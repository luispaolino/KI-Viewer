"""Check stage-specific vertical views and both KI2 arena expansions."""
import ctypes as ct
import sys
from pathlib import Path
from PIL import ImageChops
from arcade_core import ArcadeCore, ROOT

out=ROOT/'work/arcade-stage-view-tests';out.mkdir(exist_ok=True)
report=[]
try:
 for game in (1,2):
  core=ArcadeCore(game,Path(sys.argv[1]).resolve() if len(sys.argv)>1 else None);e=core.engine
  e.ki_stage_view.argtypes=[ct.c_float,ct.c_int];e.ki_stage_features.argtypes=[ct.POINTER(ct.c_float)]
  e.ki_scroll.argtypes=[ct.c_float,ct.c_int];e.ki_snapshot.argtypes=[ct.c_void_p,ct.c_int];e.ki_snapshot.restype=ct.c_size_t
  gallery=ROOT/'library'/('kinst' if game==1 else 'kinst2')
  for state in sorted((gallery/'stages').glob('*.state')):
   core.load(state);e.ki_freeze(1);core.run(4)
   saved=ct.create_string_buffer(e.ki_snapshot(None,0));e.ki_snapshot(saved,0)
   features=(ct.c_float*5)();e.ki_stage_features(features)
   supported=bool(features[0]);expected=game==1 and int(state.stem[-2:]) in (5,6,7,8,9)
   if supported!=expected:raise AssertionError('Vertical capability does not match audited floor renderer')
   if bool(features[3])!=(game==2 and int(state.stem[-2:]) in (0,4)):raise AssertionError('Expansion capability does not match native boundary-writing routines')
   shots=[];heights=[];maximum=float(features[2]) if supported else 96
   for height in (0,maximum/2,maximum):
    e.ki_snapshot(saved,1);e.ki_stage_view(height,0);e.ki_scroll(0,1);core.run(4)
    image=core.image(True);shots.append(image)
    if supported:image.save(out/f'ki{game}-{state.stem}-height{int(height)}.png')
    camera=0x861c0 if game==1 else 0x7f5680
    heights.append(ct.c_int32.from_address(ct.addressof(core.ram.contents)+camera+4).value/256)
    e.ki_snapshot(saved,1);restored=ct.create_string_buffer(len(saved));e.ki_snapshot(restored,0)
    if saved.raw!=restored.raw:raise AssertionError('View change altered a paused machine checkpoint')
   diff=ImageChops.difference(shots[0],shots[-1]);changed=sum(p!=(0,0,0) for p in diff.get_flattened_data())
   if supported:
    if changed<1000:raise AssertionError('Vertical view did not reveal stage artwork')
    actual_offset=heights[-1]-heights[0]
    if actual_offset<=0 or abs(actual_offset-2*(heights[1]-heights[0]))>.02:raise AssertionError('Vertical projection did not follow the requested height')
    zeros=lambda im:sum(pixel==(0,0,0) for pixel in im.get_flattened_data())
    if zeros(shots[-1])-zeros(shots[0])>1536:raise AssertionError('Vertical view exposed a large unpainted region')
    live=[]
    for height in (0,maximum):
     e.ki_snapshot(saved,1);e.ki_stage_view(height,0);e.ki_scroll(0,1);core.run(48)
     live.append(ct.c_int32.from_address(ct.addressof(core.ram.contents)+0x861c4).value/256)
    if abs(live[1]-live[0]-actual_offset)>.05:raise AssertionError('Vertical offset drifted during playback')
   elif changed:raise AssertionError('Unsupported vertical movement displaced fixed-room graphics')
   if game==2 and state.stem.endswith('-00'):
    wall=[]
    for broken in (0,1,0):
     e.ki_snapshot(saved,1);e.ki_stage_view(0,broken);e.ki_scroll(1,1);core.run(8)
     info=(ct.c_float*6)();e.ki_scroll_info.argtypes=[ct.POINTER(ct.c_float)];e.ki_scroll_info(info);e.ki_stage_features(features)
     image=core.image(True);image.save(out/f'sabrewulf-{"broken" if broken else "intact"}.png');wall.append(image)
     if info[3]!=(700 if broken else 507) or bool(features[4])!=bool(broken):raise AssertionError('Sabrewulf wall state/bounds are incorrect')
    if ImageChops.difference(wall[0],wall[1]).getbbox() is None:raise AssertionError('Expanded room was not rendered')
    if ImageChops.difference(wall[0],wall[2]).getbbox():raise AssertionError('Intact wall state was not restored')
    # Also toggle during live playback, without reloading the entry point.
    e.ki_stage_view(0,1);core.run(8);e.ki_stage_view(0,0);core.run(8);e.ki_stage_features(features)
    if features[4]:raise AssertionError('Live wall reset failed')
    report.append('KI2 Sabrewulf: intact/broken variants, 507 -> 700 right extent, restored wall, and live toggling passed.')
   if game==2 and state.stem.endswith('-04'):
    expanded=[]
    barrel_slots=[p for p in range(0x7fc0b0,0x7fe8b0,256) if core.ram[p]==0x33]
    if len(barrel_slots)!=3:raise AssertionError('Helipad entry state has unexpected barrel objects')
    for broken in (0,1,0):
     e.ki_snapshot(saved,1);e.ki_stage_view(0,broken);e.ki_scroll(-1,1);core.run(8)
     info=(ct.c_float*6)();e.ki_scroll_info.argtypes=[ct.POINTER(ct.c_float)];e.ki_scroll_info(info);e.ki_stage_features(features)
     if info[2]!=(0 if broken else 260) or info[3]!=820 or bool(features[4])!=bool(broken):raise AssertionError('Helipad expansion bounds are incorrect')
     if broken and any(core.ram[p]==0x33 for p in barrel_slots):raise AssertionError('Broken barrels still obstruct the expanded arena')
     image=core.image(True);image.save(out/f'helipad-{"expanded" if broken else "intact"}.png');expanded.append(image)
    if ImageChops.difference(expanded[0],expanded[1]).getbbox() is None:raise AssertionError('Helipad extension was not visible')
    if ImageChops.difference(expanded[0],expanded[2]).getbbox():raise AssertionError('Helipad intact view was not restored')
    e.ki_stage_view(0,1);core.run(48);e.ki_stage_view(0,0);core.run(8);e.ki_stage_features(features)
    if features[4] or any(core.ram[p]!=0x33 for p in barrel_slots):raise AssertionError('Helipad live reset failed to restore its barrels')
    # The complete machine and barrel-entry backups must survive paused redraws.
    e.ki_snapshot(saved,1);e.ki_stage_view(0,1);core.run(4);e.ki_snapshot(saved,1)
    restored=ct.create_string_buffer(len(saved));e.ki_snapshot(restored,0)
    if restored.raw!=saved.raw:raise AssertionError('Helipad expansion changed a paused checkpoint')
    report.append('KI2 Helipad: left extent 260 -> 0, destroyed barrels, intact reset, live toggling, and paused checkpoint passed.')
   report.append(f'KI{game} {state.stem}: {"vertical enabled" if supported else "fixed vertical framing preserved"}; {changed} changed pixels; paused checkpoint restored.')
   (out/'results.txt').write_text('\n'.join(report))
 print('\n'.join(report))
except Exception as error:
 report.append(repr(error));(out/'results.txt').write_text('\n'.join(report));raise
