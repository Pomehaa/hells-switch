# Expand the offline resources into obj, where they won't show up in the gallery on GitHub.
# Only data belongs in these archives. The complete program logic lives in src.
param([Parameter(Mandatory=$true)][string]$Destination, [switch]$WithMotion)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$art = Join-Path $Destination 'CharacterAssets'
[void][IO.Directory]::CreateDirectory($art)
$checksums = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path $PSScriptRoot 'SHA256SUMS.txt')) {
    if ($line -cnotmatch '^([a-f0-9]{64})  (collection|motion-0[1-5]|welcome)\.zip$') { throw 'Invalid asset checksum entry.' }
    $checksums[$Matches[2]] = $Matches[1]
}
$packs = @('collection')
if ($WithMotion) { $packs += 1..5 | ForEach-Object { 'motion-0' + $_ } }
if ($WithMotion) { $packs += 'welcome' }
$seen = @{}
foreach ($pack in $packs) {
    $file = Join-Path $PSScriptRoot ($pack + '.zip')
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $checksums[$pack]) {
        throw "Archive checksum mismatch: $pack"
    }
    $archive = [IO.Compression.ZipFile]::OpenRead($file)
    try {
        foreach ($entry in $archive.Entries) {
            $name = $entry.FullName
            if ($name -cnotmatch '^(stage-text\.json|(Borough|Ramparts|Firmament|inferno|heaven|HellFloor|AngelFloor)\.png|(hell|angel)(0[1-9]|10)(\.png|-atlas\.png|-idle\.webp)|welcome\.(hell|angel)01-idle\.webp)\z' -or
                $entry.Length -gt 32MB -or $seen.ContainsKey($name)) { throw "Invalid resource in $pack" }
            $seen[$name] = $true
            $path = Join-Path $art $name
            if ([IO.File]::Exists($path) -and ([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Expected a regular resource file.'
            }
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $path, $true)
        }
    } finally { $archive.Dispose() }
}
if ($seen.Count -ne (28 + 22 * [int]$WithMotion.IsPresent)) { throw 'Incomplete resource collection.' }

# Only whole, quoted catalog keys are substituted. Data cannot introduce delimiters or extra code.
$catalog = Get-Content -LiteralPath (Join-Path $art 'stage-text.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$strings = @{}
foreach ($item in $catalog.PSObject.Properties) {
    if ($item.Name -cnotmatch '^@stage\.(angel|hell)\.(0[1-9]|10)\.(name|effect|copy)\.(ru|en)$' -or
        $item.Value -isnot [string] -or $item.Value -match '["\\\p{Cc}\p{Zl}\p{Zp}]') {
        throw 'Invalid stage text.'
    }
    $strings[$item.Name] = $item.Value
}
$source = Join-Path (Split-Path -Parent $PSScriptRoot) 'src'
$utf8 = New-Object System.Text.UTF8Encoding($false)
foreach ($file in Get-ChildItem -LiteralPath $source -File) {
    $target = Join-Path $Destination $file.Name
    if ([IO.File]::Exists($target) -and ([IO.File]::GetAttributes($target) -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Expected a regular output file.'
    }
    if ($file.Extension -eq '.cs') {
        $text = [IO.File]::ReadAllText($file.FullName)
        $text = [regex]::Replace($text, '"(@stage\.[a-z0-9.]+)"', {
            param($match)
            $key = $match.Groups[1].Value
            if (!$strings.ContainsKey($key)) { throw "Missing stage text: $key" }
            return '"' + $strings[$key] + '"'
        })
        if ($text.Contains('"@stage.')) { throw "Unresolved stage reference in $($file.Name)" }
        [IO.File]::WriteAllText($target, $text, $utf8)
    } elseif ($file.Extension -in '.manifest','.ico','.png','.html') {
        [IO.File]::Copy($file.FullName, $target, $true)
    }
}
