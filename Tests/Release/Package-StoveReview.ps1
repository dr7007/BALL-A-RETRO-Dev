param(
    [Parameter(Mandatory = $true)][string]$PlayerRoot,
    [Parameter(Mandatory = $true)][string]$OutputZip,
    [ValidateSet('STOVE', 'Steam', 'SteamDemo')][string]$Platform = 'STOVE',
    [ValidateSet('Windows', 'Linux')][string]$TargetOS = 'Windows'
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $PlayerRoot).Path.TrimEnd('\', '/')
$zipPath = [IO.Path]::GetFullPath($OutputZip)
if (Test-Path -LiteralPath $zipPath) { throw 'Use a new ZIP path.' }
if ($zipPath.StartsWith($root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Save the ZIP outside the player folder.'
}
$executable = if ($TargetOS -eq 'Linux') { 'BALL-A-RETRO.x86_64' } else { 'BALL-A-RETRO.exe' }
if (!(Test-Path -LiteralPath (Join-Path $root $executable))) { throw 'Missing player executable.' }
& "$PSScriptRoot/Verify-Player.ps1" -PlayerRoot $root -EvidencePath "$zipPath.player-audit.json" -Platform $Platform -TargetOS $TargetOS
$files = @(Get-ChildItem -LiteralPath $root -File -Recurse | Where-Object {
    $relative = [IO.Path]::GetRelativePath($root, $_.FullName)
    $relative -notmatch '(^|[/\\])[^/\\]*_(BurstDebugInformation|BackUpThisFolderButDontShipIt)' -and
        $_.Extension -ne '.pdb'
})
$archive = [IO.Compression.ZipFile]::Open($zipPath, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in $files) {
        $name = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\', '/')
        $entry = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $name, [IO.Compression.CompressionLevel]::Optimal)
        if ($TargetOS -eq 'Linux') {
            $mode = if ($name -in @($executable, 'UnityCrashHandler64') -or $name.EndsWith('.sh')) { 33261 } else { 33188 }
            $entry.ExternalAttributes = $mode -shl 16 # regular file, Unix 0755 or 0644
        }
    }
}
finally { $archive.Dispose() }
if ($TargetOS -eq 'Linux') { & "$PSScriptRoot/Set-LinuxArchiveMetadata.ps1" -ArchivePath $zipPath }
# Read the finished archive and compare each decompressed entry with the player file.
$archive = [IO.Compression.ZipFile]::OpenRead($zipPath)
$manifest = @()
try {
    if ($archive.Entries.Count -ne $files.Count) { throw 'ZIP file count mismatch.' }
    foreach ($entry in $archive.Entries) {
        $stream = $entry.Open()
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $hash = [Convert]::ToHexString($sha.ComputeHash($stream)) }
        finally { $sha.Dispose(); $stream.Dispose() }
        $original = Join-Path $root $entry.FullName
        if ($hash -ne (Get-FileHash -LiteralPath $original -Algorithm SHA256).Hash) {
            throw "ZIP integrity mismatch: $($entry.FullName)"
        }
        $manifest += [pscustomobject]@{ path = $entry.FullName; bytes = $entry.Length; sha256 = $hash }
    }
}
finally { $archive.Dispose() }
$manifest | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath "$zipPath.files.json" -Encoding utf8
$zipHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
"$zipHash  $([IO.Path]::GetFileName($zipPath))" | Set-Content -LiteralPath "$zipPath.sha256" -Encoding utf8
Write-Output "Verified archive: $zipPath ($($files.Count) files)"
