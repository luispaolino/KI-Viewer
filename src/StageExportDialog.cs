using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace KIViewer
{
    internal sealed class StageExportJob
    {
        public string Path,Name,CancelPath;
        public int Seconds;
        public bool Particles;
        public volatile bool Done;
        public volatile int Percent;
        public volatile string Message="Preparing stage export…",Error;
    }

    internal sealed class StageExportDialog : Form
    {
        internal static void Run(IWin32Window owner,StageSession session,string path,string name,int seconds) {
            string cancel=Path.Combine(Path.GetTempPath(),"ki-glb-"+Guid.NewGuid().ToString("N")+".cancel");
            bool paused;
            lock(session.Gate) {paused=session.Paused;session.Paused=true;}
            try {
                var job=session.ExportGlb(path,name,seconds,cancel);
                using(var dialog=new StageExportDialog(job)) dialog.ShowDialog(owner);
                if(job.Error!=null) {
                    if(File.Exists(cancel)) throw new OperationCanceledException("Stage export cancelled.");
                    throw new IOException(job.Error);
                }
            } finally {
                lock(session.Gate) session.Paused=paused;
                session.Refresh();
                if(File.Exists(cancel)) File.Delete(cancel);
            }
        }

        StageExportDialog(StageExportJob job) {
            Text="Export stage GLB";ClientSize=new Size(430,156);FormBorderStyle=FormBorderStyle.FixedDialog;
            StartPosition=FormStartPosition.CenterParent;MaximizeBox=false;MinimizeBox=false;ShowInTaskbar=false;
            var label=new Label {Left=18,Top=18,Width=394,Height=44,Text=job.Message};
            var bar=new ProgressBar {Left=18,Top=69,Width=394,Height=20};
            var cancel=new Button {Left=322,Top=111,Width=90,Text="Cancel"};
            bool cancelling=false;
            Action requestCancel=()=>{if(cancelling||job.Done) return;cancelling=true;
                File.WriteAllText(job.CancelPath,"");cancel.Enabled=false;label.Text="Cancelling stage export…";};
            cancel.Click+=(s,e)=>requestCancel();
            FormClosing+=(s,e)=>{if(!job.Done) {e.Cancel=true;requestCancel();}};
            Controls.AddRange(new Control[]{label,bar,cancel});
            var timer=new Timer {Interval=100};
            timer.Tick+=(s,e)=>{bar.Value=Math.Max(0,Math.Min(100,job.Percent));if(!cancelling) label.Text=job.Message;
                if(job.Done) {timer.Stop();Close();}};
            Shown+=(s,e)=>timer.Start();FormClosed+=(s,e)=>timer.Dispose();
        }
    }
}
