param(
    [string]$Python = 'python',
    [string]$Chdman = 'chdman',
    [string]$Decoder = (Join-Path $PSScriptRoot 'bin/DCSExplorer.exe'),
    [string]$GoldCore = '',
    [ValidateSet('kinst', 'kinst2', 'kigold')]
    [string[]]$Set = @('kinst', 'kinst2', 'kigold')
)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)
New-Item -ItemType Directory work -Force | Out-Null

function Invoke-Importer {
    & $Python @args
    if ($LASTEXITCODE) { throw "Import failed ($LASTEXITCODE)" }
}

foreach ($game in $Set) {
    if ($game -eq 'kigold') {
        Invoke-Importer tools/import_gold.py
        Invoke-Importer tools/import_gold_media.py
        if ($GoldCore) {
            Invoke-Importer tools/capture_gold.py --core $GoldCore
            Invoke-Importer tools/import_gold_stages.py --core $GoldCore
        }
        continue
    }
    $disk = @("Game/$game/$game.chd", "Game/$game.chd") | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $disk) { throw "Place the arcade hard disk at Game/$game/$game.chd" }

    $info = (& $Chdman info -i $disk | Out-String)
    if ($LASTEXITCODE) { throw "Could not open $disk" }
    $sha = if ($game -eq 'kinst') { '81d833236e994528d1482979261401b198d1ca53' } else { 'e7c9291b4648eae0012ea0cc230731ed4987d1d5' }
    if ($info -notmatch "(?m)^SHA1:\s+$sha\s*$") { throw "Unsupported disk revision in $disk" }

    $raw = "work/$game.raw"
    & $Chdman extractraw -i $disk -o $raw -f
    if ($LASTEXITCODE) { throw "Could not extract $disk" }

    Invoke-Importer tools/import_fighters.py $game $raw
    Invoke-Importer tools/import_pictures.py $game $raw
    Invoke-Importer tools/import_hud.py $game $raw
    Invoke-Importer tools/import_graphics.py $game $raw
    Invoke-Importer tools/import_selection.py $game $raw
    Invoke-Importer tools/import_audio.py --decoder $Decoder --set $game
}
