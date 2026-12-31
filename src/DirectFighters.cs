using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace KIViewer
{
    // In-memory equivalent of the fighter importers. Index the original banks
    // once and render only visible/exported frames through the normal image cache.
    internal sealed class DirectFighters
    {
        static readonly string[] Ki = { "Jago", "TJ Combo", "Spinal", "Chief Thunder", "Glacius", "Fulgore",
            "Cinder", "Sabrewulf", "Orchid", "Riptor", "Eyedol" };
        static readonly string[] Ki2 = { "Jago", "TJ Combo", "Spinal", "Tusk", "Glacius", "Fulgore",
            "Kim Wu", "Sabrewulf", "Orchid", "Maya", "Gargos" };
        static readonly int[] EdgeAlpha = { 0, 128, 64, 192 };
        readonly byte[] data;
        readonly int[] palette, effectPalette;
        readonly int tree;
        const int Opaque = unchecked((int)0xff000000);

        DirectFighters(byte[] data, int[] palette, int[] effectPalette, int tree) {
            this.data = data;
            this.palette = palette;
            this.effectPalette = effectPalette;
            this.tree = tree;
        }

        [DllImport("runtime/ki_chd.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int ki_chd_read(string path, [Out] byte[] buffer, int length);

        internal static Asset[] Read(RomFolder source, int game) {
            if (game == 2) return ReadGold(source.GoldData);
            int first = game == 0 ? 3000 : 1000, stride = game == 0 ? 5120 : 5500;
            var bytes = new byte[(first + 11 * stride) * 512];
            try {
                if (ki_chd_read(source.Disk(game), bytes, bytes.Length) == 0)
                    throw new IOException("Could not read the fighter data. Check that the CHD is complete and readable.");
            } catch (DllNotFoundException) {
                throw new IOException("Missing runtime/ki_chd.dll. Extract the entire KI Viewer Windows ZIP and try again.");
            }
            // The header alone does not verify the compressed data. Check the exact
            // decoded region before using any of the revision-specific offsets.
            string expected = game == 0 ? "4954B380C9FBBD0B43E29FDBA4D24FC5CBCA49502A284AC13EB0BFE2F05B3418"
                                        : "D3CAA5ECA92CC3A02118A6050864FEBD0DDC762191A117B2367A5E9F4C37CA5D";
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "") != expected)
                    throw new IOException("The fighter data is damaged or belongs to a different disk revision.");
            var ids = game == 0 ? new[] { 1, 7, 13, 19, 25, 31, 37, 43, 49, 55, 61 }
                                : new[] { 3, 7, 13, 19, 27, 35, 38, 43, 49, 60, 61 };
            int[] effects = game == 1 ? ArcadePalette(bytes, 0x32000 + 67 * 256) : null;
            return (game == 0 ? Ki : Ki2).Select((name, i) => {
                int bank = (first + i * stride) * 512;
                var colors = ArcadePalette(bytes, (game == 0 ? 0x155400 : 0x32000) + ids[i] * 256);
                return new DirectFighters(bytes, colors, effects, 0).Index(name, bank, bank + stride * 512);
            }).ToArray();
        }

        static int Rgb(int r, int g, int b) {
            return ((r & 31) * 255 / 31 << 16) | ((g & 31) * 255 / 31 << 8) | ((b & 31) * 255 / 31);
        }

        static int[] ArcadePalette(byte[] bytes, int start) {
            return Enumerable.Range(0, 128).Select(i => {
                int word = BitConverter.ToUInt16(bytes, start + i * 2);
                return Rgb(word, word >> 5, word >> 10);
            }).ToArray();
        }

        static int BigEndian(byte[] bytes, int p) {
            return bytes[p] << 24 | bytes[p + 1] << 16 | bytes[p + 2] << 8 | bytes[p + 3];
        }

        static Asset[] ReadGold(byte[] rom) {
            // The verified Rev B cartridge stores the bank directory in compressed code.
            int start = BigEndian(rom, 0x7de0) + 2, end = BigEndian(rom, 0x7de4);
            byte[] code;
            using (var input = new MemoryStream(rom, start, end - start))
            using (var inflate = new DeflateStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream()) {
                inflate.CopyTo(output);
                code = output.ToArray();
            }
            return Ki2.Select((name, i) => {
                int entry = 0x45d30 - 0xf960 + i * 32;
                int bank = BigEndian(code, entry), tree = BigEndian(code, entry + 8);
                int colors = BigEndian(code, entry + 24);
                var palette = new int[16];
                for (int j = 0; j < palette.Length; j++) {
                    int word = rom[colors++] << 8 | rom[colors++];
                    palette[j] = Rgb(word >> 11, word >> 6, word >> 1);
                }
                return new DirectFighters(rom, palette, null, tree).Index(name, bank, tree);
            }).ToArray();
        }

        Asset Index(string name, int bank, int end) {
            var frames = new List<SpriteFrame>();
            var clips = new List<Clip>();
            int rejected = 0;
            for (int group = bank; group + 8 < end && data[group + 2] != 0; ) {
                int number = data[group], size = BitConverter.ToInt32(data, group + 4);
                var offsets = Enumerable.Range(0, data[group + 2]).Select(i => BitConverter.ToInt32(data, group + 8 + i * 4)).ToArray();
                // Repeated offsets are held poses. The end offset is a sentinel.
                var sorted = offsets.Concat(new[] { size }).Distinct().OrderBy(i => i).ToArray();
                var known = new Dictionary<int, int>();
                for (int j = 0; j + 1 < sorted.Length; j++) {
                    var frame = Frame(group, group + sorted[j], group + sorted[j + 1]);
                    if (frame == null) { rejected++; continue; }
                    known.Add(sorted[j], frames.Count);
                    frames.Add(frame);
                }
                int[] sequence = offsets.Where(known.ContainsKey).Select(offset => known[offset]).ToArray();
                if (sequence.Length != 0) {
                    int missing = offsets.Count(offset => offset != size) - sequence.Length;
                    clips.Add(new Clip {
                        name = number == 0 ? "Idle (00)" : "Sequence " + number.ToString("X2"),
                        frames = sequence, rate = 15,
                        timing = "Preview timing" + (missing == 0 ? "" : " · " + missing + " unsupported frames")
                    });
                }
                group += size;
            }
            if (clips.Count == 0) throw new IOException("Could not read the fighter bank for " + name + ".");
            return new Asset {
                id = "fighter-" + name.ToLowerInvariant().Replace(' ', '-'), name = name, category = "Characters",
                frames = frames.ToArray(), clips = clips.ToArray(), audioStages = new string[0],
                source = (tree == 0 ? "Arcade disk" : "Gold USA Rev B") + " / 0x" + bank.ToString("X8") +
                    (rejected > 0 ? "\n" + rejected + " unsupported frames" : "")
            };
        }

        SpriteFrame Frame(int group, int start, int limit) {
            if (start + 8 >= limit) return null;
            int w = BitConverter.ToInt16(data, start + 4), h = BitConverter.ToInt16(data, start + 6);
            if (w <= 0 || w > 320 || h <= 0 || h > 255) return null;
            // Validate spans without allocating a bitmap. Some sequences contain
            // additive masks interleaved with the normal paletted frames.
            int pos = start + 8;
            bool neutral = effectPalette != null && group == 0x826a90;
            var colors = neutral ? effectPalette : palette;
            Func<int[], bool> decode = pixels => tree == 0
                ? Arcade(pos, limit, w, h, colors, pixels)
                : GoldSprites.Decode(data, tree, pos, limit, w, h, colors, pixels);
            bool mask = !decode(null);
            if (mask) {
                decode = pixels => Light(pos, limit, w, h, group == 0x60f178, pixels);
                if (!decode(null)) return null;
            }
            return new SpriteFrame {
                width = w, height = h, x = -BitConverter.ToInt16(data, start), y = BitConverter.ToInt16(data, start + 2) - h + 1,
                file = "direct/" + start.ToString("x8"),
                source = (tree == 0 ? "Disk" : "N64 ROM") + " 0x" + start.ToString("X8") +
                    (mask ? " · Additive light mask" : neutral ? " · Neutral effect palette" : ""),
                Decode = () => {
                    int[] pixels = new int[w * h];
                    decode(pixels);
                    var image = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                    var bits = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, image.PixelFormat);
                    try { Marshal.Copy(pixels, 0, bits.Scan0, pixels.Length); }
                    finally { image.UnlockBits(bits); }
                    return image;
                }
            };
        }

        internal static void Edges(int[] pixels, int w, int at, int count, int flags) {
            int left = EdgeAlpha[(flags >> 1) & 3], right = EdgeAlpha[(flags >> 4) & 3];
            if (left != 0 && at % w > 0) pixels[at - 1] = left << 24 | (pixels[at] & 0xffffff);
            if (right != 0 && at % w + count < w) pixels[at + count] = right << 24 | (pixels[at + count - 1] & 0xffffff);
        }

        bool Arcade(int p, int limit, int w, int h, int[] colors, int[] pixels) {
            for (int row = h - 1; row >= 0; row--) {
                if (p >= limit || data[p] == 0) return false;
                int end = p + data[p], x = 0;
                if (end > limit) return false;
                p++;
                while (p < end) {
                    if (p + 3 > end) return false;
                    int flags = data[p++];
                    x += data[p++];
                    int count = data[p++];
                    if (x + count > w || p + count > end) return false;
                    if (pixels != null && count > 0) {
                        int at = row * w + x;
                        for (int i = 0; i < count; i++) pixels[at + i] = Opaque | colors[data[p + i] >> 1];
                        Edges(pixels, w, at, count, flags);
                    }
                    p += count;
                    x += count;
                }
            }
            return true;
        }

        bool Light(int p, int limit, int w, int h, bool spinal, int[] pixels) {
            for (int row = 0; row < h; row++) {
                if (p >= limit || data[p] == 0) return false;
                int end = p + data[p], x = 0;
                if (end > limit) return false;
                p++;
                bool skip = true;
                while (p < end) {
                    if (skip) {
                        x += data[p++];
                        // Gold allows a fully transparent row with just a skip.
                        if (tree != 0 && p == end) break;
                        if (p == end) return false;
                        skip = false;
                    }
                    int code = data[p++], count, alpha;
                    if (tree != 0 && code == 0) {
                        if (p == end) return false;
                        skip = true;
                        continue;
                    }
                    if (tree == 0) {
                        count = (code & 7) + 1;
                        alpha = Math.Min(31, (code >> 3) + (spinal ? 1 : 0)) * 255 / 31;
                    } else {
                        int level = code >> 4;
                        count = code & 7;
                        if ((code & 8) != 0) {
                            int next = level + ((count & 4) != 0 ? -(count & 3) - 1 : count + 1);
                            if (next < 0 || next > 15 || x + 2 > w) return false;
                            if (pixels != null) pixels[row * w + x] = level << 28 | 0xffffff;
                            x++;
                            level = next;
                            count = 1;
                        } else if (count == 0) {
                            if (p >= end) return false;
                            count = data[p++];
                        }
                        alpha = level * 16;
                    }
                    if (x + count > w) return false;
                    if (pixels != null) {
                        int at = (tree == 0 ? h - 1 - row : row) * w + x;
                        for (int i = 0; i < count; i++) pixels[at + i] = alpha << 24 | 0xffffff;
                    }
                    x += count;
                    if (tree == 0 && p < end && data[p] == 0) {
                        if (++p == end) return false;
                        skip = true;
                    }
                }
            }
            return limit - p <= 3;
        }
    }
}
