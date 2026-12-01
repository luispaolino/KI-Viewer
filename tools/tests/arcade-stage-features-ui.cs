using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using KIViewer;
class ArcadeStageFeaturesUiCheck {
 static T Field<T>(Viewer v,string name) {return (T)typeof(Viewer).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(v);}
 static void Wait(Func<bool> ready,string why) {var timer=System.Diagnostics.Stopwatch.StartNew();while(!ready()) {if(timer.Elapsed.TotalSeconds>15) throw new Exception(why);Application.DoEvents();Thread.Sleep(15);}Application.DoEvents();}
 static double Difference(Bitmap a,Bitmap b) {if(a.Size!=b.Size) return 1;int changed=0,total=0;for(int y=4;y<a.Height;y+=12) for(int x=4;x<a.Width;x+=12) {total++;if(a.GetPixel(x,y)!=b.GetPixel(x,y)) changed++;}return changed/(double)total;}
 static bool Changed(StageSession session,Bitmap before) {using(var image=session.Capture()) return image!=null&&Difference(before,image)>.01;}
 static void Pause(Viewer viewer,StageSession s) {var before=s.Image;Field<TransportButton>(viewer,"play").PerformClick();Wait(()=>s.Paused&&s.Image!=before,"Pause did not render");UiStageWait.Paused(s);}
 static void Select(Viewer viewer,int game,int index) {
  Field<ComboBox>(viewer,"game").SelectedIndex=game;Field<ComboBox>(viewer,"category").SelectedIndex=1;
  var list=Field<ListBox>(viewer,"list");list.SelectedIndex=list.Items.Cast<Asset>().Select((a,i)=>new{a,i}).First(x=>x.a.stage.index==index).i;
  var s=Field<StageView>(viewer,"stageView").Session;Wait(()=>s.Image!=null&&s.ArcadeFeatures!=null,"Stage features not received");
 }
 static void Shot(Viewer v,string path) {using(var image=new Bitmap(v.Width,v.Height)) {v.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(path);}}
 [STAThread] static int Main(string[] args) {
  if(args.Length==4&&args[0]=="--arcade-stage-host") return ArcadeEngine.Host(args);
  if(args.Length==4&&args[0]=="--stage-host") return GoldEngine.Host(args);
  string folder=Path.GetFullPath("work/arcade-stage-view-ui-tests");Directory.CreateDirectory(folder);var log=new System.Collections.Generic.List<string>();
  try {
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   using(var viewer=new Viewer(new Library(Path.GetFullPath("library")))) {
    viewer.Show();Application.DoEvents();
    for(int index=5;index<=9;index++) {
     Select(viewer,0,index);var view=Field<StageView>(viewer,"stageView");var s=view.Session;Pause(viewer,s);
     view.ScrollStage(0);Wait(()=>s.ArcadeCameraInfo[5]>0&&Math.Abs(s.ArcadeCameraInfo[0])<.001,"Center not rendered");
     var slider=Field<TrackBar>(viewer,"stageHeight");
     if(!slider.Visible||slider.Maximum!=(index==7?32:96)) throw new Exception("Incorrect vertical control or limit");
     double clock=s.Seconds;
     using(var before=s.Capture()) {slider.Value=slider.Maximum;Wait(()=>Changed(s,before),"Vertical view did not change scenery");}
     Shot(viewer,Path.Combine(folder,"ki1-stage-"+index+"-higher.png"));
     using(var before=s.Capture()) {slider.Value=0;Wait(()=>Changed(s,before),"Vertical reset did not render");}
     if(s.Seconds!=clock) throw new Exception("Vertical controls advanced the paused clock");
     log.Add("KI1 stage "+index+": vertical slider, correct range, changed scenery, reset and paused clock passed.");
    }
    Select(viewer,0,0);if(Field<TrackBar>(viewer,"stageHeight").Visible) throw new Exception("Fixed-room height control was visible");
    Select(viewer,1,0);var saber=Field<StageView>(viewer,"stageView").Session;Pause(viewer,saber);
    if(Field<TrackBar>(viewer,"stageHeight").Visible) throw new Exception("KI2 prop-only height control was visible");
    var wall=Field<CheckBox>(viewer,"brokenStageWall");if(!wall.Visible) throw new Exception("Sabrewulf wall toggle is missing");
    Field<Button>(viewer,"rightStageCorner").PerformClick();Wait(()=>saber.ArcadeCameraInfo[5]>0&&saber.ArcadeCameraInfo[0]>.999,"Right corner missing");
    double seconds=saber.Seconds;
    using(var intact=saber.Capture()) {
     wall.Checked=true;Wait(()=>saber.ArcadeFeatures[4]>0&&saber.ArcadeCameraInfo[3]==700,"Expanded wall state not rendered");
     using(var broken=saber.Capture()) if(Difference(intact,broken)<.1) throw new Exception("Expanded room was not visible");
    }
    Shot(viewer,Path.Combine(folder,"sabrewulf-expanded.png"));
    wall.Checked=false;Wait(()=>saber.ArcadeFeatures[4]==0&&saber.ArcadeCameraInfo[3]==507,"Intact wall not restored");
    if(saber.Seconds!=seconds) throw new Exception("Wall state change advanced the paused clock");
    Field<TransportButton>(viewer,"play").PerformClick();Wait(()=>saber.Seconds>seconds,"Wall preview did not resume");
    log.Add("KI2 Sabrewulf: visible toggle, larger right extent and scenery, intact reset, paused clock and resume passed.");
    Select(viewer,1,1);if(Field<CheckBox>(viewer,"brokenStageWall").Visible) throw new Exception("Wall toggle leaked into another stage");
   }
   File.WriteAllLines(Path.Combine(folder,"results.txt"),log);return 0;
  } catch(Exception error) {log.Add(error.ToString());File.WriteAllLines(Path.Combine(folder,"results.txt"),log);return 1;}
 }
}
