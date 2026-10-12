param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [Parameter(Mandatory)][string]$OutputPath,
    [string]$Version
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath $SourceRoot).Path
$manifest = Get-Content -LiteralPath (Join-Path $repo 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if (!$Version) { $Version = [string]$manifest.version_number }
if ($Version -notmatch '^\d+\.\d+\.\d+$' -or $Version -cne [string]$manifest.version_number) {
    throw 'README export version must match manifest.json.'
}
$source = Join-Path $repo 'README.md'
$output = [IO.Path]::GetFullPath($OutputPath)
if ($output.Equals([IO.Path]::GetFullPath($source), [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Export into a staging directory; never overwrite the repository README.'
}
$markdown = [IO.File]::ReadAllText($source, [Text.Encoding]::UTF8)
$pattern = 'src="(assets/readme/[A-Za-z0-9._-]+\.(?:png|jpg|svg))"'
$images = [regex]::Matches($markdown, $pattern)
if ($images.Count -ne 9 -or $markdown -match 'https://raw\.githubusercontent\.com/[^" ]+/assets/readme/') {
    throw 'Repository README must use nine relative preview image paths.'
}
foreach ($image in $images) {
    $relative = $image.Groups[1].Value
    if (!(Test-Path -LiteralPath (Join-Path $repo $relative) -PathType Leaf)) { throw "Missing README image: $relative" }
    $markdown = $markdown.Replace($image.Value,
        ('src="https://raw.githubusercontent.com/Auuueser/LC-Chinese-Project/v' + $Version + '/' + $relative + '"'))
}
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($output)) | Out-Null
[IO.File]::WriteAllText($output, $markdown, [Text.UTF8Encoding]::new($false))
Write-Host "PASS Thunderstore README export: version=$Version images=$($images.Count) output=$output"
