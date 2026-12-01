"""Prepare every arcade stage using the original program and scenery controllers."""
import argparse
from concurrent.futures import ProcessPoolExecutor
import json
from pathlib import Path
import shutil
from arcade_core import ArcadeCore,ROOT
from import_pictures import save_frame,update_catalog

def prepare(job):
 game,index,name=job;identity=f'arcade-stage-{index:02d}'
 gallery=ROOT/'library'/('kinst' if game==1 else 'kinst2');state=gallery/f'stages/{identity}.state'
 c=ArcadeCore(game);c.engine.ki_stage(index)
 c.load(ROOT/f'work/ki{game}-{"ready" if game==1 else "select"}.state')
 end=2960 if game==1 else 5076
 while c.engine.ki_frame()<end:
  frame=c.engine.ki_frame()+1;buttons=0
  if game==1:
   if 2544<=frame<2574 and (frame-2544)%10<5:buttons|=1<<11
   if 2582<=frame<2662 and (frame-2582)%20<6:buttons|=1<<10
  confirm=2730 if game==1 else 4560
  if confirm<=frame<confirm+120 and (frame-confirm)%15<5:buttons|=1
  c.run(1,buttons)
 c.engine.ki_freeze(1);c.run(4);c.save(state)
 first=c.image(True);frame=save_frame(first,gallery,f'stages/{identity}.png','Original arcade scene compositor')
 c.run(23);later=c.image(True)
 from PIL import ImageChops
 changed=sum(p!=(0,0,0) for p in ImageChops.difference(first,later).getdata())
 (ROOT/'work/arcade-stages').mkdir(exist_ok=True)
 later.save(ROOT/f'work/arcade-stages/{game}-{index:02d}.png')
 print(game,index,name,'moving pixels',changed,flush=True)
 return {'id':identity,'name':name,'category':'Stages','source':'Live original arcade scenery / pre-rendered 320 × 240 source',
         'frames':[frame],'stage':{'engine':'arcade','state':f'stages/{identity}.state','index':index,'camera':[0]*6}}

def main():
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('--jobs',type=int,default=2);p.add_argument('--game',type=int,choices=(1,2));a=p.parse_args()
 groups=json.loads((ROOT/'tools/audio_groups.json').read_text());jobs=[]
 for game,key in [(1,'kinst'),(2,'kinst2')]:
  if a.game and a.game!=game:continue
  gallery=ROOT/'library'/key;folder=gallery/'stages';folder.mkdir(exist_ok=True)
  raw=ROOT/f'work/{key}.raw'
  if not (folder/'disk.raw').exists():
   try:(folder/'disk.raw').hardlink_to(raw)
   except OSError:shutil.copyfile(raw,folder/'disk.raw')
  roms=ROOT/f'work/rom{game}'
  for path in roms.iterdir():
   if path.is_file():shutil.copyfile(path,folder/(f'ki{game}.u98' if path.suffix=='.u98' else path.name))
  indices=list(range(16)) if game==1 else [0,1,3,4,5,6,7,8,9,10,11,12,15]
  jobs.extend((game,index,name) for index,name in zip(indices,groups[key]['stages']))
 with ProcessPoolExecutor(max_workers=a.jobs,max_tasks_per_child=1) as pool:
  for asset,job in zip(pool.map(prepare,jobs),jobs):
   gallery=ROOT/'library'/('kinst' if job[0]==1 else 'kinst2')
   update_catalog(gallery,[asset],lambda old:old['id']==asset['id'] or old['id']=='render-stage')

if __name__=='__main__':main()
