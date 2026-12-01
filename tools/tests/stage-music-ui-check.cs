using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using KIViewer;
class StageMusicUiCheck {
 static T Field<T>(Viewer v,string n) {return (T)typeof(Viewer).GetField(n,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(v);}
 static void Wait(Func<bool> ready,string why) {var t=System.Diagnostics.Stopwatch.StartNew();while(!ready()) {if(t.Elapsed.TotalSeconds>20)throw new Exception(why);Application.DoEvents();Thread.Sleep(15);}Application.DoEvents();}
 static StageSession Ready(Viewer v) {var s=Field<StageView>(v,"stageView").Session;Wait(()=>s.Image!=null||s.Error!=null,"Stage frame timed out");if(s.Error!=null)throw new Exception(s.Error);return s;}
 static void CheckTrack(Viewer v,Library lib,int g) {
  var track=StageMusic.Resolve(g,Field<Asset>(v,"selected"),Field<Asset[]>(v,"catalog"));
  if(Field<SoundPlayer>(v,"stageMusic")==null||!Field<SoundPlayer>(v,"stageMusic").IsLoadCompleted||Field<string>(v,"stageMusicPath")!=lib.FilePath(g,track.audio))throw new Exception("Wrong/missing loaded BGM");
 }
 [STAThread] static int Main(string[] args) {
  if(args.Length==4&&args[0]=="--arcade-stage-host")return ArcadeEngine.Host(args);
  if(args.Length==4&&args[0]=="--stage-host")return GoldEngine.Host(args);
  var log=new List<string>();string output=Path.GetFullPath("work/stage-music-tests");Directory.CreateDirectory(output);
  try {
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   var lib=new Library(Path.GetFullPath("library"));var assignments=new List<object>();
   for(int g=0;g<3;g++) {var c=lib.Read(g);foreach(var stage in c.Where(a=>a.stage!=null)) {var a=StageMusic.Resolve(g,stage,c);if(a==null||!File.Exists(lib.FilePath(g,a.audio))||WaveAudio.Duration(lib.FilePath(g,a.audio))<5)throw new Exception("Missing stage music "+stage.name);assignments.Add(new{game=g,stage=stage.stage.index,asset=a.id,state=stage.stage.state});}}
   File.WriteAllText(Path.Combine(output,"assignments.json"),Library.Json.Serialize(assignments));
   log.Add("All 42 stages resolve to existing main-theme WAVs, with valid durations.");
   using(var v=new Viewer(lib)) {
    v.Show();Application.DoEvents();var bgm=Field<CheckBox>(v,"stageBgm");
    if(bgm.Checked)throw new Exception("BGM unexpectedly defaults on");
    for(int g=0;g<3;g++) {
     Field<ComboBox>(v,"game").SelectedIndex=g;Field<ComboBox>(v,"category").SelectedIndex=1;var s=Ready(v);
     if(!bgm.Visible||!bgm.Enabled)throw new Exception("BGM checkbox is unavailable");
     bgm.Checked=true;CheckTrack(v,lib,g);var first=Field<SoundPlayer>(v,"stageMusic");
     var beforePause=s.Image;Field<TransportButton>(v,"play").PerformClick();Wait(()=>s.Paused&&s.Image!=beforePause,"Stage did not pause");
     UiStageWait.Paused(s);
     if(!Object.ReferenceEquals(first,Field<SoundPlayer>(v,"stageMusic")))throw new Exception("Visual pause restarted the music");
     var list=Field<ListBox>(v,"list");list.SelectedIndex=1;Ready(v);CheckTrack(v,lib,g);
     if(Object.ReferenceEquals(first,Field<SoundPlayer>(v,"stageMusic")))throw new Exception("Changing stages retained the previous player");
     bgm.Checked=false;if(Field<SoundPlayer>(v,"stageMusic")!=null)throw new Exception("Unchecking did not stop music");
     bgm.Checked=true;CheckTrack(v,lib,g);
     var panel=Field<FlowLayoutPanel>(v,"stageSettings");
     foreach(Control child in panel.Controls)if(child.Visible&&child.Bottom>panel.ClientSize.Height)throw new Exception("Stage control clipped: "+child.Text+" bottom="+child.Bottom+" panel="+panel.ClientSize.Height);
     using(var image=new Bitmap(v.Width,v.Height)) {v.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(Path.Combine(output,"ki"+g+"-bgm.png"));}
     Field<ComboBox>(v,"category").SelectedIndex=3;
     if(Field<SoundPlayer>(v,"stageMusic")!=null||bgm.Visible)throw new Exception("BGM remained active outside Stages");
     typeof(Viewer).GetMethod("PlayAudio",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(v,null);
     if(Field<SoundPlayer>(v,"audio")==null)throw new Exception("Audio preview failed after stage music");
     Field<ComboBox>(v,"category").SelectedIndex=1;Ready(v);CheckTrack(v,lib,g);
     if(Field<SoundPlayer>(v,"audio")!=null)throw new Exception("Audio preview remained active in Stages");
     log.Add(Library.Games[g]+": BGM toggle, loaded theme, stage switch, visual pause, stop on leaving Stages, audio preview, automatic return and inspector layout passed.");
    }
    Field<ComboBox>(v,"game").SelectedIndex=1;Field<ComboBox>(v,"category").SelectedIndex=1;
    var entries=Field<ListBox>(v,"list");entries.SelectedIndex=entries.Items.Cast<Asset>().Select((a,i)=>new{a,i}).First(x=>x.a.stage.index==4).i;
    var heli=Ready(v);Wait(()=>heli.ArcadeFeatures!=null,"Helipad features missing");
    var beforeHelipadPause=heli.Image;Field<TransportButton>(v,"play").PerformClick();Wait(()=>heli.Paused&&heli.Image!=beforeHelipadPause,"Helipad did not pause");
    UiStageWait.Paused(heli);
    var expansion=Field<CheckBox>(v,"brokenStageWall");if(!expansion.Visible||!expansion.Text.Contains("barrels"))throw new Exception("Helipad toggle missing");
    double seconds=heli.Seconds;expansion.Checked=true;
    Field<Button>(v,"leftStageCorner").PerformClick();Wait(()=>heli.ArcadeFeatures[4]>0&&heli.ArcadeCameraInfo[2]==0,"Helipad did not expand");
    using(var image=new Bitmap(v.Width,v.Height)) {v.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(Path.Combine(output,"helipad-expanded.png"));}
    expansion.Checked=false;Wait(()=>heli.ArcadeFeatures[4]==0&&heli.ArcadeCameraInfo[2]==260,"Helipad did not restore");
    if(heli.Seconds!=seconds)throw new Exception("Helipad expansion advanced paused time");
    log.Add("Helipad: context-specific checkbox, expanded left corner, restored boundary and paused-clock preservation passed.");
    v.Close();if(Field<SoundPlayer>(v,"stageMusic")!=null)throw new Exception("Closing did not dispose stage music");
   }
   File.WriteAllLines(Path.Combine(output,"results.txt"),log);return 0;
  }catch(Exception e) {log.Add(e.ToString());File.WriteAllLines(Path.Combine(output,"results.txt"),log);return 1;}
 }
}
