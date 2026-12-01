# KI Viewer 1.0

Developed by RatonMalo. Release packages are prepared for
[luispaolino/KI-Viewer](https://github.com/luispaolino/KI-Viewer/releases).

## Windows package

`KI-Viewer-1.0-Windows-x64.zip` includes:

- `KIViewer.exe`: the three-game asset browser.
- `GLBViewer.exe` and `GLBViewer.html`: the standalone offline GLB viewer.
- `runtime/ki_arcade.dll` and `runtime/parallel_n64_libretro.dll`: stage helpers.
- Runtime copyright/license notices, player instructions and SHA-256 manifest.

Sprites and animations export as PNG, GIF, single-row sheets and registered
frame ZIPs. The inspector includes the remembered games folder, resolution
settings and stage BGM. Native stage cameras expose off-screen scenery and
the two verified KI2 expansion states. Gold stages export textured GLB files
with baked lighting and sampled animation.

## Standalone GLB package

`KI-GLB-Viewer-1.0.zip` includes `GLBViewer.html`, its optional Windows launcher,
instructions and the Three.js license. Open the HTML in a modern browser with
WebGL 2, or use the launcher on Windows. It works without ROMs, runtime DLLs,
the asset library or a server. GLB files are read locally.

## Source package

`KI-Viewer-1.0-source.zip` includes both viewers' source, the self-contained GLB
HTML, import/build/test tools, documentation, reviewed README images and
third-party source/notices. It compiles without an original icon or game files.

## Setup and limits

The Windows asset browser needs your supported ROMs and a separately prepared
local `library/`. The games-folder picker detects availability but does not
extract that library. Some capture-based paths need private preparation
checkpoints/traces. See [source-package.md](source-package.md) and
[usage.md](usage.md#rebuild) for the current preparation workflow.

KI/KI2 stages use raster scenery; original 3D GLB export is available for Gold.
GLB exports record submitted geometry and animation, with baked lighting.
Some N64 rendering effects differ in glTF, and the sky does not reproduce
Gold's camera-dependent projection after free-camera rotation. Isolated menu
and unused-graphic extraction remains incomplete. Video previews are silent.

ROMs, disks, the decoded asset library, stage states, sample GLBs and user
exports are excluded from the downloads. `release/SHA256SUMS.txt` lists the
three ZIP checksums after packaging. Publishing those files as a GitHub Release
is separate from preparing them locally.
