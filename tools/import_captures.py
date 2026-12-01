"""Import arcade compositor captures for stage and full-screen video previews."""
import argparse
from pathlib import Path
from struct import iter_unpack, pack

from PIL import Image, ImageChops

from import_pictures import ROOT, RGB555, save_frame, update_catalog

SAMPLES = {
    "kinst": ("Tiger Shrine", (0x88030CCC, 0x88030D0C), True),
    "kinst2": ("Helipad", (0x8802D7D8, 0x8802DD00), False),
}
WIDTH = 320
HEIGHT = 240
FRAME_BYTES = WIDTH * HEIGHT * 2
FRAME_HZ = 58.9634
OPENING_STEP = 4
ATTRACT_STEP = 6
ATTRACT = {
    "kinst": (
        ("demo-jago-combo", "Demo · Jago vs. TJ Combo", 4986, 6306),
        ("cinder", "Cinder Showcase", 6702, 7014),
        ("orchid", "Orchid Showcase", 7026, 7284),
        ("riptor", "Riptor Showcase", 7674, 7920),
        ("spinal", "Spinal Showcase", 7932, 8136),
        ("thunder", "Chief Thunder Showcase", 8526, 8796),
        ("sabrewulf", "Sabrewulf Showcase", 8808, 9132),
        ("demo-spinal-thunder", "Demo · Spinal vs. Chief Thunder", 12720, 13974),
        ("combo", "TJ Combo Showcase and Biography", 16740, 18042),
        ("fulgore", "Fulgore Showcase and Biography", 18054, 19530),
        ("glacius", "Glacius Showcase and Biography", 19926, 21192),
        ("jago", "Jago Showcase and Biography", 21210, 22488),
        ("demo-glacius-fulgore", "Demo · Glacius vs. Fulgore", 22992, 24378),
    ),
    "kinst2": (
        ("fulgore", "Fulgore Showcase and Biography", 1614, 3048),
        ("demo-maya-orchid", "Demo · Maya vs. Orchid", 3942, 5040),
        ("combo", "TJ Combo Showcase and Biography", 5052, 6510),
        ("orchid", "Orchid Showcase and Biography", 7356, 9138),
        ("jago", "Jago Showcase and Biography", 9426, 11136),
        ("glacius", "Glacius Showcase and Biography", 12012, 13824),
        ("demo-tusk-sabrewulf", "Demo · Tusk vs. Sabrewulf", 14772, 15834),
        ("tusk", "Tusk Showcase and Biography", 16230, 17886),
        ("spinal", "Spinal Showcase and Biography", 18738, 20088),
        ("kim-wu", "Kim Wu Showcase and Biography", 24066, 25752),
        ("demo-kim-combo", "Demo · Kim Wu vs. TJ Combo", 26772, 27894),
        ("sabrewulf", "Sabrewulf Showcase", 27906, 28230),
    ),
}
MATCH_SCREENS = {
    "kinst": (
        ("rare-credits", "Nintendo and Rare Credits", 600),
        ("midway-license", "Midway Licensing Screen", 1200),
        ("select", "Character Select Screen", 2700),
        ("versus", "Versus Screen", 2800),
    ),
    "kinst2": (
        ("select", "Character Select Screen", 4600),
        ("versus", "Versus Screen", 4700),
    ),
}
ATTRACT_SCREENS = {
    "kinst": (
        ("attract-credits", "Title and Credits Screen", 2640),
        ("speed-demons", "Speed Demons Leaderboard", 9660),
        ("winning-streak", "Winning Streak Leaderboard", 9840),
        ("killer-kings", "Killer Kings Leaderboard", 10200),
    ),
    "kinst2": (
        ("legends", "Legends Leaderboard", 20280),
        ("streak", "Streak Leaderboard", 20640),
        ("speed", "Speed Leaderboard", 20820),
    ),
}


def as_image(buffer):
    pixels = b"".join(RGB555[color & 0x7fff] for color, in iter_unpack("<H", buffer))
    return Image.frombytes("RGB", (WIDTH, HEIGHT), pixels)


def stage_sample(path, game, gallery):
    name, (first_pc, last_pc), split = SAMPLES[game]
    buffers = {0x30000: bytearray(FRAME_BYTES), 0x58000: bytearray(FRAME_BYTES)}
    coverage = dict.fromkeys(buffers, 0)
    for pc, address, count, low, high in iter_unpack("<5I", path.read_bytes()):
        if not first_pc <= pc <= last_pc or count not in (1, 2, 4, 8):
            continue
        for base, buffer in buffers.items():
            offset = address - base
            if 0 <= offset <= FRAME_BYTES - count:
                buffer[offset:offset + count] = pack("<II", low, high)[:count]
                coverage[base] += count
    if split:
        if sum(coverage.values()) < FRAME_BYTES:
            raise ValueError("Incomplete stage compositor capture")
        buffer = bytearray(FRAME_BYTES)
        for pos in range(0, FRAME_BYTES, 2):
            first, second = (image[pos:pos + 2] for image in buffers.values())
            buffer[pos:pos + 2] = second if any(second) else first
    else:
        base = max(coverage, key=coverage.get)
        if coverage[base] < FRAME_BYTES:
            raise ValueError("Incomplete stage compositor capture")
        buffer = buffers[base]
    frame = save_frame(as_image(buffer), gallery, "stages/stage-sample.png", "320 × 240 compositor output")
    return {"id": "render-stage", "category": "Stages", "name": name, "frames": [frame],
            "source": "Arcade renderer / Stage background capture"}


def capture_bytes(path):
    data = path.read_bytes()
    if len(data) != FRAME_BYTES:
        raise ValueError(f"Invalid capture frame {path.name}")
    return data


def capture_path(folder, number):
    return folder / f"frame-{number:05d}.rgb555"


def video_clip(paths, gallery, slug, name, step):
    frames, ticks = [], []
    previous = None
    for file in paths:
        data = capture_bytes(file)
        if data == previous:
            ticks[-1] += step
            continue
        previous = data
        index = len(frames)
        frames.append(save_frame(as_image(data), gallery, f"video/{slug}/{index:04d}.png", file.stem))
        ticks.append(step)
    if len(frames) < 2:
        raise ValueError(f"{name} requires at least two distinct capture frames")
    return {"id": f"render-{slug}", "category": "Videos", "name": name,
            "source": f"Arcade renderer / Sampled every {step} frames",
            "frames": frames, "clips": [{"name": name, "frames": list(range(len(frames))),
                                       "ticks": ticks, "rate": FRAME_HZ, "timing": "Arcade capture timing"}]}


def attract_clips(folder, game, gallery):
    for slug, name, first, last in ATTRACT[game]:
        paths = [capture_path(folder, number) for number in range(first, last + 1, ATTRACT_STEP)]
        yield video_clip(paths, gallery, f"attract-{slug}", name, ATTRACT_STEP)


def ui_capture(gallery, slug, name, image, source, capture):
    frame = save_frame(image, gallery, f"hud/{slug}.png", capture.stem)
    return {"id": f"hud-{slug}", "category": "Other", "name": f"UI · {name}", "source": source,
            "frames": [frame]}


def ui_screens(folder, gallery, screens):
    for slug, name, number in screens:
        path = capture_path(folder, number)
        yield ui_capture(gallery, f"screen-{slug}", name, as_image(capture_bytes(path)),
                         "Arcade renderer / 320 × 240 screen capture", path)


def isolate_title_art(image):
    red, green, blue = image.split()
    ink = ImageChops.lighter(ImageChops.lighter(red, green), blue)
    image.putalpha(ink.point(lambda value: 255 if value else 0))
    return image


def title_assets(folder, gallery, icon):
    path = capture_path(folder, 2352)
    image = as_image(capture_bytes(path))
    # Both letters are visible before the rest of the title is drawn.
    initials = Image.new("RGBA", (90, 57))
    initials.alpha_composite(isolate_title_art(image.crop((62, 110, 124, 167))), (0, 0))
    initials.alpha_composite(isolate_title_art(image.crop((156, 110, 192, 167))), (54, 0))
    if icon:
        canvas = Image.new("RGBA", (96, 96))
        canvas.alpha_composite(initials, (3, 19))
        canvas.resize((256, 256), Image.Resampling.NEAREST).save(
            icon, sizes=[(size, size) for size in (16, 20, 24, 32, 40, 48, 64, 256)])
    yield ui_capture(gallery, "title-initials", "Arcade Title Initials", initials,
                     "Arcade renderer / K and I from the KI title animation", path)
    path = capture_path(folder, 2544)
    logo = isolate_title_art(as_image(capture_bytes(path)).crop((0, 84, WIDTH, 174)))
    yield ui_capture(gallery, "title-logo", "Arcade Title Logo", logo.crop(logo.getbbox()),
                     "Arcade renderer / Title animation", path)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("set", choices=tuple(SAMPLES))
    parser.add_argument("--intro", type=Path)
    parser.add_argument("--attract", type=Path)
    parser.add_argument("--ui-screens", type=Path)
    parser.add_argument("--title-assets", type=Path)
    parser.add_argument("--icon", type=Path)
    parser.add_argument("--stage", type=Path)
    parser.add_argument("--library", type=Path, default=ROOT / "library")
    args = parser.parse_args()
    if args.title_assets and args.set != "kinst":
        parser.error("The title asset profile is for Killer Instinct.")
    if args.icon and not args.title_assets:
        parser.error("--icon requires --title-assets.")
    gallery = args.library / args.set
    assets = []
    if args.intro:
        assets.append(video_clip(sorted(args.intro.glob("frame-*.rgb555")), gallery, "attract",
                                 "Opening attract sequence", OPENING_STEP))
    if args.attract:
        assets.extend(attract_clips(args.attract, args.set, gallery))
        assets.extend(ui_screens(args.attract, gallery, ATTRACT_SCREENS[args.set]))
    if args.ui_screens:
        assets.extend(ui_screens(args.ui_screens, gallery, MATCH_SCREENS[args.set]))
    if args.title_assets:
        assets.extend(title_assets(args.title_assets, gallery, args.icon))
    if args.stage:
        assets.append(stage_sample(args.stage, args.set, gallery))
    ids = {asset["id"] for asset in assets}
    update_catalog(gallery, assets, lambda entry: entry["id"] in ids)
    print(f"{args.set}: imported {len(assets)} arcade captures")


if __name__ == "__main__":
    main()
