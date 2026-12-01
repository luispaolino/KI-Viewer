"""Import Gold's N64 audio banks, HUD, shared effects, and captured scenes."""
import argparse
from array import array
import json
from pathlib import Path
from struct import unpack_from
import wave

from PIL import Image

from import_fighters import decode_sprite as decode_indexed, animation_groups, FIGHTERS
from import_gold import DEFAULT_ROM, read_rom, inflate, decode_light_sprite, huffman_codes, decode_sprite
from import_pictures import ROOT, save_frame, update_catalog


def sort_catalog(gallery):
    update_catalog(gallery, [], lambda asset: False,
                   sort_key=lambda asset: (1 if asset["category"] == "Audio & BGM" else 0,
                   0 if asset["id"].startswith("gold-music-") else 1 if asset["id"].startswith("gold-sfx-") else 2))


def palette(data, address, count, byte_order=">"):
    return [bytes(((value >> 11) * 255 // 31, (value >> 6 & 31) * 255 // 31,
                   (value >> 1 & 31) * 255 // 31))
            for value in unpack_from(f"{byte_order}{count}H", data, address)]


def adpcm(data, coefficients, predictors):
    """Decode the SDK's 9-byte / 16-sample, order-two VADPCM blocks."""
    result = array("h")
    history = [0, 0]
    for start in range(0, len(data) // 9 * 9, 9):
        header = data[start]
        shift, predictor = header >> 4, header & 15
        if predictor >= predictors:
            raise ValueError("ADPCM predictor is outside the codebook")
        first = coefficients[predictor * 16:predictor * 16 + 8]
        second = coefficients[predictor * 16 + 8:predictor * 16 + 16]
        for half in (start + 1, start + 5):
            residuals = []
            for value in data[half:half + 4]:
                for nibble in (value >> 4, value & 15):
                    residuals.append((nibble if nibble < 8 else nibble - 16) << shift)
            decoded = []
            for index, residual in enumerate(residuals):
                value = (residual << 11) + first[index] * history[-2] + second[index] * history[-1]
                value += sum(residuals[j] * second[index - j - 1] for j in range(index))
                decoded.append(max(-32768, min(32767, value >> 11)))
            result.extend(decoded)
            history = decoded[-2:]
    return result


def audio_assets(rom, gallery):
    for base, samples, title, identity in (
            (0x9AF4A0, 0x9B9AC0, "Sound effect / voice", "sfx"),
            (0x8F9F90, 0x907570, "Music instrument", "instrument")):
        if rom[base:base + 4] != b"B1\x00\x01":
            raise ValueError("Unexpected N64 audio bank")
        word = lambda offset: unpack_from(">I", rom, base + offset)[0]
        short = lambda offset: unpack_from(">H", rom, base + offset)[0]
        bank = word(4)
        rate = word(bank + 4)
        waves = {}
        for instrument in range(short(bank)):
            inst = word(bank + 12 + instrument * 4)
            for sound in range(short(inst + 14)):
                item = word(inst + 16 + sound * 4)
                waves.setdefault(word(item + 8), []).append((instrument, sound))
        for index, (address, references) in enumerate(waves.items(), 1):
            offset, length = unpack_from(">II", rom, base + address)
            kind = rom[base + address + 8]
            data = rom[samples + offset:samples + offset + length]
            if len(data) != length:
                raise ValueError("Audio sample extends outside the ROM")
            if kind == 0:
                book = word(address + 16)
                order, predictors = unpack_from(">II", rom, base + book)
                if order != 2 or not 1 <= predictors <= 16:
                    raise ValueError("Unsupported ADPCM book")
                coefficients = unpack_from(f">{16 * predictors}h", rom, base + book + 8)
                pcm = adpcm(data, coefficients, predictors)
            elif kind == 1:
                pcm = array("h", unpack_from(f">{len(data) // 2}h", data))
            else:
                raise ValueError("Unsupported N64 sample type")
            relative = f"audio/{identity}/{index:03d}.wav"
            target = gallery / relative
            target.parent.mkdir(parents=True, exist_ok=True)
            with wave.open(str(target), "wb") as output:
                output.setparams((1, 2, rate, 0, "NONE", "not compressed"))
                output.writeframes(pcm.tobytes())
            yield {"id": f"gold-{identity}-{index:03d}", "name": f"{title} {index:03d}",
                   "category": "Audio & BGM", "audio": relative,
                   "source": f"Gold N64 sound bank 0x{base:08X}\nROM 0x{samples + offset:08X}"
                             f"\n{len(pcm) / rate:.2f} s / {rate} Hz / original sample pitch"
                             f"\n{len(references)} sound-table references"}
        print(f"{title}: {len(waves)} unique samples", flush=True)


def packed_groups(rom, first, end):
    cursor = first
    while cursor < end:
        if end - cursor <= 15 and all(value in (0, 255) for value in rom[cursor:end]):
            cursor = end
            break
        size = unpack_from(">I", rom, cursor)[0]
        if size < 6 or cursor + size > end:
            raise ValueError(f"Invalid packed graphics block at ROM 0x{cursor:X}")
        yield cursor, inflate(rom, cursor + 4, cursor + size)
        cursor += size
    if cursor != end:
        raise ValueError("Graphics blocks do not end at the expected boundary")


def frame_table(data):
    number, count, size = unpack_from("<HHI", data)
    if size != len(data) or not 1 <= count <= 512:
        raise ValueError("Unexpected sprite group")
    offsets = unpack_from(f"<{count}I", data, 8)
    if any(offset < 8 + count * 4 or offset > size for offset in offsets):
        raise ValueError("Sprite offset is outside its group")
    addresses = sorted(set(offsets) - {size})
    return number, offsets, addresses, dict(zip(addresses, addresses[1:] + [size]))


def static_asset(gallery, identity, title, image, source, x=0, y=0):
    return {"id": identity, "name": title, "category": "Other", "source": source,
            "frames": [save_frame(image, gallery, f"other/{identity}.png", source, x, y)]}


def raw_groups(rom, first, end):
    cursor = first
    while cursor + 12 <= end:
        number, count, size = unpack_from("<HHI", rom, cursor)
        if number > 255 or not 1 <= count <= 512 or size % 4 or size < 8 + count * 4 or cursor + size > end:
            cursor += 4
            continue
        data = rom[cursor:cursor + size]
        try:
            frame_table(data)
        except ValueError:
            cursor += 4
            continue
        yield cursor, data
        cursor += size


def effect_asset(gallery, data, location, decoder, title):
    number, offsets, addresses, limits = frame_table(data)
    frames, known, rejected = [], {}, 0
    for offset in addresses:
        try:
            image, x, y, note = decoder(data, offset, limits[offset])
        except ValueError:
            rejected += 1
            continue
        known[offset] = len(frames)
        frames.append(save_frame(image, gallery, f"other/shared-{location:08x}/{offset:04x}.png",
                                 f"Gold N64 ROM 0x{location:08X} / 0x{offset:04X}" + note, x, y))
    if not frames:
        return None
    return {"id": f"gold-vfx-{location:08x}", "name": title, "category": "Other", "frames": frames,
            "source": "Gold N64 shared sprites" + (f"\n{rejected} unsupported frames omitted" if rejected else ""),
            "clips": [{"name": f"Sequence {number:02X}", "frames": [known[o] for o in offsets if o in known],
                       "rate": 15, "timing": "Preview timing"}] if len(frames) > 1 else []}


def other_assets(rom, gallery):
    first, end = unpack_from(">II", rom, 0x7DE0)
    code = inflate(rom, first, end)
    hud_palette = palette(code, 0x47B18 - 0xF960, 128, "<")
    labels = {
        2: ["Life Bar Frame (P1)", "Life Bar Frame (P2)"],
        17: ["Manual", "Auto", "Juggle 1", "Juggle 2", "Juggle 3", "Damage"],
        20: list("0123456789") + ["Hits", "Percent"],
        6: ["Combo Meter (Blue)", "Combo Meter (Red)", "Combo Meter (Yellow)"],
        31: ["Ready", "Time Out"],
    }
    for location, data in packed_groups(rom, 0x8F6AD0, 0x8F9F90):
        number, _, addresses, limits = frame_table(data)
        letters = []
        for index, offset in enumerate(addresses):
            image, x, y = decode_indexed(data, offset, limits[offset], hud_palette)
            image = image.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
            source = f"Gold N64 HUD / ROM 0x{location:08X} / decoded offset 0x{offset:04X}"
            if number == 11:
                letters.append(save_frame(image, gallery, f"other/alphabet/{index:02d}.png",
                                          chr(65 + index) + " / " + source, x, y))
            else:
                name = labels[number][index]
                if number == 20 and index < 10:
                    name = "HUD Digit " + name
                yield static_asset(gallery, f"hud-gold-{number:02x}-{index:02d}", "UI · " + name, image, source, x, y)
        if letters:
            yield {"id": "hud-gold-alphabet", "name": "UI · Alphabet", "category": "Other",
                   "source": "Gold N64 HUD / original palette", "frames": letters}

    for location, data in packed_groups(rom, 0x8E6220, 0x8F6AD0):
        number, offsets, addresses, limits = frame_table(data)
        frames, known = [], {}
        for offset in addresses:
            image, x, y = decode_light_sprite(data, offset, limits[offset])
            known[offset] = len(frames)
            frames.append(save_frame(image, gallery, f"other/light-{location:08x}/{offset:04x}.png",
                                     f"Gold N64 ROM 0x{location:08X} / 0x{offset:04X} · Additive light mask", x, y))
        yield {"id": f"gold-light-{location:08x}", "name": f"Shared VFX · Sequence {number:02X}",
               "category": "Other", "source": "Gold N64 shared effects / neutral additive light mask",
               "frames": frames, "clips": [{"name": f"Sequence {number:02X}",
                    "frames": [known[offset] for offset in offsets if offset in known],
                    "rate": 15, "timing": "Preview timing"}]}

    def light(data, offset, limit):
        return (*decode_light_sprite(data, offset, limit), " · Additive light mask")

    for location, data in raw_groups(rom, 0x8B60, 0x2ECA0):
        asset = effect_asset(gallery, data, location, light, f"Shared VFX · ROM {location:06X}")
        if asset:
            yield asset

    for row in (12, 13):
        bank, _, tree, tree_end, _, _, colors, _ = unpack_from(">8I", code, 0x45D30 - 0xF960 + row * 32)
        tree_data = rom[tree:tree_end]
        tables = [huffman_codes(tree_data, previous * 128, False) for previous in range(16)]
        tables.append(huffman_codes(tree_data, 2048, True))
        colors = palette(rom, colors, 16)

        def decode(data, offset, limit):
            try:
                return (*decode_sprite(data, offset, limit, colors, tables), "")
            except ValueError:
                return light(data, offset, limit)

        for location, data in raw_groups(rom, bank, tree):
            asset = effect_asset(gallery, data, location, decode, f"Shared VFX · ROM {location:06X}")
            if asset:
                yield asset

    for index, (location, data) in enumerate(raw_groups(rom, 0x49FC0, 0x566C0)):
        _, _, tree, tree_end, _, _, colors, _ = unpack_from(">8I", code, 0x45D30 - 0xF960 + index * 32)
        tree_data = rom[tree:tree_end]
        tables = [huffman_codes(tree_data, previous * 128, False) for previous in range(16)]
        tables.append(huffman_codes(tree_data, 2048, True))
        colors = palette(rom, colors, 16)

        def decode(data, offset, limit):
            return (*decode_sprite(data, offset, limit, colors, tables), "")

        asset = effect_asset(gallery, data, location, decode, "Extra fighter sprite · " + FIGHTERS["kinst2"][index])
        if asset:
            yield asset

    artwork = (
        (0xA77950, "Jago"), (0xA7B320, "TJ Combo"), (0xA7E6E0, "Spinal"),
        (0xA814C0, "Tusk"), (0xA83F80, "Glacius"), (0xA86540, "Fulgore"),
        (0xA89B10, "Sabrewulf"), (0xA8BC40, "Orchid"), (0xA8E2A0, "Maya"),
        (0xA910E0, "Kim Wu"),
    )
    for index, (location, name) in enumerate(artwork):
        end = artwork[index + 1][0] if index + 1 < len(artwork) else 0xA94D70
        data = inflate(rom, location, end)
        if len(data) != 768 + 256 * 150:
            raise ValueError("Unexpected indexed character artwork dimensions")
        image = Image.frombytes("P", (256, 150), data[768:])
        image.putpalette(data[:768])
        yield static_asset(gallery, f"gold-artwork-{location:08x}", "Character artwork · " + name,
                           image.convert("RGB"), f"Gold N64 ROM 0x{location:08X} / original 256 × 150 indexed artwork")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", nargs="?", type=Path, default=DEFAULT_ROM)
    parser.add_argument("--library", type=Path, default=ROOT / "library")
    parser.add_argument("--sections", nargs="+", choices=("audio", "other"), default=["audio", "other"])
    args = parser.parse_args()
    rom = read_rom(args.rom)
    gallery = args.library / "kigold"
    if "audio" in args.sections:
        entries = list(audio_assets(rom, gallery))
        update_catalog(gallery, entries, lambda asset: asset["id"].startswith(("gold-sfx-", "gold-instrument-")))
    if "other" in args.sections:
        entries = list(other_assets(rom, gallery))
        update_catalog(gallery, entries, lambda asset: asset["id"].startswith(("hud-gold-", "gold-light-", "gold-vfx-", "gold-artwork-")))
        print(f"Other: {len(entries)} sprite groups and UI elements", flush=True)
    sort_catalog(gallery)


if __name__ == "__main__":
    main()
