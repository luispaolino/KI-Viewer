"""Build the local sample catalog from the original KI sound-ROM ZIPs."""
import argparse
import json
import re
import shutil
import subprocess
import tempfile
import wave
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
SETS = ("kinst", "kinst2")
TRACK = re.compile(r"^([\da-f]{2}) ([\da-f]{2})\s+(\d)\s+1 Play\s+", re.M)
GROUPS_FILE = Path(__file__).with_name("audio_groups.json")


def audio_groups(set_name):
    groups = json.loads(GROUPS_FILE.read_text(encoding="utf-8"))[set_name]
    tags = {}
    for name, commands in groups["characters"].items():
        for command in commands:
            tags.setdefault(command, {})["audioCharacter"] = name
    for name, commands in groups["stages"].items():
        for command in commands:
            tags.setdefault(command, {}).setdefault("audioStages", []).append(name)
    return tags


def write_catalog(path, assets):
    tmp = path.with_suffix(".tmp")
    tmp.write_text(json.dumps(assets, ensure_ascii=False, indent=2), encoding="utf-8")
    tmp.replace(path)


def tag_existing_audio(set_name, root):
    catalog = root / set_name / "catalog.json"
    assets = json.loads(catalog.read_text(encoding="utf-8"))
    tags = audio_groups(set_name)
    for entry in assets:
        if entry["category"] == "Audio & BGM" and entry["id"].startswith("dcs-"):
            entry.update(tags.get(entry["id"][4:], {}))
    write_catalog(catalog, assets)
    print(f"{set_name}: tagged audio by character and stage")


def audible(path):
    with wave.open(str(path)) as sound:
        frames = sound.getnframes()
        signal = sound.readframes(frames)
        if not any(signal):
            return 0
        return frames / sound.getframerate()


def audio_catalog(set_name, rom, decoder, root):
    target = root / set_name
    destination = target / "audio"
    destination.mkdir(parents=True, exist_ok=True)
    catalog = target / "catalog.json"
    previous = json.loads(catalog.read_text(encoding="utf-8")) if catalog.is_file() else []
    assets = [entry for entry in previous if entry["category"] != "Audio & BGM"]
    tags = audio_groups(set_name)

    with tempfile.TemporaryDirectory(prefix="ki-audio-") as directory:
        temporary = Path(directory)
        output = subprocess.run(
            [str(decoder), "--tracks", "--extract-tracks=track-", str(rom)],
            cwd=temporary, check=True, capture_output=True, text=True, errors="replace",
        ).stdout
        tracks = {first + second: int(channel) for first, second, channel in TRACK.findall(output)}
        for file in sorted(temporary.glob("track-*.wav")):
            track = file.stem.split("_")[-1].lower()
            duration = audible(file)
            if duration < 0.035:
                continue
            channel = tracks.get(track)
            assets.append({
                "id": f"dcs-{track}",
                "name": f"Track ${track.upper()}",
                "category": "Audio & BGM",
                "audio": f"audio/{track}.wav",
                "source": f"DCS command ${track.upper()}\n{duration:.2f} s  /  Channel {channel}" if channel is not None
                          else f"DCS command ${track.upper()}\n{duration:.2f} s",
                **tags.get(track, {}),
            })
            shutil.copyfile(file, destination / f"{track}.wav")

    if not any(entry["category"] == "Audio & BGM" for entry in assets):
        raise RuntimeError(f"Read no audible tracks from {rom}")
    write_catalog(catalog, assets)
    print(f"{set_name}: {sum(a['category'] == 'Audio & BGM' for a in assets)} audible DCS tracks")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--decoder", type=Path, help="Path to the KI build of DCSExplorer")
    parser.add_argument("--groups-only", action="store_true", help="Tag existing audio without extracting WAV files")
    parser.add_argument("--game-dir", type=Path, default=ROOT / "Game")
    parser.add_argument("--library", type=Path, default=ROOT / "library")
    parser.add_argument("--set", choices=SETS, action="append")
    options = parser.parse_args()
    if not options.groups_only and not options.decoder:
        parser.error("--decoder is required when extracting WAV files")
    for set_name in options.set or SETS:
        if options.groups_only:
            tag_existing_audio(set_name, options.library.resolve())
        else:
            audio_catalog(set_name, (options.game_dir / f"{set_name}.zip").resolve(),
                          options.decoder.resolve(), options.library.resolve())


if __name__ == "__main__":
    main()
