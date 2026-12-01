"""Read the arcade RGB555 RLE resources and update the local visual catalog."""
import argparse
import json
import mmap
import os
import re
import time
import uuid
from contextlib import contextmanager
from pathlib import Path
from struct import unpack_from

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
RGB555 = tuple(bytes((channel * 255 // 31 for channel in (i & 31, (i >> 5) & 31, (i >> 10) & 31)))
               for i in range(32768))
ENDING_START = 0xBE6E000
ENDING_END = 0xC6D5E00
KI2_UI = {
    0xC6D5E00: "Midway licensing screen",
    0xC6E6600: "Nintendo and Rare credits",
    0xC6F5400: "Parental advisory",
    0xC707800: "Winners Don’t Use Drugs",
    0xC716000: "Great Games campaign screen",
    0xC740200: "Recycling notice",
}


def rle_picture(data, address, end=None):
    width, height = unpack_from("<HH", data, address)
    if width not in (160, 320) or height != 240:
        raise ValueError("Unexpected arcade image dimensions")
    cursor = address + 4
    output = bytearray()
    expected = width * height * 3
    end = end or len(data)
    while len(output) < expected and cursor + 3 <= end:
        run, high, low = data[cursor:cursor + 3]
        cursor += 3
        output.extend(RGB555[((high << 8) | low) & 0x7fff] * (run + 1))
    if len(output) < expected:
        raise ValueError(f"RLE length does not match the image at 0x{address:X}: {len(output)} of {expected}")
    image = Image.frombytes("RGB", (width, height), output[:expected])
    if width == 160:
        image = image.resize((320, 240), Image.Resampling.NEAREST)
    return image


def save_frame(image, gallery, relative, source, x=0, y=0):
    path = gallery / relative
    path.parent.mkdir(parents=True, exist_ok=True)
    image.save(path)
    return {"file": relative, "width": image.width, "height": image.height,
            "x": x, "y": y, "source": source}


def picture_asset(data, gallery, address, name, category):
    identity = f"disk-{address:08x}"
    image = rle_picture(data, address)
    frame = save_frame(image, gallery, f"images/{identity}.png", f"Disk 0x{address:08X}")
    return {"id": identity, "name": name, "category": category, "frames": [frame],
            "source": "Arcade disk / RGB555 still"}


def import_pictures(game, raw, gallery):
    with raw.open("rb") as stream, mmap.mmap(stream.fileno(), 0, access=mmap.ACCESS_READ) as data:
        if game == "kinst":
            base = 0x40000
            offsets = [unpack_from("<I", data, base + i * 4)[0] for i in range(47)]
            frames = []
            for index, offset in enumerate(offsets):
                end = base + offsets[index + 1] if index + 1 < len(offsets) else None
                image = rle_picture(data, base + offset, end)
                frames.append(save_frame(image, gallery, f"video/jago/{index:04d}.png",
                                         f"Disk 0x{base + offset:08X}"))
            yield {"id": "disk-jago", "name": "Jago attract sequence", "category": "Videos", "frames": frames,
                   "source": "Arcade disk / RGB555 frame table",
                   "clips": [{"name": "Jago attract sequence", "frames": list(range(len(frames))), "rate": 15,
                              "timing": "Preview timing"}]}
            yield picture_asset(data, gallery, 0x7AEEE00, "Nintendo Ultra 64 logo", "Other")
        else:
            end_images = [m.start() for m in re.compile(b"\x40\x01\xF0\x00").finditer(data, ENDING_START, ENDING_END)
                          if m.start() % 512 == 0 and m.start() != 0xC0EA400]
            for index, address in enumerate(end_images, start=1):
                yield picture_asset(data, gallery, address, f"Ending still {index:02d}", "Other")
            for address, name in KI2_UI.items():
                yield picture_asset(data, gallery, address, name, "Other")


@contextmanager
def catalog_lock(gallery):
    gallery.mkdir(parents=True, exist_ok=True)
    with (gallery / "catalog.lock").open("a+b") as lock:
        lock.seek(0, os.SEEK_END)
        if lock.tell() == 0:
            lock.write(b"\x00")
            lock.flush()
        lock.seek(0)
        if os.name == "nt":
            import msvcrt
            msvcrt.locking(lock.fileno(), msvcrt.LK_LOCK, 1)
        else:
            import fcntl
            fcntl.flock(lock, fcntl.LOCK_EX)
        try:
            yield
        finally:
            lock.seek(0)
            if os.name == "nt":
                msvcrt.locking(lock.fileno(), msvcrt.LK_UNLCK, 1)
            else:
                fcntl.flock(lock, fcntl.LOCK_UN)


def update_catalog(gallery, assets, owned, sort_key=None):
    with catalog_lock(gallery):
        path = gallery / "catalog.json"
        previous = json.loads(path.read_text(encoding="utf-8")) if path.is_file() else []
        combined = [entry for entry in previous if not owned(entry)] + list(assets)
        if sort_key is not None:
            combined.sort(key=sort_key)
        tmp = gallery / f"catalog-{uuid.uuid4().hex}.tmp"
        try:
            tmp.write_text(json.dumps(combined, ensure_ascii=False, indent=2), encoding="utf-8")
            for attempt in range(40):
                try:
                    tmp.replace(path)
                    break
                except PermissionError as error:
                    if getattr(error, "winerror", None) not in (32, 33) or attempt == 39:
                        raise
                    time.sleep(0.05)  # A viewer can briefly hold the old catalog open.
        finally:
            tmp.unlink(missing_ok=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("set", choices=("kinst", "kinst2"))
    parser.add_argument("raw", type=Path)
    parser.add_argument("--library", type=Path, default=ROOT / "library")
    args = parser.parse_args()
    gallery = args.library / args.set
    assets = list(import_pictures(args.set, args.raw, gallery))
    update_catalog(gallery, assets, lambda entry: entry["id"].startswith("disk-"))
    print(f"{args.set}: imported {len(assets)} disk pictures and sequences")


if __name__ == "__main__":
    main()
