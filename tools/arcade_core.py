"""Headless preparation interface to the viewer's arcade interpreter."""
import ctypes as ct
from pathlib import Path
from PIL import Image

ROOT=Path(__file__).resolve().parent.parent

class ArcadeCore:
    def __init__(self, game, core_path=None):
        self.game=game
        self.engine=ct.CDLL(str(core_path or ROOT/'dist/runtime/ki_arcade.dll'))
        for name,args,result in (
            ('ki_open',[ct.c_int,ct.c_char_p,ct.c_char_p,ct.c_char_p],ct.c_int),
            ('ki_state',[ct.c_char_p,ct.c_int],ct.c_int),
            ('ki_run',[ct.c_int,ct.c_uint,ct.c_uint],None),
            ('ki_pixels',[ct.c_void_p,ct.c_int],None),
            ('ki_ram',[],ct.POINTER(ct.c_ubyte)),
            ('ki_trace',[ct.c_char_p],None),
        ):
            method=getattr(self.engine,name);method.argtypes=args;method.restype=result
        folder=ROOT/f'work/rom{game}'
        boot=folder/('ki-l15d.u98' if game==1 else 'ki2-l14.u98')
        disk=ROOT/f'work/{"kinst" if game==1 else "kinst2"}.raw'
        if not self.engine.ki_open(game==2,str(boot).encode(),str(disk).encode(),str(folder).encode()):
            raise RuntimeError('Could not open arcade inputs')
        self.ram=self.engine.ki_ram()
    def load(self,path):
        if not self.engine.ki_state(str(Path(path).resolve()).encode(),1): raise RuntimeError('Cannot load arcade state')
    def save(self,path):
        if not self.engine.ki_state(str(Path(path).resolve()).encode(),0): raise RuntimeError('Cannot save arcade state')
    def run(self,count=1,p1=0,p2=0): self.engine.ki_run(count,p1,p2)
    def image(self,background=False):
        pixels=ct.create_string_buffer(320*240*4);self.engine.ki_pixels(pixels,background)
        return Image.frombytes('RGBA',(320,240),pixels.raw,'raw','BGRA').convert('RGB')

if __name__=='__main__':
    import sys,time
    g=int(sys.argv[1]);c=ArcadeCore(g);c.load(ROOT/f'work/ki{g}-select.state');t=time.time()
    c.run(20);c.image().save(ROOT/f'work/arcade-select{g}.png')
    print('frame',c.engine.ki_frame(),'elapsed',time.time()-t,flush=True)
