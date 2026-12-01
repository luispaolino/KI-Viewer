"""Capture the original animated selection screens as labelled composite UI previews."""
import argparse
from pathlib import Path
from import_pictures import ROOT,save_frame,update_catalog

def gold():
 from gold_core import GoldCore
 from import_gold import read_rom,DEFAULT_ROM
 gallery=ROOT/'library/kigold';folder=ROOT/'work/gold-selection';folder.mkdir(exist_ok=True)
 core=GoldCore(ROOT/'dist/runtime/parallel_n64_libretro.dll',read_rom(DEFAULT_ROM),folder,fast_audio=True)
 try:
  core.run(1000);core.press('START');core.run(80);frames=[]
  for tick in range(240):
   core.run(video=tick%4==0)
   if tick%4==0:frames.append(save_frame(core.image,gallery,f'selection/screen/{len(frames):03d}.png',f'Gold selection screen / VI {tick}'))
 finally:core.close()
 asset={'id':'selection-screen-animation','name':'UI · Animated character-select screen','category':'Other','frames':frames,
        'source':'Original Gold selection screen / rendered composite, includes figures and animated background / silent',
        'clips':[{'name':'Character selection','frames':list(range(len(frames))),'rate':15,'timing':'Original N64 playback timing'}]}
 update_catalog(gallery,[asset],lambda a:a['id']==asset['id'])
 print('Gold selection screen:',len(frames),'frames',flush=True)

def arcade(game):
 from arcade_core import ArcadeCore
 gallery=ROOT/'library'/('kinst' if game==1 else 'kinst2');c=ArcadeCore(game)
 c.load(ROOT/f'work/ki{game}-{"menu" if game==1 else "select"}.state')
 frames=[]
 for tick in range(60 if game==1 else 120):
  c.run()
  if tick%4==0:frames.append(save_frame(c.image(),gallery,f'selection/screen/{len(frames):03d}.png',f'Arcade selection screen / frame {c.engine.ki_frame()}'))
 asset={'id':'selection-screen-animation','name':'UI · Animated character-select screen','category':'Other','frames':frames,
        'source':'Original arcade selection screen / rendered composite, includes figures and animated background / silent',
        'clips':[{'name':'Character selection','frames':list(range(len(frames))),'rate':58.9634/4,'timing':'Original arcade playback timing'}]}
 update_catalog(gallery,[asset],lambda a:a['id']==asset['id'])
 print('KI',game,'selection screen:',len(frames),'frames',flush=True)

if __name__=='__main__':
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('game',choices=('1','2','gold'));a=p.parse_args()
 if a.game=='gold':gold()
 else:arcade(int(a.game))
