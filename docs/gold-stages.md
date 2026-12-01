# Gold live 3D stages

Select **Killer Instinct Gold > Stages** in `dist/KIViewer.exe`. The 13 entries
include the eleven fighter stages, Sky, and Dojo. They execute the supplied
USA Rev B cartridge's stage renderer, with its original geometry, textures,
lighting, blending, animated scenery, rain, snow, and flames.

Left-drag to orbit, middle/right-drag to pan, and turn the wheel to dolly.
Dragging selects **Free camera**. Select **Game camera** to return to the
original controller. The inspector controls particles, fighter sprites, and
HUD visibility. Fighter visibility also controls the characters' ground
shadows and Dojo's moving ghost. HUD visibility includes Dojo's training
prompts. Dragging right rotates the view to the right; dragging left rotates
it to the left. Play/pause and the forward button control simulation; the
back button and **Restart stage** restore the entry point. Camera and draw
layer changes work while paused. **Save stage PNG** captures the current view.

The four resolution settings remain at the top of the inspector. The GPU
N64 renderer rasterizes geometry at 320 × 240, 640 × 480, or 1280 × 960 for
Native, Native x 2, or Native x 4. Every mode fits the complete 4:3 stage
into the viewport; increasing resolution adds detail without changing the
camera framing. Free View selects x2 or x4 to suit the viewport. Resolution also works while paused, with
either camera. PNG captures retain the current render resolution. Stage
music can be enabled with **Play stage BGM** in the inspector. It loops the
stage's original theme using its decoded WAV, continues during visual pause,
and switches when you select another stage. Sound effects remain excluded.
The same tracks are available under the stage filters in **Audio & BGM**.
**Export stage GLB** exports Gold geometry, embedded textures,
baked shading, and a sampled animation clip; see the README for export details
and the camera-dependent sky limitation.

The arcade KI/KI2 stage entries execute their original scenery controllers in
the arcade interpreter. Left-drag scrolls the original horizontal stage
camera; **Left corner** / **Right corner**, the stage-position slider, and
**Home/End** reach the arena ends. Special sky/scrolling scenes without finite
ends show left/right views instead. Middle/right drag pans the displayed
frame, the wheel zooms, and a double-click centers the stage and resets the
view. Camera scrolling also works while paused. Native, x2, and x4 display at 320 × 240, 640 × 480, and
1280 × 960; Free View fits the available space. The source remains raster
artwork, so this 3D orbit camera and higher-detail geometry apply to Gold.

KI1's Canyon Bridge, three rooftop variants, and Sky Platform also offer a
limited **Vertical view** slider and Up/Down keys. The range follows the
available artwork; fixed-background stages keep their original vertical
framing. KI2 Sabrewulf's Castle offers **Broken wall · expanded stage**;
enable it and choose **Right corner** to inspect the additional room.
Unchecking it restores the intact variant. Both controls also work paused.

## Regenerate

With Python 3.11+ and Pillow:

```powershell
python tools/import_gold_stages.py --core <parallel_n64_libretro.dll>
./build.ps1 -Test -TestStages
```

The importer reads `Game/Killer Instinct Gold (USA) (Rev B).zip` by default.
It validates normalized SHA1 `aaeb492b1e538af65a3544a97240675ef438a04f`.
`--rom` selects a different path to that revision; `--jobs 1` reduces load.
`--ids 4 7 9` regenerates specific entries with the same core build. Changing
cores requires rebuilding all stage entry points.

Output goes to `library/kigold/stages/` and the existing Gold catalog. The
normalized local cartridge is `stages/game.z64`; each stage has a compressed
machine entry point and a PNG poster. `stages/manifest.json` pins the core
SHA256. The runtime verifies both cartridge and core before executing a scene.
The importer copies the core and notices into `dist/runtime/`.

The cached two-controller selection state lives under `work/gold-stages/`.
Its core hash is checked automatically. Each preparation job runs in a fresh
process because a libretro core has process-global plugin state.

## Renderer integration

`src/GoldEngine.cs` implements the libretro frontend. `src/StageView.cs` hosts
its private helper process over a local named pipe and displays completed
frames. The UI thread never calls the emulator. Leaving a stage closes the
pipe and stops its helper. A renderer failure is isolated from the viewer.
`src/GlStageContext.cs` provides a private OpenGL 3.3 render surface for
GLideN64. Stage geometry and effects render on the GPU. The offscreen surface
avoids desktop-window readback stalls; the viewer receives completed images.
The status bar reports live presentation FPS. Gold normally updates its
scene once per two NTSC VIs, so the viewer targets 30 presented frames/second.

Original code and asset loaders remain in use. Only these guest call sites
are hooked in generated entry points, outside the source cartridge:

| Address | Hook |
| --- | --- |
| `8000FCB0` | Choose the stage before the original fight asset loader |
| `800108C0`, `800116D8` | Keep the game camera, or retain the viewer camera |
| `80021DC4` | Toggle fighter sprite drawing |
| `80010C80` | Toggle character ground shadows with fighter visibility |
| `80048B1C` | Filter Dojo's type-61 fighter ghost draw dispatch |
| `80010CA0` | Hide actor-owned entities and hit effects with fighters |
| `80010DBC` | Toggle HUD drawing |
| `80010D98`, `80010EEC` | Toggle queued training and fight overlays with HUD visibility |
| `80010D34`, `80010D44` | Toggle original rain/snow rectangles |
| `80013608` | Toggle original torch particles |

Stubs live at `807F1000`, in expansion RAM outside Gold's 4 MiB game memory.
Control words start at `807EF000`: free camera, hide fighters, hide HUD,
hide particles. Camera position XYZ and Euler rotation XYZ are the six floats
at `800694BC`. The game's matrix builder and CPU geometry/particle projection
consume those same values, so scenery and effects follow the camera together.
Both camera update calls must be hooked: one runs during rendering and the
other during simulation.

The GPU host keeps a 1280 × 960 presentation surface and sets GLideN64's
native-resolution factor for Native, x2, or x4. Completed output is sent at
the selected resolution. The Angrylion reference path uses its raster
upscaling factor and corrects Gold's VI pixel aspect and overscan border.

The host keeps health full and the round timer at 99 while stage controllers
continue to run. It does not loop a recording. Paused camera inspection saves
the machine state, renders the changed view, and restores the same simulation
state. Stage time advances only when playing or stepping.

## Verification

`./build.ps1 -Test` checks the viewer controls, real helper connection, native
PNG capture, and existing sprite/media exports. `-TestStages` loads all 13
entry points, checks free camera movement and animated output, verifies paused
inspection and particle visibility on Spaceship, Castle, and Jungle, then
runs beyond a complete 99-second round without ending the scene. Results and
native stage images go under `work/stage-tests/`.

`dist/KIViewer.exe --stage-render-test` checks all 13 clean scenes, Tiger
Shrine's cleared shadow region, Dojo's hidden overlay/ghost, and actual
1x/2x/4x raster sizes. It also switches resolution while paused and verifies
the exported PNG dimensions under `work/stage-render-tests/`.

`--stage-gpu-test` warms each stage's shaders and measures an uncapped
120-VI interval at x4, saving images and timings under `work/stage-gpu-tests/`.

References: [Gold ROM layout](https://github.com/geno55/kigold-recomp/blob/main/docs/rom_map.md),
[Gold particle rendering hooks](https://github.com/geno55/kigold-recomp/blob/main/src/game/kig_hooks.cpp),
[libretro API](https://github.com/libretro/libretro-common/blob/master/include/libretro.h),
[ParaLLEl N64 source](https://github.com/libretro/parallel-n64/tree/9846ba3).
