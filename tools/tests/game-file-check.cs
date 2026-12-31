using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using KIViewer;

// Uses only the supported original game inputs and the CHD runtime. Never
// consult the developer's prepared library or overwrite the user's preference.
internal static class GameFileCheck
{
    static T Field<T>(Viewer viewer, string name) {
        return (T)typeof(Viewer).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(viewer);
    }

    static void Check(bool ok, string message) {
        if (!ok) throw new Exception(message);
    }

    static void Reject(Action open) {
        try { open(); }
        catch (IOException) { return; }
        catch (InvalidDataException) { return; }
        throw new Exception("An invalid file was accepted.");
    }

    [STAThread] static int Main() {
        string work = Path.GetFullPath("work/game-file-tests");
        Directory.CreateDirectory(work);
        string log = Path.Combine(work, "results.txt");
        try {
            var files = new[] { "Game/kinst.zip", "Game/kinst2/kinst2.chd", Directory.GetFiles("Game", "*Gold*.zip").Single() };
            string settings = Path.Combine(work, "source.txt");
            string renamed = Path.Combine(work, "My archive 日本語.zip");
            File.Copy(files[0], renamed, true);
            try {
                RomFolder.OpenFile(renamed);
                throw new Exception("A ZIP alone was accepted.");
            } catch (MissingCompanion error) {
                Check(error.FileName == "kinst.chd", "Incorrect companion requested.");
            }
            var pair = RomFolder.OpenFile(renamed, "Game/kinst/kinst.chd");
            pair.Save(settings);
            Check(RomFolder.Restore(work, settings).Available(0), "A separately located CHD was forgotten.");
            Reject(() => RomFolder.OpenFile(renamed, files[1]));
            File.Delete(renamed);
            var lost = pair.Rescan();
            Check(lost.Count == 0 && lost.SelectedFile == renamed, "Removed file still active.");
            File.Copy(files[2], renamed);
            File.WriteAllText(Path.Combine(work, "bad.zip"), "broken");
            Reject(() => RomFolder.OpenFile(Path.Combine(work, "bad.zip")));
            var gold = RomFolder.OpenFile(renamed);
            Check(gold.Available(2), "Renamed Gold ZIP was rejected.");
            var raw = Path.Combine(work, "cartridge.z64");
            File.WriteAllBytes(raw, gold.GoldData);
            Check(RomFolder.OpenFile(raw).Available(2), "Raw Gold cartridge was rejected.");
            File.WriteAllText(raw, "bad");
            Reject(() => RomFolder.OpenFile(raw));
            File.Delete(raw);
            File.Delete(renamed);

            var lib = new Library(Path.Combine(work, "no-library"));
            lib.GamesFolder = RomFolder.Scan(Path.Combine(work, "no-games"));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var viewer = new Viewer(lib)) {
                viewer.Show();
                Application.DoEvents();
                var open = Field<Button>(viewer, "openGameFile");
                var preview = Field<Preview>(viewer, "preview");
                Check(open.Visible && viewer.AllowDrop && preview.MessageBody.Contains("Ctrl+O"), "Missing first-run controls.");
                var category = Field<ComboBox>(viewer, "category");
                var list = Field<ListBox>(viewer, "list");
                int[] counts = { 6014, 6989, 5821 };
                for (int i = 0; i < files.Length; i++) {
                    var source = RomFolder.OpenFile(files[i]);
                    Check(source.Count == 1 && source.Available(i), "Selected the wrong game.");
                    source.Save(settings);
                    viewer.SetSource(RomFolder.Restore(lib.Root, settings), false);
                    Application.DoEvents();
                    Check(Field<ComboBox>(viewer, "game").SelectedIndex == i && category.SelectedIndex == 0, "Wrong game or category.");
                    var fighters = list.Items.Cast<Asset>().ToArray();
                    Check(fighters.Length == 11 && fighters.Sum(a => a.frames.Length) == counts[i], "Incorrect fighter count for " + files[i]);
                    foreach (var asset in fighters) {
                        Check(asset.clips.Length > 0 && asset.clips.All(c => c.frames.All(f => f >= 0 && f < asset.frames.Length)), "Invalid clips.");
                        using (var image = asset.frames[0].Decode()) Check(image.Width == asset.frames[0].width, "Invalid direct frame.");
                    }
                    string result = Path.Combine(work, "animation.gif");
                    GifAnimation.Save(result, fighters[0], fighters[0].clips[0], preview.LoadImage, 1, true);
                    using (var image = Image.FromFile(result))
                        Check(image.GetFrameCount(FrameDimension.Time) == fighters[0].clips[0].frames.Length, "GIF export failed.");
                    category.SelectedIndex = 1;
                    Check(list.Items.Count == 0 && preview.MessageTitle.Contains("prepared library"), "Missing category guidance.");
                }
                viewer.SetGamesFolder(Path.GetFullPath("Game"), false);
                viewer.TestControls();
                Check(!Directory.Exists(lib.Root), "The viewer wrote an asset library.");
                using (var image = new Bitmap(viewer.Width, viewer.Height)) {
                    viewer.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                    image.Save(Path.Combine(work, "direct.png"), ImageFormat.Png);
                }
                viewer.Close();
            }
            File.WriteAllText(log, "Game file selection, pairing, persistence, 33 fighters, 18,824 frames, animation playback and GIF export passed without a library.");
            return 0;
        } catch (Exception error) {
            File.WriteAllText(log, error.ToString());
            return 1;
        }
    }
}
