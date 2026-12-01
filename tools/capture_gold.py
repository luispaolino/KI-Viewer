"""Capture Gold's rendered music and scenes with an external parallel_n64 libretro core."""
import argparse
from array import array
from concurrent.futures import ProcessPoolExecutor
import ctypes as ct
import json
import math
from pathlib import Path
from struct import unpack_from, pack_into, iter_unpack
import wave
import zlib

from gold_core import GoldCore, AVInfo
from gold_sequences import music_table
from import_gold import read_rom, DEFAULT_ROM
from import_pictures import ROOT, save_frame, update_catalog
from import_fighters import FIGHTERS
from import_gold_media import sort_catalog
from PIL import Image


def music_state(core_file, rom, folder):
    core = GoldCore(core_file, rom, folder)
    try:
        core.run(1000)
        if core.read(0x8000BBC1) != 7:
            raise RuntimeError("Gold did not reach the title screen")
        core.press("START")
        core.run(80)
        core.press("A")
        core.run(450)
        if not core.read(0x8004A2D0):
            raise RuntimeError("Gold did not enter the fight music controller")
        core.press("START")
        core.run(40)
        return core.save()
    finally:
        core.close()


def set_music(core, index):
    core.write(0x8004AB7B, index)
    # The pause screen holds the fight still. Clear queued effect commands so the
    # exported track contains music, with no announcer or fighter sounds mixed in.
    core.write(0x8004A150, 0, 4)


def render_music(job):
    core_file, rom_file, state_file, folder, entries = job
    folder = Path(folder)
    core = GoldCore(core_file, Path(rom_file).read_bytes(), folder, fast_audio=True)
    core.run(1)
    state = Path(state_file).read_bytes()
    result = []
    try:
        for index, address, info in entries:
            core.load(state)
            core.audio = None
            for _ in range(90):
                set_music(core, 0)
                core.run()
            av = AVInfo()
            core.engine.retro_get_system_av_info(ct.byref(av))
            rate = round(av.timing.sample_rate)
            core.audio = bytearray()
            seconds = info["seconds"] + (0.25 if info["loop"] else 2.0)
            last_peak = 0
            for frame in range(math.ceil(seconds * av.timing.fps)):
                set_music(core, index)
                core.run()
                # One-shot cues can have a long empty MIDI tail. Stop after the
                # notes have released and two complete seconds are silent.
                if not info["loop"] and frame % 60 == 59:
                    signal = array("h", core.audio[last_peak:])
                    if signal and max(map(abs, signal)) > 8:
                        last_peak = len(core.audio)
                    elif frame > 180 and len(core.audio) - last_peak > rate * 4 * 2:
                        break
            pcm = array("h", core.audio)
            peak = max(map(abs, pcm), default=0)
            if peak < 16:
                print(f"Music ${index:02X}: silent sequence omitted", flush=True)
                continue
            # Remove the silent stop/start buffer before the first note and
            # excess silence at the end of non-looping cues.
            first = next((i // 2 for i, value in enumerate(pcm) if abs(value) > 8), 0)
            start = max(0, first - rate // 100) * 2
            end = len(pcm)
            if not info["loop"]:
                last = next(i // 2 for i in range(len(pcm) - 1, -1, -1) if abs(pcm[i]) > 8)
                end = min(end, (last + rate // 4) * 2)
            pcm = pcm[start:end]
            relative = f"audio/music/{index:02x}.wav"
            target = folder / relative
            target.parent.mkdir(parents=True, exist_ok=True)
            with wave.open(str(target), "wb") as output:
                output.setparams((2, 2, rate, 0, "NONE", "not compressed"))
                output.writeframes(pcm.tobytes())
            result.append({"id": f"gold-music-{index:02x}", "name": f"BGM · Sequence ${index:02X}",
                           "category": "Audio & BGM", "audio": relative,
                           "source": f"Gold N64 music / sequence {index} / ROM 0x{address:08X}"
                                     f"\n{len(pcm) / (rate * 2):.2f} s / stereo / {rate} Hz"
                                     + ("\nOne complete MIDI loop, rendered with the original sound bank"
                                        if info["loop"] else "\nOriginal cue, including note releases")})
            print(f"Music ${index:02X}: {len(pcm) / (rate * 2):.2f} s", flush=True)
    finally:
        core.close()
    return result


def capture_music(args, rom, gallery, work):
    work.mkdir(parents=True, exist_ok=True)
    normalized = work / "source.z64"
    normalized.write_bytes(rom)
    state = work / "paused.state"
    if not state.exists():
        state.write_bytes(music_state(args.core, rom, work))
    entries = [entry for entry in music_table(rom) if entry[0] != 0]
    if args.music_ids:
        entries = [entry for entry in entries if entry[0] in args.music_ids]
    jobs = [(str(args.core.resolve()), str(normalized.resolve()), str(state.resolve()),
             str(gallery.resolve()), entries[index::args.jobs]) for index in range(args.jobs)]
    with ProcessPoolExecutor(max_workers=args.jobs) as workers:
        assets = [asset for batch in workers.map(render_music, jobs) for asset in batch]
    assets.sort(key=lambda asset: asset["id"])
    owned = {f"gold-music-{index:02x}" for index, _, _ in entries}
    update_catalog(gallery, assets, lambda asset: asset["id"] in owned)
    print(f"Imported {len(assets)} rendered music tracks", flush=True)


def crc6102(rom):
    accum = [0xF8CA4DDC] * 6
    for (word,) in iter_unpack(">I", rom[0x1000:0x101000]):
        if accum[5] + word > 0xFFFFFFFF:
            accum[3] = (accum[3] + 1) & 0xFFFFFFFF
        accum[5] = (accum[5] + word) & 0xFFFFFFFF
        accum[2] ^= word
        shift = word & 31
        rotated = ((word << shift) | (word >> (32 - shift))) & 0xFFFFFFFF if shift else word
        accum[4] = (accum[4] + rotated) & 0xFFFFFFFF
        accum[1] ^= rotated if accum[1] > word else accum[5] ^ word
        accum[0] = (accum[0] + (accum[4] ^ word)) & 0xFFFFFFFF
    return accum[5] ^ accum[3] ^ accum[2], accum[4] ^ accum[1] ^ accum[0]


def biography_rom(original, character):
    """Select a biography in a temporary in-memory copy; retain every original asset."""
    from import_gold import inflate
    rom = bytearray(original)
    start, end = unpack_from(">II", rom, 0x7DE8)
    overlay = bytearray(inflate(rom, start, end))
    instruction = 0x801AD3CC - 0x801ACB20
    if unpack_from(">I", overlay, instruction)[0] != 0x91CE7C30:
        raise ValueError("Unexpected Gold biography selector")
    pack_into(">I", overlay, instruction, 0x240E0000 | character)
    compressor = zlib.compressobj(9, wbits=-15)
    packed = b"\x11\x72" + compressor.compress(overlay) + compressor.flush()
    address = len(rom)
    rom.extend(packed)
    pack_into(">II", rom, 0x7DE8, address, len(rom))
    # Cartridge images are whole megabytes. Keep the patched overlay in a new
    # cartridge page, leaving the original ROM ranges and all graphics intact.
    rom.extend(bytes(0x1000000 - len(rom)))
    pack_into(">II", rom, 0x10, *crc6102(rom))
    return bytes(rom)


def render_biography(job):
    core_file, rom_file, gallery, folder, character = job
    gallery, folder = Path(gallery), Path(folder)
    folder.mkdir(parents=True, exist_ok=True)
    manifest = folder / "biography.json"
    if manifest.is_file():
        cached = json.loads(manifest.read_text(encoding="utf-8"))
        if all((gallery / frame["file"]).is_file() for frame in cached["frames"]):
            return cached
    name = FIGHTERS["kinst2"][character]
    identity = name.lower().replace(" ", "-")
    core = GoldCore(core_file, biography_rom(Path(rom_file).read_bytes(), character), folder, fast_audio=True)
    frames = []
    try:
        for _ in range(3600):
            core.run()
            if core.read(0x8000BBC1) == 4:
                break
        else:
            raise RuntimeError(f"{name} did not reach the biography scene")
        core.run(45)  # Let the incoming scene fade in before its first preview frame.
        for tick in range(3600):
            core.run(video=tick % 4 == 0)
            if core.read(0x8000BBC1) != 4:
                break
            if tick % 4 == 0 and core.image is not None:
                frames.append(save_frame(core.image, gallery, f"video/bio-{identity}/{len(frames):04d}.png",
                                         f"Gold N64 attract biography / {name} / VI {tick}"))
        else:
            raise RuntimeError(f"{name} biography did not finish")
        if len(frames) < 60:
            raise RuntimeError(f"{name} biography is unexpectedly short")
        print(f"{name} biography: {len(frames)} captured frames", flush=True)
        asset = {"id": "gold-bio-" + identity, "name": name + " attract biography", "category": "Videos",
                 "frames": frames, "source": "Gold N64 in-engine attract biography / rendered from the supplied ROM / silent preview",
                 "clips": [{"name": name + " attract biography", "frames": list(range(len(frames))),
                            "rate": core.info.timing.fps / 4, "timing": "Captured N64 playback timing"}]}
        manifest.write_text(json.dumps(asset, ensure_ascii=False, indent=2), encoding="utf-8")
        return asset
    finally:
        core.close()


def capture_attract(core_file, rom, folder):
    folder.mkdir(parents=True, exist_ok=True)
    core = GoldCore(core_file, rom, folder, fast_audio=True)
    try:
        for tick in range(5200):
            core.run(video=tick % 4 == 0)
            if tick % 4 == 0 and core.image is not None:
                core.image.save(folder / f"{tick:06d}.png", compress_level=2)
            if tick % 600 == 0:
                print(f"Attract capture: {tick // 60} s", flush=True)
    finally:
        core.close()


def capture_videos(args, rom, gallery, work):
    folder = args.frames_root or work / "attract"
    if args.frames_root is None:
        capture_attract(args.core, rom, folder)
    assets = []
    for identity, name, first, last in (
            ("opening", "Opening logos and presentation", 120, 720),
            ("title", "Title logo and fire animation", 720, 1560),
            ("demo", "Attract demo match", 3600, 5100)):
        frames = []
        for tick in range(first, last, 4):
            path = folder / f"{tick:06d}.png"
            if not path.is_file():
                raise FileNotFoundError(f"Missing captured Gold frame: {path}")
            with Image.open(path) as image:
                frames.append(save_frame(image, gallery, f"video/{identity}/{len(frames):04d}.png",
                                         f"Gold N64 in-engine capture / VI {tick}"))
        assets.append({"id": "gold-video-" + identity, "name": name, "category": "Videos", "frames": frames,
                       "source": "Gold N64 in-engine capture / silent preview",
                       "clips": [{"name": name, "frames": list(range(len(frames))), "rate": 15,
                                  "timing": "Captured N64 playback timing"}]})
    normalized = work / "source.z64"
    normalized.write_bytes(rom)
    jobs = [(str(args.core.resolve()), str(normalized.resolve()), str(gallery.resolve()),
             str((work / f"bio-{character}").resolve()), character) for character in range(10)]
    update_catalog(gallery, assets, lambda asset: asset["id"].startswith("gold-video-"))
    # A fresh process per cartridge prevents state left in a core's static plugin
    # globals from leaking between the independently selected biographies.
    with ProcessPoolExecutor(max_workers=args.jobs, max_tasks_per_child=1) as workers:
        for asset in workers.map(render_biography, jobs):
            assets.append(asset)
            update_catalog(gallery, [asset], lambda old: old["id"] == asset["id"])
    update_catalog(gallery, assets, lambda asset: asset["id"].startswith(("gold-video-", "gold-bio-")))
    print(f"Imported {len(assets)} playable Gold videos", flush=True)
    screens = []
    for identity, name, tick in (("nintendo", "Nintendo 64 logo", 180), ("rare", "Rareware logo", 300),
                                 ("presents", "Presentation screen", 600), ("title", "Title screen", 1200)):
        with Image.open(folder / f"{tick:06d}.png") as image:
            screens.append({"id": "gold-screen-" + identity, "name": name, "category": "Other",
                            "source": "Gold N64 rendered screen / opaque image",
                            "frames": [save_frame(image, gallery, f"other/screens/{identity}.png", f"Captured N64 VI {tick}")]})
    update_catalog(gallery, screens, lambda asset: asset["id"].startswith("gold-screen-"))


def render_menus(job):
    core_file, rom, gallery, folder = job
    gallery, folder = Path(gallery), Path(folder)
    folder.mkdir(parents=True, exist_ok=True)
    core = GoldCore(core_file, rom, folder, fast_audio=True)
    assets = []

    def screen(identity, title):
        core.run(1, video=True)
        if core.image is None:
            raise RuntimeError("Menu screen was not rendered")
        assets.append({"id": "gold-menu-" + identity, "name": title, "category": "Other",
                       "source": "Gold N64 rendered menu / opaque image",
                       "frames": [save_frame(core.image, gallery, f"other/screens/{identity}.png", "Gold N64 rendered menu")]})

    try:
        core.run(1000)
        title_state = core.save()
        core.press("START")
        core.run(80)
        screen("character-select", "Character-select screen")
        core.press("A")
        core.run(450)
        core.press("START")
        core.run(40)
        screen("pause", "Pause menu screen")
        core.load(title_state)
        core.write(0x80127C40, 7)
        core.run(10)
        core.press("START")
        core.run(90)
        screen("options", "Options screen")
        return assets
    finally:
        core.close()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--core", required=True, type=Path, help="parallel_n64_libretro DLL")
    parser.add_argument("--rom", type=Path, default=DEFAULT_ROM)
    parser.add_argument("--library", type=Path, default=ROOT / "library")
    parser.add_argument("--work", type=Path, default=ROOT / "work" / "gold-capture")
    parser.add_argument("--jobs", type=int, choices=range(1, 9), default=3)
    parser.add_argument("--music-ids", type=int, nargs="+")
    parser.add_argument("--sections", nargs="+", choices=("music", "videos", "menus"), default=["music", "videos", "menus"])
    parser.add_argument("--frames-root", type=Path, help="Reuse a complete local attract capture")
    args = parser.parse_args()
    rom, gallery = read_rom(args.rom), args.library / "kigold"
    args.work.mkdir(parents=True, exist_ok=True)
    if "music" in args.sections:
        capture_music(args, rom, gallery, args.work)
    if "videos" in args.sections:
        capture_videos(args, rom, gallery, args.work)
    if "menus" in args.sections:
        with ProcessPoolExecutor(max_workers=1) as workers:
            assets = list(workers.map(render_menus, [(str(args.core.resolve()), rom, str(gallery.resolve()),
                                                   str((args.work / "menus").resolve()))]))[0]
        update_catalog(gallery, assets, lambda asset: asset["id"].startswith("gold-menu-"))
        print(f"Imported {len(assets)} Gold menu screens", flush=True)
    sort_catalog(gallery)


if __name__ == "__main__":
    main()
