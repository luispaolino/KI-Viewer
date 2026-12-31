param([switch]$SkipBuild, [string]$IconPath)
$ErrorActionPreference = 'Stop'
if ($IconPath) {
    if ($SkipBuild) { throw 'Embedding an icon requires a rebuild. Omit -SkipBuild.' }
    $IconPath = (Resolve-Path -LiteralPath $IconPath).Path
    if (!(Test-Path -LiteralPath $IconPath -PathType Leaf)) { throw 'Choose an .ico file for -IconPath.' }
}
$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
Set-Location $root
if (-not $SkipBuild) {
    if (!$IconPath -and !(Test-Path -LiteralPath 'Game/KIViewer.ico' -PathType Leaf)) {
        Write-Warning 'Both launchers will use the default Windows icon. Supply -IconPath to include the KI Viewer icon.'
    }
    & (Join-Path $root 'build.ps1') -IconPath $IconPath
}

$release = Join-Path $root 'release'
New-Item -ItemType Directory -Path $release -Force | Out-Null
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

function New-FileEntry([string]$relative, [string]$source) {
    $file = Get-Item -LiteralPath $source
    if ($file.PSIsContainer) { throw "Expected a file: $source" }
    [PSCustomObject]@{Name=$relative; Source=$file.FullName; Text=$null}
}
function New-TextEntry([string]$name, [string]$text) {
    [PSCustomObject]@{Name=$name; Source=$null; Text=$text}
}
function Write-Package([string]$name, [object[]]$entries) {
    $destination = Join-Path $release $name
    $temp = Join-Path $release ([Guid]::NewGuid().ToString('N') + '.tmp')
    $manifest = New-Object 'System.Collections.Generic.List[string]'
    $encoding = New-Object Text.UTF8Encoding($false)
    try {
        $stream = [IO.File]::Create($temp)
        try {
            $zip = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
            try {
                foreach ($item in $entries) {
                    if ($item.Name -match '(^|/)(Game|library|work|node_modules|__pycache__)/|\.(chd|raw|rom|z64|v64|n64|state|glb|wav|mp4|png|jpg|ico|zip)$') {
                        throw "Game or generated media path in release package: $($item.Name)"
                    }
                    if ($item.Source) {
                        $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $item.Source, $item.Name, [IO.Compression.CompressionLevel]::Optimal)
                        $digest = (Get-FileHash -LiteralPath $item.Source -Algorithm SHA256).Hash.ToLowerInvariant()
                    } else {
                        $entry = $zip.CreateEntry($item.Name)
                        $bytes = $encoding.GetBytes($item.Text)
                        $output = $entry.Open()
                        try { $output.Write($bytes, 0, $bytes.Length) } finally { $output.Dispose() }
                        $sha = [Security.Cryptography.SHA256]::Create()
                        try { $digest = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '').ToLowerInvariant() } finally { $sha.Dispose() }
                    }
                    $manifest.Add("$digest  $($item.Name)")
                }
                $entry = $zip.CreateEntry('FILE-MANIFEST.sha256')
                $writer = New-Object IO.StreamWriter($entry.Open(), $encoding)
                try { foreach ($line in $manifest) { $writer.WriteLine($line) } } finally { $writer.Dispose() }
            } finally { $zip.Dispose() }
        } finally { $stream.Dispose() }
        if ([IO.File]::Exists($destination)) { [IO.File]::Replace($temp, $destination, [NullString]::Value) }
        else { [IO.File]::Move($temp, $destination) }
    } finally { if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) } }
    Write-Output "Created $destination"
}

# Keep the pinned Gold core and its corresponding source/license notice paired.
$core = Join-Path $root 'dist/runtime/parallel_n64_libretro.dll'
$notice = Get-Content -LiteralPath (Join-Path $root 'third-party/parallel-n64/NOTICE.txt') -Raw
$expectedCore = [regex]::Match($notice, 'SHA256:\s*([a-fA-F0-9]{64})').Groups[1].Value
if (-not $expectedCore -or (Get-FileHash -LiteralPath $core -Algorithm SHA256).Hash -ne $expectedCore) {
    throw 'The Gold runtime does not match its pinned source/version notice.'
}
foreach ($name in @('KIViewer.exe', 'GLBViewer.exe')) {
    $version = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $root (Join-Path 'dist' $name))).FileVersion
    if ($version -ne '1.1.0.0') { throw "Unexpected application version for $name : $version" }
}
if ((Get-FileHash -LiteralPath 'dist/GLBViewer.html').Hash -ne (Get-FileHash -LiteralPath 'glb-viewer/GLBViewer.html').Hash) {
    throw 'The copied GLB viewer is stale. Run build.ps1 before packaging.'
}

$playerInstructions = @'
KI Viewer 1.1 - Developed by RatonMalo
https://github.com/luispaolino/KI-Viewer

THIS PACKAGE INCLUDES BOTH VIEWERS
KIViewer.exe: KI / KI2 / KI Gold asset browser.
GLBViewer.exe + GLBViewer.html: standalone offline GLB viewer.
Keep the executables, HTML and runtime folder together.

KI ASSET BROWSER
Run KIViewer.exe and click Open game file, press Ctrl+O or drop a game file.
KI requires kinst.zip (boot v1.5d) and kinst.chd.
KI2 requires kinst2.zip (boot v1.4) and kinst2.chd.
Open either file and select its partner if prompted. Keep runtime/ki_chd.dll.
Gold accepts a USA Rev B .z64, .n64, .v64 or ZIP containing the cartridge.
Choose Characters to browse and export sprites and animations immediately.
For multiple games, use Inspector > Settings > Choose games folder.

For stages, videos, audio and other graphics, put a prepared library/ beside
KIViewer.exe or use --library <folder>. Click Reload library after preparation.
https://github.com/luispaolino/KI-Viewer/blob/v1.1/docs/usage.md#rebuild
Some capture paths need local preparation checkpoints/traces.

GLB VIEWER
Run GLBViewer.exe on Windows or open GLBViewer.html in a WebGL 2 browser.
Drop a .glb into the page or choose Open GLB. This viewer needs no game files,
asset library, runtime DLLs or server. Your model stays on your computer.

ROMs, disks, game libraries, stage states and sample GLBs are not included.
The runtime notices include their component licenses and source references.
'@
$glbInstructions = @'
KI GLB Viewer 1.1 - Developed by RatonMalo
https://github.com/luispaolino/KI-Viewer

Open GLBViewer.html in a modern browser with WebGL 2, or run GLBViewer.exe
on Windows. Keep the HTML next to the Windows launcher.
Drop a .glb onto the page, choose Open GLB, or press Ctrl+O.
Left drag orbits; middle/right drag pans; the wheel zooms.
The left list selects animations. Space plays/pauses; use the timeline to scrub.
The inspector controls resolution, camera, lighting, wireframe and textures.

This standalone viewer runs offline. It does not upload your files, and it
needs no game ROMs, asset library, runtime DLLs, installation or local server.
Ordinary embedded PNG/JPEG textures are supported. Optional Draco, Meshopt and
KTX2 decoder packages are not included. No sample game models are included.
Three.js license: THREE-LICENSE.txt.
'@

$windows = New-Object 'System.Collections.Generic.List[object]'
foreach ($name in @('KIViewer.exe', 'GLBViewer.exe', 'GLBViewer.html', 'runtime/ki_chd.dll', 'runtime/ki_arcade.dll', 'runtime/parallel_n64_libretro.dll')) {
    $windows.Add((New-FileEntry $name (Join-Path $root (Join-Path 'dist' $name))))
}
if (!(Test-Path -LiteralPath 'dist/runtime/licenses/libchdr-NOTICE.txt')) { throw 'Run build.ps1 to copy the CHD runtime notice.' }
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $root 'dist/runtime/licenses') -Recurse -File) {
    if ($file.Extension -ne '.txt' -and $file.Name -ne 'LICENSE') { throw "Unexpected runtime notice: $($file.Name)" }
    $relative = $file.FullName.Substring((Join-Path $root 'dist').Length + 1).Replace('\', '/')
    $windows.Add((New-FileEntry $relative $file.FullName))
}
$windows.Add((New-TextEntry 'README.txt' $playerInstructions))
$windows.Add((New-FileEntry 'RELEASE_NOTES.md' (Join-Path $root 'docs/release-notes.md')))
$windows.Add((New-FileEntry 'THIRD_PARTY.md' (Join-Path $root 'THIRD_PARTY.md')))
Write-Package 'KI-Viewer-1.1-Windows-x64.zip' $windows.ToArray()

$standalone = @(
    (New-FileEntry 'GLBViewer.exe' (Join-Path $root 'dist/GLBViewer.exe')),
    (New-FileEntry 'GLBViewer.html' (Join-Path $root 'glb-viewer/GLBViewer.html')),
    (New-FileEntry 'THREE-LICENSE.txt' (Join-Path $root 'glb-viewer/THREE-LICENSE.txt')),
    (New-TextEntry 'README.txt' $glbInstructions)
)
Write-Package 'KI-GLB-Viewer-1.1.zip' $standalone
& (Join-Path $PSScriptRoot 'export-source.ps1')
$checksums = foreach ($name in @('KI-Viewer-1.1-Windows-x64.zip', 'KI-GLB-Viewer-1.1.zip', 'KI-Viewer-1.1-source.zip')) {
    $hash = (Get-FileHash -LiteralPath (Join-Path $release $name) -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name"
}
[IO.File]::WriteAllLines((Join-Path $release 'SHA256SUMS.txt'), $checksums, (New-Object Text.UTF8Encoding($false)))
Write-Output 'Release packages and SHA256SUMS.txt are ready under release/.'
