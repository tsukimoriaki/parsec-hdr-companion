param(
    [string]$PublishedDirectory,
    [string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot
if (!$PublishedDirectory) { $PublishedDirectory = Join-Path $repository 'artifacts\win-x64' }
if (!$OutputPath) {
    $project = [xml][IO.File]::ReadAllText((Join-Path $repository 'src\ParsecHdrCompanion\ParsecHdrCompanion.csproj'))
    $version = $project.Project.PropertyGroup.Version
    $OutputPath = Join-Path $repository "artifacts\ParsecHdrCompanion-$version-win-x64.zip"
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$manifest = [ordered]@{}
foreach ($binary in 'ParsecHdrCompanion.exe', 'libSkiaSharp.dll', 'libHarfBuzzSharp.dll') {
    $manifest[$binary] = Join-Path $PublishedDirectory $binary
}
$manifest['QuickStart.md'] = Join-Path $repository 'docs\QuickStart.md'
$manifest['THIRD-PARTY-NOTICES.md'] = Join-Path $repository 'docs\THIRD-PARTY-NOTICES.md'
foreach ($license in (Get-ChildItem -LiteralPath (Join-Path $repository 'docs\licenses') -File | Sort-Object Name)) {
    $manifest["licenses/$($license.Name)"] = $license.FullName
}
foreach ($file in $manifest.Values) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing release file $file" }
}

$absoluteOutput = [IO.Path]::GetFullPath($OutputPath)
$null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($absoluteOutput))
$temporary = $absoluteOutput + '.' + [Guid]::NewGuid() + '.tmp'
try {
    $archive = [IO.Compression.ZipFile]::Open($temporary, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($item in $manifest.GetEnumerator()) {
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $archive, $item.Value, $item.Key, [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $archive.Dispose() }
    Move-Item -LiteralPath $temporary -Destination $absoluteOutput -Force
} finally {
    if ([IO.File]::Exists($temporary)) { [IO.File]::Delete($temporary) }
}

$hash = (Get-FileHash -LiteralPath $absoluteOutput -Algorithm SHA256).Hash.ToLowerInvariant()
$fileName = [IO.Path]::GetFileName($absoluteOutput)
[IO.File]::WriteAllText("$absoluteOutput.sha256", "$hash  $fileName`n")
Get-Item -LiteralPath $absoluteOutput, "$absoluteOutput.sha256"
