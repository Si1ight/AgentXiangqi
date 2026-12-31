#requires -Version 7.2
[CmdletBinding()]
param([switch]$VerifyOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$version = 'AgentXiangqi-1.0.0'
$original = '2DD816C3BF4FDED4AD0788568881E70D1103A8D6A51C2F09F7F9C1A8BA8AA759'
function Read-Manifest([string]$Name, [int]$Count) {
    $rows = [ordered]@{}
    foreach ($line in [IO.File]::ReadAllLines((Join-Path $PSScriptRoot $Name), $utf8)) {
        if ($line -cnotmatch '^([A-F0-9]{64})  ([\p{L}\p{N}._/-]+)$') { throw "Malformed $Name" }
        $key = $Matches[2]
        if ($key.Contains('..') -or $key.StartsWith('/') -or $rows.Contains($key)) { throw "Invalid key $key" }
        $rows[$key] = $Matches[1]
    }
    if ($rows.Count -ne $Count) { throw "Unexpected number of files in $Name" }
    return $rows
}
function Assert-Digest([string]$Path,[string]$Hash) {
    if ((Get-Item -LiteralPath $Path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Link $Path" }
    if ((Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -cne $Hash) { throw "Unexpected contents of $Path" }
}
$source = Read-Manifest 'source.sha256' 77
$checks = Read-Manifest 'client.sha256' 4
# Build the recovered files in their own tree, independent of Git metadata and user data.
$work = Join-Path ([IO.Path]::GetTempPath()) ('agent-xiangqi-' + [guid]::NewGuid().ToString('N'))
$project = Join-Path $work 'Xiangqi'
foreach ($name in $source.Keys) {
    $infile = Join-Path $root $name
    Assert-Digest $infile $source[$name]
    $target = Join-Path $project $name
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    [IO.File]::Copy($infile,$target,$false)
}
foreach ($part in 'Client','Cli') {
    dotnet build (Join-Path $project $part) -c Release --nologo
    if ($LASTEXITCODE) { throw "Build error for $part" }
}
$items = [ordered]@{
    '象棋.exe'  = "$project/Client/bin/Release/net48/象棋.exe"
    'xq.exe'   = "$project/Cli/bin/Release/net48/xq.exe"
    'AGENTS.md' = "$project/Docs/AGENTS.md"
    '机制说明.md' = "$project/Docs/机制说明.md"
}
# ZIP DOS times use two-second intervals. Preserve the original entry order and times.
$times = @('15:43:16', '15:43:32', '15:42:30', '15:42:30')
foreach ($name in $items.Keys) { Assert-Digest $items[$name] $checks[$name] }
function Add-PackageFile($Zip,[string]$File,[string]$Name,[string]$Time,[IO.Compression.CompressionLevel]$Level) {
    $entry = $Zip.CreateEntry($Name,$Level)
    $entry.LastWriteTime = [DateTimeOffset]::Parse(('2026-12-29T'+$Time+'+08:00'))
    $outStream = $entry.Open()
    try {
        $inputStream = [IO.File]::OpenRead($File)
        try { $inputStream.CopyTo($outStream) } finally { $inputStream.Dispose() }
    } finally { $outStream.Dispose() }
}
function New-ClientZip([string]$To,[bool]$WithLicense) {
    $zip = [IO.Compression.ZipFile]::Open($To,[IO.Compression.ZipArchiveMode]::Create,$utf8)
    try {
        $i = 0
        foreach ($name in $items.Keys) {
            $from = $items[$name]
            if ($WithLicense -and $name -ceq '机制说明.md') {
                $from = Join-Path $work $name
                $guide = [IO.File]::ReadAllText($items[$name],$utf8).TrimEnd()
                $license = [IO.File]::ReadAllText((Join-Path $root 'LICENSE'),$utf8).TrimEnd()
                $lf = [string][char]10
                $fence = ([string][char]96) * 3
                $tail = $lf+$lf+'## 许可'+$lf+$lf+$fence+'text'+$lf+$license+$lf+$fence+$lf
                [IO.File]::WriteAllText($from,$guide+$tail,$utf8)
            }
            Add-PackageFile $zip $from ('象棋/'+$name) $times[$i] 'Optimal'
            $i++
        }
    } finally { $zip.Dispose() }
}
$archive = Join-Path $work '象棋.zip'
New-ClientZip $archive $false
Assert-Digest $archive $original
Write-Output "Verified all 77 original source and asset files, four outputs and the historical client ZIP."
if ($VerifyOnly) { return }
$publish = Join-Path $root 'dist'
[void][IO.Directory]::CreateDirectory($publish)
$win = Join-Path $publish "$version-win-x64.zip"
$backup = Join-Path $publish "$version-original.zip"
if ((Test-Path -LiteralPath $win) -or (Test-Path -LiteralPath $backup)) { throw "An output file exists in $publish" }
New-ClientZip $win $true
$zip = [IO.Compression.ZipFile]::Open($backup,[IO.Compression.ZipArchiveMode]::Create,$utf8)
try {
    foreach ($pair in @(@($archive,'象棋.zip'),@((Join-Path $root 'LICENSE'),'LICENSE'))) {
        Add-PackageFile $zip $pair[0] $pair[1] '15:43:32' 'NoCompression'
    }
} finally { $zip.Dispose() }
Get-FileHash -LiteralPath $win,$backup -Algorithm SHA256
