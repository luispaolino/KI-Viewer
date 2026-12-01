"""Prepare live N64 stage entry points, using only the local Gold cartridge.

Saved states retain the game's geometry, lights, animation controllers and RDP
commands. The hooks select the stage, expose its camera and hide draw layers.
The supplied cartridge is never modified. See docs/gold-stages.md.
"""
import argparse
from concurrent.futures import ProcessPoolExecutor
import gzip
import hashlib
import json
from pathlib import Path
from struct import pack, unpack
import shutil

from gold_core import GoldCore
from import_gold import DEFAULT_ROM, read_rom
from import_pictures import ROOT, update_catalog

CONTROL = 0x807EF000
STUB = 0x807F1000
CAMERA = 0x800694BC
STAGES = ('Tiger Shrine · Jago', 'Rooftop · TJ Combo', 'Ship · Spinal',
          'Stonehenge · Tusk', 'Spaceship · Glacius', 'Factory · Fulgore',
          'Street · Kim Wu', 'Castle · Sabrewulf', 'Helipad · Orchid',
          'Jungle · Maya', 'Lair · Gargos', 'Sky', 'Dojo')

def floats(core, address, count):
    return [unpack('>f', core.read(address + i*4, 4).to_bytes(4, 'big'))[0] for i in range(count)]

def write_words(core, address, words):
    for i, word in enumerate(words):
        core.write(address + i*4, word, 4)

def hooks(core, stage):
    # The fight loader's stage decision precedes its original asset loader.
    write_words(core, 0x8000FCB0,
                [0x24190000 | stage, 0x3C018005, 0xA039AB78, 0x08003F3C, 0])
    # Replace call sites, preserving the original functions and delay slots.
    # Stubs use expansion RAM outside the game's 4 MiB address space.
    # Each flag is a host-endian-independent guest word.
    for address in (0x800108C0, 0x800116D8):
        core.write(address, 0x0C000000 | ((STUB >> 2) & 0x3FFFFFF), 4)
    write_words(core, STUB, [0x3C08807F, 0x8D09F000, 0x15200003, 0,
                             0x0800AE9C, 0, 0x03E00008, 0])
    # Fighter sprite draw: void function, takes a pointer to the display list.
    core.write(0x80021DC4, 0x0C000000 | (((STUB + 0x40) >> 2) & 0x3FFFFFF), 4)
    write_words(core, STUB + 0x40, [0x3C08807F, 0x8D09F004, 0x15200003, 0,
                                    0x080078DF, 0, 0x03E00008, 0])
    # The ground-shadow pass is separate from fighter sprite drawing. Share
    # the fighter flag so hidden fighters cannot leave silhouettes on the floor.
    core.write(0x80010C80, 0x0C000000 | (((STUB + 0x140) >> 2) & 0x3FFFFFF), 4)
    write_words(core, STUB + 0x140, [0x3C08807F, 0x8D09F004, 0x15200003, 0,
                                     0x0800783D, 0, 0x03E00008, 0])
    # Training prompts use the shared overlay queue, outside the fight HUD.
    for address in (0x80010D98, 0x80010EEC):
        core.write(address, 0x0C000000 | (((STUB + 0x180) >> 2) & 0x3FFFFFF), 4)
    write_words(core, STUB + 0x180, [0x3C08807F, 0x8D09F008, 0x15200003, 0,
                                     0x0800C156, 0, 0x03E00008, 0])
    # Dojo's moving ghost is a separate type-61 fighter entity. Filter only
    # its draw dispatch, retaining the entity simulation and stage particles.
    core.write(0x80048B1C, STUB + 0x1C0, 4)
    write_words(core, STUB + 0x1C0, [0x3C18807F, 0x8F19F004, 0x13200003, 0,
                                     0x08008D8E, 0, 0x08008CED, 0])
    # Actor-owned projectiles, hit flashes and training effects use the entity
    # draw pass. Environmental rain, snow and torches have separate passes.
    core.write(0x80010CA0, 0x0C000000 | (((STUB + 0x200) >> 2) & 0x3FFFFFF), 4)
    write_words(core, STUB + 0x200, [0x3C08807F, 0x8D09F004, 0x15200003, 0,
                                     0x080086EB, 0, 0x03E00008, 0])
    # HUD draw: void function, its caller also passes a display-list pointer.
    core.write(0x80010DBC, 0x0C000000 | (((STUB + 0x80) >> 2) & 0x3FFFFFF), 4)
    write_words(core, STUB + 0x80, [0x3C08807F, 0x8D09F008, 0x15200003, 0,
                                    0x0800950C, 0, 0x03E00008, 0])
    # Screen-space rain/snow returns the advanced display-list cursor.
    for address in (0x80010D34, 0x80010D44):
        core.write(address, 0x0C000000 | (((STUB + 0xC0) >> 2) & 0x3FFFFFF), 4)
    write_words(core, STUB + 0xC0, [0x3C08807F, 0x8D09F00C, 0x15200003, 0,
                                    0x0800A050, 0, 0x03E00008, 0x00801025])
    # Torch sprites share the particle visibility flag. They also return a Gfx*.
    core.write(0x80013608, 0x0C000000 | (((STUB + 0x100) >> 2) & 0x3FFFFFF), 4)
    write_words(core, STUB + 0x100, [0x3C08807F, 0x8D09F00C, 0x15200003, 0,
                                     0x0800A22F, 0, 0x03E00008, 0x00801025])
    for offset, flag in enumerate((0, 1, 1, 0)):
        core.write(CONTROL + offset*4, flag, 4)

def make_select(core, path):
    core.run(1000)
    if core.read(0x8000BBC1) != 7:
        raise RuntimeError('Gold did not reach its title')
    core.press('START')
    core.run(80)
    # Join the second controller, so neither fighter is AI controlled.
    core.buttons2 = 1 << 3
    core.run(9)
    core.buttons2 = 0
    core.run(30)
    path.write_bytes(core.save())

def prepare(job):
    stage, core_path, rom_path, select_path, destination, work = job
    destination, work = Path(destination), Path(work)
    core = GoldCore(core_path, Path(rom_path).read_bytes(), work, fast_audio=True)
    try:
        core.run(1)
        core.load(Path(select_path).read_bytes())
        hooks(core, stage)
        core.load(core.save())  # invalidate translated code before entering fight
        core.press('A')
        core.run(15)
        core.buttons2 = 1
        core.run(9)
        core.buttons2 = 0
        core.run(420, video=True)
        if core.read(0x8004AB78) != stage or core.read(0x8004A2D1) != 1:
            raise RuntimeError(f'Stage {stage} did not enter its live renderer')
        # Verify simulation continues and the camera hook really changes geometry.
        camera = floats(core, CAMERA, 6)
        if not all(abs(value) < 1000000 for value in camera):
            raise RuntimeError('Invalid stage camera')
        state = core.save()
        folder = destination / 'stages'
        folder.mkdir(exist_ok=True)
        relative = f'stages/{stage:02d}'
        core.image.save(destination / (relative + '.png'))
        (destination / (relative + '.state.gz')).write_bytes(gzip.compress(state, compresslevel=6, mtime=0))
        core.write(CONTROL, 1, 4)
        core.write(CAMERA, int.from_bytes(pack('>f', camera[0] + 250), 'big'), 4)
        core.run(12, video=True)
        core.image.save(work / f'camera-{stage:02d}.png')
        result = {'id': f'gold-stage-{stage:02d}', 'name': STAGES[stage], 'category': 'Stages',
                  'source': 'Gold N64 · live 3D stage\nOriginal game lighting and effects',
                  'stage': {'state': relative + '.state.gz', 'camera': camera, 'index': stage},
                  'frames': [{'file': relative + '.png', 'width': 320, 'height': 240}], 'clips': []}
        print(f'Stage {stage}: {STAGES[stage]} / camera {camera}', flush=True)
        return result
    finally:
        core.close()

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--rom', type=Path, default=DEFAULT_ROM)
    parser.add_argument('--core', type=Path, default=ROOT / 'dist/runtime/parallel_n64_libretro.dll')
    parser.add_argument('--jobs', type=int, default=2)
    parser.add_argument('--ids', type=int, nargs='*')
    args = parser.parse_args()
    if args.jobs < 1 or args.jobs > 4:
        parser.error('--jobs must be between 1 and 4')
    ids = list(range(len(STAGES))) if args.ids is None else sorted(set(args.ids))
    if not ids or any(stage < 0 or stage >= len(STAGES) for stage in ids):
        parser.error('stage IDs must be between 0 and 12')
    work = ROOT / 'work/gold-stages'
    work.mkdir(exist_ok=True)
    destination = ROOT / 'library/kigold'
    (destination / 'stages').mkdir(exist_ok=True)
    rom_path = destination / 'stages/game.z64'
    rom_path.write_bytes(read_rom(args.rom))
    core_path = str(args.core.resolve())
    core_hash = hashlib.sha256(args.core.read_bytes()).hexdigest()
    manifest_path = destination / 'stages/manifest.json'
    if manifest_path.exists() and args.ids is not None:
        if json.loads(manifest_path.read_text())['coreSha256'] != core_hash:
            parser.error('regenerate every stage when changing the core build')
    select = work / 'two-player.state'
    select_hash = work / 'select-core.sha256'
    if not select.exists() or not select_hash.exists() or select_hash.read_text().strip() != core_hash:
        core = GoldCore(core_path, rom_path.read_bytes(), work, fast_audio=True)
        try:
            make_select(core, select)
            select_hash.write_text(core_hash + '\n')
        finally:
            core.close()
    jobs = [(stage, core_path, str(rom_path), str(select), str(destination), str(work)) for stage in ids]
    with ProcessPoolExecutor(max_workers=args.jobs, max_tasks_per_child=1) as pool:
        assets = list(pool.map(prepare, jobs))
    update_catalog(destination, assets, lambda item: item['id'] in {asset['id'] for asset in assets})
    manifest = {'romSha1': hashlib.sha1(rom_path.read_bytes()).hexdigest(),
                'coreSha256': core_hash,
                'control': CONTROL, 'camera': CAMERA,
                'stages': sum('stage' in item for item in json.loads((destination / 'catalog.json').read_text(encoding='utf-8')))}
    (destination / 'stages/manifest.json').write_text(json.dumps(manifest, indent=2) + '\n')
    runtime = ROOT / 'dist/runtime'
    runtime.mkdir(exist_ok=True)
    target_core = runtime / 'parallel_n64_libretro.dll'
    if args.core.resolve() != target_core.resolve() and (not target_core.exists() or
            hashlib.sha256(target_core.read_bytes()).hexdigest() != core_hash):
        shutil.copy2(args.core, target_core)
    shutil.copytree(ROOT / 'third-party/parallel-n64', runtime / 'licenses', dirs_exist_ok=True)

if __name__ == '__main__':
    main()
