# KI Viewer usage and technical reference

**Version 1.1 · Developed by RatonMalo.** A Windows viewer for the sprites, animations, stages, graphics, videos, and music in **Killer Instinct**, **Killer Instinct 2**, and **Killer Instinct Gold**.

Extract the Windows package and run **KIViewer.exe**. For a source checkout, see [build instructions](source-package.md) for the CHD reader and run `./build.ps1`, then **`dist/KIViewer.exe`**. This source tree excludes game files, extracted assets and runtime executables.

See [clean-checkout build and source packaging](source-package.md) and [third-party components](../THIRD_PARTY.md). `./tools/export-source.ps1` creates the source-only upload ZIP under `release/`; it excludes local ROMs, media, caches, binaries and installed dependencies. Keep `Game/`, `library/`, and `work/` local.

## Open a game

Click **Open game file...**, press **Ctrl+O**, or drop a file onto the viewer. Open either the arcade ZIP or its CHD. If the second file is elsewhere, select it when asked. Gold accepts the USA Rev B cartridge in `.z64`, `.v64`, `.n64` or ZIP form. The [revision guide](../README.md#roms-and-disk-images-used) lists the supported inputs. Opening one file selects that game and switches to **Characters**.

To switch among several games, drop a folder or click **Inspector > Settings > Choose games folder...**. KI and KI2 use `kinst.zip` and `kinst2.zip` with each CHD in its matching subfolder or beside the ZIP. Extracted boot and sound ROMs in the root or matching game subfolder also work. Put Gold in the selected folder or its `kigold` subfolder. The viewer remembers the last file, pair or folder. **Reload library** checks that location again.

Without a character catalog, KI Viewer reads the fighter banks into memory and decodes sprites as you view or export them. It leaves the game files and any local library unchanged. Stages, videos, audio and other graphics require a [prepared library](#rebuild). The coverage details below describe a fully prepared library.

## GLB viewer

Click **GLB viewer** beneath **Export stage GLB** in KI Viewer's inspector, run **`dist/GLBViewer.exe`**, or open **`dist/GLBViewer.html`** directly. The viewer runs offline in a modern browser with WebGL 2. It does not need the game library or ROMs. Keep `GLBViewer.html` beside the launcher when copying it elsewhere.

- Choose **Open GLB**, press **Ctrl+O**, or drop a `.glb` onto the viewer. Embedded textures, materials, cameras, lights, and animation clips are loaded from the file. Nothing is uploaded.
- Files with a camera open in that camera. Left drag changes to **Free camera** and orbits using the same left/right direction as KI Viewer. Middle/right drag pans; the wheel moves closer or farther away. Choose the included camera again to restore its composition.
- Click an animation in the left list, or use **Up/Down** in the list, to select and play it. The transport supports play/pause, restart, scrubbing, looping, and playback speed. **Space** plays/pauses while the viewport is focused.
- Resolution, camera, lighting, background, wireframe, and sky/screen-effect controls are visible in the inspector. **Native**, **Native x 2**, and **Native x 4** change the rendering resolution; **Free View** uses the available viewport. The inspector also shows file-content counts and embedded texture previews.
- KI exports preserve their baked shading with **From file** lighting. The 2D sky and screen effects retain the exported camera-space placement. Use the original stage camera for their intended composition, or turn **Sky & screen effects** off to inspect the world meshes. Animated mesh variants with zero scale are skipped during rendering.

The viewer accepts self-contained binary glTF 2.0 files with ordinary PNG/JPEG textures. Optional Draco, Meshopt, and KTX2 decoder packages are not bundled. It uses the [Three.js GLTF loader](https://threejs.org/docs/#GLTFLoader) and [OrbitControls](https://threejs.org/docs/#OrbitControls); the MIT license is included in `dist/runtime/licenses/three-LICENSE.txt`.

## Browse and export

- Select a game and asset type from the dropdowns above **Library** in the left panel. In **Audio & BGM**, the dropdown below the Library heading narrows the list to a fighter, a stage, or **Other** for shared and unassigned tracks.
- In **Characters**, select a fighter and use **Sprite Sheet** or **Animation**. The sheet shows all of the fighter's frames in a single grid. Use the scrollbar to browse the rows or the timeline to jump to a frame. Use the mouse wheel to zoom and middle or right drag to pan. Select a frame to inspect its dimensions and disk offset.
- The **Animations** list sits immediately left of the inspector and contains every sequence for the selected asset. Click a sequence or use **Up/Down** while the list is focused to switch to animation view and start it automatically. Click a paused selection or press **Enter** to restart it. Play, pause, step, scrub, loop, and adjust playback speed with the existing controls.
- Right-click a sprite in either view to export its PNG, a GIF, or a single-row PNG animation sheet. In **Sprite Sheet**, the animation commands use the sequence containing the clicked frame. The row uses equal-size cells with a shared sprite origin and includes repeated frames in playback order. GIF uses the current speed and loop settings and supports transparent or opaque pixels.
- **Save sheet PNG** exports all frames for the selected asset in one transparent image. **Save frame PNG** exports the selected frame. **Export animation ZIP** writes registered PNG frames plus `animation.json` with canvas size, origin, frame order, and delays. In **Audio & BGM**, double-click a track to play it and use **Save WAV** to export it.
- In Gold **Stages**, choose **Export stage GLB** in the inspector. Set **GLB animation length (seconds)** from 1–30 (default 5). Export records the current stage and camera at 30 FPS, honors the Particles setting, and excludes fighters and HUD. Progress and cancellation are available; the live scene is restored afterward. The `.glb` contains its PNG textures and animation, so no sidecar files are needed.
- The **Resolution** dropdown at the top of the inspector offers **Native** (320 × 240), **Native x 2** (640 × 480), **Native x 4** (1280 × 960), and **Free View**. Fixed modes show the animation canvas at the specified pixel scale. Free View fits animations to the available space and scales sprite sheets to display their full width with at least one visible row. Exports use source pixels.

## Asset coverage

Gold GLB exports decode the original N64 F3D display lists into textured 3D meshes. Lighting is retained as baked vertex shading with unlit materials, rather than invented editable lamps. Actual N64 directional-light records, when present, are also included through `KHR_lights_punctual`. Geometry, UV scrolling, material changes, and particle animation are sampled into a standard glTF STEP animation that switches mesh variants; these are recorded clips, not procedural game controllers. Select **Stage animation** in the importing application's animation player. Longer clips produce larger files and more mesh nodes.

The original 2D sky and screen-space effects remain camera-aligned planes; use the included **Original stage camera** to view their intended composition. The sky animation records that view and does not preserve Gold's camera-dependent sky projection when orbiting in Free camera. Native N64 color combiners, additive blending, fog, and texture filtering do not have exact equivalents in standard glTF materials, so their appearance can differ between importing applications. Export captures the display lists emitted for the current view; it cannot recover objects the game never submits. KI and KI2 store pre-rendered raster stage layers, without the original 3D models. Their GLB button is disabled; stage PNG export remains available.

The arcade library contains all 22 fighter banks with the default arcade palettes. It reads the original frame order, repeated poses, and sprite offsets. Character clips use adjustable 15 FPS preview timing. Additive effects export as transparent light masks with neutral colors. The inspector identifies those frames and other effects that use a neutral preview palette.

**Killer Instinct Gold** imports its own 11 N64 fighter banks and default 16-color palettes from the supplied USA Rev B ROM. These work with the same sheet, animation, and PNG/GIF/animation-sheet exports. The importer reads the ROM's frame tables, context Huffman codes, and additive light runs. Unsupported frames are omitted and counted in the inspector and `library/kigold/import-report.json`.

Gold's **Audio & BGM** contains 47 rendered music sequences, 255 distinct effect/voice samples, and 229 distinct music-instrument samples. Music uses the game's sequence player and original sound bank, with one complete pass through looping tracks and note releases for shorter cues. The original sample exports retain their sound-bank sample rate and sample pitch. Music is labelled **BGM · Sequence $xx** and appears before the sample banks. The thirteen main stage themes are assigned from the original stage states' music-controller sequence requests and appear in the stage audio filters. Unassigned cues and samples remain under **Other**.

Gold's **Videos** contains the opening, animated title, attract demo match, and ten playable fighter biographies rendered from the N64 game. These are silent previews. **Other** contains the HUD life-bar frames, alphabet, digits, messages, combo meters, shared effects, extra fighter sprites, ten original 256 × 150 character-art images, logos, and menu screens. HUD sprites and effects preserve transparency; character art and captured screens are opaque.

Gold's **Stages** contains 13 live 3D scenes with the original game's lighting, animated scenery, and particles, including Sky and Dojo. Left-drag to orbit, middle/right-drag to pan, and use the wheel to dolly. Horizontal orbit follows the drag direction. The inspector offers Game/Free camera, particles, fighter and HUD visibility, and restart. Hiding fighters also hides their shadows and Dojo's moving ghost; hiding HUD removes training prompts. Pause and step use the transport controls; the camera also works while paused. Native x2 renders at 640 × 480 and Native x4 at 1280 × 960. Free View selects x2 or x4 for the viewport and fits the image at 4:3. **Save stage PNG** exports the current render at its full resolution. See [Gold stage details and rebuild steps](gold-stages.md). The arcade coverage below applies to KI and KI2.

Gold's stage viewer uses GPU rendering and caches compiled shaders. Both stage backends show presentation FPS in the status bar.

KI and KI2 **Stages** run 16 and 13 original arcade scenes respectively, using a separate headless arcade interpreter and the supplied boot ROMs and disks. The scene compositor retains animated scenery and foreground objects while excluding fighter and HUD passes. Use **Left corner** / **Right corner** in the inspector to reach an arena's ends, or drag with the left mouse button to scroll its original horizontal camera. The **Stage position** slider selects any point between the ends; **Home/End** jump to them while the viewport is focused, and the arrow keys scroll in smaller steps. This re-renders the original scenery and floor perspective to reveal off-screen parts of the stage. Sky and automatically scrolling scenes without finite ends show **Left view / Right view** instead; a screen-aligned sky can remain unchanged as the world camera moves.

Boxing Gym's background keeps its original vertical framing: changing the vertical camera target does not reveal additional room scenery. Middle/right drag pans the existing frame vertically. KI's scenery compositor retains the game's narrow border-clearing pass, preventing old floor pixels from remaining at the right edge during camera movement.

**Vertical view** is available in KI1's **Canyon Bridge**, **Chicago Rooftop**, **Castle Rooftop**, **Desert Rooftop**, and **Sky Platform**. Use the inspector slider, **Up/Down**, or vertical left-drag to raise the view; move back to the slider's start or double-click to restore its original height. The range is limited to useful painted coverage, with a smaller range for Castle Rooftop. The remaining KI/KI2 stages were checked: vertical targets either leave the background unchanged or displace individual props without revealing additional scenery, so the height control stays hidden there.

Two KI2 arena expansions are exposed in the inspector. In **Sabrewulf's Castle**, enable **Broken wall · expanded stage**, then choose **Right corner** to reach the room beyond the wall (right boundary 507 → 700). In **Helipad**, enable **Expanded stage · barrels**, then choose **Left corner** to reach its extra left side (left boundary 260 → 0). The destroyed barrels are removed using the original object's final destruction state; unchecking restores the entry-state barrels and boundary. These select before/after states rather than playing combat-triggered destruction sequences. The original KI2 boundary-write routines at 0x880087EC and 0x8800882C implement these two expansions; the other boundary write initializes the stage's normal range. All 29 KI/KI2 scenes expose their existing full camera ranges. Knock-off destinations and the ship's lower deck are separate library entries. The expansion toggles and vertical views work while paused and retain the frozen simulation state.

**Play stage BGM** in the inspector loops the main theme of the selected stage in all three games (42 stage entries). Music changes with the selected stage and stops when you uncheck it or leave Stages. The checkbox remains selected while browsing stages. Stage music continues during a visual pause; it uses the existing decoded WAV track, so it does not increase the stage emulator's audio-processing cost. This playback is separate from GLB export; music is not embedded in the exported model.

Middle/right drag pans the displayed frame, the wheel zooms around the pointer, and a double-click resets pan/zoom and centers the stage. Camera scrolling works while paused without advancing the underlying simulation. **Native**, **Native x 2**, and **Native x 4** display the scene at 320 × 240, 640 × 480, and 1280 × 960 pixels respectively; **Free View** fits the scene to the available area. Changing resolution resets display pan and zoom while keeping the stage position. Stage PNG export saves the complete frame from the current stage position at the selected pixel scale. The arcade games store pre-rendered raster backgrounds and sprite layers, so enlargement preserves the 320 × 240 source pixels and does not add 3D detail. They do not expose Gold's 3D orbit camera. Pause, step, and restart remain available.

**Videos** contains 15 playable KI clips and 13 playable KI2 clips, including fighter showcases and demo matches from the arcade attract mode. KI also has a directly decoded Jago sequence. The video previews are silent. KI2's 65 **ending stills are images**, and are now listed under **Other**. Catalog loading also moves any older Videos entry without a playable sequence to Other.

Other includes the life bars, timer digits, fighter nameplates, combo messages, and captured character select, versus, and leaderboard screens. The disk graphics include alternate fight messages, shared particles, letter and timer glows, and extra fighter sprites. The decoded artwork uses transparent PNGs. The collection covers the sprites and screens identified so far.

Browse **Other** for **Selection / versus animation** to find the separately decoded arcade menu figures and their additional layers. **Animated character-select screen** in all three games is an opaque composite preview of the original menu, including its moving background. These captures do not represent a complete extraction of every individual menu texture or portrait. Gold's ten standalone character-art images remain listed as **Character artwork**. The library is still incomplete for isolated menu graphics and unused artwork.

Audio & BGM lists decoded DCS tracks by command number. Fighter assignments come from the arcade sound tables. Stage assignments use the arcade music tables and were matched against running stages. Stages that use the same cues each list those tracks.

## Rebuild

Run `./build.ps1 -Test` in PowerShell. The script uses the Windows .NET Framework compiler and writes `dist/KIViewer.exe`. The viewer reads `library/` next to `dist/`, or a custom library passed with `--library <folder>`.

The build also creates `dist/GLBViewer.exe` and copies the prebuilt offline `GLBViewer.html`. To regenerate the HTML after changing `glb-viewer/`, install its pinned dependencies with `npm install --prefix glb-viewer`, then run `node tools/build-glb-viewer.cjs`. Node/npm is not required for a normal .NET rebuild. With the GLB stage test samples prepared, `node tools/test-glb-viewer.cjs` runs browser checks against all 13 Gold exports and a five-second clip, including animation, camera movement, resolutions, texture previews, invalid files, and offline loading. Test screenshots and results are under `work/glb-viewer-tests/`.

Run `./build.ps1 -TestStageGlb` to export one-second clips from all 13 Gold stages, check embedded content and state restoration, test cancellation, and exercise the GPU helper export path. Results and sample GLBs are written to `work/stage-glb-tests/`. The exported files can also be checked with the [Khronos glTF Validator](https://github.com/KhronosGroup/glTF-Validator).

To regenerate the direct disk and sound imports, install Python with Pillow and make MAME's `chdman` available. Then run `./tools/prepare.ps1`. The script accepts `-Python`, `-Chdman`, `-Decoder`, and `-Set` overrides. It expects these inputs.

| Set | Sound and boot ROM ZIP | Arcade disk |
| --- | --- | --- |
| Killer Instinct | `Game/kinst.zip` | `Game/kinst/kinst.chd` |
| Killer Instinct 2 | `Game/kinst2.zip` | `Game/kinst2/kinst2.chd` |

Gold uses `Game/Killer Instinct Gold (USA) (Rev B).zip`. To regenerate Gold's direct ROM imports, run `./tools/prepare.ps1 -Set kigold -Python <python.exe>`. This needs Python with Pillow and does not need `chdman` or DCS Explorer. Alternatively, run `python tools/import_gold.py <ROM-or-ZIP>` for fighters or `python tools/import_gold_media.py <ROM-or-ZIP>` for sound banks, HUD, effects, and character artwork. `.z64`, `.v64`, and `.n64` byte orders are detected from the ROM header. The importer verifies the normalized ROM SHA1 before reading revision-specific offsets.

Rendered music, videos, and menus use an external **parallel_n64 libretro core**. With Python 3.11 or newer and Pillow, run `python tools/capture_gold.py --core <parallel_n64_libretro.dll>`. `--sections music`, `--sections videos`, and `--sections menus` can regenerate those separately; `--jobs 1` reduces concurrent work. `prepare.ps1` also accepts `-GoldCore <parallel_n64_libretro.dll>` to run the capture step. Capturing biographies selects each character in a temporary in-memory ROM copy; the source archive and ROM are never modified. Capture states and completed-biography manifests are cached under `work/gold-capture/`; remove this cache when switching core builds.

The importer reads your source files and writes generated output to the private `library/` and `work/` directories.

The stage and video samples use the UltraCombo arcade renderer with your local game sets. `tools/import_captures.py` imports RGB555 frames and background pixel traces. The `--attract` and `--ui-screens` options use the documented frame ranges and numbers in the script. For KI, `--title-assets` imports the title logo and its K and I initials from the opening capture; `--icon Game/KIViewer.ico` keeps the original Windows icon local. The .NET build uses it when present and also builds without it. The sound importer uses a local build of DCS Explorer with the arcade ROM bank labels added; its source patch and notice are in `third-party/dcsexplorer/`, and its local executable goes in `tools/bin/`.

`tools/import_hud.py` reads the original disk sprites and can rebuild the rendered HUD samples from local framebuffer traces. Use `--round-trace` for the life bars and timer, `--continue-trace` for Continue, and `--game-over-trace` for KI2 Game Over.

`tools/import_graphics.py` decodes the shared effects and additional sprite groups. Run `tools/import_audio.py --groups-only` with Python to update the audio filters in an existing library from `tools/audio_groups.json`.

`tools/import_selection.py <kinst|kinst2> <raw-disk>` imports the arcade selection/versus figures. `tools/capture_selection.py <1|2|gold>` captures the selection-screen UI excerpt. The arcade capture tools use the preparation checkpoints and extracted boot/sound ROMs in `work/`.

The arcade runtime is built from the MIT-licensed source snapshot in `third-party/ultracombo` plus `native/arcade.c`. Run `sh tools/build_arcade.sh` with MinGW-w64 (or through WSL) to rebuild `dist/runtime/ki_arcade.dll`. `tools/import_arcade_stages.py --jobs 2` prepares the arcade states and scene entries from the local raw disks, ROM directories and preparation checkpoints. Source inputs are read only; extracted raw disks may be hard-linked into the stage library. Stop arcade helpers before replacing the DLL.

`python tools/test_arcade_camera.py` checks left, center, and right views on all 29 prepared arcade stages and verifies that paused camera redraws restore the machine and compositor. It needs Pillow. Pass an optional DLL path to check a separately built runtime. Reports and comparison images are written to `work/arcade-camera-tests/`.

`python tools/test_arcade_stage_views.py` checks vertical-view capabilities and limits across all 29 stages, sustained playback without height drift, preserved framing on unsupported stages, Sabrewulf's and Helipad's intact/expanded states and camera boundaries, and paused checkpoints. Results and images are written to `work/arcade-stage-view-tests/`.

`./tools/test-ui.ps1 -Check GameFile` tests opening all three games with the original inputs under `Game/` and the CHD reader, without a library. The `Camera`, `StageFeatures`, `GamesFolder` and `StageMusic` checks also need a prepared library and stage runtimes. Test executables and reports stay in ignored local directories.

## References

- [MAME Killer Instinct hardware driver](https://github.com/mamedev/mame/blob/master/src/mame/rare/kinst.cpp)
- [UltraCombo arcade renderer and disk checksums](https://github.com/thefixinhixon/UltraCombo)
- [DCS Explorer](https://github.com/mjrgh/DCSExplorer)
- [Killer Instinct Gold ROM segment layout research](https://github.com/geno55/kigold-recomp/blob/main/docs/rom_map.md)
- [N64 Tools sound-bank references and VADPCM decoder](https://github.com/jombo23/N64-Tools)
- [parallel_n64 core](https://github.com/libretro/parallel-n64) and [libretro frontend API](https://github.com/libretro/libretro-common/blob/master/include/libretro.h)
- [The Killer Instinct Project disk backup references](https://www.thekillerinstinctproject.com/?p=55)
