param(
    [ValidateSet('Camera', 'StageFeatures', 'GamesFolder', 'GameFile', 'StageMusic')]
    [string[]]$Check = @('Camera', 'StageFeatures', 'GamesFolder', 'GameFile', 'StageMusic')
)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$sources = Get-ChildItem src -Filter '*.cs' | ForEach-Object FullName
$iconArgs = @()
if (Test-Path -LiteralPath 'Game/KIViewer.ico' -PathType Leaf) { $iconArgs = @('/win32icon:Game/KIViewer.ico') }
$shared = Join-Path $PSScriptRoot 'tests/UiStageWait.cs'
$tests = @{
    Camera = @('arcade-camera-ui-check.cs', 'ArcadeCameraUiCheck')
    StageFeatures = @('arcade-stage-features-ui.cs', 'ArcadeStageFeaturesUiCheck')
    GamesFolder = @('games-folder-check.cs', 'GamesFolderCheck')
    GameFile = @('game-file-check.cs', 'GameFileCheck')
    StageMusic = @('stage-music-ui-check.cs', 'StageMusicUiCheck')
}
New-Item -ItemType Directory -Path dist -Force | Out-Null
foreach ($name in $Check) {
    $test = $tests[$name]
    $probe = Join-Path $PSScriptRoot (Join-Path 'tests' $test[0])
    $output = Join-Path (Join-Path (Get-Location).Path 'dist') ($test[1] + '.exe')
    & $compiler /nologo /optimize+ /target:winexe /platform:x64 "/main:$($test[1])" "/out:$output" @iconArgs /reference:System.Windows.Forms.dll,System.Drawing.dll,System.Web.Extensions.dll,System.IO.Compression.dll,System.IO.Compression.FileSystem.dll $sources $shared $probe
    if ($LASTEXITCODE) { throw "Compilation failed for $name" }
    $process = Start-Process -FilePath $output -WindowStyle Hidden -PassThru -Wait
    if ($process.ExitCode) { throw "$name UI check failed. Reports are under work/." }
    Write-Output "$name UI check passed."
}
