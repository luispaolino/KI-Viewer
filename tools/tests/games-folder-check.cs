using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using KIViewer;
class GamesFolderCheck {
 static T Field<T>(Viewer v,string n) {return (T)typeof(Viewer).GetField(n,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(v);}
 static void Check(bool value,string message) {if(!value)throw new Exception(message);}
 static void Wait(Func<bool> ready,string message) {var timer=System.Diagnostics.Stopwatch.StartNew();while(!ready()) {if(timer.Elapsed.TotalSeconds>20)throw new Exception(message);Application.DoEvents();Thread.Sleep(15);}Application.DoEvents();}
 [STAThread] static int Main(string[] args) {
  if(args.Length==4&&args[0]=="--arcade-stage-host")return ArcadeEngine.Host(args);
  if(args.Length==4&&args[0]=="--stage-host")return GoldEngine.Host(args);
  var log=new List<string>();string folder=Path.GetFullPath("work/games-folder-tests");Directory.CreateDirectory(folder);
  try {
   string source=Path.GetFullPath("Game");var scan=RomFolder.Scan(source);
   Check(scan.Count==3,"Default ROM folder did not detect all three games: "+String.Join(";",Enumerable.Range(0,3).Select(scan.Problem)));
   log.Add("Existing arcade ZIP/CHD layouts and the zipped Gold Rev B cartridge detected correctly.");
   string alternate=Path.Combine(folder,"My ROMs 日本語");Directory.CreateDirectory(alternate);
   string originalZip=Directory.GetFiles(source,"*Gold*.zip").Single();
   File.Copy(originalZip,Path.Combine(alternate,"renamed-cartridge.zip"),true);
   File.WriteAllText(Path.Combine(alternate,"invalid.zip"),"not an archive");
   var onlyGold=RomFolder.Scan(alternate);Check(onlyGold.Count==1&&onlyGold.Available(2),"Renamed Gold ZIP or corrupt sibling detection failed");
   string settings=Path.Combine(folder,"preference.txt");scan.Save(settings);onlyGold.Save(settings);
   var restored=RomFolder.Restore(Path.GetFullPath("library"),settings);
   Check(restored.Root==alternate&&restored.Count==1,"Saved games-folder selection did not survive reload");
   log.Add("Folder paths with spaces and Unicode, renamed ZIPs, corrupt sibling archives and replacing/restoring saved preferences passed.");
   byte[] original=File.ReadAllBytes("library/kigold/stages/game.z64");
   for(int mode=0;mode<3;mode++) {
    byte[] data=(byte[])original.Clone();string ext=mode==0?"z64":mode==1?"v64":"n64";
    if(mode==1)for(int i=0;i<data.Length;i+=2){byte a=data[i];data[i]=data[i+1];data[i+1]=a;}
    if(mode==2)for(int i=0;i<data.Length;i+=4)Array.Reverse(data,i,4);
    string raw=Path.Combine(folder,ext);Directory.CreateDirectory(raw);File.WriteAllBytes(Path.Combine(raw,"game."+ext),data);
    Check(RomFolder.Scan(raw).Available(2),"Gold "+ext+" byte order was not recognized");
   }
   log.Add("Uncompressed Gold .z64, .v64 and .n64 byte orders verified against the original cartridge hash.");
   string empty=Path.Combine(folder,"empty");Directory.CreateDirectory(empty);
   Check(RomFolder.Scan(empty).Count==0,"Empty folder was accepted");
   string missing=Path.Combine(folder,"moved-away");var unavailable=RomFolder.Scan(missing);unavailable.Save(settings);
   restored=RomFolder.Restore(Path.GetFullPath("library"),settings);
   Check(restored.Root==missing&&restored.Count==0&&restored.Problem(0).Contains("not found"),"Unavailable saved folder did not retain its location");
   log.Add("Missing and empty folders are detected; a moved saved folder retains its path for correction.");
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   var lib=new Library(Path.GetFullPath("library"));lib.GamesFolder=scan;
   using(var viewer=new Viewer(lib)) {
    viewer.Show();Application.DoEvents();var path=Field<TextBox>(viewer,"gamesFolderPath");var button=Field<Button>(viewer,"chooseGamesFolder");
    Check(path.ReadOnly&&path.Text==source&&button.Visible,"Inspector folder controls did not load");
    viewer.SetGamesFolder(alternate,false);
    Check(Field<ComboBox>(viewer,"game").SelectedIndex==2&&path.Text==alternate&&Field<ListBox>(viewer,"list").Items.Count==11,"Choosing a Gold-only folder did not load its fighters");
    Check(lib.Read(0).Length==0&&lib.Read(1).Length==0&&lib.Read(2).Length>0,"ROM selection did not affect game availability");
    var refresh=button.Parent.Controls.OfType<Button>().First(control=>control.Text=="Reload library");
    string rom=Path.Combine(alternate,"renamed-cartridge.zip"),moved=rom+"."+Guid.NewGuid().ToString("N");
    File.Move(rom,moved);
    try {refresh.PerformClick();Check(lib.GamesFolder.Count==0&&Field<ListBox>(viewer,"list").Items.Count==0&&path.Text==alternate,"Rescan retained removed ROMs or forgot the folder");}
    finally {File.Move(moved,rom);}
    refresh.PerformClick();Check(lib.GamesFolder.Count==1&&Field<ListBox>(viewer,"list").Items.Count==11,"Rescan did not rediscover the moved-back ROM");
    var before=lib.GamesFolder;bool rejected=false;try{viewer.SetGamesFolder(empty,false);}catch(IOException){rejected=true;}
    Check(rejected&&Object.ReferenceEquals(lib.GamesFolder,before)&&path.Text==alternate,"Invalid selection changed the active folder");
    Field<ComboBox>(viewer,"game").SelectedIndex=0;
    Check(Field<ListBox>(viewer,"list").Items.Count==0&&Field<Label>(viewer,"status").Text.Contains("Missing"),"Missing game retained stale assets");
    viewer.SetGamesFolder(source,false);Check(lib.Read(0).Length>0&&path.Text==source,"Returning to the source folder failed");
    Field<ComboBox>(viewer,"game").SelectedIndex=2;Field<ComboBox>(viewer,"category").SelectedIndex=1;
    var s=Field<StageView>(viewer,"stageView").Session;Wait(()=>s.Image!=null||s.Error!=null,"Stage did not render after folder change");Check(s.Error==null,s.Error??"");
    foreach(Control control in button.Parent.Controls)if(control.Visible)Check(control.Bottom<=control.Parent.ClientSize.Height,"Settings control clipped: "+control.Text);
    using(var image=new Bitmap(viewer.Width,viewer.Height)){viewer.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(Path.Combine(folder,"inspector.png"));}
    log.Add("Inspector path/button, automatic game selection, invalid-folder rollback, removed/restored ROM rescanning and live stage startup after switching folders passed.");
    viewer.Close();
   }
   File.WriteAllLines(Path.Combine(folder,"results.txt"),log);return 0;
  }catch(Exception error){log.Add(error.ToString());File.WriteAllLines(Path.Combine(folder,"results.txt"),log);return 1;}
 }
}
