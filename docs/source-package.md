# Source package and local files

The GitHub source tree consists of `src/`, `native/`, `tools/`, `docs/`,
`glb-viewer/`, `third-party/`, and the root build/dependency/documentation files.
Third-party license texts remain with their components. The project's own
license has not been assigned by this cleanup.

## Build a clean checkout

On 64-bit Windows with .NET Framework 4.x and PowerShell, run:

```powershell
./build.ps1
```

This builds `dist/KIViewer.exe` and `dist/GLBViewer.exe` and copies the prebuilt
offline GLB viewer HTML. No ROM, original icon, Node installation, or prepared
library is needed to compile. The GLB viewer can open exported models without
game files.

Gold character browsing is built in. For direct KI and KI2 character browsing,
copy `runtime/ki_chd.dll` from the Windows package into `dist/runtime/` or run
the following in a shell with MinGW-w64, curl, tar and sha256sum, such as WSL.

```sh
sh tools/build_chd.sh
```

The script downloads the pinned libchdr source into `work/`, checks its SHA-256
and builds the x64 DLL. Run `./build.ps1` again to copy the runtime notice.
Users of the Windows ZIP only need to extract it in full.

Stages, videos, audio and other graphics require a local `library/` prepared
from the supported game revisions. See the [import commands](usage.md#rebuild).
Some captured arcade menus, videos, and live-stage preparation paths also need
locally generated traces/checkpoints. Those private preparation inputs are not
part of the source package.

Install Pillow for the Python importers with `python -m pip install -r requirements.txt`.
Supply `chdman`, DCS Explorer, and the Gold libretro runtime
separately when using the corresponding importers. The local DCS Explorer
default is `tools/bin/DCSExplorer.exe`; its label patch and license are in
`third-party/dcsexplorer/`. See `THIRD_PARTY.md` for component source references.

To rebuild the standalone GLB HTML after changing its source:

```powershell
npm install --prefix glb-viewer
npm run build --prefix glb-viewer
```

Node dependencies stay in the ignored `glb-viewer/node_modules/` directory.

## Keep private files local

The following directories are deliberately excluded from Git and source ZIPs:

- `Game/`: original ROMs/CHDs and the optional title-sprite Windows icon.
- `library/`: decoded sprites, music, videos, stage ROM copies and checkpoints.
- `work/`: raw disks, preparation inputs, generated captures and test results.
- `dist/`: compiled viewers, runtime DLLs and copied notices.
- `tools/bin/`: local preparation executables.
- `release/`, `output/`, and `Exports/`: source archives and generated media.
- `node_modules/` and Python caches: installed dependencies and bytecode.

Both launchers use `Game/KIViewer.ico` when it exists. To keep the original
icon when packaging from a clean checkout, point the build at your local copy.

```powershell
./tools/package-release.ps1 -IconPath 'D:\My games\KIViewer.ico'
```

The same option works with `./build.ps1`. The compiler embeds the icon in the
executables. The ICO file stays outside Git and the source ZIP. Without an
icon the build uses the Windows default and the packaging script warns you.

## Export and verify the source

```powershell
./tools/export-source.ps1 -VerifyOnly
./tools/export-source.ps1
```

The second command writes `release/KI-Viewer-1.1-source.zip`. It includes only
allowlisted source/document files, three reviewed README illustrations and the
standalone GLB HTML without embedded title-sprite branding, plus a
`SOURCE-MANIFEST.sha256` entry. It rejects unexpected binary headers, linked
content and large files. This protects a manual upload as well as Git usage.
Do not upload the working directory as an unfiltered ZIP: Git ignore rules
do not apply to a file-browser upload.

## Prepare the downloadable viewers

With the CHD reader and both stage runtime DLLs in `dist/runtime/`, run:

```powershell
./tools/package-release.ps1
```

This builds both Windows launchers, creates the Windows viewer ZIP and the
standalone GLB viewer ZIP, refreshes the source ZIP and writes
`release/SHA256SUMS.txt`. The Windows ZIP includes **KIViewer.exe**,
**GLBViewer.exe**, **GLBViewer.html**, the CHD reader, both stage runtime DLLs, instructions and
component notices. The standalone GLB ZIP contains its HTML, optional Windows
launcher, instructions and Three.js notice, without game/runtime inputs.

Upload the three ZIPs and `SHA256SUMS.txt` as assets of a GitHub Release at
`https://github.com/luispaolino/KI-Viewer/releases`. The README download links
use those exact asset names. Packaging creates local files only; it does not
create a tag, push source or publish a GitHub Release.

The three images under `docs/images/` are deliberately allowed through Git
and the source packager for the README. Other game media, ROMs and decoded
asset collections stay excluded. The complete GLB source and prebuilt HTML
are included in every source export under `glb-viewer/`.

With the original games in `Game/` and the CHD reader, run
`./tools/test-ui.ps1 -Check GameFile` to check direct file loading without a library.
With a prepared local library and runtime DLLs, `./build.ps1 -Test` runs the
viewer smoke test. `./tools/test-ui.ps1` runs the retained camera, expansion,
ROM-folder and stage-music UI checks. Their generated reports stay in `work/`.
