"""Import the original N64 fighter sprites from Killer Instinct Gold (USA Rev B)."""
import argparse
import hashlib
import json
import zipfile
import zlib
from pathlib import Path
from struct import unpack_from

from PIL import Image

from import_fighters import EDGE_ALPHA, FIGHTERS, animation_groups, sprite_header
from import_pictures import ROOT, save_frame, update_catalog

ROM_SHA1 = "aaeb492b1e538af65a3544a97240675ef438a04f"
DEFAULT_ROM = ROOT / "Game" / "Killer Instinct Gold (USA) (Rev B).zip"


def read_rom(path):
    if zipfile.is_zipfile(path):
        with zipfile.ZipFile(path) as archive:
            names = [name for name in archive.namelist()
                     if Path(name).suffix.lower() in (".z64", ".v64", ".n64")]
            if len(names) != 1:
                raise ValueError("Expected one N64 ROM in the ZIP")
            data = archive.read(names[0])
    else:
        data = path.read_bytes()
    # Detect the byte order from the header, independent of the filename extension.
    if data[:4] == bytes.fromhex("37804012"):
        output = bytearray(data)
        output[0::2], output[1::2] = data[1::2], data[0::2]
        data = bytes(output)
    elif data[:4] == bytes.fromhex("40123780"):
        data = b"".join(data[i:i + 4][::-1] for i in range(0, len(data), 4))
    if hashlib.sha1(data).hexdigest() != ROM_SHA1:
        raise ValueError("Unsupported ROM revision: expected Killer Instinct Gold (USA) (Rev B)")
    return data


def inflate(data, start, end):
    if data[start:start + 2] != b"\x11\x72":
        raise ValueError("Missing compressed segment header")
    decoder = zlib.decompressobj(-15)
    result = decoder.decompress(data[start + 2:end])
    if not decoder.eof:
        raise ValueError("Incomplete compressed segment")
    return result


def huffman_codes(data, base, control):
    """Read the game's relative, three-byte Huffman tree nodes."""
    codes = {}

    def visit(address, code, bits, ancestors):
        if address in ancestors or address < 0 or address + 3 > len(data) or bits > 255:
            raise ValueError("Invalid Huffman tree")
        flags, left, right = data[address:address + 3]
        if not flags:
            codes[(bits, code)] = left
            return
        if control:
            left += (flags >> 5) << 8
            right += (flags & 28) << 6
        ancestors = ancestors | {address}
        visit(address + left * 3, code << 1, bits + 1, ancestors)
        visit(address + right * 3, code << 1 | 1, bits + 1, ancestors)

    visit(base, 0, 0, set())
    return codes


class SpriteBits:
    def __init__(self, data, start, end, tables):
        self.data, self.cursor, self.end, self.tables = data, start, end, tables
        self.remaining = self.value = 0

    def symbol(self, table=16):
        code = 0
        codes = self.tables[table]
        if (0, 0) in codes:
            return codes[(0, 0)]
        for bits in range(1, 256):
            if not self.remaining:
                if self.cursor >= self.end:
                    raise ValueError("Sprite bitstream is incomplete")
                self.value = self.data[self.cursor]
                self.cursor += 1
                self.remaining = 8
            self.remaining -= 1
            code = code << 1 | (self.value >> self.remaining & 1)
            key = bits, code
            if key in codes:
                return codes[key]
        raise ValueError("Invalid sprite Huffman code")


def decode_sprite(data, address, limit, palette, tables):
    left, top, width, height = sprite_header(data, address, limit)
    rgba = bytearray(width * height * 4)
    reader = SpriteBits(data, address + 8, limit, tables)
    position = 0
    skip = reader.symbol()
    initial = True
    # Gold's spans run top to bottom. Skips can continue into the following row.
    # FF ends a row, FE extends a skip; the initial skip uses F3 for the extension.
    if skip == 243:
        skip = 254 + reader.symbol()
    while position < width * height:
        if skip == 255:
            position = ((position + width - 1) // width) * width if not initial else position + width
            if position == width * height:
                break
            skip = reader.symbol()
            initial = True
            continue
        if skip == 254:
            skip = 254 + reader.symbol()
        position += skip
        if position >= width * height:
            break
        try:
            flags, length = reader.symbol(), reader.symbol()
        except ValueError:
            # Some frames omit the final transparent border row from the stream.
            if position >= width * (height - 2) and reader.cursor == limit:
                position = width * height
                break
            raise
        if not length or position % width + length > width:
            if position >= width * (height - 2) and limit - reader.cursor <= 3:
                position = width * height
                break
            raise ValueError("Sprite run ends outside its row")
        start = position
        previous = 0
        colors = []
        for _ in range(length):
            previous = reader.symbol(previous)
            if previous >= len(palette):
                raise ValueError("Invalid sprite palette index")
            colors.append(palette[previous])
        for side, edge in ((-1, flags >> 1 & 3), (length, flags >> 4 & 3)):
            if edge and 0 <= start % width + side < width:
                index = (start + side) * 4
                rgba[index:index + 4] = colors[0 if side < 0 else -1] + bytes([EDGE_ALPHA[edge]])
        index = start * 4
        rgba[index:index + length * 4] = b"".join(color + b"\xff" for color in colors)
        position += length
        if position == width * height:
            break
        skip = reader.symbol()
        initial = False
    if position > width * height or limit - reader.cursor > 3:
        raise ValueError("Sprite dimensions or bitstream length do not match")
    return Image.frombytes("RGBA", (width, height), rgba), left, top


def decode_light_sprite(data, address, limit):
    """Decode Gold's uncompressed, four-bit additive light runs."""
    left, top, width, height = sprite_header(data, address, limit)
    rgba = bytearray(width * height * 4)
    cursor = address + 8
    for row in range(height):
        if cursor >= limit or not data[cursor]:
            raise ValueError("Missing light sprite row")
        end = cursor + data[cursor]
        cursor += 1
        if end > limit:
            raise ValueError("Light sprite row ends outside the frame")
        if cursor == end:
            continue
        x = data[cursor]
        cursor += 1
        while cursor < end:
            code = data[cursor]
            cursor += 1
            if not code:
                if cursor >= end:
                    raise ValueError("Missing light sprite skip")
                x += data[cursor]
                cursor += 1
                continue
            level = code >> 4
            length = code & 7
            if code & 8:
                delta = -(length & 3) - 1 if length & 4 else length + 1
                levels = [level, level + delta]
            else:
                if not length:
                    if cursor >= end:
                        raise ValueError("Missing extended light run")
                    length = data[cursor]
                    cursor += 1
                levels = [level] * length
            if x + len(levels) > width or any(level < 0 or level > 15 for level in levels):
                raise ValueError("Invalid light sprite run")
            for level in levels:
                pos = (row * width + x) * 4
                rgba[pos:pos + 4] = bytes((255, 255, 255, level * 16))
                x += 1
    if limit - cursor > 3:
        raise ValueError("Unexpected data after light sprite rows")
    return Image.frombytes("RGBA", (width, height), rgba), left, top


def import_fighters(data, gallery):
    start, end = unpack_from(">2I", data, 0x7DE0)
    code = inflate(data, start, end)
    for index, name in enumerate(FIGHTERS["kinst2"]):
        bank, primary_end, tree, tree_end, _, _, palette_start, _ = unpack_from(
            ">8I", code, 0x45D30 - 0xF960 + index * 32)
        if tree_end - tree != 4096:
            raise ValueError(f"Unexpected sprite tree size for {name}")
        tree_data = data[tree:tree_end]
        tables = [huffman_codes(tree_data, previous * 128, False) for previous in range(16)]
        tables.append(huffman_codes(tree_data, 2048, True))
        palette = [bytes((word >> 11, word >> 6 & 31, word >> 1 & 31))
                   for word in unpack_from(">16H", data, palette_start)]
        palette = [bytes(channel * 255 // 31 for channel in color) for color in palette]
        identity = name.lower().replace(" ", "-")
        frames, clips, rejected = [], [], []
        for number, group, size, offsets in animation_groups(data, bank, tree):
            addresses = sorted(set(offsets) - {size})
            limits = dict(zip(addresses, addresses[1:] + [size]))
            known = {}
            for offset in addresses:
                location, limit = group + offset, group + limits[offset]
                source = f"N64 ROM 0x{location:08X}"
                try:
                    image, x, y = decode_sprite(data, location, limit, palette, tables)
                except ValueError as error:
                    try:
                        image, x, y = decode_light_sprite(data, location, limit)
                        source += " · Additive light mask"
                    except ValueError:
                        rejected.append({"address": f"0x{location:08X}", "error": str(error)})
                        continue
                known[offset] = len(frames)
                frames.append(save_frame(image, gallery, f"fighters/{identity}/{location:08x}.png",
                                         source, x, y))
            sequence = [known[offset] for offset in offsets if offset in known]
            if sequence:
                missing = sum(offset != size and offset not in known for offset in offsets)
                clips.append({"name": "Idle (00)" if number == 0 else f"Sequence {number:02X}",
                              "frames": sequence, "rate": 15,
                              "timing": "Preview timing" + (f" • {missing} unsupported frames" if missing else "")})
        if not frames or not clips:
            raise ValueError(f"No fighter sprites decoded for {name}")
        print(f"{name}: {len(frames)} frames, {len(clips)} clips, {len(rejected)} unsupported frames", flush=True)
        yield {"id": f"fighter-{identity}", "name": name, "category": "Characters",
               "frames": frames, "clips": clips,
               "source": f"Killer Instinct Gold / USA Rev B / N64 ROM 0x{bank:08X}" +
                         (f"\n{len(rejected)} frames use unsupported formats" if rejected else "")}, rejected


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", nargs="?", type=Path, default=DEFAULT_ROM)
    parser.add_argument("--library", type=Path, default=ROOT / "library")
    args = parser.parse_args()
    data = read_rom(args.rom)
    gallery = args.library / "kigold"
    results = list(import_fighters(data, gallery))
    update_catalog(gallery, [asset for asset, _ in results], lambda asset: asset["category"] == "Characters")
    report = {asset["name"]: rejected for asset, rejected in results if rejected}
    (gallery / "import-report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")


if __name__ == "__main__":
    main()
