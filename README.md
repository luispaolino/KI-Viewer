# KI Viewer

<p align="center">
  <a href="https://youtu.be/SRAsWpbUQXw"><img src="docs/images/ki-viewer-banner.jpg" width="920" alt="KI Viewer 1.0 — Killer Instinct, Killer Instinct 2 and Killer Instinct Gold"></a>
</p>

<p align="center">
  <strong>Take an ULTRA close look at the art behind the combos.</strong><br>
  Sprites, animations, stages, videos, UI and music from your original games.
</p>

<p align="center">
  <a href="https://github.com/luispaolino/KI-Viewer/releases"><img src="https://img.shields.io/badge/Download-Windows_x64-31a9d6?style=for-the-badge&amp;logo=windows11&amp;logoColor=white" alt="Download for Windows x64"></a>
  <img src="https://img.shields.io/badge/Version-1.0-e9b64b?style=for-the-badge" alt="Version 1.0">
  <a href="#included-glb-viewer"><img src="https://img.shields.io/badge/GLB_Viewer-Included-68ccae?style=for-the-badge" alt="Standalone GLB viewer included"></a>
</p>

<p align="center">
  <a href="#downloads"><strong>Downloads</strong></a> &middot;
  <a href="https://youtu.be/SRAsWpbUQXw"><strong>Watch the video</strong></a> &middot;
  <a href="#features">Features</a> &middot;
  <a href="#quick-start">Quick start</a> &middot;
  <a href="#included-glb-viewer">GLB viewer</a> &middot;
  <a href="https://github.com/luispaolino/KI-Viewer/issues">Feedback</a>
</p>

**KI Viewer** is a Windows asset browser for **Killer Instinct**, **Killer Instinct 2** and **Killer Instinct Gold**, developed by **RatonMalo**. Browse character sheets, play animations, explore stages, listen to their music and export your favorite graphics. A separate offline **GLB Viewer** is included for inspecting exported models and animations.

## Preview

<p align="center">
  <img src="docs/images/ki-viewer-preview.png" width="1000" alt="KI Viewer showing Jago's sprite sheet, animation list, export controls and games-folder settings">
</p>

<p align="center">
  <a href="https://youtu.be/SRAsWpbUQXw"><strong>Watch the KI Viewer introduction on YouTube</strong></a>
</p>

## Downloads

Get the packages from [GitHub Releases](https://github.com/luispaolino/KI-Viewer/releases).

| Package | Includes |
| --- | --- |
| [KI Viewer — Windows x64](https://github.com/luispaolino/KI-Viewer/releases/latest/download/KI-Viewer-1.0-Windows-x64.zip) | KI Viewer, the GLB viewer, stage runtime DLLs and third-party notices |
| [Standalone GLB Viewer](https://github.com/luispaolino/KI-Viewer/releases/latest/download/KI-GLB-Viewer-1.0.zip) | Offline HTML viewer, optional Windows launcher and Three.js license; no game files needed |
| [Source code](https://github.com/luispaolino/KI-Viewer/releases/latest/download/KI-Viewer-1.0-source.zip) | Viewer and importer source, prebuilt GLB HTML, documentation and third-party source/notices |

**The Windows package includes both viewers.** You do not need the standalone GLB download as well. SHA-256 checksums accompany the release packages.

ROMs, CHDs, extracted game libraries and stage checkpoints are not included. The screenshots above are documentation previews.

## Quick start

1. Extract the **KI Viewer — Windows x64** ZIP into its own folder. Keep the executables, `GLBViewer.html` and `runtime/` together.
2. Prepare your local asset library from your own supported games using the [asset setup instructions](docs/usage.md#rebuild). Put `library/` beside `KIViewer.exe`, or launch with `KIViewer.exe --library <folder>`.
3. Run **KIViewer.exe**. In **Inspector → Settings → Choose games folder...**, choose the folder containing your ROMs. The viewer remembers this location.
4. Choose a game and an asset category above **Library**, then select an entry to explore it.

The folder picker detects which games are available; **it does not extract the asset library automatically**. Some capture-based preparation steps require local traces or checkpoints. See the [build and preparation notes](docs/source-package.md) before setting up a fresh checkout.

For the standalone GLB viewer, open **GLBViewer.html** in a modern browser or run **GLBViewer.exe** on Windows, then drop a `.glb` into the viewer. It runs locally without ROMs, an asset library or a server.

## Features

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

KI and KI2 stage artwork is pre-rendered raster scenery, so it does not export as original 3D geometry. Gold GLB exports retain a sampled animation; the sky and some rendering effects can look different after free-camera rotation. See [Gold stage details](docs/gold-stages.md).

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

Arcade preparation uses the supported KI/KI2 boot and disk revisions. Gold uses **USA Rev B**, including `.z64`, `.v64` and `.n64` byte orders or a ZIP containing the ROM. [Source layouts and import commands](docs/usage.md#rebuild) describe the expected files.

## Controls

| View | Action |
| --- | --- |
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
- **Game browsing:** your supported original ROMs/disks and a locally prepared asset library.
- Python, Pillow and the preparation tools are needed for importing assets, not for opening an already prepared library.

## Build from source

```powershell
./build.ps1
```

This builds both Windows launchers and copies the prebuilt offline GLB viewer. A normal build does not need Node or game files.

To change and rebuild the browser viewer:

```powershell
npm install --prefix glb-viewer
npm run build --prefix glb-viewer
```

See [source setup, tests and packaging](docs/source-package.md) for the native stage runtimes, asset preparation and release commands. The longer [usage and technical reference](docs/usage.md) retains the detailed export, coverage and rebuilding notes.

## Release notes

**Version 1.0** includes all three game libraries, sprite and animation exports, stage camera controls, stage BGM, the games-folder picker, Gold GLB export and the standalone offline GLB viewer. See [release notes](docs/release-notes.md) for package contents and current limits.

## Credits and feedback

**Developed by RatonMalo.**

The arcade stage runtime builds on UltraCombo. Gold uses the ParaLLEl N64 libretro core; the standalone GLB viewer uses Three.js. DCS Explorer and Pillow support local asset preparation. Component sources and license notices are listed in [THIRD_PARTY.md](THIRD_PARTY.md).

Found a missing graphic or a preview problem? [Open an issue](https://github.com/luispaolino/KI-Viewer/issues) with the game, asset name, steps to reproduce and a screenshot.
