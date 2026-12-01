using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

namespace KIViewer
{
    internal static class GoldStageExport
    {
        internal static int Test(Library library,string folder,bool helperOnly=false) {
            string work=Path.GetFullPath(Path.Combine(folder,"..","work","stage-glb-tests"));Directory.CreateDirectory(work);
            var log=new List<string>();
            try {
                if(!helperOnly) using(var engine=new GoldEngine(library.FilePath(2,"stages/game.z64"),Path.Combine(folder,"runtime","parallel_n64_libretro.dll"))) {
                    foreach(var asset in library.Read(2).Where(a=>a.stage!=null).OrderBy(a=>a.stage.index)) {
                        engine.Load(library.FilePath(2,asset.stage.state));engine.Run(2,false,false,false,true,asset.stage.camera);
                        byte[] before=engine.Snapshot();
                        string path=Path.Combine(work,asset.stage.index.ToString("00")+".glb");
                        Save(engine,path,asset.name,1,true,()=>false,(p,s)=>{});
                        if(!before.SequenceEqual(engine.Snapshot())) throw new Exception(asset.name+": export changed the stage state.");
                        using(var reader=new BinaryReader(File.OpenRead(path))) {
                            if(reader.ReadInt32()!=0x46546C67||reader.ReadInt32()!=2||reader.ReadInt32()!=reader.BaseStream.Length) throw new Exception("Invalid GLB header.");
                            int size=reader.ReadInt32();if(reader.ReadInt32()!=0x4E4F534A) throw new Exception("Missing GLB JSON chunk.");
                            var doc=new JavaScriptSerializer {MaxJsonLength=64*1024*1024}.Deserialize<Dictionary<string,object>>(System.Text.Encoding.UTF8.GetString(reader.ReadBytes(size)));
                            foreach(string field in new[]{"meshes","images","materials","animations","cameras"})
                                if(!doc.ContainsKey(field)) throw new Exception(asset.name+": missing "+field);
                        }
                        engine.Run(2,false,false,false,true,asset.stage.camera);
                        var frame=new N64Scene(engine.SceneMemory(),new Dictionary<string,SceneImage>()).Read();
                        if(frame.Triangles<20) throw new Exception(asset.name+": no substantial stage geometry.");
                        log.Add(asset.name+": "+frame.Triangles+" triangles; embedded textures and animation; state restored; "+new FileInfo(path).Length+" bytes");
                        File.WriteAllLines(Path.Combine(work,"results.txt"),log);
                    }
                    byte[] initial=engine.Snapshot();bool stopped=false;
                    try {Save(engine,Path.Combine(work,"cancelled.glb"),"Cancelled",1,true,()=>true,(p,s)=>{});}
                    catch(OperationCanceledException) {stopped=true;}
                    if(!stopped||!initial.SequenceEqual(engine.Snapshot())||File.Exists(Path.Combine(work,"cancelled.glb"))) throw new Exception("Cancellation did not preserve the scene.");
                    log.Add("Cancellation preserved the scene and created no output.");
                }
                // Exercise the same GPU helper/pipe path used by the export UI.
                var sample=library.Read(2).First(a=>a.stage!=null&&a.stage.index==2);
                using(var session=new StageSession(library.FilePath(2,sample.stage.state),library.FilePath(2,"stages/game.z64"),
                    Path.Combine(folder,"runtime","parallel_n64_libretro.dll"),sample.stage.camera)) {
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    while(true) {lock(session.Gate) {if(session.Error!=null) throw new Exception(session.Error);if(session.Image!=null) break;}
                        if(clock.Elapsed.TotalSeconds>20) throw new Exception("Stage helper startup timed out.");System.Threading.Thread.Sleep(30);}
                    string cancel=Path.Combine(work,"helper.cancel");if(File.Exists(cancel)) File.Delete(cancel);
                    lock(session.Gate) session.Paused=true;
                    var job=session.ExportGlb(Path.Combine(work,"helper.glb"),sample.name,5,cancel);
                    clock.Restart();while(!job.Done) {if(clock.Elapsed.TotalSeconds>90) {File.WriteAllText(cancel,"");throw new Exception("Stage helper export timed out.");}System.Threading.Thread.Sleep(30);}
                    if(job.Error!=null) throw new Exception(job.Error);
                    using(var capture=session.Capture()) if(capture==null) throw new Exception("Stage preview was lost after export.");
                    log.Add("Default five-second GPU helper export and preview preservation passed.");
                    string partial=Path.Combine(work,"helper-cancelled.glb");if(File.Exists(partial)) File.Delete(partial);
                    job=session.ExportGlb(partial,sample.name,5,cancel);clock.Restart();
                    while(!job.Done&&job.Percent<10) {if(clock.Elapsed.TotalSeconds>30) throw new Exception("Helper cancellation setup timed out.");System.Threading.Thread.Sleep(30);}
                    if(job.Done) throw new Exception("The cancellation fixture finished before cancellation.");
                    File.WriteAllText(cancel,"");clock.Restart();
                    while(!job.Done) {if(clock.Elapsed.TotalSeconds>15) throw new Exception("Helper cancellation timed out.");System.Threading.Thread.Sleep(30);}
                    File.Delete(cancel);
                    if(job.Error==null||File.Exists(partial)) throw new Exception("Mid-export cancellation left an output or succeeded.");
                    double previous;
                    lock(session.Gate) {previous=session.Seconds;session.Paused=false;}session.Refresh();clock.Restart();
                    while(true) {lock(session.Gate) {if(session.Error!=null) throw new Exception(session.Error);if(session.Seconds>previous) break;}
                        if(clock.Elapsed.TotalSeconds>15) throw new Exception("Preview did not resume after cancellation.");System.Threading.Thread.Sleep(30);}
                    log.Add("Mid-export cancellation left no output; the GPU preview resumed.");
                }
                File.WriteAllLines(Path.Combine(work,helperOnly?"helper-results.txt":"results.txt"),log);return 0;
            } catch(Exception error) {log.Add(error.ToString());File.WriteAllLines(Path.Combine(work,helperOnly?"helper-results.txt":"results.txt"),log);return 1;}
        }

        internal static void Save(GoldEngine engine,string path,string name,int seconds,bool particles,
            Func<bool> cancelled,Action<int,string> progress) {
            if(seconds<1||seconds>30) throw new ArgumentOutOfRangeException("seconds");
            byte[] original=engine.Snapshot();
            try {
                engine.InstallBackdropCapture();
                var camera=engine.CurrentCamera();var images=new Dictionary<string,SceneImage>();
                var glb=new StageGlb(name);int frames=seconds*30;
                for(int i=0;i<=frames;i++) {
                    if(cancelled()) throw new OperationCanceledException("Stage export cancelled.");
                    progress(i*90/(frames+1),"Capturing stage animation "+i+" / "+frames);
                    var before=engine.Snapshot();
                    engine.Write(0x807FDF00,0);
                    engine.Run(2,true,false,false,particles,camera,1);
                    var frame=new N64Scene(engine.SceneMemory(),images).Read();
                    var after=engine.Snapshot();
                    engine.Restore(before);engine.Write(0x807FDF00,1);
                    engine.Run(2,true,false,false,particles,camera,1);
                    AddBackdrop(frame,engine.Image,images);
                    engine.Restore(after);
                    glb.AddFrame(frame,i/30f);
                }
                if(cancelled()) throw new OperationCanceledException("Stage export cancelled.");
                glb.Write(path,progress);
            } finally {engine.Restore(original);}
        }

        static void AddBackdrop(SceneFrame frame,Bitmap bitmap,Dictionary<string,SceneImage> images) {
            if(bitmap==null) throw new IOException("The original stage backdrop could not be captured.");
            var rgba=new byte[bitmap.Width*bitmap.Height*4];var row=new byte[bitmap.Width*4];
            var bits=bitmap.LockBits(new Rectangle(0,0,bitmap.Width,bitmap.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try {for(int y=0;y<bitmap.Height;y++) {
                Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),row,0,row.Length);
                for(int x=0;x<bitmap.Width;x++) {int p=(y*bitmap.Width+x)*4;
                    rgba[p]=row[x*4+2];rgba[p+1]=row[x*4+1];rgba[p+2]=row[x*4];rgba[p+3]=255;}
            }} finally {bitmap.UnlockBits(bits);}
            string key=bitmap.Width+"x"+bitmap.Height+":"+SceneMath.Hash(rgba);SceneImage image;
            if(!images.TryGetValue(key,out image)) {image=new SceneImage {Key=key,Rgba=rgba,Width=bitmap.Width,Height=bitmap.Height};images.Add(key,image);}
            var material=new SceneMaterial {Key="backdrop/"+key,Image=image,WrapS=33071,WrapT=33071,Filter=9729,Factor=new[]{1f,1f,1f,1f}};
            // Gold draws its sky as a 2D RDP pass. Keep it a camera-aligned
            // backdrop instead of inventing sky geometry or environment lights.
            double depth=1000;
            foreach(var mesh in frame.Parts) foreach(float coordinate in mesh.Positions) depth=Math.Max(depth,Math.Abs(coordinate)*4+1000);
            var part=new ScenePart {Key="backdrop",Name="Original animated 2D sky",Overlay=true,Material=material};
            foreach(var xy in new[]{new[]{0f,0f},new[]{1f,0f},new[]{1f,1f},new[]{0f,0f},new[]{1f,1f},new[]{0f,1f}}) {
                part.Positions.AddRange(new[]{(float)((xy[0]*2-1)*depth/frame.Projection[0]),(float)((1-xy[1]*2)*depth/frame.Projection[5]),(float)-depth});
                part.Uv.AddRange(xy);part.Colors.AddRange(new[]{1f,1f,1f,1f});
            }
            frame.Parts.Insert(0,part);
        }
    }
}
