"""Exercise native stage scrolling and paused checkpoints on every prepared stage."""
import ctypes as ct
import sys
from pathlib import Path
from PIL import ImageChops
from arcade_core import ArcadeCore, ROOT

out=ROOT/'work/arcade-camera-tests'
out.mkdir(exist_ok=True)
report=[]
try:
    for game in (1,2):
        core=ArcadeCore(game,Path(sys.argv[1]).resolve() if len(sys.argv)>1 else None)
        engine=core.engine
        engine.ki_scroll.argtypes=[ct.c_float,ct.c_int]
        engine.ki_scroll_info.argtypes=[ct.POINTER(ct.c_float)]
        engine.ki_snapshot.argtypes=[ct.c_void_p,ct.c_int]
        engine.ki_snapshot.restype=ct.c_size_t
        catalog=ROOT/'library'/('kinst' if game==1 else 'kinst2')
        for state in sorted((catalog/'stages').glob('*.state')):
            core.load(state);engine.ki_freeze(1);core.run(4)
            size=engine.ki_snapshot(None,0);saved=ct.create_string_buffer(size);engine.ki_snapshot(saved,0)
            before=core.image(True);frame=engine.ki_frame();shots=[];positions=[];bound=None
            for position,name in ((-1,'left'),(0,'center'),(1,'right')):
                engine.ki_snapshot(saved,1);engine.ki_scroll(position,1);core.run(4)
                image=core.image(True);info=(ct.c_float*6)();engine.ki_scroll_info(info)
                shots.append(image);positions.append(info[1]);bound=bool(info[4]);image.save(out/f'ki{game}-{state.stem}-{name}.png')
                if game==1 and core.ram[0x86238] not in (5,6):
                    # The top HUD can write after the scene's border pass;
                    # compare the lower clipping edge where the stale floor
                    # artefact occurred, without admitting HUD into scenery.
                    edge=image.crop((313,96,320,240))
                    if edge.getbbox() or ImageChops.difference(edge,core.image(False).crop((313,96,320,240))).getbbox():
                        raise AssertionError(f'KI1 {state.stem}: stale pixels in the game clipping border')
                expected=info[2]+(info[3]-info[2])*(position+1)/2
                if bound and abs(info[1]-expected)>16:raise AssertionError(f'KI{game} {state.stem}: camera missed target {info[1]} vs {expected}')
                engine.ki_snapshot(saved,1)
                after=ct.create_string_buffer(size);engine.ki_snapshot(after,0)
                if saved.raw!=after.raw:raise AssertionError('Paused camera changed the machine checkpoint')
                if engine.ki_frame()!=frame or ImageChops.difference(core.image(True),before).getbbox():raise AssertionError('Paused camera changed the live frame or compositor')
            changed=sum(pixel!=(0,0,0) for pixel in ImageChops.difference(shots[0],shots[2]).getdata())
            if bound and changed<1000:raise AssertionError(f'KI{game} {state.stem}: stage did not reveal different scenery')
            if abs(positions[0]-positions[2])<16:raise AssertionError(f'KI{game} {state.stem}: native camera did not move')
            kind='native corners' if bound else 'screen-aligned sky without corners' if changed<1000 else 'scrolling scene without fixed corners'
            line=f'KI{game} {state.stem}: {kind}, native camera moved ({changed} changed pixels); paused state/compositor restored.'
            report.append(line);print(line,flush=True)
            (out/'results.txt').write_text('\n'.join(report))
        if game==1:
            core.load(catalog/'stages/arcade-stage-00.state');engine.ki_freeze(1);core.run(4)
            for step in range(21):
                engine.ki_scroll(-1+step/10,1);core.run(2)
                edge=core.image(True).crop((313,96,320,240))
                if edge.getbbox() or ImageChops.difference(edge,core.image(False).crop((313,96,320,240))).getbbox():
                    raise AssertionError('Boxing Gym camera sweep exposed stale edge pixels')
            report.append('Boxing Gym: 21-position camera sweep retained the original lower-right framebuffer clipping border.')
            (out/'results.txt').write_text('\n'.join(report))
except Exception as error:
    report.append(repr(error));(out/'results.txt').write_text('\n'.join(report));raise
