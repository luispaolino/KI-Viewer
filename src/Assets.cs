using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Web.Script.Serialization;

namespace KIViewer
{
    public sealed class SpriteFrame
    {
        internal Func<Bitmap> Decode;
        public string file { get; set; }
        public int width { get; set; }
        public int height { get; set; }
        public int x { get; set; }
        public int y { get; set; }
        public string source { get; set; }
    }

    public sealed class Clip
    {
        public string name { get; set; }
        public int[] frames { get; set; }
        public int[] ticks { get; set; }
        public double rate { get; set; }
        public string timing { get; set; }
        internal double TicksPerSecond { get { return rate > 0 ? rate : 12; } }
        public int Delay(int step) {
            return ticks != null && step < ticks.Length ? Math.Max(1, ticks[step]) : 1;
        }
    }

    public sealed class StageData
    {
        public string engine { get; set; }
        public string state { get; set; }
        public float[] camera { get; set; }
        public int index { get; set; }
    }

    public sealed class StageManifest
    {
        public string coreSha256 { get; set; }
    }

    public sealed class Asset
    {
        public string id { get; set; }
        public string name { get; set; }
        public string category { get; set; }
        public string source { get; set; }
        public string audio { get; set; }
        public string audioCharacter { get; set; }
        public string[] audioStages { get; set; }
        public StageData stage { get; set; }
        public SpriteFrame[] frames { get; set; }
        public Clip[] clips { get; set; }
        public override string ToString() { return name; }
    }

    public sealed class Library
    {
        public static readonly string[] Games = { "Killer Instinct", "Killer Instinct 2", "Killer Instinct Gold" };
        public static readonly string[] Sets = { "kinst", "kinst2", "kigold" };
        public static readonly string[] Categories = { "Characters", "Stages", "Videos", "Audio & BGM", "Other" };
        public static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };
        public readonly string Root;
        internal RomFolder GamesFolder;

        public Library(string root) { Root = Path.GetFullPath(root); }

        public Asset[] Read(int game) {
            return Read(game, GamesFolder);
        }

        internal Asset[] Read(int game, RomFolder source) {
            if (source != null && !source.Available(game)) return new Asset[0];
            var path = Path.Combine(Root, Sets[game], "catalog.json");
            var entries = File.Exists(path) ? Json.Deserialize<Asset[]>(File.ReadAllText(path)) : new Asset[0];
            if (entries == null) throw new IOException("Invalid asset catalog at " + path);
            if (source != null && !entries.Any(entry => entry.category == "Characters" && entry.frames != null && entry.frames.Length > 0))
                entries = DirectFighters.Read(source, game).Concat(entries.Where(entry => entry.category != "Characters")).ToArray();
            foreach (var entry in entries) {
                if (entry.frames == null) entry.frames = new SpriteFrame[0];
                if (entry.clips == null) entry.clips = new Clip[0];
                if (entry.audioStages == null) entry.audioStages = new string[0];
                entry.clips = entry.clips.Where(c => c.frames != null && c.frames.Length > 0 &&
                    c.frames.All(i => i >= 0 && i < entry.frames.Length)).ToArray();
                // Still artwork belongs with images even in an older imported catalog.
                if (entry.category == "Videos" && entry.clips.Length == 0) entry.category = "Other";
            }
            if (game == 2) StageMusic.TagGoldStages(entries);
            return entries;
        }

        public string FilePath(int game, string file) {
            string folder = Path.GetFullPath(Path.Combine(Root, Sets[game])) + Path.DirectorySeparatorChar;
            string path = Path.GetFullPath(Path.Combine(folder, file));
            if (!path.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Asset path must stay inside its game library.");
            return path;
        }
    }

    internal sealed class Images : IDisposable
    {
        private readonly Dictionary<string, Bitmap> items = new Dictionary<string, Bitmap>();
        private readonly LinkedList<string> recent = new LinkedList<string>();
        public Bitmap Get(string path, Func<Bitmap> decode = null) {
            Bitmap bitmap;
            if (items.TryGetValue(path, out bitmap)) {
                recent.Remove(path);
            } else {
                if (decode != null) bitmap = decode();
                else {
                    using (var stream = File.OpenRead(path))
                    using (var source = Image.FromStream(stream))
                        bitmap = new Bitmap(source);
                }
                items.Add(path, bitmap);
            }
            recent.AddLast(path);
            if (recent.Count > 112) {
                string old = recent.First.Value;
                items[old].Dispose();
                items.Remove(old);
                recent.RemoveFirst();
            }
            return bitmap;
        }
        public void Dispose() {
            foreach (var bitmap in items.Values) bitmap.Dispose();
            items.Clear();
            recent.Clear();
        }
    }

    internal sealed class SheetLayout
    {
        const int MaxColumns = 8;
        public readonly int Count, CellWidth, CellHeight, Columns;
        public readonly Size Size;

        public SheetLayout(SpriteFrame[] frames) {
            Count = frames.Length;
            CellWidth = frames.Max(frame => frame.width) + 12;
            CellHeight = frames.Max(frame => frame.height) + 18;
            Columns = Math.Min(MaxColumns, Count);
            Size = new Size(CellWidth * Columns, CellHeight * ((Count + Columns - 1) / Columns));
        }
        public Rectangle Cell(int index) {
            return new Rectangle(index % Columns * CellWidth, index / Columns * CellHeight, CellWidth, CellHeight);
        }
        public Rectangle Image(int index, SpriteFrame frame) {
            var cell = Cell(index);
            return new Rectangle(cell.X + (cell.Width - frame.width) / 2,
                cell.Bottom - frame.height - 13, frame.width, frame.height);
        }
    }

    internal static class Exporter
    {
        public static void PixelGraphics(Graphics graphics) {
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
        }

        public static void Sheet(string path, Asset asset, SheetLayout layout, Func<int, Bitmap> image) {
            using (var sheet = new Bitmap(layout.Size.Width, layout.Size.Height, PixelFormat.Format32bppArgb)) {
                using (var graphics = Graphics.FromImage(sheet)) {
                    graphics.Clear(Color.Transparent);
                    PixelGraphics(graphics);
                    for (int i = 0; i < layout.Count; i++)
                        graphics.DrawImageUnscaled(image(i), layout.Image(i, asset.frames[i]).Location);
                }
                sheet.Save(path, ImageFormat.Png);
            }
        }

        public static Rectangle Bounds(Asset asset, Clip clip) {
            Rectangle bounds = Rectangle.Empty;
            foreach (var i in clip.frames) {
                var frame = asset.frames[i];
                var rect = new Rectangle(frame.x, frame.y, frame.width, frame.height);
                bounds = bounds.IsEmpty ? rect : Rectangle.Union(bounds, rect);
            }
            return bounds;
        }

        internal static void DrawRegisteredFrame(Graphics graphics, Rectangle bounds, SpriteFrame frame,
            Bitmap image, int cellX) {
            graphics.DrawImageUnscaled(image, cellX + frame.x - bounds.X, frame.y - bounds.Y);
        }

        public static void AnimationSheet(string path, Asset asset, Clip clip, Func<int, Bitmap> image) {
            var bounds = Bounds(asset, clip);
            int width = checked(bounds.Width * clip.frames.Length);
            using (var sheet = new Bitmap(width, bounds.Height, PixelFormat.Format32bppArgb)) {
                using (var graphics = Graphics.FromImage(sheet)) {
                    graphics.CompositingMode = CompositingMode.SourceCopy;
                    for (int i = 0; i < clip.frames.Length; i++) {
                        int index = clip.frames[i];
                        DrawRegisteredFrame(graphics, bounds, asset.frames[index], image(index), i * bounds.Width);
                    }
                }
                sheet.Save(path, ImageFormat.Png);
            }
        }

        public static void Animation(string path, Asset asset, Clip clip, Func<int, Bitmap> image) {
            var bounds = Bounds(asset, clip);
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create)) {
                var entries = new List<object>();
                for (int i = 0; i < clip.frames.Length; i++) {
                    int index = clip.frames[i];
                    var frame = asset.frames[index];
                    var name = String.Format("frame-{0:D4}.png", i + 1);
                    using (var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb))
                    using (var graphics = Graphics.FromImage(bitmap))
                    using (var buffer = new MemoryStream()) {
                        DrawRegisteredFrame(graphics, bounds, frame, image(index), 0);
                        bitmap.Save(buffer, ImageFormat.Png);
                        buffer.Position = 0;
                        using (var output = zip.CreateEntry(name).Open()) buffer.CopyTo(output);
                    }
                    entries.Add(new { file = name, sprite = index, ticks = clip.Delay(i), source = frame.source });
                }
                using (var writer = new StreamWriter(zip.CreateEntry("animation.json").Open()))
                    writer.Write(Library.Json.Serialize(new {
                        asset = asset.name, animation = clip.name, timing = clip.timing,
                        ticksPerSecond = clip.TicksPerSecond,
                        width = bounds.Width, height = bounds.Height,
                        originX = -bounds.X, originY = -bounds.Y, frames = entries
                    }));
            }
        }
    }
}
