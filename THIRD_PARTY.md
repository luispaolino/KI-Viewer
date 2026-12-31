# Third-party components

Game ROMs, disk images, exported asset collections, audio, save states and the
prepared asset library remain private local inputs and generated data. The
source package includes three reviewed README illustrations: a promotional
thumbnail and two interface screenshots. Original game content shown in those
illustrations is not covered by the component licenses below.

| Component | Included material | License / notices |
| --- | --- | --- |
| [libchdr](https://github.com/rtissera/libchdr/tree/72db197125ab29f1ef3bec4066884ec0e10851c8) | Read-only arcade disk support in `ki_chd.dll`. The build script fetches a pinned source archive. | [libchdr and bundled codec notices](third-party/libchdr/NOTICE.txt) |
| [UltraCombo](https://github.com/thefixinhixon/UltraCombo) | Arcade interpreter/device source snapshot, including KI Viewer hooks | [MIT license](third-party/ultracombo/LICENSE) and [snapshot notes](third-party/ultracombo/README.viewer.md) |
| [ParaLLEl N64](https://github.com/libretro/parallel-n64/tree/9846ba3) | Notices for the separately supplied Gold runtime; no DLL in source export | [Runtime source/version notice](third-party/parallel-n64/NOTICE.txt) and component license texts in the same directory |
| [DCS Explorer](https://github.com/mjrgh/DCSExplorer) | KI sound-ROM label patch; decoder executable is local only | [BSD 3-Clause notice](third-party/dcsexplorer/DCSExplorer-LICENSE.txt) and [patch](third-party/dcsexplorer/dcsexplorer-ki.patch) |
| [Three.js](https://github.com/mrdoob/three.js) | Pinned dependency and code in the standalone offline GLB viewer bundle | [MIT license](glb-viewer/THREE-LICENSE.txt) |
| [esbuild](https://github.com/evanw/esbuild) | Build-time npm dependency, not vendored | Upstream MIT license in the installed package |
| [Playwright](https://github.com/microsoft/playwright) | Browser-test npm dependency, not vendored | Upstream Apache-2.0 license in the installed package |
| [Pillow](https://python-pillow.github.io/) | Python importer dependency, not vendored | Upstream license in the installed package |

KI Viewer's headless arcade runner is `native/arcade.c`. Viewer-specific changes
to the UltraCombo snapshot are described in its snapshot notes. All supplied
upstream copyright and license notices are retained.

The source-only GLB viewer uses the authored SVG cube in `glb-viewer/icon.svg`.
The title-sprite Windows icon can be generated locally as `Game/KIViewer.ico`;
it is excluded from Git and the source package.
