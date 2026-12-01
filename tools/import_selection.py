"""Decode the arcade character-select/versus figures, separately from gameplay banks."""
import argparse
import mmap
from struct import unpack_from
from import_fighters import DISK_LAYOUT,FIGHTERS,decode_sprite,decode_light_sprite,LIGHT_MASK,disk_palette
from import_pictures import ROOT,save_frame,update_catalog

FIGURES={
 'kinst':[(0x35F79C4,1),(0x3610B08,0),(0x3626B7C,7),(0x36428E0,4),
          (0x365BFF8,4),(0x3660458,5),(0x36728B0,5),(0x3676A60,6),(0x368DE98,6),(0x369EF70,9),
          (0x36BAD3C,8),(0x36D8528,2),(0x36EABCC,3),(0x37076CC,3),(0x370AE0C,10),(0x372F1B4,10)],
 'kinst2':[(0x6392748,5),(0x63BC8D8,1),(0x63E0808,8),(0x6402218,0),
           (0x6427C70,4),(0x6452838,3),(0x647CA10,2),(0x6497BB0,9),
           (0x64B9AE0,7),(0x64E0B60,6),(0x6501260,10)]}

def figures(game,raw,gallery):
 with raw.open('rb') as f,mmap.mmap(f.fileno(),0,access=mmap.ACCESS_READ) as data:
  for group,character in FIGURES[game]:
   name=FIGHTERS[game][character];count=unpack_from('<H',data,group+2)[0];size=unpack_from('<I',data,group+4)[0]
   offsets=unpack_from('<'+'I'*count,data,group+8);addresses=sorted(set(offsets)-{size})
   palette=disk_palette(data,DISK_LAYOUT[game][2],DISK_LAYOUT[game][3][character])
   frames=[];known={};identity=f'selection-figure-{group:08x}'
   for offset,limit in zip(addresses,addresses[1:]+[size]):
    try: image,x,y=decode_sprite(data,group+offset,group+limit,palette)
    except ValueError: image,x,y=decode_light_sprite(data,group+offset,group+limit,LIGHT_MASK)
    known[offset]=len(frames)
    frames.append(save_frame(image,gallery,f'selection/{identity}/{len(frames):03d}.png',f'Disk 0x{group+offset:08X}',x,y))
   title='Selection / versus animation · '+name
   if game=='kinst' and group in (0x365BFF8,0x36728B0,0x368DE98,0x37076CC,0x372F1B4):title+=' · additional layer'
   yield {'id':identity,'name':title,'category':'Other','frames':frames,
          'source':f'Original arcade selection/versus sprite bank 0x{group:08X} / fighter palette',
          'clips':[{'name':title,'frames':[known[o] for o in offsets if o in known],'rate':15,'timing':'Preview timing'}]}

if __name__=='__main__':
 from pathlib import Path
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('set',choices=FIGURES);p.add_argument('raw',type=Path);a=p.parse_args()
 gallery=ROOT/'library'/a.set;assets=list(figures(a.set,a.raw,gallery))
 update_catalog(gallery,assets,lambda a:a['id'].startswith('selection-figure-'))
 print(a.set,len(assets),'selection/versus animations,',sum(len(a['frames']) for a in assets),'frames')
