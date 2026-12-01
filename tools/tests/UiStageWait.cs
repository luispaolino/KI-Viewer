using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using KIViewer;

internal static class UiStageWait
{
    internal static void Paused(StageSession session) {
        // A live frame may already be in flight when Pause is clicked. Wait for
        // two requested redraws before recording the frozen simulation time.
        for (int redraw = 0; redraw < 2; redraw++) {
            var before = session.Image;
            session.Refresh();
            var timeout = Stopwatch.StartNew();
            while (session.Image == before) {
                if (session.Error != null) throw new Exception(session.Error);
                if (timeout.Elapsed.TotalSeconds > 20) throw new Exception("Paused redraw was not acknowledged.");
                Application.DoEvents(); Thread.Sleep(15);
            }
            if (!session.Paused) throw new Exception("The stage resumed before the paused check.");
        }
    }
}
