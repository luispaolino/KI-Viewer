using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace KIViewer
{
    internal static class GlbViewer
    {
        [STAThread]
        static int Main() {
            Application.EnableVisualStyles();
            return Open(null)?0:1;
        }
        internal static bool Open(IWin32Window owner) {
            try {
                string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"GLBViewer.html");
                if(!File.Exists(path)) throw new FileNotFoundException("GLBViewer.html is missing. Rebuild KI Viewer to copy the offline viewer next to the application.");
                Process.Start(new ProcessStartInfo(path) {UseShellExecute=true});return true;
            } catch(Exception error) {
                MessageBox.Show(owner,error.Message,"Could not open GLB viewer",MessageBoxButtons.OK,MessageBoxIcon.Error);return false;
            }
        }
    }
}
