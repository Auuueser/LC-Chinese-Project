param(
    [switch]$SkipPrepare,
    [string]$DistDir,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'speech-native-utils.ps1')

if (!$SkipPrepare) {
    & (Join-Path $PSScriptRoot 'prepare-speech-payload.ps1')
}

$payload = Join-Path $repo 'assets\speech-payload'
$hashManifest = Join-Path $payload 'files.json'
if (!(Test-Path -LiteralPath $hashManifest -PathType Leaf)) {
    throw 'Prepare the complete offline speech payload first (missing assets/speech-payload/files.json).'
}

$sourceManifest = Join-Path $repo 'assets\speech-manifest.json'
if (!(Test-Path -LiteralPath $sourceManifest -PathType Leaf)) {
    throw 'Missing assets/speech-manifest.json.'
}

$speechSource = Get-Content -LiteralPath $sourceManifest -Raw -Encoding UTF8 | ConvertFrom-Json
$hashes = @(Assert-SpeechPayload $payload $speechSource -SourceRoot $repo)
if ((Get-FileHash -LiteralPath $sourceManifest -Algorithm SHA256).Hash -ne
    (Get-FileHash -LiteralPath (Join-Path $payload 'source-manifest.json') -Algorithm SHA256).Hash) {
    throw 'Speech payload provenance differs from assets/speech-manifest.json.'
}

$payloadNames = @((@($hashes.path) + @('files.json')) | Sort-Object)
$requiredRuntimeFiles = @(
    'V81SpeechWorker.exe',
    'onnxruntime.dll',
    'sherpa-onnx-c-api.dll',
    'models/model.int8.onnx',
    'models/tokens.txt'
)
foreach ($required in $requiredRuntimeFiles) {
    if ($required -notin $payloadNames) {
        throw "Speech payload is missing required runtime file: $required"
    }
}

# Verify SpeechPackManagerService.cs trusted SHA256 constants stay in sync with the packaged payload.
$managerPath = Join-Path $repo 'src\V81TestChn\Speech\SpeechPackManagerService.cs'
if (Test-Path -LiteralPath $managerPath -PathType Leaf) {
    $managerText = Get-Content -LiteralPath $managerPath -Raw -Encoding UTF8
    foreach ($entry in $hashes) {
        if ($entry.path -notin $requiredRuntimeFiles) { continue }
        $expectedPattern = [regex]::Escape($entry.path) + '",\s*' + [regex]::Escape([string]$entry.size) + 'L,\s*"' + [regex]::Escape([string]$entry.sha256) + '"'
        if ($managerText -notmatch $expectedPattern) {
            throw "SpeechPackManagerService.cs TrustedRequiredFiles hash/size is out of sync for $($entry.path) (size=$($entry.size), sha256=$($entry.sha256)). Update TrustedRequiredFiles before publishing."
        }
    }
}

$dist = if ($DistDir) { [IO.Path]::GetFullPath($DistDir) } else { Join-Path $repo 'dist' }
New-Item -ItemType Directory -Path $dist -Force | Out-Null

$archiveName = 'LC_Chinese_Project-SpeechPack-win-x64.zip'
$archive = Join-Path $dist $archiveName
if (Test-Path -LiteralPath $archive) {
    if ($Force) {
        Remove-Item -LiteralPath $archive -Force
    } else {
        throw "Refusing to overwrite an existing speech pack archive: $archive (pass -Force to overwrite)."
    }
}

$tempArchive = "$archive.tmp"
if (Test-Path -LiteralPath $tempArchive) {
    Remove-Item -LiteralPath $tempArchive -Force
}

$sourceFileMap = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
foreach ($relative in $payloadNames) {
    $fullSource = Resolve-SpeechChildPath $payload $relative
    if (!(Test-Path -LiteralPath $fullSource -PathType Leaf)) {
        throw "Missing speech payload file: $relative"
    }
    $entryName = 'speech/' + $relative.Replace('\', '/')
    $sourceFileMap.Add($entryName, $fullSource)
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
try {
    $zip = [IO.Compression.ZipFile]::Open($tempArchive, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($pair in $sourceFileMap.GetEnumerator()) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $zip,
                $pair.Value,
                $pair.Key,
                [IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    } finally {
        $zip.Dispose()
    }

    # Verified ZIP readback: validate entry paths, byte counts, and SHA256 digests directly from archive streams.
    $zip = [IO.Compression.ZipFile]::OpenRead($tempArchive)
    try {
        if ($zip.Entries.Count -ne $sourceFileMap.Count) {
            throw "Speech pack archive entry count mismatch: expected $($sourceFileMap.Count), got $($zip.Entries.Count)."
        }

        $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($entry in $zip.Entries) {
            if ($entry.FullName -match '(^|/)\.\.?(/|$)|^[A-Za-z]:|^/|\\' -or !$entry.FullName.StartsWith('speech/', [StringComparison]::Ordinal)) {
                throw "Unsafe or unexpected speech pack archive entry: $($entry.FullName)"
            }
            if (!$seen.Add($entry.FullName) -or !$sourceFileMap.ContainsKey($entry.FullName)) {
                throw "Unexpected or duplicate speech pack archive entry: $($entry.FullName)"
            }

            $stream = $entry.Open()
            $sha = [Security.Cryptography.SHA256]::Create()
            try {
                $digest = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '')
            } finally {
                $stream.Dispose()
                $sha.Dispose()
            }

            $original = $sourceFileMap[$entry.FullName]
            $expectedHash = (Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash
            $expectedLength = (Get-Item -LiteralPath $original).Length
            if ($digest -ne $expectedHash -or $entry.Length -ne $expectedLength) {
                throw "Speech pack archive readback mismatch: $($entry.FullName)"
            }
        }
    } finally {
        $zip.Dispose()
    }

    Move-Item -LiteralPath $tempArchive -Destination $archive -Force
} catch {
    if (Test-Path -LiteralPath $tempArchive) {
        Remove-Item -LiteralPath $tempArchive -Force -ErrorAction SilentlyContinue
    }
    throw
}

$archiveHash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
$checksumPath = Join-Path $dist 'SHA256SUMS-SpeechPack.txt'
[IO.File]::WriteAllText(
    $checksumPath,
    "$($archiveHash.ToLowerInvariant())  $archiveName`n",
    [Text.Encoding]::ASCII)

$archiveBytes = (Get-Item -LiteralPath $archive).Length
$evidence = [pscustomobject]@{
    archive = $archive
    checksum = $checksumPath
    archiveSha256 = $archiveHash
    archiveBytes = $archiveBytes
    archiveEntries = $sourceFileMap.Count
    speechAssets = $hashes.Count
    engine = [string]$speechSource.engine
    engineVersion = [string]$speechSource.engineVersion
    model = [string]$speechSource.model
    target = [string]$speechSource.target
}

Write-Host ("PASS speech-pack: {0} verified files ({1:N1} MiB); ZIP readback SHA256 verified -> {2}" -f $sourceFileMap.Count, ($archiveBytes / 1MB), $archive)
Write-Host "Release attachment target: tag 'speech-pack-v1', asset '$archiveName'"
$evidence
