"""Import shared effects and alternate UI artwork from the arcade disks."""
import argparse
import mmap
from pathlib import Path

from import_fighters import (DISK_LAYOUT, FIGHTERS, LIGHT_MASK, animation_groups, decode_light_sprite,
                             decode_sprite, disk_palette)
from import_pictures import ROOT, save_frame, update_catalog


# Disk group, label, indexed palette (None for additive light), and animated flag.
GRAPHICS = {
    "kinst": {
        0x14B400: ("UI · Alternate Fight Messages", 74, False),
        0x15A100: ("FX · Blood Spray", 68, True),
        0x15B03C: ("FX · Starburst", None, True),
        0x15C39C: ("FX · Falling Sparks", None, True),
        0x15C914: ("FX · Dust Puffs", None, True),
        0x15EA18: ("FX · Debris", 67, True),
        0x15EF40: ("FX · Small Particles", 67, True),
        0x15F068: ("FX · Blood Spray 32", 68, True),
        0x15FEB0: ("FX · Blood Spray 33", 68, True),
        0x16025C: ("FX · Blood Spray 36", 68, True),
        0x160F9C: ("FX · Blood Spray 37", 68, True),
        0x16142C: ("FX · Blood Spray 38", 68, True),
        0x161A68: ("FX · Blood Spray 39", 68, True),
        0x161D1C: ("FX · Blood Spray 3A", 68, True),
        0x162F04: ("FX · Blood Spray 3D", 68, True),
        0x1647A0: ("FX · Blood Spray 40", 68, True),
        0x168DDC: ("FX · Horizontal Light Flare", None, True),
        0x174AD0: ("UI · Ready Animation", 74, True),
    },
    "kinst2": {
        0x037C00: ("FX · Blood Spray", 68, True),
        0x038B3C: ("FX · Starburst", None, True),
        0x039E9C: ("FX · Dust Puffs", None, True),
        0x03BFA0: ("FX · Large Spark Burst", None, True),
        0x0437D0: ("FX · Spark Burst", None, True),
        0x046D8C: ("FX · Small Spark Burst", None, True),
        0x0482C8: ("FX · Impact Flashes", None, False),
        0x04ADD8: ("FX · Light Trail 46", None, True),
        0x052FA0: ("FX · Light Trail 47", None, True),
        0x054C04: ("FX · Light Trail 48", None, True),
        0x057FD4: ("FX · Light Trail 49", None, True),
        0x05B294: ("FX · Debris", 67, True),
        0x05B7BC: ("FX · Small Particles", 67, True),
        0x05B8E4: ("FX · Blood Spray 32", 68, True),
        0x05C72C: ("FX · Blood Spray 33", 68, True),
        0x05CAD8: ("FX · Blood Spray 36", 68, True),
        0x05D818: ("FX · Blood Spray 37", 68, True),
        0x05DCA8: ("FX · Blood Spray 38", 68, True),
        0x05E2E4: ("FX · Blood Spray 39", 68, True),
        0x05E598: ("FX · Blood Spray 3A", 68, True),
        0x05F780: ("FX · Blood Spray 3D", 68, True),
        0x06101C: ("FX · Blood Spray 40", 68, True),
        0x063E1C: ("UI · Timer Digit Glow", None, False),
        0x068BB4: ("UI · Initials Alphabet Glow", None, False),
        0x06D8D4: ("UI · Sparkle Animation", None, True),
    },
}
EXTRA_FIGHTER_GROUPS = {
    "kinst": (
        0x28C9C00, 0x28D1600, 0x28DBE00, 0x28E2400, 0x28EA800,
        0x28F3400, 0x28FD200, 0x2908E00, 0x2911600, 0x2918200,
    ),
    "kinst2": (
        0x4B60400, 0x4B62600, 0x4B65800, 0x4B68200, 0x4B6BA00,
        0x4B6E800, 0x4B71E00, 0x4B74200, 0x4B78400, 0x4B7A800,
    ),
}


def import_graphics(game, raw, gallery):
    _, _, palette_base, fighter_palettes = DISK_LAYOUT[game]
    profiles = dict(GRAPHICS[game])
    for group, character, palette_id in zip(EXTRA_FIGHTER_GROUPS[game], FIGHTERS[game], fighter_palettes):
        profiles[group] = (f"Extra Sprites · {character}", palette_id, True)
    with raw.open("rb") as stream, mmap.mmap(stream.fileno(), 0, access=mmap.ACCESS_READ) as data:
        for group, (title, palette_id, animated) in profiles.items():
            _, _, size, offsets = next(animation_groups(data, group, len(data)))
            addresses = sorted(set(offsets) - {size})
            palette = None if palette_id is None else disk_palette(data, palette_base, palette_id)
            identity = f"graphics-{group:08x}"
            description = "Additive light mask" if palette is None else f"Indexed sprite · Palette {palette_id}"
            frames = []
            indices = {}
            for offset, limit in zip(addresses, addresses[1:] + [size]):
                address = group + offset
                if palette is None:
                    image, x, y = decode_light_sprite(data, address, group + limit, LIGHT_MASK)
                else:
                    image, x, y = decode_sprite(data, address, group + limit, palette)
                indices[offset] = len(frames)
                frames.append(save_frame(image, gallery, f"graphics/{identity}/{address:08x}.png",
                                         f"Disk 0x{address:08X}", x, y))
            asset = {"id": identity, "name": title, "category": "Other", "frames": frames,
                     "source": f"Arcade disk / Group 0x{group:08X}\n{description}"}
            if animated:
                asset["clips"] = [{"name": title, "frames": [indices[frame] for frame in offsets if frame in indices],
                                   "rate": 15, "timing": "Preview timing"}]
            yield asset


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("set", choices=tuple(GRAPHICS))
    parser.add_argument("raw", type=Path)
    parser.add_argument("--library", type=Path, default=ROOT / "library")
    options = parser.parse_args()
    gallery = options.library / options.set
    assets = list(import_graphics(options.set, options.raw, gallery))
    update_catalog(gallery, assets, lambda entry: entry["id"].startswith("graphics-"))
    print(f"{options.set}: imported {sum(len(asset['frames']) for asset in assets)} graphics in {len(assets)} groups")


if __name__ == "__main__":
    main()
