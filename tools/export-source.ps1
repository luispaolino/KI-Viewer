param(
    [string]$Destination = '',
    [switch]$VerifyOnly
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot)).TrimEnd('\', '/')
if (-not $Destination) { $Destination = Join-Path $root 'release/KI-Viewer-1.0-source.zip' }

# Use a source allowlist rather than copying the working directory. This also
# protects a manual ZIP upload, for which .gitignore alone has no effect.
$rules = @{
    'src' = @('.cs')
    'native' = @('.c', '.h')
    'docs' = @('.md', '.txt')
    'tools' = @('.py', '.ps1', '.sh', '.cjs', '.json', '.cs')
    'third-party' = @('.c', '.h', '.md', '.txt', '.patch')
    'glb-viewer' = @('.js', '.css', '.json', '.html', '.txt', '.svg')
}
$files = New-Object 'System.Collections.Generic.List[System.IO.FileInfo]'
$readmeImages = @('docs/images/ki-viewer-banner.jpg', 'docs/images/ki-viewer-preview.png', 'docs/images/glb-viewer-preview.png')
foreach ($name in @('.gitignore', '.gitattributes', 'README.md', 'build.ps1', 'requirements.txt', 'THIRD_PARTY.md', 'LICENSE')) {
    $path = Join-Path $root $name
    if (Test-Path -LiteralPath $path -PathType Leaf) { $files.Add((Get-Item -LiteralPath $path)) }
}
foreach ($name in $readmeImages) { $files.Add((Get-Item -LiteralPath (Join-Path $root $name))) }
foreach ($name in $rules.Keys) {
    $pending = New-Object 'System.Collections.Generic.Stack[System.IO.DirectoryInfo]'
    $pending.Push((Get-Item -LiteralPath (Join-Path $root $name)))
    while ($pending.Count) {
        $directory = $pending.Pop()
        foreach ($item in $directory.GetFileSystemInfos()) {
            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Linked content is not allowed in the source package: $($item.FullName)" }
            if ($item -is [IO.DirectoryInfo]) {
                if (@('node_modules', '__pycache__', 'bin', 'obj', '.git', '.venv') -notcontains $item.Name) { $pending.Push($item) }
            } elseif ($rules[$name] -contains $item.Extension.ToLowerInvariant() -or @('LICENSE', 'COPYING', 'NOTICE') -contains $item.Name) {
                $files.Add($item)
            }
        }
    }
}
$ordered = @($files | Sort-Object FullName)
$manifest = New-Object 'System.Collections.Generic.List[string]'
$total = 0L
foreach ($file in $ordered) {
    if ($file.Length -gt 5MB) { throw "Unexpected large source file: $($file.FullName)" }
    $relative = $file.FullName.Substring($root.Length + 1).Replace('\', '/')
    $header = New-Object byte[] 8
    $stream = $file.OpenRead()
    try { $null = $stream.Read($header, 0, 8) } finally { $stream.Dispose() }
    $magic = [BitConverter]::ToString($header)
    if ($magic -match '^(4D-5A|50-4B|4D-43-6F-6D-70-72-48-44|80-37-12-40|37-80-40-12|40-12-37-80|00-00-01-00)' -or
        ($magic -match '^(89-50-4E-47|FF-D8-FF)' -and $readmeImages -notcontains $relative)) {
        throw "A binary, archive or game image was found under a source filename: $($file.FullName)"
    }
    $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $manifest.Add("$hash  $relative")
    $total += $file.Length
}
Write-Output ("Verified {0} source files ({1:N2} MiB); ROMs, game assets, binaries and local dependencies are excluded." -f $ordered.Count, ($total / 1MB))
if ($VerifyOnly) { return }

$destinationPath = [IO.Path]::GetFullPath($Destination)
if ([IO.Path]::GetExtension($destinationPath) -ne '.zip') { throw 'The source package destination must end in .zip.' }
$parent = [IO.Path]::GetDirectoryName($destinationPath)
New-Item -ItemType Directory -Path $parent -Force | Out-Null
$temp = Join-Path $parent ([Guid]::NewGuid().ToString('N') + '.tmp')
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
try {
    $stream = [IO.File]::Create($temp)
    try {
        $zip = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
        try {
            foreach ($file in $ordered) {
                $relative = $file.FullName.Substring($root.Length + 1).Replace('\', '/')
                $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $relative, [IO.Compression.CompressionLevel]::Optimal)
            }
            $entry = $zip.CreateEntry('SOURCE-MANIFEST.sha256')
            $writer = New-Object IO.StreamWriter($entry.Open(), (New-Object Text.UTF8Encoding($false)))
            try { foreach ($line in $manifest) { $writer.WriteLine($line) } } finally { $writer.Dispose() }
        } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }
    if ([IO.File]::Exists($destinationPath)) { [IO.File]::Replace($temp, $destinationPath, [NullString]::Value) }
    else { [IO.File]::Move($temp, $destinationPath) }
} finally { if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) } }
Write-Output "Created $destinationPath"
