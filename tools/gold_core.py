"""Small offline libretro frontend for capturing the supplied Gold ROM.

The libretro core is an external tool, not part of the viewer. API reference:
https://github.com/libretro/libretro-common/blob/master/include/libretro.h
"""
import ctypes as ct
from pathlib import Path

from PIL import Image


class Game(ct.Structure):
    _fields_ = [("path", ct.c_char_p), ("data", ct.c_void_p), ("size", ct.c_size_t), ("meta", ct.c_char_p)]


class Option(ct.Structure):
    _fields_ = [("key", ct.c_char_p), ("value", ct.c_char_p)]


class Geometry(ct.Structure):
    _fields_ = [("width", ct.c_uint), ("height", ct.c_uint), ("max_width", ct.c_uint),
                ("max_height", ct.c_uint), ("aspect", ct.c_float)]


class Timing(ct.Structure):
    _fields_ = [("fps", ct.c_double), ("sample_rate", ct.c_double)]


class AVInfo(ct.Structure):
    _fields_ = [("geometry", Geometry), ("timing", Timing)]


class GoldCore:
    def __init__(self, core, rom, folder, fast_audio=False):
        self.engine = ct.CDLL(str(Path(core).resolve()))
        self.directory = str(Path(folder).resolve()).encode()
        self.options = {b"parallel-n64-gfxplugin": b"angrylion", b"parallel-n64-rspplugin": b"cxd4",
                        b"parallel-n64-pak1": b"none", b"parallel-n64-pak2": b"none",
                        b"parallel-n64-pak3": b"none", b"parallel-n64-pak4": b"none"}
        if fast_audio:
            self.options[b"parallel-n64-rspplugin"] = b"hle"
        self.want_video = True
        self.pixel_format = 0
        self.image = None
        self.audio = None
        self.buttons = 0
        self.buttons2 = 0
        self.callbacks = []
        types = (
            ("environment", ct.c_bool, (ct.c_uint, ct.c_void_p), self.environment),
            ("video_refresh", None, (ct.c_void_p, ct.c_uint, ct.c_uint, ct.c_size_t), self.video),
            ("audio_sample", None, (ct.c_int16, ct.c_int16), lambda left, right: None),
            ("audio_sample_batch", ct.c_size_t, (ct.c_void_p, ct.c_size_t), self.samples),
            ("input_poll", None, (), lambda: None),
            ("input_state", ct.c_int16, (ct.c_uint, ct.c_uint, ct.c_uint, ct.c_uint), self.input),
        )
        for name, result, parameters, function in types:
            callback = ct.CFUNCTYPE(result, *parameters)(function)
            self.callbacks.append(callback)
            getattr(self.engine, "retro_set_" + name)(callback)
        self.engine.retro_init()
        self.rom_buffer = ct.create_string_buffer(rom, len(rom))
        game = Game(b"kigold.z64", ct.cast(self.rom_buffer, ct.c_void_p), len(rom), None)
        self.engine.retro_load_game.restype = ct.c_bool
        if not self.engine.retro_load_game(ct.byref(game)):
            raise RuntimeError("The N64 core could not load Gold")
        self.info = AVInfo()
        self.engine.retro_get_system_av_info(ct.byref(self.info))
        self.engine.retro_get_memory_data.restype = ct.c_void_p
        self.memory = None
        self.engine.retro_serialize_size.restype = ct.c_size_t
        self.engine.retro_serialize.restype = ct.c_bool
        self.engine.retro_unserialize.restype = ct.c_bool

    def environment(self, command, destination):
        command &= 0xFFFF
        if command in (9, 31):
            ct.cast(destination, ct.POINTER(ct.c_char_p))[0] = self.directory
            return True
        if command == 3:
            ct.cast(destination, ct.POINTER(ct.c_bool))[0] = True
            return True
        if command == 10:
            self.pixel_format = ct.cast(destination, ct.POINTER(ct.c_int))[0]
            return self.pixel_format in (0, 1, 2)
        if command == 15:
            option = ct.cast(destination, ct.POINTER(Option))[0]
            if option.key not in self.options:
                return False
            ct.cast(destination, ct.POINTER(Option))[0].value = self.options[option.key]
            return True
        if command == 47:
            ct.cast(destination, ct.POINTER(ct.c_int))[0] = 3 if self.want_video else 2
            return True
        if command == 32:
            self.info = AVInfo.from_buffer_copy(ct.string_at(destination, ct.sizeof(AVInfo)))
            return True
        return False

    def video(self, pixels, width, height, pitch):
        if not pixels or not self.want_video:
            return
        raw = ct.string_at(pixels, pitch * height)
        if self.pixel_format == 1:
            result = Image.frombytes("RGBX", (width, height), raw, "raw", "BGRX", pitch).convert("RGB")
        else:
            result = Image.frombytes("RGB", (width, height), raw, "raw",
                                     "BGR;16" if self.pixel_format == 2 else "BGR;15", pitch)
        self.image = result.resize((320, 240), Image.Resampling.NEAREST)

    def samples(self, data, count):
        if self.audio is not None:
            self.audio.extend(ct.string_at(data, count * 4))
        return count

    def input(self, port, device, index, button):
        buttons = self.buttons if port == 0 else self.buttons2 if port == 1 else 0
        return int(device == 1 and bool(buttons & (1 << button)))

    def run(self, count=1, video=False):
        self.want_video = video
        for _ in range(count):
            self.engine.retro_run()

    def press(self, name, frames=9):
        self.buttons = 1 << {"A": 0, "B": 1, "START": 3, "UP": 4, "DOWN": 5, "LEFT": 6, "RIGHT": 7}[name]
        self.run(frames)
        self.buttons = 0

    def read(self, address, size=1):
        self.ensure_memory()
        offset = (address & 0x7FFFFF) ^ (4 - size if size < 4 else 0)
        return int.from_bytes(bytes(self.memory[offset:offset + size]), "little")

    def write(self, address, value, size=1):
        self.ensure_memory()
        offset = (address & 0x7FFFFF) ^ (4 - size if size < 4 else 0)
        self.memory[offset:offset + size] = value.to_bytes(size, "little")

    def ensure_memory(self):
        if self.memory is None:
            pointer = self.engine.retro_get_memory_data(2)
            if not pointer:
                raise RuntimeError("The N64 core has not initialized RDRAM")
            self.memory = (ct.c_ubyte * 0x800000).from_address(pointer)

    def save(self):
        size = self.engine.retro_serialize_size()
        data = ct.create_string_buffer(size)
        if not self.engine.retro_serialize(data, size):
            raise RuntimeError("N64 state capture failed")
        return data.raw

    def load(self, state):
        data = ct.create_string_buffer(state, len(state))
        if not self.engine.retro_unserialize(data, len(state)):
            raise RuntimeError("N64 state restore failed")

    def close(self):
        self.engine.retro_unload_game()
        self.engine.retro_deinit()
