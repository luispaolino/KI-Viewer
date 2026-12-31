namespace KIViewer
{
    // USA Rev B uses a different Huffman tree for each previous palette
    // index, plus a wider tree for span controls. See tools/import_gold.py.
    internal struct GoldSprites
    {
        byte[] data;
        int tree, cursor, limit, bits, value;

        int Symbol(int table = 16) {
            int node = tree + table * 128;
            while (data[node] != 0) {
                if (bits == 0) {
                    if (cursor == limit) return -1;
                    value = data[cursor++];
                    bits = 8;
                }
                int bit = (value >> --bits) & 1;
                int delta = data[node + 1 + bit];
                if (table == 16) delta += bit == 0 ? (data[node] >> 5) << 8 : (data[node] & 28) << 6;
                node += delta * 3;
            }
            return data[node + 1];
        }

        internal static bool Decode(byte[] data, int tree, int start, int limit, int w, int h, int[] palette, int[] pixels) {
            var reader = new GoldSprites { data = data, tree = tree, cursor = start, limit = limit };
            int at = 0, skip = reader.Symbol();
            bool initial = true;
            if (skip == 243) {
                skip = reader.Symbol();
                if (skip < 0) return false;
                skip += 254;
            }
            while (at < w * h) {
                if (skip < 0) return false;
                if (skip == 255) {
                    at = initial ? at + w : (at + w - 1) / w * w;
                    if (at == w * h) break;
                    skip = reader.Symbol();
                    initial = true;
                    continue;
                }
                if (skip == 254) {
                    skip = reader.Symbol();
                    if (skip < 0) return false;
                    skip += 254;
                }
                at += skip;
                if (at >= w * h) break;
                int flags = reader.Symbol(), count = reader.Symbol();
                // A few frames omit the last transparent border row.
                if (count <= 0 || at % w + count > w)
                    return at >= w * (h - 2) && limit - reader.cursor <= 3;
                int previous = 0;
                for (int i = 0; i < count; i++) {
                    previous = reader.Symbol(previous);
                    if (previous < 0 || previous >= palette.Length) return false;
                    if (pixels != null) pixels[at + i] = unchecked((int)0xff000000) | palette[previous];
                }
                if (pixels != null) DirectFighters.Edges(pixels, w, at, count, flags);
                at += count;
                if (at == w * h) break;
                skip = reader.Symbol();
                initial = false;
            }
            return at == w * h && limit - reader.cursor <= 3;
        }
    }
}
