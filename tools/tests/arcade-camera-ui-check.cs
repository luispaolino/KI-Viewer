using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using KIViewer;
class ArcadeCameraUiCheck {
 static T Field<T>(Viewer viewer,string name) {return (T)typeof(Viewer).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(viewer);}
 static void Wait(Func<bool> ready,string reason) {
  var clock=System.Diagnostics.Stopwatch.StartNew();
  while(!ready()) {if(clock.Elapsed.TotalSeconds>15) throw new Exception(reason);Application.DoEvents();Thread.Sleep(15);}
  Application.DoEvents();
 }
 static void Input(StageView view,string method,EventArgs args) {typeof(StageView).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(view,new[]{(object)args});Application.DoEvents();}
 static bool At(StageSession session,float value) {lock(session.Gate) return session.ArcadeCameraInfo!=null&&session.ArcadeCameraInfo[5]>0&&Math.Abs(session.ArcadeCameraInfo[0]-value)<.002;}
 [STAThread] static int Main(string[] args) {
  if(args.Length==4&&args[0]=="--arcade-stage-host") return ArcadeEngine.Host(args);
  if(args.Length==4&&args[0]=="--stage-host") return GoldEngine.Host(args);
  string work=Path.GetFullPath("work/arcade-camera-ui-tests");Directory.CreateDirectory(work);
  var log=new System.Collections.Generic.List<string>();
  try {
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   using(var viewer=new Viewer(new Library(Path.GetFullPath("library")))) {
    viewer.Show();Application.DoEvents();
    for(int game=0;game<2;game++) {
     Field<ComboBox>(viewer,"game").SelectedIndex=game;Field<ComboBox>(viewer,"category").SelectedIndex=1;
     var view=Field<StageView>(viewer,"stageView");var session=view.Session;
     Wait(()=>session.ArcadeCameraInfo!=null&&session.Image!=null,"Arcade helper did not start");
     var old=session.Image;Field<TransportButton>(viewer,"play").PerformClick();
     Wait(()=>session.Paused&&session.Image!=old,"Paused redraw did not finish");
     UiStageWait.Paused(session);
     double seconds=session.Seconds;
     Field<Button>(viewer,"leftStageCorner").PerformClick();Wait(()=>At(session,-1),"Left corner did not reach helper");
     using(var left=session.Capture()) {
      using(var shot=new Bitmap(viewer.Width,viewer.Height)) {viewer.DrawToBitmap(shot,new Rectangle(Point.Empty,shot.Size));shot.Save(Path.Combine(work,"ki"+(game+1)+"-left.png"));}
      Field<Button>(viewer,"rightStageCorner").PerformClick();Wait(()=>At(session,1),"Right corner did not reach helper");
      using(var right=session.Capture()) {
       int changed=0;for(int y=0;y<left.Height;y+=4) for(int x=0;x<left.Width;x+=4) if(left.GetPixel(x,y)!=right.GetPixel(x,y)) changed++;
       if(changed<500) throw new Exception("Corner controls did not reveal new scenery in the exported frame");
      }
     }
     Field<TrackBar>(viewer,"stagePosition").Value=0;Wait(()=>At(session,0),"Stage slider did not center");
     lock(session.Gate) {var info=session.ArcadeCameraInfo;if(Math.Abs(info[1]-(info[2]+info[3])/2)>.05) throw new Exception("Native camera is not at the center");}
     Input(view,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,200,200,0));
     Input(view,"OnMouseMove",new MouseEventArgs(MouseButtons.Left,0,280,200,0));
     Input(view,"OnMouseUp",new MouseEventArgs(MouseButtons.Left,1,280,200,0));
     float target=session.Camera[0];if(target>=0) throw new Exception("Stage drag direction is inverted");
     Wait(()=>At(session,target),"Stage drag was not rendered");
     Input(view,"OnMouseDown",new MouseEventArgs(MouseButtons.Middle,1,200,200,0));
     Input(view,"OnMouseMove",new MouseEventArgs(MouseButtons.Middle,0,220,215,0));
     Input(view,"OnMouseUp",new MouseEventArgs(MouseButtons.Middle,1,220,215,0));
     if(session.Camera[0]!=target) throw new Exception("View panning changed the native stage position");
     Input(view,"OnKeyDown",new KeyEventArgs(Keys.End));Wait(()=>At(session,1),"End shortcut failed");
     Input(view,"OnKeyDown",new KeyEventArgs(Keys.Home));Wait(()=>At(session,-1),"Home shortcut failed");
     Input(view,"OnMouseDoubleClick",new MouseEventArgs(MouseButtons.Left,2,200,200,0));Wait(()=>At(session,0),"Double-click did not center stage");
     if(session.Seconds!=seconds) throw new Exception("Paused stage clock advanced during camera controls");
     Field<TransportButton>(viewer,"play").PerformClick();Wait(()=>session.Seconds>seconds,"Playback did not resume");
     if(session.Error!=null) throw new Exception(session.Error);
     log.Add("KI"+(game+1)+": corner buttons, slider, drag direction, view pan, Home/End, center reset, corner PNG content, paused clock, and resume passed.");
    }
   }
   File.WriteAllLines(Path.Combine(work,"results.txt"),log);return 0;
  } catch(Exception error) {log.Add(error.ToString());File.WriteAllLines(Path.Combine(work,"results.txt"),log);return 1;}
 }
}
