param([switch]$Test, [switch]$TestStages, [switch]$TestStageGlb, [string]$IconPath)
$ErrorActionPreference = 'Stop'
if ($IconPath) { $IconPath = (Resolve-Path -LiteralPath $IconPath).Path }
Set-Location $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
New-Item -ItemType Directory dist -Force | Out-Null
$sources = Get-ChildItem src -Filter '*.cs' | ForEach-Object FullName
# The original title-sprite icon is generated locally from the user's game.
# A clean source checkout also builds successfully without it.
$iconArgs = @()
if (!$IconPath) { $IconPath = Join-Path $PSScriptRoot 'Game/KIViewer.ico' }
if (Test-Path -LiteralPath $IconPath -PathType Leaf) { $iconArgs = @("/win32icon:$IconPath") }
& $compiler /nologo /optimize+ /target:winexe /platform:x64 /main:KIViewer.Program /out:dist/KIViewer.exe @iconArgs /reference:System.Windows.Forms.dll,System.Drawing.dll,System.Web.Extensions.dll,System.IO.Compression.dll,System.IO.Compression.FileSystem.dll $sources
if ($LASTEXITCODE) { throw "Build failed ($LASTEXITCODE)" }
$glbLauncher = (Resolve-Path src/GlbViewer.cs).Path
$assemblyInfo = (Resolve-Path src/AssemblyInfo.cs).Path
& $compiler /nologo /optimize+ /target:winexe /platform:x64 /define:GLB_VIEWER /out:dist/GLBViewer.exe @iconArgs /reference:System.Windows.Forms.dll $glbLauncher $assemblyInfo
if ($LASTEXITCODE) { throw "GLB viewer launcher build failed ($LASTEXITCODE)" }
Copy-Item -LiteralPath glb-viewer/GLBViewer.html -Destination dist/GLBViewer.html -Force
New-Item -ItemType Directory dist/runtime/licenses -Force | Out-Null
Copy-Item -LiteralPath glb-viewer/THREE-LICENSE.txt -Destination dist/runtime/licenses/three-LICENSE.txt -Force
if (Test-Path -LiteralPath 'dist/runtime/ki_chd.dll') {
    Copy-Item -LiteralPath 'third-party/libchdr/NOTICE.txt' -Destination 'dist/runtime/licenses/libchdr-NOTICE.txt' -Force
}
if (Test-Path -LiteralPath 'dist/runtime/parallel_n64_libretro.dll') {
    New-Item -ItemType Directory 'dist/runtime/licenses' -Force | Out-Null
    Get-ChildItem -LiteralPath 'third-party/parallel-n64' -File | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination 'dist/runtime/licenses' -Force
    }
}
if (Test-Path -LiteralPath 'dist/runtime/ki_arcade.dll') {
    New-Item -ItemType Directory 'dist/runtime/licenses/ultracombo' -Force | Out-Null
    Copy-Item -LiteralPath 'third-party/ultracombo/LICENSE' -Destination 'dist/runtime/licenses/ultracombo/LICENSE' -Force
}
if ($Test) {
    $result = Start-Process -FilePath (Resolve-Path dist/KIViewer.exe) -ArgumentList '--self-test' -Wait -PassThru -WindowStyle Hidden
    if ($result.ExitCode) { throw "Self-test failed ($($result.ExitCode)). See work/self-test.txt." }
    Get-Content work/self-test.txt
}
if ($TestStages) {
    $result = Start-Process -FilePath (Resolve-Path dist/KIViewer.exe) -ArgumentList '--stage-self-test' -Wait -PassThru -WindowStyle Hidden
    if ($result.ExitCode) { throw "Stage test failed ($($result.ExitCode)). See work/stage-tests/results.txt." }
    Get-Content work/stage-tests/results.txt
}
if ($TestStageGlb) {
    $result = Start-Process -FilePath (Resolve-Path dist/KIViewer.exe) -ArgumentList '--stage-glb-test' -Wait -PassThru -WindowStyle Hidden
    if ($result.ExitCode) { throw "GLB stage test failed ($($result.ExitCode)). See work/stage-glb-tests/results.txt." }
    Get-Content work/stage-glb-tests/results.txt
}
