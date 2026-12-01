"""Decode the KI and KI2 fighter banks from the original arcade disk."""
import argparse
import mmap
from pathlib import Path
from struct import unpack_from

from PIL import Image

from import_pictures import ROOT, RGB555, save_frame, update_catalog

FIGHTERS = {
    "kinst": ("Jago", "TJ Combo", "Spinal", "Chief Thunder", "Glacius", "Fulgore",
              "Cinder", "Sabrewulf", "Orchid", "Riptor", "Eyedol"),
    "kinst2": ("Jago", "TJ Combo", "Spinal", "Tusk", "Glacius", "Fulgore",
               "Kim Wu", "Sabrewulf", "Orchid", "Maya", "Gargos"),
}
DISK_LAYOUT = {
    "kinst": (3000, 5120, 0x155400, (1, 7, 13, 19, 25, 31, 37, 43, 49, 55, 61)),
    "kinst2": (1000, 5500, 0x32000, (3, 7, 13, 19, 27, 35, 38, 43, 49, 60, 61)),
}
# KI2 Spinal's Sequence 6D draws from slots left unused in his fighter palette.
# Use the disk's shared grayscale palette for a neutral preview of these effect sprites.
EFFECT_PALETTE_IDS = {"kinst2": {0x826A90: 67}}
EDGE_ALPHA = (0, 128, 64, 192)
LIGHT_MASK = tuple(b"\xff\xff\xff" + bytes([level * 255 // 31]) for level in range(32))
SPINAL_LIGHT_RAMP = LIGHT_MASK[1:] + LIGHT_MASK[-1:]


def sprite_header(data, address, limit):
    if address + 8 >= limit:
        raise ValueError("Missing sprite header")
    origin_x, baseline, width, height = unpack_from("<4h", data, address)
    if not 0 < width <= 320 or not 0 < height <= 255:
        raise ValueError("Invalid sprite dimensions")
    return -origin_x, baseline - height + 1, width, height


def decode_sprite(data, address, limit, palette):
    left, top, width, height = sprite_header(data, address, limit)
    rgba = bytearray(width * height * 4)
    cursor = address + 8
    for row in range(height - 1, -1, -1):
        if cursor >= limit or not data[cursor]:
            raise ValueError("Missing row")
        row_end = cursor + data[cursor]
        cursor += 1
        x = 0
        if row_end > limit:
            raise ValueError("Row ends outside the frame")
        while cursor < row_end:
            if cursor + 3 > row_end:
                raise ValueError("Incomplete row span")
            flags, skip, length = data[cursor:cursor + 3]
            cursor += 3
            x += skip
            if x + length > width or cursor + length > row_end:
                raise ValueError("Unsupported row encoding")
            for side, edge in ((-1, flags >> 1 & 3), (length, flags >> 4 & 3)):
                if edge and length and 0 <= x + side < width:
                    color = palette[data[cursor if side < 0 else cursor + length - 1] >> 1]
                    i = (row * width + x + side) * 4
                    rgba[i:i + 4] = color + bytes([EDGE_ALPHA[edge]])
            i = (row * width + x) * 4
            opaque = b"".join(palette[index >> 1] + b"\xff" for index in data[cursor:cursor + length])
            rgba[i:i + len(opaque)] = opaque
            x += length
            cursor += length
    return Image.frombytes("RGBA", (width, height), rgba), left, top


def decode_light_sprite(data, address, limit, ramp):
    left, top, width, height = sprite_header(data, address, limit)
    rgba = bytearray(width * height * 4)
    cursor = address + 8
    for row in range(height - 1, -1, -1):
        if cursor >= limit or not data[cursor]:
            raise ValueError("Missing light sprite row")
        row_end = cursor + data[cursor]
        if row_end > limit:
            raise ValueError("Light sprite row ends outside the frame")
        cursor += 1
        x = 0
        while cursor < row_end:
            x += data[cursor]
            cursor += 1
            if cursor >= row_end:
                raise ValueError("Missing light sprite run")
            while True:
                code = data[cursor]
                cursor += 1
                length = (code & 7) + 1
                if x + length > width:
                    raise ValueError("Light sprite run ends outside the frame")
                pos = (row * width + x) * 4
                rgba[pos:pos + length * 4] = ramp[code >> 3] * length
                x += length
                if cursor == row_end:
                    break
                if not data[cursor]:
                    cursor += 1
                    if cursor == row_end:
                        raise ValueError("Missing light sprite skip after separator")
                    break
    if limit - cursor > 3:
        raise ValueError("Unexpected data after the light sprite rows")
    return Image.frombytes("RGBA", (width, height), rgba), left, top


def animation_groups(data, bank, end):
    group = bank
    while group + 8 < end:
        number, _, count, _ = data[group:group + 4]
        size = unpack_from("<I", data, group + 4)[0]
        if not count:
            break
        if not size or size % 4 or group + size > end or size < 8 + 4 * count:
            raise ValueError(f"Invalid animation group at disk 0x{group:X}")
        offsets = unpack_from(f"<{count}I", data, group + 8)
        if any(offset < 8 + 4 * count or offset > size for offset in offsets):
            raise ValueError(f"Invalid frame table at disk 0x{group:X}")
        yield number, group, size, offsets
        group += size


def fighter(data, gallery, name, bank, end, palette, effect_palettes):
    identity = name.lower().replace(" ", "-")
    frames = []
    clips = []
    rejected = 0
    for number, group, size, offsets in animation_groups(data, bank, end):
        effect_palette = effect_palettes.get(group)
        # The KI2 renderer uses its white light ramp for Spinal's Sequence 15.
        light_ramp = SPINAL_LIGHT_RAMP if group == 0x60F178 else LIGHT_MASK
        addresses = sorted(set(offsets) - {size})
        limits = dict(zip(addresses, addresses[1:] + [size]))
        known = {}
        for offset in addresses:
            location = group + offset
            limit = group + limits[offset]
            source = f"Disk 0x{location:08X}"
            try:
                image, x, y = decode_sprite(data, location, limit, effect_palette or palette)
                if effect_palette is not None:
                    source += " · Neutral effect palette"
            except ValueError:
                try:
                    image, x, y = decode_light_sprite(data, location, limit, light_ramp)
                    source += " · Additive light mask"
                except ValueError:
                    rejected += 1
                    continue
            known[offset] = len(frames)
            frames.append(save_frame(image, gallery, f"fighters/{identity}/{location:08x}.png", source, x, y))
        sequence = [known[offset] for offset in offsets if offset in known]
        if not sequence:
            continue
        missing = sum(offset not in known and offset != size for offset in offsets)
        timing = "Preview timing"
        if missing:
            timing += f" • {missing} frames in an unsupported sprite format"
        clips.append({"name": "Idle (00)" if number == 0 else f"Sequence {number:02X}",
                      "frames": sequence, "rate": 15, "timing": timing})
    if not clips:
        raise ValueError(f"Could not decode the bank for {name}")
    return {"id": f"fighter-{identity}", "name": name, "category": "Characters",
            "source": f"Arcade disk / 0x{bank:08X}\n{rejected} frames use unsupported formats" if rejected
                      else f"Arcade disk / 0x{bank:08X}",
            "frames": frames, "clips": clips}


def disk_palette(data, base, index):
    return tuple(RGB555[word & 0x7fff] for word in unpack_from("<128H", data, base + index * 256))


def import_fighters(set_name, raw, gallery):
    first, stride, palette_base, palette_ids = DISK_LAYOUT[set_name]
    with raw.open("rb") as stream, mmap.mmap(stream.fileno(), 0, access=mmap.ACCESS_READ) as data:
        effect_palettes = {group: disk_palette(data, palette_base, index)
                           for group, index in EFFECT_PALETTE_IDS.get(set_name, {}).items()}
        for index, name in enumerate(FIGHTERS[set_name]):
            palette = disk_palette(data, palette_base, palette_ids[index])
            bank = (first + index * stride) * 512
            asset = fighter(data, gallery, name, bank, bank + stride * 512, palette, effect_palettes)
            print(f"{name}: {len(asset['frames'])} frames, {len(asset['clips'])} clips", flush=True)
            yield asset


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("set", choices=tuple(DISK_LAYOUT))
    parser.add_argument("raw", type=Path)
    parser.add_argument("--library", type=Path, default=ROOT / "library")
    args = parser.parse_args()
    gallery = args.library / args.set
    entries = list(import_fighters(args.set, args.raw, gallery))
    update_catalog(gallery, entries, lambda asset: asset["category"] == "Characters")


if __name__ == "__main__":
    main()
