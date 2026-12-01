using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows.Forms;

namespace KIViewer
{
    static class Program
    {
        internal const string ReleaseVersion = ReleaseInfo.Version;

        [STAThread]
        static int Main(string[] args) {
            if (args.Length == 4 && args[0] == "--stage-host") return GoldEngine.Host(args);
            if (args.Length == 4 && args[0] == "--arcade-stage-host") return ArcadeEngine.Host(args);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if(args.Contains("--glb-viewer")) return GlbViewer.Open(null)?0:1;
            var folder = AppDomain.CurrentDomain.BaseDirectory;
            string local = Path.Combine(folder, "library");
            string current = Directory.Exists(local) ? local : Path.Combine(folder, "..", "library");
            if (args.Length > 1 && args[0] == "--library") current = args[1];
            var library = new Library(current);
            if (args.Contains("--stage-gpu-test")) return GoldEngine.TestGpu(library, folder);
            if (args.Contains("--stage-glb-test")) return GoldStageExport.Test(library, folder);
            if (args.Contains("--stage-glb-helper-test")) return GoldStageExport.Test(library, folder, true);
            if (args.Contains("--stage-render-test")) return GoldEngine.TestRendering(library, folder);
            if (args.Contains("--stage-self-test")) return GoldEngine.Test(library, folder);
            if (args.Contains("--self-test")) return Test(library, folder);
            library.GamesFolder = RomFolder.Restore(library.Root);
            using (var viewer = new Viewer(library)) Application.Run(viewer);
            return 0;
        }

        static int Test(Library library, string folder) {
            var work = Path.GetFullPath(Path.Combine(folder, "..", "work"));
            Directory.CreateDirectory(work);
            var log = Path.Combine(work, "self-test.txt");
            try {
                var fixture = new Asset {
                    name = "Export test",
                    frames = new[] {
                        new SpriteFrame { width = 6, height = 7, x = -1, y = -3 },
                        new SpriteFrame { width = 6, height = 7, x = -3, y = -5 }
                    }
                };
                var clip = new Clip { name = "Test clip", frames = new[] { 0, 1, 0 }, ticks = new[] { 2, 3, 1 }, rate = 60 };
                Rectangle rect = Exporter.Bounds(fixture, clip);
                if (rect != new Rectangle(-3, -5, 8, 9)) throw new Exception("Animation bounds");
                var sheetFixture = new Asset { frames = Enumerable.Repeat(fixture.frames[0], 65).ToArray() };
                string sheet = Path.Combine(work, "test-sheet.png");
                string animationSheet = Path.Combine(work, "test-animation-sheet.png");
                string gif = Path.Combine(work, "test-animation.gif");
                string zip = Path.Combine(work, "test-animation.zip");
                File.Delete(zip);
                using (var sprite = new Bitmap(6, 7))
                using (var second = new Bitmap(6, 7)) {
                    sprite.SetPixel(1, 2, Color.Red);
                    second.SetPixel(1, 2, Color.Blue);
                    second.SetPixel(5, 6, Color.FromArgb(64, 0, 255, 0));
                    Exporter.Sheet(sheet, sheetFixture, new SheetLayout(sheetFixture.frames), index => index == 64 ? second : sprite);
                    Exporter.Animation(zip, fixture, clip, _ => sprite);
                    Exporter.AnimationSheet(animationSheet, fixture, clip, index => index == 0 ? sprite : second);
                    GifAnimation.Save(gif, fixture, clip, index => index == 0 ? sprite : second, 1, true);
                }
                using (var rendered = new Bitmap(sheet)) {
                    if (rendered.Size != new Size(144, 225) || rendered.GetPixel(0, 0).A != 0 ||
                        rendered.GetPixel(7, 7).ToArgb() != Color.Red.ToArgb() ||
                        rendered.GetPixel(7, 207).ToArgb() != Color.Blue.ToArgb())
                        throw new Exception("Full sheet dimensions, transparency or coordinates");
                }
                using (var archive = ZipFile.OpenRead(zip)) {
                    if (archive.Entries.Count != 4 || archive.GetEntry("animation.json") == null)
                        throw new Exception("Missing animation data");
                    using (var stream = archive.GetEntry("frame-0002.png").Open())
                    using (var image = new Bitmap(stream)) {
                        if (image.Size != rect.Size || image.GetPixel(1, 2).ToArgb() != Color.Red.ToArgb() ||
                            image.GetPixel(0, 0).A != 0) throw new Exception("Frame registration or alpha");
                    }
                }
                using (var row = new Bitmap(animationSheet)) {
                    if (row.Size != new Size(24, 9) || row.GetPixel(3, 4).ToArgb() != Color.Red.ToArgb() ||
                        row.GetPixel(9, 2).ToArgb() != Color.Blue.ToArgb() ||
                        row.GetPixel(19, 4).ToArgb() != Color.Red.ToArgb() || row.GetPixel(13, 6).A != 64)
                        throw new Exception("Animation row order, registration or alpha");
                }
                using (var animated = new Bitmap(gif)) {
                    if (animated.Size != rect.Size || animated.GetFrameCount(FrameDimension.Time) != 3 ||
                        animated.GetPixel(3, 4).ToArgb() != Color.Red.ToArgb())
                        throw new Exception("GIF dimensions, palette or frame count");
                    animated.SelectActiveFrame(FrameDimension.Time, 1);
                    if (animated.GetPixel(1, 2).ToArgb() != Color.Blue.ToArgb() ||
                        animated.GetPixel(3, 4).A != 0 || animated.GetPixel(5, 6).A != 0)
                        throw new Exception("GIF registration or background clearing");
                }
                File.Delete(sheet);
                File.Delete(zip);

                int gold = Array.IndexOf(Library.Sets, "kigold");
                var goldFighter = library.Read(gold).First(asset => asset.category == "Characters");
                var goldClip = goldFighter.clips.First(value => value.frames.Length > 1);
                Rectangle goldBounds = Exporter.Bounds(goldFighter, goldClip);
                using (var goldImages = new Images()) {
                    Func<int, Bitmap> image = index => goldImages.Get(library.FilePath(gold, goldFighter.frames[index].file));
                    string goldRow = Path.Combine(work, "test-gold-animation-sheet.png");
                    string goldGif = Path.Combine(work, "test-gold-animation.gif");
                    Exporter.AnimationSheet(goldRow, goldFighter, goldClip, image);
                    GifAnimation.Save(goldGif, goldFighter, goldClip, image, 1, true);
                    using (var rendered = new Bitmap(goldRow))
                    using (var animated = new Bitmap(goldGif)) {
                        if (rendered.Size != new Size(goldBounds.Width * goldClip.frames.Length, goldBounds.Height) ||
                            animated.Size != goldBounds.Size || animated.GetFrameCount(FrameDimension.Time) != goldClip.frames.Length)
                            throw new Exception("Gold sprite animation export failed.");
                    }
                }

                using (var viewer = new Viewer(library))
                using (var screenshot = new Bitmap(viewer.Width, viewer.Height)) {
                    viewer.Show();
                    Application.DoEvents();
                    viewer.TestControls();
                    Application.DoEvents();
                    viewer.DrawToBitmap(screenshot, new Rectangle(Point.Empty, screenshot.Size));
                    screenshot.Save(Path.Combine(work, "viewer.png"), ImageFormat.Png);
                }
                File.WriteAllLines(log, Library.Games.Select((game, i) =>
                    game + "  " + String.Join(", ", library.Read(i).GroupBy(asset => asset.category)
                        .Select(group => group.Count() + " " + group.Key))).Concat(new[] {
                    "Full sprite sheet, one-row animation sheet, animated GIF, ZIP, and all-game viewer smoke test passed."
                }));
                return 0;
            } catch (Exception ex) {
                File.WriteAllText(log, ex.ToString());
                return 1;
            }
        }
    }
}
