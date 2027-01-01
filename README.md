# KI Viewer 1.1

<p align="center">
  <a href="https://youtu.be/SRAsWpbUQXw"><img src="docs/images/ki-viewer-banner.jpg" width="920" alt="KI Viewer — Killer Instinct, Killer Instinct 2 and Killer Instinct Gold"></a>
</p>

<p align="center">
  <strong>Take an ULTRA close look at the art behind the combos.</strong><br>
  Sprites, animations, stages, videos, UI and music from your original games.
</p>

<p align="center">
  <a href="https://github.com/luispaolino/KI-Viewer/releases/download/v1.1.0/KI-Viewer-1.1-Windows-x64.zip"><img src="https://img.shields.io/badge/Download-Windows_x64-31a9d6?style=for-the-badge&amp;logo=windows11&amp;logoColor=white" alt="Download KI Viewer 1.1 for Windows x64"></a>
  <img src="https://img.shields.io/badge/Version-1.1-e9b64b?style=for-the-badge" alt="Version 1.1">
  <a href="#included-glb-viewer"><img src="https://img.shields.io/badge/GLB_Viewer-Included-68ccae?style=for-the-badge" alt="Standalone GLB viewer included"></a>
</p>

<p align="center">
  <a href="#downloads"><strong>Downloads</strong></a> &middot;
  <a href="https://youtu.be/SRAsWpbUQXw"><strong>Watch the video</strong></a> &middot;
  <a href="#features">Features</a> &middot;
  <a href="#quick-start">Quick start</a> &middot;
  <a href="#roms-and-disk-images-used">ROM versions</a> &middot;
  <a href="#included-glb-viewer">GLB viewer</a> &middot;
  <a href="https://github.com/luispaolino/KI-Viewer/issues">Feedback</a>
</p>

**KI Viewer** is a Windows asset browser for **Killer Instinct**, **Killer Instinct 2** and **Killer Instinct Gold**, developed by **RatonMalo**. Version 1.1 opens your game files directly so you can browse character sheets, play animations and export sprites without setting up a library.

**[Download KI Viewer 1.1 for Windows x64](https://github.com/luispaolino/KI-Viewer/releases/download/v1.1.0/KI-Viewer-1.1-Windows-x64.zip)** · [Release notes](https://github.com/luispaolino/KI-Viewer/releases/tag/v1.1.0) · [Quick start](#quick-start)

## What's new in 1.1

**If your Library was empty in 1.0**, extract the full 1.1 ZIP into a new folder and run **KIViewer.exe**. Click **Open game file...**, press **Ctrl+O**, or drag a game file into the viewer. All 11 fighters per game are available under **Characters** without Python or a separate disk extraction step.

For KI and KI2 you can open either the ROM ZIP or the CHD. If the viewer can't find the other file, it asks you to locate it. Gold opens from a cartridge ROM or ZIP. The viewer remembers your selection. [See the steps for each game](#quick-start).

Stages, videos, audio and other graphics still use a [prepared asset library](https://github.com/luispaolino/KI-Viewer/blob/v1.1.0/docs/usage.md#rebuild). Existing libraries continue to work.

## Preview

<p align="center">
  <img src="docs/images/ki-viewer-preview.png" width="1000" alt="KI Viewer showing Jago's sprite sheet, animation list, export controls and games-folder settings">
</p>

<p align="center">
  <a href="https://youtu.be/SRAsWpbUQXw"><strong>Watch the KI Viewer introduction on YouTube</strong></a>
</p>

## Downloads

Choose the **Windows x64** ZIP to run KI Viewer. It includes both viewers and all three runtime DLLs. The source ZIP is for [building the app](#build-from-source).

| Package | Includes |
| --- | --- |
| [KI Viewer 1.1 — Windows x64](https://github.com/luispaolino/KI-Viewer/releases/download/v1.1.0/KI-Viewer-1.1-Windows-x64.zip) | KI Viewer, GLB viewer, arcade disk reader, stage runtimes and third-party notices |
| [Standalone GLB Viewer](https://github.com/luispaolino/KI-Viewer/releases/download/v1.1.0/KI-GLB-Viewer-1.1.zip) | Offline HTML viewer, optional Windows launcher and Three.js license |
| [Source code](https://github.com/luispaolino/KI-Viewer/releases/download/v1.1.0/KI-Viewer-1.1-source.zip) | Viewer and importer source, prebuilt GLB HTML, documentation and third-party notices |

You can verify the three ZIPs with the [SHA-256 checksums](https://github.com/luispaolino/KI-Viewer/releases/download/v1.1.0/SHA256SUMS.txt).

ROMs, CHDs, extracted game libraries and stage checkpoints are not included. The screenshots above are documentation previews.

## Quick start

1. Extract the entire Windows x64 ZIP into its own folder. Keep `runtime/` beside **KIViewer.exe**.
2. Run **KIViewer.exe** and click **Open game file...** in the upper left, press **Ctrl+O**, or drop one of your own files onto the viewer.
3. Choose the file for your game below. For arcade games, select the matching second file if prompted.
4. Select a fighter under **Characters** and click an animation to play it. Right-click a sprite to export it.

| Game | File to open | What you need |
| --- | --- | --- |
| Killer Instinct | `kinst.zip` or `kinst.chd` | Both files, with boot v1.5d and sound ROMs in the ZIP |
| Killer Instinct 2 | `kinst2.zip` or `kinst2.chd` | Both files, with boot v1.4 and sound ROMs in the ZIP |
| Killer Instinct Gold | `.z64`, `.v64`, `.n64` or a ZIP containing the ROM | USA Rev B cartridge |

**Opening several games** — Drop a folder or use **Inspector → Settings → Choose games folder...**. Follow the [folder layout and revision guide](#roms-and-disk-images-used), then switch games above **Library**. **Reload library** checks the saved file or folder again.

**If a game won't open** — Check the [supported revisions](#roms-and-disk-images-used). For arcade games, keep `runtime/ki_chd.dll` in the extracted viewer folder and keep the CHD outside the ROM ZIP. If you see no **Open game file...** button, check that you launched version 1.1.

**To browse additional categories** — Put your prepared `library/` beside `KIViewer.exe` or launch with `KIViewer.exe --library <folder>`. Click **Reload library** after preparation. Some captures need local traces or checkpoints. See [asset setup](https://github.com/luispaolino/KI-Viewer/blob/v1.1.0/docs/usage.md#rebuild) and [build notes](https://github.com/luispaolino/KI-Viewer/blob/v1.1.0/docs/source-package.md).

For the standalone GLB viewer, open **GLBViewer.html** in a modern browser or run **GLBViewer.exe** on Windows, then drop a `.glb` into the viewer. It runs locally without ROMs, an asset library or a server.

## Features

Characters and animations work directly from the supported games. The sections on stages, music, videos and other graphics describe a fully prepared library.

### Characters and animations

- Browse full character sheets with transparency, zoom and pan.
- Select animations from the list beside the inspector. Click a clip or use **↑ / ↓** to play it immediately.
- Pause, step through frames, scrub the timeline, loop and adjust playback speed.
- Right-click a sprite to export **PNG**, **animated GIF**, or a **single-row animation sprite sheet**.
- Export complete sheets, registered animation frames in a ZIP, and their timing metadata.

### Stages and music

- **42 stage entries** across the three games, with moving scenery and original presentation.
- KI and KI2 expose their original horizontal camera ranges. Selected KI stages also reveal more scenery through **Vertical view**.
- Explore the expanded right side of **KI2 Sabrewulf's Castle** and the extra left side of **KI2 Helipad** with their inspector toggles.
- Gold stages use original **3D geometry**, lighting, animated scenery and particles, with game and free cameras.
- Enable **Play stage BGM** in the inspector to loop the selected stage's theme. Music follows stage selection and continues during visual pause.
- Save stage PNGs. Export **Gold stages as GLB** with embedded textures, baked lighting and a recorded animation clip.

KI and KI2 stage artwork is pre-rendered raster scenery, so it does not export as original 3D geometry. Gold GLB exports retain a sampled animation; the sky and some rendering effects can look different after free-camera rotation. See [Gold stage details](https://github.com/luispaolino/KI-Viewer/blob/v1.1.0/docs/gold-stages.md).

### Videos, audio and other graphics

- Browse attract sequences, fighter showcases and other captured video clips.
- Double-click audio to play it, follow its playback timeline and export WAV files.
- Filter audio by character, stage or shared/other sounds.
- Explore HUD graphics, life bars, messages, portraits, character artwork, selection-screen previews and shared effects under **Other**. Coverage of isolated menu and unused graphics is still incomplete.
- Ending still images are listed under **Other**, separately from playable videos.

### Inspector settings

Choose **Native**, **Native × 2**, **Native × 4** or **Free View** from the top of the inspector. Gold stages render additional 3D detail at higher resolutions; arcade stages retain their original 320 × 240 pixels. Set the games folder, reload the library and access exports from the same panel.

## Included GLB viewer

<p align="center">
  <img src="docs/images/glb-viewer-preview.png" width="1000" alt="Standalone GLB viewer displaying an exported Gold stage with animation playback, camera controls and an inspector">
</p>

Open it from the **GLB viewer** button below **Export stage GLB**, use the separate **GLBViewer.exe**, or open **GLBViewer.html** directly. The self-contained HTML is also included in the source tree at [`glb-viewer/GLBViewer.html`](glb-viewer/GLBViewer.html).

- Open or drag in a `.glb`; inspect embedded textures, materials, cameras and animations.
- Switch between the original camera and a free orbit camera.
- Use the animation list, timeline, speed and loop controls to inspect motion.
- Choose native/2×/4×/free resolution, file or studio lighting, wireframe and background settings.
- Inspect texture previews and file statistics, and toggle sky/screen effects.

The viewer works offline and does not upload your files. It accepts self-contained GLB files with ordinary PNG/JPEG textures; optional Draco, Meshopt and KTX2 decoders are not bundled.

## Supported games

| Game | Characters | Stages | Stage rendering |
| --- | --- | --- | --- |
| Killer Instinct | 11 | 16 | Original animated raster scenery |
| Killer Instinct 2 | 11 | 13 | Original animated raster scenery |
| Killer Instinct Gold | 11 | 13 | Original 3D geometry and effects |

Arcade preparation uses the supported KI/KI2 boot and disk revisions. Gold uses **USA Rev B**, including `.z64`, `.v64` and `.n64` byte orders or a ZIP containing the ROM. [Source layouts and import commands](https://github.com/luispaolino/KI-Viewer/blob/v1.1.0/docs/usage.md#rebuild) describe the expected files.

## ROMs and disk images used

These are the actual files used to prepare and test the current library. The arcade ROM ZIP and hard-disk image are separate inputs: having the CHD alone is not enough.

| Game | ROM archive used | Specific revision / boot ROM | Hard-disk image used |
| --- | --- | --- | --- |
| Killer Instinct (arcade, MAME set `kinst`) | `kinst.zip` | **Boot v1.5d** — `ki-l15d.u98` | `kinst/kinst.chd` |
| Killer Instinct 2 (arcade, MAME set `kinst2`) | `kinst2.zip` | **Boot v1.4** — `ki2-l14.u98` | `kinst2/kinst2.chd` |
| Killer Instinct Gold (Nintendo 64) | `Killer Instinct Gold (USA) (Rev B).zip` | **USA Rev B** — the archive used contains `Killer Instinct Gold (USA) (Rev B).n64` | Not used; this is a cartridge ROM |

The arcade ZIPs must also contain their sound ROMs:

- **KI:** `u10-l1`, `u11-l1`, `u12-l1`, `u13-l1`, `u33-l1`, `u34-l1`, `u35-l1`, `u36-l1`.
- **KI2:** `ki2_l1.u10`, `ki2_l1.u11`, `ki2_l1.u12`, `ki2_l1.u13`, `ki2_l1.u33`, `ki2_l1.u34`, `ki2_l1.u35`, `ki2_l1.u36`.

Each listed arcade boot/sound ROM is **524,288 bytes (512 KiB)**. The Gold cartridge is **12,582,912 bytes (12 MiB)** before ZIP compression. The actual Gold `.n64` file used has a byte-swapped header; the importer detects byte order from the contents rather than relying on the filename extension.

Use this layout inside the folder selected in the inspector:

```text
Game/
├── kinst.zip
├── kinst/
│   └── kinst.chd
├── kinst2.zip
├── kinst2/
│   └── kinst2.chd
└── Killer Instinct Gold (USA) (Rev B).zip
```

The detector also accepts each CHD beside its corresponding ZIP. Extracted arcade boot/sound files can be in the selected folder or its `kinst` / `kinst2` subfolder. Keep the arcade ZIP names and boot/sound filenames as listed above; renaming a different revision does not make it compatible. Gold can be an uncompressed `.n64`, `.z64` or `.v64` file, or a ZIP containing it, in the selected folder or a `kigold` subfolder. Gold filenames may vary; the detector checks the cartridge contents and byte order. The archive's name alone does not establish compatibility.

<details>
<summary><strong>Exact revision checksums (SHA-1)</strong></summary>

| Input | SHA-1 |
| --- | --- |
| KI boot `ki-l15d.u98` | `607394d4ba1713f38c2cb5159303cace9cde991e` |
| KI disk `kinst.chd` — internal CHD SHA-1 | `81d833236e994528d1482979261401b198d1ca53` |
| KI2 boot `ki2-l14.u98` | `aa7a2a9d72a47dd0ea2ee7b2776b79288060b179` |
| KI2 disk `kinst2.chd` — internal CHD SHA-1 | `e7c9291b4648eae0012ea0cc230731ed4987d1d5` |
| Gold `.n64` file actually used — byte-swapped contents | `291f62378dc3d378d443d649689cfcbf43382174` |
| Gold cartridge normalized to big-endian `.z64` byte order | `aaeb492b1e538af65a3544a97240675ef438a04f` |

For arcade disks, compare the **SHA1** shown by `chdman info -i <file.chd>` with the internal CHD values above; hashing the compressed `.chd` file itself produces a different value. The local KI image used CHD format v5 and KI2 used v4. These are container formats, separate from the boot/game revisions.

For uncompressed boot ROMs or the exact Gold `.n64` file above, PowerShell can calculate a file hash with `Get-FileHash -Algorithm SHA1 -LiteralPath <file>`. Other supported Gold byte orders have a different physical file hash but must match the normalized cartridge hash after conversion. ZIP container hashes are not used to identify the game revision.

</details>

ROMs, disks and the prepared library are not distributed with the project.

## Controls

| View | Action |
| --- | --- |
| KI Viewer | **Ctrl+O** opens a game file. Drop a file or folder to open it. |
| Character sheet | Mouse wheel: zoom; middle/right drag: pan; right-click: export menu |
| Animation list | Click or **↑ / ↓**: select and play |
| KI / KI2 stage | Left drag: scroll; **Home / End**: ends; **← / →**: smaller steps |
| Supported KI vertical views | **↑ / ↓** or vertical left drag: change height |
| Gold stage / GLB viewer | Left drag: orbit; middle/right drag: pan; wheel: dolly |
| Audio library | Double-click a track: play |
| GLB viewer | **Ctrl+O**: open; **Space**: play/pause |

## Requirements

- **KI Viewer:** Windows x64 and .NET Framework 4.x. Gold's stage renderer needs an OpenGL-capable graphics driver.
- **GLB Viewer:** a modern browser with WebGL 2. The optional launcher is for Windows.
- **Characters and animations** require your supported original game files. The Windows package includes the arcade CHD reader.
- **Other categories** require a locally prepared library. The separate import tools use Python and Pillow.

## Build from source

Use the [1.1 source ZIP](https://github.com/luispaolino/KI-Viewer/releases/download/v1.1.0/KI-Viewer-1.1-source.zip) or check out [v1.1.0](https://github.com/luispaolino/KI-Viewer/tree/v1.1.0) to build this release. The default branch still contains the 1.0 application code.

```powershell
./build.ps1
```

This builds both Windows launchers and copies the prebuilt offline GLB viewer. A normal build does not need Node or game files.

For direct arcade loading, copy `runtime/ki_chd.dll` from the 1.1 Windows package into `dist/runtime/` or run `sh tools/build_chd.sh` with MinGW-w64, then rerun `./build.ps1`. See the [native build instructions](https://github.com/luispaolino/KI-Viewer/blob/v1.1.0/docs/source-package.md). Gold's cartridge reader is built into the viewer.

To change and rebuild the browser viewer:

```powershell
npm install --prefix glb-viewer
npm run build --prefix glb-viewer
```

See [source setup, tests and packaging](https://github.com/luispaolino/KI-Viewer/blob/v1.1.0/docs/source-package.md) for the native stage runtimes, asset preparation and release commands. The longer [usage and technical reference](https://github.com/luispaolino/KI-Viewer/blob/v1.1.0/docs/usage.md) retains the detailed export, coverage and rebuilding notes.

## Release notes

**Version 1.1** adds direct character browsing from game files, drag and drop, and remembered arcade file pairs. See [release notes](https://github.com/luispaolino/KI-Viewer/blob/v1.1.0/docs/release-notes.md) for package contents and current limits.

## Credits and feedback

**Developed by RatonMalo.**

The arcade stage runtime builds on UltraCombo. Gold uses the ParaLLEl N64 libretro core; the standalone GLB viewer uses Three.js. DCS Explorer and Pillow support local asset preparation. Component sources and license notices are listed in [THIRD_PARTY.md](https://github.com/luispaolino/KI-Viewer/blob/v1.1.0/THIRD_PARTY.md).

Found a missing graphic or a preview problem? [Open an issue](https://github.com/luispaolino/KI-Viewer/issues) with the game, asset name, steps to reproduce and a screenshot.
