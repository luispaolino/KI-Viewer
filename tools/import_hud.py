"""Import original HUD sprites and isolated arcade renderer output."""
import argparse
import mmap
from pathlib import Path
from struct import iter_unpack, unpack_from

from PIL import Image

from import_fighters import decode_sprite
from import_pictures import ROOT, RGB555, save_frame, update_catalog

PALETTES = {"kinst": 0x159E00, "kinst2": 0x36C00}
SPRITES = {
    "kinst": (
        ("ready", "Ready", 0x17587C, (148, 33)),
        ("insert-coin", "Insert Coin", 0x166B64, (56, 8)),
        ("press-start", "Press Start", 0x166930, (61, 8)),
        ("please-wait", "Please Wait", 0x166D78, (59, 10)),
        ("time-out", "Time Out", 0x173B80, (109, 23)),
        ("ultimate", "Ultimate", 0x174378, (101, 21)),
        ("hits", "Hits", 0x16637C, (26, 8)),
        ("points", "Points", 0x16648C, (21, 8)),
        ("jago-name", "Jago Nameplate", 0x1679DC, (32, 8)),
        ("combo-name", "TJ Combo Nameplate", 0x167AFC, (40, 8)),
        ("thunder-name", "Chief Thunder Nameplate", 0x167C74, (54, 8)),
        ("spinal-name", "Spinal Nameplate", 0x167E70, (40, 8)),
        ("glacius-name", "Glacius Nameplate", 0x167FDC, (48, 8)),
        ("fulgore-name", "Fulgore Nameplate", 0x1681A0, (51, 8)),
        ("meltdown-name", "Meltdown Nameplate", 0x168378, (56, 8)),
        ("sabrewulf-name", "Sabrewulf Nameplate", 0x16859C, (56, 8)),
        ("orchid-name", "Orchid Nameplate", 0x1687AC, (43, 8)),
        ("riptor-name", "Riptor Nameplate", 0x168948, (39, 8)),
        ("cinder-name", "Cinder Nameplate", 0x168ACC, (41, 8)),
        ("eyedol-name", "Eyedol Nameplate", 0x168C58, (42, 8)),
        ("combo-triple", "Triple Combo", 0x170334, (90, 13)),
        ("combo-super", "Super Combo", 0x170724, (87, 13)),
        ("combo-hyper", "Hyper Combo", 0x170B50, (86, 13)),
        ("combo-master", "Master Combo", 0x170F54, (106, 13)),
        ("combo-monster", "Monster Combo", 0x171464, (129, 13)),
        ("combo-brutal", "Brutal Combo", 0x171A88, (101, 13)),
        ("combo-king", "King Combo", 0x171EC0, (62, 13)),
        ("combo-blaster", "Blaster Combo", 0x1721E0, (116, 13)),
        ("combo-awesome", "Awesome Combo", 0x172748, (136, 13)),
        ("combo-killer", "Killer Combo", 0x172DD8, (88, 13)),
        ("combo-ultra", "Ultra Combo", 0x1731C4, (84, 13)),
        ("combo-breaker", "Combo Breaker", 0x17352C, (127, 13)),
    ),
    "kinst2": (
        ("ready", "Ready", 0x6B7CC, (173, 38)),
        ("insert-coin", "Insert Coin", 0x64BCC, (67, 11)),
        ("press-start", "Press Start", 0x64EF4, (71, 11)),
        ("please-wait", "Please Wait", 0x66690, (71, 11)),
        ("time-out", "Time Out", 0x6C988, (191, 30)),
        ("manual", "Manual", 0x62600, (57, 12)),
        ("auto", "Auto", 0x628A4, (34, 12)),
        ("damage", "Damage", 0x63170, (56, 12)),
        ("hits", "Hits", 0x66EB8, (30, 13)),
        ("jago-name", "Jago Nameplate", 0x65A80, (28, 11)),
        ("orchid-name", "Orchid Nameplate", 0x65E6C, (38, 11)),
        ("fulgore-name", "Fulgore Nameplate", 0x65230, (49, 11)),
        ("combo-name", "TJ Combo Nameplate", 0x65480, (36, 11)),
        ("gargos-name", "Gargos Nameplate", 0x65650, (42, 11)),
        ("glacius-name", "Glacius Nameplate", 0x65864, (45, 11)),
        ("kim-name", "Kim Wu Nameplate", 0x65BDC, (18, 11)),
        ("maya-name", "Maya Nameplate", 0x65CE4, (29, 11)),
        ("sabrewulf-name", "Sabrewulf Nameplate", 0x66064, (63, 11)),
        ("spinal-name", "Spinal Nameplate", 0x66354, (39, 11)),
        ("tusk-name", "Tusk Nameplate", 0x66524, (28, 11)),
        ("life-frame-p1", "Life Bar Frame (P1)", 0x6DC34, (129, 20)),
        ("life-frame-p2", "Life Bar Frame (P2)", 0x6DEEC, (128, 20)),
    ),
}
DIGITS = "0123456789"
GROUPS = {
    "kinst": (
        ("combo-digits", "Combo Hit Count Digits", DIGITS,
         (0x165DD0, 0x165E68, 0x165EE4, 0x165F74, 0x166004, 0x1660A0, 0x166138, 0x1661D0, 0x166258, 0x1662F0)),
        ("score-digits", "Score Digits", DIGITS,
         (0x16655C, 0x1665BC, 0x166608, 0x166664, 0x1666C0, 0x16670C, 0x166764, 0x1667BC, 0x166808, 0x166864)),
        ("timer-digits", "Round Timer Digits", DIGITS,
         (0x167058, 0x167154, 0x1671FC, 0x1672D4, 0x1673B0, 0x16747C, 0x167550, 0x167630, 0x1677CC, 0x1678C4)),
    ),
    "kinst2": (
        ("juggle", "Juggle Messages", ("First", "Second", "Third"), (0x62A5C, 0x62CB8, 0x62F18)),
        ("timer-digits", "Round Timer Digits", DIGITS,
         (0x63434, 0x63554, 0x63604, 0x6371C, 0x63818, 0x6390C, 0x63A24, 0x63B1C, 0x63BF8, 0x63D24)),
        ("small-digits", "Small HUD Digits", DIGITS,
         (0x669EC, 0x66A78, 0x66AE0, 0x66B58, 0x66BCC, 0x66C48, 0x66CB8, 0x66D38, 0x66DA4, 0x66E3C)),
        ("alphabet", "Initials Alphabet", "ABCDEFGHIJKLMNOPQRSTUVWXYZ",
         (0x6711C, 0x67218, 0x6735C, 0x6743C, 0x67574, 0x6765C, 0x67730, 0x67838, 0x67968,
          0x67A24, 0x67AF4, 0x67C14, 0x67CCC, 0x67E08, 0x67F48, 0x68070, 0x68180, 0x682C0,
          0x683EC, 0x684C4, 0x68594, 0x686A0, 0x687A4, 0x688D0, 0x689D4, 0x68AB8)),
        ("meter", "Combo Meter Sprites", ("Blue", "Red", "Yellow"), (0x6E1B8, 0x6E448, 0x6E6D0)),
    ),
}
ROUND = {
    "kinst": (
        ((10, 0, 147, 12), ((0x8800B400, 0x8800B600),)),
        ((174, 0, 310, 12), ((0x8800B400, 0x8800B600),)),
        ((147, 0, 173, 24), ((0x880107A8, 0x880124A0),)),
    ),
    "kinst2": (
        ((10, 0, 142, 19), ((0x880138B0, 0x88013AA0), (0x88017BC8, 0x8801A000))),
        ((178, 0, 310, 19), ((0x880138B0, 0x88013AA0), (0x88017BC8, 0x8801A000))),
        ((141, 0, 179, 24), ((0x88017BC8, 0x8801A000),)),
    ),
}
CONTINUE = {
    "kinst": ((52, 16, 267, 60), ((0x88022A90, 0x88022BD4),)),
    "kinst2": ((82, 32, 238, 62), ((0x88024490, 0x88024550),)),
}


def asset(gallery, slug, title, image, source, offset="", x=0, y=0):
    frame = save_frame(image, gallery, f"hud/{slug}.png", offset, x, y)
    return {"id": f"hud-{slug}", "name": f"UI · {title}", "category": "Other",
            "source": source, "frames": [frame]}


def disk_sprites(game, raw, gallery):
    source = "Arcade disk / HUD sprite"
    with raw.open("rb") as input_file, mmap.mmap(input_file.fileno(), 0, access=mmap.ACCESS_READ) as data:
        palette = tuple(RGB555[word & 32767] for word in unpack_from("<128H", data, PALETTES[game]))
        for slug, title, offset, dimensions in SPRITES[game]:
            image, x, y = decode_sprite(data, offset, len(data), palette)
            if image.size != dimensions:
                raise ValueError(f"Unexpected HUD sprite at disk 0x{offset:08X}")
            yield asset(gallery, slug, title, image, source, f"Disk 0x{offset:08X}", x, y)
        for slug, title, labels, offsets in GROUPS[game]:
            frames = []
            for index, (label, offset) in enumerate(zip(labels, offsets)):
                image, x, y = decode_sprite(data, offset, len(data), palette)
                if game == "kinst" and offset == 0x167630:
                    # The timer's seven is stored in a tall frame with an extra pixel outside the glyph.
                    image = image.crop((12, 0, 22, 19))
                    x += 12
                frames.append(save_frame(image, gallery, f"hud/{slug}/{index:02d}.png",
                                         f"{label} · Disk 0x{offset:08X}", x, y))
            yield {"id": f"hud-{slug}", "name": f"UI · {title}", "category": "Other",
                   "source": source, "frames": frames}


def layer(trace, box, pc_ranges, combine=False):
    """Read the original HUD draw calls from a 20-byte framebuffer write trace."""
    left, top, right, bottom = box
    pages = {base: Image.new("RGBA", (right - left, bottom - top)) for base in (0x30000, 0x58000)}
    pixels = {base: image.load() for base, image in pages.items()}
    for pc, address, count, low, high in iter_unpack("<5I", trace.read_bytes()):
        if count not in (2, 4, 8) or not any(first <= pc <= last for first, last in pc_ranges):
            continue
        base = 0x30000 if address < 0x58000 else 0x58000
        index = (address - base) // 2
        color = low | high << 32
        for step in range(count // 2):
            y, x = divmod(index + step, 320)
            if left <= x < right and top <= y < bottom:
                pixels[base][x - left, y - top] = tuple(RGB555[color & 32767]) + (255,)
            color >>= 16

    first, second = sorted(pages.values(), key=lambda page: page.getchannel("A").histogram()[255])
    result = Image.alpha_composite(first, second) if combine else second
    bounds = result.getchannel("A").getbbox()
    if not bounds:
        raise ValueError(f"No HUD pixels found in {trace}")
    return result.crop(bounds)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(SPRITES))
    parser.add_argument("raw", type=Path)
    parser.add_argument("--round-trace", type=Path)
    parser.add_argument("--continue-trace", type=Path)
    parser.add_argument("--game-over-trace", type=Path)
    parser.add_argument("--library", type=Path, default=ROOT / "library")
    options = parser.parse_args()
    gallery = options.library / options.game
    assets = list(disk_sprites(options.game, options.raw, gallery))
    source = "Arcade renderer / Isolated HUD draw"
    if options.round_trace:
        elements = (("life-p1", "Life Bar (P1)"), ("life-p2", "Life Bar (P2)"), ("timer", "Round Timer"))
        for (slug, title), (box, ranges) in zip(elements, ROUND[options.game]):
            image = layer(options.round_trace, box, ranges)
            assets.append(asset(gallery, slug, title, image, source))
    if options.continue_trace:
        box, ranges = CONTINUE[options.game]
        image = layer(options.continue_trace, box, ranges, combine=options.game == "kinst")
        assets.append(asset(gallery, "continue", "Continue", image, source))
    if options.game_over_trace:
        if options.game != "kinst2":
            parser.error("The Game Over capture profile is for Killer Instinct 2.")
        image = layer(options.game_over_trace, (77, 18, 243, 65), ((0x88024490, 0x88024550),))
        assets.append(asset(gallery, "game-over", "Game Over", image, source))
    ids = {entry["id"] for entry in assets}
    update_catalog(gallery, assets, lambda entry: entry["id"] in ids)
    print(f"{options.game}: imported {len(assets)} HUD assets")


if __name__ == "__main__":
    main()
