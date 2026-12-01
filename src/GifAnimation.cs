using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace KIViewer
{
    internal static class GifAnimation
    {
        public static void Save(string path, Asset asset, Clip clip, Func<int, Bitmap> image, double speed, bool loop) {
            var bounds = Exporter.Bounds(asset, clip);
            var canvas = new Rectangle(Point.Empty, bounds.Size);
            using (var writer = new BinaryWriter(File.Create(path)))
            using (var frame = new Bitmap(canvas.Width, canvas.Height, PixelFormat.Format32bppArgb))
            using (var indexed = new Bitmap(canvas.Width, canvas.Height, PixelFormat.Format8bppIndexed))
            using (var encoded = new MemoryStream()) {
                writer.Write(Encoding.ASCII.GetBytes("GIF89a"));
                writer.Write(checked((ushort)canvas.Width));
                writer.Write(checked((ushort)canvas.Height));
                writer.Write((byte)0xf0); // Two-entry global table with index zero as the background.
                writer.Write(new byte[8]); // Background index, aspect ratio, and two RGB entries.
                if (loop) {
                    writer.Write(new byte[] { 0x21, 0xff, 11 });
                    writer.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
                    writer.Write(new byte[] { 3, 1, 0, 0, 0 });
                }

                double remainder = 0;
                for (int i = 0; i < clip.frames.Length; i++) {
                    int index = clip.frames[i];
                    using (var graphics = Graphics.FromImage(frame)) {
                        graphics.Clear(Color.Transparent);
                        graphics.CompositingMode = CompositingMode.SourceCopy;
                        Exporter.DrawRegisteredFrame(graphics, bounds, asset.frames[index], image(index), 0);
                    }
                    IndexFrame(frame, indexed, canvas);
                    encoded.SetLength(0);
                    indexed.Save(encoded, ImageFormat.Gif);
                    double exact = 100 * clip.Delay(i) / (clip.TicksPerSecond * speed) + remainder;
                    double delay = Math.Round(exact);
                    remainder = exact - delay;
                    writer.Write(new byte[] { 0x21, 0xf9, 4, 0x09 }); // Clear the frame and make index zero transparent.
                    writer.Write((ushort)Math.Max(2, Math.Min(ushort.MaxValue, delay)));
                    writer.Write((ushort)0); // Transparent index and block terminator.
                    WriteImageBlock(writer, encoded);
                }
                writer.Write((byte)0x3b);
            }
        }

        static void IndexFrame(Bitmap frame, Bitmap indexed, Rectangle canvas) {
            var pixels = new int[canvas.Width * canvas.Height];
            var source = frame.LockBits(canvas, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                for (int y = 0; y < canvas.Height; y++)
                    Marshal.Copy(IntPtr.Add(source.Scan0, y * source.Stride), pixels, y * canvas.Width, canvas.Width);
            } finally { frame.UnlockBits(source); }

            var indices = new byte[pixels.Length];
            var palette = indexed.Palette;
            palette.Entries[0] = Color.FromArgb(0);
            if (!TryExactPalette(pixels, indices, palette.Entries))
                QuantizePalette(pixels, indices, palette.Entries);
            indexed.Palette = palette;
            var target = indexed.LockBits(canvas, ImageLockMode.WriteOnly, PixelFormat.Format8bppIndexed);
            try {
                for (int y = 0; y < canvas.Height; y++)
                    Marshal.Copy(indices, y * canvas.Width, IntPtr.Add(target.Scan0, y * target.Stride), canvas.Width);
            } finally { indexed.UnlockBits(target); }
        }

        static bool TryExactPalette(int[] pixels, byte[] indices, Color[] palette) {
            var entries = new Dictionary<int, byte>();
            for (int i = 0; i < pixels.Length; i++) {
                if ((pixels[i] & int.MinValue) == 0) continue;
                int color = pixels[i] | unchecked((int)0xff000000);
                byte index;
                if (!entries.TryGetValue(color, out index)) {
                    if (entries.Count == 255) return false;
                    index = (byte)(entries.Count + 1);
                    entries.Add(color, index);
                    palette[index] = Color.FromArgb(color);
                }
                indices[i] = index;
            }
            return true;
        }

        static void QuantizePalette(int[] pixels, byte[] indices, Color[] palette) {
            // A six-by-seven-by-six RGB cube leaves one index available for transparency.
            for (int index = 0; index < 252; index++)
                palette[index + 1] = Color.FromArgb(index / 42 * 255 / 5, (index / 6 % 7) * 255 / 6, (index % 6) * 255 / 5);
            for (int i = 0; i < pixels.Length; i++) {
                if ((pixels[i] & int.MinValue) == 0) continue;
                var color = Color.FromArgb(pixels[i]);
                int red = (color.R * 5 + 127) / 255;
                int green = (color.G * 6 + 127) / 255;
                int blue = (color.B * 5 + 127) / 255;
                indices[i] = (byte)(1 + red * 42 + green * 6 + blue);
            }
        }

        static void WriteImageBlock(BinaryWriter writer, MemoryStream encoded) {
            // GDI+ supplies the indexed palette and compressed pixels for one image.
            // Move its palette into the animation's local image descriptor.
            const int headerSize = 13;
            var bytes = encoded.GetBuffer();
            int length = checked((int)encoded.Length);
            int screenFlags = bytes[10];
            int tableSize = (screenFlags & 0x80) != 0 ? 3 << ((screenFlags & 7) + 1) : 0;
            int image = headerSize + tableSize;
            while (image < length && bytes[image] == 0x21) {
                image += 2;
                while (image < length && bytes[image] != 0) image += bytes[image] + 1;
                image++;
            }
            if (image + 10 >= length || bytes[image] != 0x2c || bytes[length - 1] != 0x3b)
                throw new InvalidDataException("The GIF codec did not return a single image block.");
            int flags = bytes[image + 9];
            if ((flags & 0x80) != 0) {
                writer.Write(bytes, image, length - image - 1);
                return;
            }
            if (tableSize == 0) throw new InvalidDataException("The GIF image has no color table.");
            writer.Write(bytes, image, 9);
            writer.Write((byte)(flags | 0x80 | (screenFlags & 7)));
            writer.Write(bytes, headerSize, tableSize);
            writer.Write(bytes, image + 10, length - image - 11);
        }
    }
}
