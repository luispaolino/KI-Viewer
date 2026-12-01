// Headless original arcade program runner. CPU and devices: UltraCombo (MIT).
#include "cpu.h"
#include "mem.h"
#include "ide.h"
#include "machine.h"
#include "game.h"
#include "sound.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>
#ifdef _WIN32
#define API __declspec(dllexport)
#else
#define API
#endif

static int frame, over, snd, stage_override = -1, second_game, freeze;
bool viewer_silent;
static uint8_t backgrounds[2][320*240*2], shown_background[320*240*2];
static FILE *sprite_trace;
static FILE *object_trace;
static FILE *pixel_trace;
static uint32_t seen[8192];
static unsigned seen_count;
static unsigned bg_first, bg_last, histogram[65536];
static unsigned sprite_return;
static int stage_sprite;
static int skipped;
static unsigned layered_owner;
static uint8_t frozen_fighters[512];
static int scroll_enabled;
static float scroll_position, scroll_origin;
static float view_height;
static int32_t applied_height;
static int32_t view_origin;
// Entry-state barrels can be restored after previewing the Helipad's open side.
// The original 88008B0C destructor clears the entire 256-byte object slot.
static uint8_t helipad_barrels[40][256];

static int vertical_supported(void) {
    unsigned stage=ram2[0x86238];return !second_game && (stage==5||stage==6);
}
static float vertical_limit(void) {
    // The castle skyline has less painted coverage below its building bases.
    return vertical_supported()?(ram2[0x8623a]==7?32:96):0;
}
static int wall_supported(void) {return second_game && (ram2[0x7f5704]==0||ram2[0x7f5704]==4);}
static int stage_expanded(void) {
    return wall_supported() && (ram2[0x7f5704]==4 ? ram2[0x7fe9ec]==0&&ram2[0x7fe9ed]==0 : ram2[0x7fea18]!=0);
}

static int32_t ram_word(unsigned offset) {int32_t value;memcpy(&value,ram2+offset,4);return value;}
static void scroll_bounds(float *low,float *high,int *bounded) {
    if(second_game) {
        int16_t lo;uint16_t hi;memcpy(&lo,ram2+0x7fe9ec,2);memcpy(&hi,ram2+0x7fe9ee,2);
        *low=lo;*high=hi;
    } else {
        unsigned stage=ram2[0x86238];
        *low=0;*high=stage<16 ? ram_word(0xe450+stage*4) : 0;
    }
    // Sky and automatically scrolling sequences do not define finite ends.
    *bounded=*high>*low && *high-*low<8192;
    if(!*bounded) {
        unsigned stage=ram2[second_game?0x7f5704:0x86238];
        if(stage==5) {
            unsigned camera=second_game?0x7f5680:0x861c0;
            int64_t width=second_game?0x1d4c0:0x25990,depth=second_game?0x2c000:0x37e06;
            float limit=(float)(width-width*ram_word(camera+12)/depth)/256.f;
            if(limit<0) limit=0;
            *low=-limit;*high=limit;
        } else {*low=scroll_origin-640;*high=scroll_origin+640;}
    }
}
static void scroll_camera(void) {
    float low,high;int bounded;scroll_bounds(&low,&high,&bounded);
    int32_t target=(int32_t)lroundf((low+(high-low)*(scroll_position+1)*.5f)*256);
    unsigned camera=(unsigned)cpu.r[3];
    if(camera<0x88000000u||camera>=0x887ffffcu) return;
    // Replace the horizontal target at the common camera-controller exit,
    // before its normal projection/parallax and draw passes. Fighters retain
    // their original positions, and all scenery continues to execute normally.
    memcpy(ram2+(second_game?0x7f79fc:0x884ec),&target,4);
    memcpy(ram2+camera-0x88000000u,&target,4);
    // Unlike ordinary baked rooms, bridge/rooftop floors use camera height.
    if(vertical_supported()) {
        int32_t offset=(int32_t)lroundf(view_height*256);
        // Rooftop scripts ease their own height after this controller. Anchor
        // manual views to the entry height so that easing cannot feed back
        // into the next frame and gradually cancel the requested offset.
        int rooftop=ram2[0x86238]==6;
        applied_height=rooftop?0:offset;
        int32_t height=(rooftop?view_origin:ram_word(camera-0x88000000u+4))+offset;
        memcpy(ram2+camera-0x88000000u+4,&height,4);
    }
}

static bool scenery_object(unsigned owner) {
    if(owner>=0x887fc0b0u && owner<0x887fe8b0u)
        return ram2[owner-0x88000000u]>=0x22;
    return true;
}

uint64_t machine_frame(void) { return frame; }
void viewer_instruction(unsigned pc) {
    if(applied_height && pc==0x8800099cu) {
        int32_t height=ram_word(0x861c4)-applied_height;
        memcpy(ram2+0x861c4,&height,4);applied_height=0;
    }
    if(scroll_enabled && pc==(second_game?0x88001e58u:0x88000ed0u)) scroll_camera();
    if(second_game && pc==0x8800330cu) layered_owner=(unsigned)cpu.r[30];
    // Skip fighter entries in the scene draw list; scenery entries still run.
    if(freeze && second_game && pc==0x88002944u &&
       ((unsigned)cpu.r[30]==0x887fc0b0u || (unsigned)cpu.r[30]==0x887fc1b0u)) {cpu.r[26]=0;skipped++;}
    if(freeze && !second_game && pc==0x88001854u &&
       ((unsigned)cpu.r[30]==0x8808bc00u || (unsigned)cpu.r[30]==0x8808bd00u)) cpu.r[26]=0;
    if(pc==sprite_return) stage_sprite=0;
    if(pc==(second_game?0x88017bc8u:0x880107a8u)) {
        unsigned ra=cpu.r[31], owner=0;memcpy(&owner,ram2+(second_game?0x7f676c:0x87278),4);
        if(second_game && ra==0x8800331cu) owner=layered_owner;
        stage_sprite=second_game ? ra==0x88020128u || ((ra==0x8800331cu || ra==0x88002b48u) && scenery_object(owner)) :
            ra==0x88019460u || (ra==0x880019e0u && owner!=0x8808bc00u && owner!=0x8808bd00u) || (ra==0x8800cf48u && owner>=2 && owner<48);
        if(object_trace) fprintf(object_trace,"ENTRY %08x %08x %d\n",ra,owner,stage_sprite);
        sprite_return=ra;
    }
    if (stage_override >= 0 && pc == (second_game ? 0x88000724u : 0x88000538u))
        cpu.r[2] = (unsigned)stage_override;
}
void probe_store(unsigned address, unsigned long long value, int count) {
    unsigned pc = cpu.cur_pc;
    if ((pc&0xfffc0000u)==0x88000000u) histogram[(pc-0x88000000u)/4]+=count;
    bool flat_background=second_game ? pc>=0x8801c800u && pc<=0x88020500u :
        (pc>=0x8800c600u && pc<=0x8800cc00u) || (pc>=0x88018a00u && pc<=0x8801d600u);
    // KI1 clears its seven rightmost clipping columns after drawing a normal
    // arena. Retain that real game pass so moving the camera cannot expose
    // old scenery pixels at the edge of our separate background compositor.
    bool scenery_border=!second_game && (pc==0x8800135cu||pc==0x88001360u||pc==0x88001364u);
    if(pixel_trace) for(int i=0;i<2;i++) {
        unsigned offset=address-(i?0x58000u:0x30000u);
        if(offset<=sizeof backgrounds[i]-count && offset%640>=624)
            fprintf(pixel_trace,"%d %08x %d %u %u %d %016llx %d\n",frame,pc,i,offset/640,offset%640/2,count,value,
                stage_sprite||flat_background||scenery_border||(pc>=bg_first&&pc<=bg_last));
    }
    if (!stage_sprite && !flat_background && !scenery_border && (pc < bg_first || pc > bg_last)) return;
    for (int i=0;i<2;i++) {
        unsigned offset = address-(i ? 0x58000u : 0x30000u);
        if (offset <= sizeof backgrounds[i]-count) memcpy(backgrounds[i]+offset,&value,count);
    }
}
void probe_sprite(unsigned pc) {
    if(pc!=(second_game?0x88017d18u:0x88010918u)) return;
    unsigned ra=cpu.r[31],owner=0;memcpy(&owner,ram2+(second_game?0x7f676c:0x87278),4);
    if(second_game && ra==0x8800331cu) owner=layered_owner;
    stage_sprite=second_game ? ra==0x88020128u || ((ra==0x8800331cu || ra==0x88002b48u) && scenery_object(owner)) :
        ra==0x88019460u || (ra==0x880019e0u && owner!=0x8808bc00u && owner!=0x8808bd00u) || (ra==0x8800cf48u && owner>=2 && owner<48);
    sprite_return=ra;
    if (!sprite_trace) return;
    unsigned ptr = (unsigned)cpu.r[3];
    if (ptr < 0x88000000 || ptr >= 0x887f0000) return;
    for (unsigned i=0;i<seen_count;i++) if (seen[i]==ptr) return;
    if (seen_count==8192) return;
    seen[seen_count++]=ptr;
    if(object_trace) {
        unsigned owner=0; memcpy(&owner,ram2+(second_game?0x7f676c:0x88410),4);
        fprintf(object_trace,"%08x %08x",ptr,(unsigned)cpu.r[31]);
        for(int i=16;i<32;i++) fprintf(object_trace," %08x",(unsigned)cpu.r[i]);
        fprintf(object_trace," owner=%08x",owner);
        if(owner>=0x88000000 && owner<0x887fff00) {
            for(int i=0;i<64;i++) {unsigned v;memcpy(&v,ram2+owner-0x88000000+i*4,4);fprintf(object_trace," %08x",v);}
        }
        fprintf(object_trace,"\n");
    }
    const uint8_t *palette=ram0;
    for (int i=0;i<48;i++) {
        const tlb_entry_t *t=&cpu.tlb[i];
        unsigned mask=(unsigned)(t->mask|0x1fff);
        if (((unsigned)t->hi & ~mask) || !(t->lo0&2)) continue;
        if (!(t->lo0&t->lo1&1) && ((t->hi^cpu.cp0[CP0_ENTRYHI])&255)) continue;
        const uint8_t *p=mem_ptr((unsigned)((t->lo0>>6)&0xffffff)<<12);
        if(p) palette=p;
        break;
    }
    unsigned header[4]={frame,ptr,(unsigned)cpu.r[31],(unsigned)cpu.r[22]};
    fwrite(header,sizeof header,1,sprite_trace);
    fwrite(palette,256,1,sprite_trace);
    fwrite(ram2+ptr-0x88000000,65536,1,sprite_trace);
}

API int ki_open(int ki2,const char *boot,const char *disk,const char *romdir) {
    second_game=ki2; game_select(game_find(ki2 ? "ki2" : "ki1"));
    bg_first=ki2 ? 0x8802d7d8u : 0x88030cccu;bg_last=ki2 ? 0x8802dd00u : 0x88030d0cu;
    FILE *f=fopen(boot,"rb"); if(!f) return 0;
    int ok=fread(rom,1,ROM_SIZE,f)==ROM_SIZE; fclose(f); if(!ok) return 0;
    if(!ide_open(disk,"",game.cyls,game.heads,game.secs,game.serial_offset)) return 0;
    if(!sound_init(romdir)) return 0;
    hw=(hw_t){.p1=~0u,.p2=~0u,.volume=~0u,.dsw=~0u};
    cpu_reset(); return 1;
}
API int ki_state(const char *path,int load) {
    FILE *f=fopen(path,load ? "rb" : "wb"); if(!f) return 0;
    void *parts[]={&frame,&over,&snd,&hw,ram};
    size_t lengths[]={sizeof frame,sizeof over,sizeof snd,sizeof hw,RAM_SIZE};
    int ok=1;
    for(int i=0;i<5;i++) ok &= (load ? fread(parts[i],lengths[i],1,f):fwrite(parts[i],lengths[i],1,f))==1;
    size_t (*states[])(uint8_t*,bool)={cpu_state,ide_state,sound_state};
    for(int i=0;i<3;i++) {
        size_t n=states[i](NULL,false); uint8_t *buf=malloc(n);
        if(load) { ok &= fread(buf,n,1,f)==1; if(ok) states[i](buf,true); }
        else { states[i](buf,false); ok &= fwrite(buf,n,1,f)==1; }
        free(buf);
    }
    fclose(f);
    if(load) {
        video_invalidate(); memset(backgrounds,0,sizeof backgrounds);
        memset(shown_background,0,sizeof shown_background);stage_sprite=0;sprite_return=0;
        memcpy(frozen_fighters,ram2+game.fighter_p1,sizeof frozen_fighters);
        scroll_origin=ram_word(second_game?0x7f5680:0x861c0)/256.f;
        view_origin=ram_word(second_game?0x7f5684:0x861c4);
        scroll_enabled=0;scroll_position=0;view_height=0;applied_height=0;
        memset(helipad_barrels,0,sizeof helipad_barrels);
        if(second_game&&ram2[0x7f5704]==4) {
            for(int i=0;i<40;i++) {
                unsigned offset=0x7fc0b0+i*256;
                if(ram2[offset]==0x33) memcpy(helipad_barrels[i],ram2+offset,256);
            }
        }
    }
    return ok;
}
// In-memory checkpoints also preserve the compositor, unlike disk entry-point
// loads. Paused camera redraws therefore neither advance the live simulation
// nor leave a cleared/partially rebuilt background when playback resumes.
API size_t ki_snapshot(uint8_t *buffer,int load) {
    void *parts[]={&frame,&over,&snd,&hw,ram,backgrounds,shown_background,
        &sprite_return,&stage_sprite,&layered_owner,frozen_fighters,
        &scroll_enabled,&scroll_position,&scroll_origin,&view_height,&applied_height,&view_origin,helipad_barrels};
    size_t lengths[]={sizeof frame,sizeof over,sizeof snd,sizeof hw,RAM_SIZE,
        sizeof backgrounds,sizeof shown_background,sizeof sprite_return,sizeof stage_sprite,
        sizeof layered_owner,sizeof frozen_fighters,sizeof scroll_enabled,sizeof scroll_position,sizeof scroll_origin,sizeof view_height,sizeof applied_height,sizeof view_origin,sizeof helipad_barrels};
    size_t offset=0;
    for(unsigned i=0;i<sizeof parts/sizeof parts[0];i++) {
        if(buffer) {if(load) memcpy(parts[i],buffer+offset,lengths[i]);else memcpy(buffer+offset,parts[i],lengths[i]);}
        offset+=lengths[i];
    }
    size_t (*states[])(uint8_t*,bool)={cpu_state,ide_state,sound_state};
    for(int i=0;i<3;i++) {
        size_t count=states[i](NULL,false);
        if(buffer) states[i](buffer+offset,load!=0);
        offset+=count;
    }
    if(buffer&&load) video_invalidate();
    return offset;
}
API void ki_scroll(float position,int enabled) {
    scroll_position=isfinite(position)?fmaxf(-1,fminf(1,position)):0;scroll_enabled=enabled!=0;
}
API void ki_scroll_info(float *info) {
    int bounded;scroll_bounds(info+2,info+3,&bounded);
    info[0]=scroll_position;info[1]=ram_word(second_game?0x7f5680:0x861c0)/256.f;
    info[4]=(float)bounded;info[5]=(float)scroll_enabled;
}
API void ki_stage_view(float height,int broken) {
    // Lower angles expose unmodelled undersides; bound higher views to the
    // useful platform coverage. Fixed-room props keep their original framing.
    view_height=vertical_supported()&&isfinite(height)?fmaxf(0,fminf(vertical_limit(),height)):0;
    if(wall_supported()) {
        int current=stage_expanded();
        if((broken!=0)!=current) {
            if(ram2[0x7f5704]==4) {
                // 880087EC opens the Helipad's left boundary. Its destroyed
                // barrels are then removed by 880086D0 -> 8800651C -> 88008B0C.
                uint16_t left=broken?0:(uint16_t)ram_word(0x16b9c+4*4);
                memcpy(ram2+0x7fe9ec,&left,2);
                for(int i=0;i<40;i++) if(helipad_barrels[i][0]) {
                    if(broken) memset(ram2+0x7fc0b0+i*256,0,256);
                    else memcpy(ram2+0x7fc0b0+i*256,helipad_barrels[i],256);
                }
            } else {
                ram2[0x7fea18]=broken?1:0;
                // 88008820 opens Sabrewulf's right range to 700. Its native
                // renderer handles the corresponding broken-wall masking.
                uint16_t right=broken?700:(uint16_t)((uint32_t)ram_word(0x16b9c)>>16);
                memcpy(ram2+0x7fe9ee,&right,2);
            }
        }
    }
}
API void ki_stage_features(float *info) {
    info[0]=(float)vertical_supported();info[1]=0;info[2]=vertical_limit();
    info[3]=(float)wall_supported();info[4]=(float)stage_expanded();
}
API void ki_stage(int index) { stage_override=index; }
API void ki_freeze(int enabled) {
    freeze=enabled; viewer_silent=enabled!=0;
    if(enabled) memcpy(frozen_fighters,ram2+game.fighter_p1,sizeof frozen_fighters);
}
API int ki_frame(void) { return frame; }
API int ki_skipped(void) { return skipped; }
API unsigned *ki_histogram(void) { return histogram; }
API void ki_background(unsigned first,unsigned last) { bg_first=first;bg_last=last; }
API uint8_t *ki_ram(void) { return ram2; }
API const char *ki_disasm(unsigned pc,char *buf) {
    unsigned op=0; if(pc>=0x88000000 && pc<0x88800000) memcpy(&op,ram2+pc-0x88000000,4);
    return cpu_disasm(pc,op,buf);
}
API void ki_trace(const char *path) {
    if(sprite_trace) fclose(sprite_trace);
    if(object_trace) fclose(object_trace);
    sprite_trace=path && *path ? fopen(path,"wb") : NULL; seen_count=0;
    object_trace=NULL;
    if(path && *path) {char out[4096];snprintf(out,sizeof out,"%s.objects",path);object_trace=fopen(out,"w");}
}
API void ki_trace_pixels(const char *path) {
    if(pixel_trace) fclose(pixel_trace);
    pixel_trace=path&&*path?fopen(path,"w"):NULL;
}
API void ki_run(int count,unsigned p1,unsigned p2) {
    for(int f=0;f<count;f++) {
        frame++; hw.p1=~p1; hw.p2=~p2;
        if(freeze) {
            // Hold combatant state while the scenery's own entities advance.
            memcpy(ram2+game.fighter_p1,frozen_fighters,sizeof frozen_fighters);
            ram2[game.health_p1]=ram2[game.health_p1+game.health_step]=game.health_max;
            ram2[game.timer_tick]=0; ram2[game.timer_ones]=9; ram2[game.timer_tens]=9;
        }
        for(int line=0;line<262;line++) {
            if(line==240) {
                video_vblank();
                memcpy(shown_background,backgrounds[(hw.vram_control&4)?1:0],sizeof shown_background);
                cpu_set_irq(0,true);
            }
            if(line==0) cpu_set_irq(0,false);
            int remain=(int)(100000000/FRAME_HZ/262);
            while(remain>0) {
                int slice=remain<256?remain:256, want=slice-over;
                if(want<=0) over=-want;
                else {
                    int ran=(int)cpu_run(want);
                    if(cpu_idle) {
                        int rest=remain-slice+want;
                        if(ran<rest) {cpu_skip(rest-ran);ran=rest;}
                        want=rest;slice=remain;
                    }
                    over=ran>want?ran-want:0;
                }
                ide_tick(slice); snd+=slice; if(!freeze) sound_run(snd/10); snd%=10; remain-=slice;
            }
        }
    }
}
API void ki_pixels(uint8_t *out,int background) {
    const uint16_t *pixels=background ? (const uint16_t*)shown_background : video_base();
    for(int i=0;i<320*240;i++) {
        uint16_t v=pixels[i]; unsigned r=v&31,g=v>>5&31,b=v>>10&31;
        out[i*4]=(b<<3)|(b>>2); out[i*4+1]=(g<<3)|(g>>2); out[i*4+2]=(r<<3)|(r>>2);out[i*4+3]=255;
    }
}
