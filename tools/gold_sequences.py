"""Inspect the ROM's SDK compressed-MIDI timing without synthesizing it."""
from struct import unpack_from


class SequenceBytes:
    def __init__(self, data, position):
        self.data, self.position, self.backup, self.remaining = data, position, 0, 0

    def byte(self):
        if self.remaining:
            value = self.data[self.backup]
            self.backup += 1
            self.remaining -= 1
            return value
        value = self.data[self.position]
        self.position += 1
        if value == 0xFE:
            high = self.data[self.position]
            self.position += 1
            if high != 0xFE:
                low, length = self.data[self.position:self.position + 2]
                self.position += 2
                self.backup = self.position - ((high << 8 | low) + 4)
                self.remaining = length
                return self.byte()
        return value

    def variable(self):
        value = 0
        for _ in range(5):
            byte = self.byte()
            value = value << 7 | byte & 127
            if byte < 128:
                return value
        raise ValueError("Invalid MIDI variable-length value")


def sequence_info(data):
    tracks = unpack_from(">16I", data)
    division = unpack_from(">I", data, 64)[0]
    tempos, ends, note_ends, loops = [(0, 500000)], [], [], []
    for offset in tracks:
        if not offset:
            continue
        reader = SequenceBytes(data, offset)
        status = ticks = 0
        for _ in range(200000):
            ticks += reader.variable()
            event = reader.byte()
            if event == 0xFF:
                meta = reader.byte()
                if meta == 0x51:
                    tempos.append((ticks, reader.byte() << 16 | reader.byte() << 8 | reader.byte()))
                    status = 0
                elif meta == 0x2F:
                    ends.append(ticks)
                    break
                elif meta == 0x2E:
                    reader.byte()
                    reader.byte()
                    status = 0
                elif meta == 0x2D:
                    loops.append(ticks)
                    break  # First complete pass; the game repeats the track from here.
                else:
                    raise ValueError(f"Unknown compressed-MIDI meta event {meta:02X}")
            else:
                if event & 128:
                    status = event
                    reader.byte()
                elif not status:
                    raise ValueError("Running MIDI status has no preceding status")
                if status & 0xF0 not in (0xC0, 0xD0):
                    reader.byte()
                    if status & 0xF0 == 0x90:
                        note_ends.append(ticks + reader.variable())
        else:
            raise ValueError("Sequence event limit exceeded")
    final_tick = max(ends + loops + note_ends + [0])
    previous_tick, tempo, seconds = 0, 500000, 0.0
    for tick, next_tempo in sorted(set(tempos)):
        if tick > final_tick:
            break
        seconds += (tick - previous_tick) * tempo / division / 1000000
        previous_tick, tempo = tick, next_tempo
    seconds += (final_tick - previous_tick) * tempo / division / 1000000
    return {"seconds": seconds, "loop": bool(loops), "tracks": sum(bool(value) for value in tracks)}


def music_table(rom):
    base = 0x992AE0
    if rom[base:base + 2] != b"S1":
        raise ValueError("Unexpected Gold sequence bank")
    for index in range(unpack_from(">H", rom, base + 2)[0]):
        offset, length = unpack_from(">II", rom, base + 4 + index * 8)
        yield index, base + offset, sequence_info(rom[base + offset:base + offset + length])
