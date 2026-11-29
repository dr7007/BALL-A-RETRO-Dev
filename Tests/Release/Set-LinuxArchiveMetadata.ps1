param(
    [Parameter(Mandatory = $true)][string]$ArchivePath,
    [switch]$VerifyOnly
)
$ErrorActionPreference = 'Stop'
$path = (Resolve-Path -LiteralPath $ArchivePath).Path
$access = if ($VerifyOnly) { [IO.FileAccess]::Read } else { [IO.FileAccess]::ReadWrite }
$stream = [IO.File]::Open($path, [IO.FileMode]::Open, $access, [IO.FileShare]::Read)
try {
    # Windows ZipArchive writes a DOS creator platform even with Unix mode bits.
    # PKWARE APPNOTE 4.3.12/4.4.2: mark those existing attributes as Unix, without
    # changing compressed data. https://pkware.cachefly.net/webdocs/casestudies/APPNOTE.TXT
    $tailLength = [int][Math]::Min($stream.Length, 65557)
    $tail = [byte[]]::new($tailLength)
    $stream.Position = $stream.Length - $tailLength
    if ($stream.Read($tail, 0, $tailLength) -ne $tailLength) { throw 'Incomplete ZIP trailer.' }
    $end = -1
    for ($i = $tailLength - 22; $i -ge 0; $i--) {
        if ([BitConverter]::ToUInt32($tail, $i) -eq 0x06054b50 -and
            $i + 22 + [BitConverter]::ToUInt16($tail, $i + 20) -eq $tailLength) { $end = $i; break }
    }
    if ($end -lt 0) { throw 'ZIP end record not found.' }
    $count = [BitConverter]::ToUInt16($tail, $end + 10)
    $size = [BitConverter]::ToUInt32($tail, $end + 12)
    $offset = [BitConverter]::ToUInt32($tail, $end + 16)
    if ([BitConverter]::ToUInt16($tail, $end + 4) -ne 0 -or [BitConverter]::ToUInt16($tail, $end + 6) -ne 0 -or
        [BitConverter]::ToUInt16($tail, $end + 8) -ne $count -or $count -eq 65535 -or
        $size -eq [uint32]::MaxValue -or $offset -eq [uint32]::MaxValue) {
        throw 'Linux web upload requires a single-volume non-ZIP64 archive.'
    }
    $directoryEnd = [long]$offset + $size
    if ($directoryEnd -ne $stream.Length - $tailLength + $end) { throw 'Unexpected ZIP central directory boundaries.' }
    $stream.Position = $offset
    $reader = [IO.BinaryReader]::new($stream, [Text.Encoding]::UTF8, $true)
    $foundPlayer = $false
    try {
        for ($entryIndex = 0; $entryIndex -lt $count; $entryIndex++) {
            $start = $stream.Position
            $header = $reader.ReadBytes(46)
            if ($header.Length -ne 46 -or [BitConverter]::ToUInt32($header, 0) -ne 0x02014b50) {
                throw 'Invalid ZIP central directory entry.'
            }
            $nameLength = [BitConverter]::ToUInt16($header, 28)
            $extraLength = [BitConverter]::ToUInt16($header, 30)
            $commentLength = [BitConverter]::ToUInt16($header, 32)
            $next = $start + 46 + $nameLength + $extraLength + $commentLength
            if ($next -gt $directoryEnd) { throw 'ZIP entry exceeds its central directory.' }
            $name = [Text.Encoding]::UTF8.GetString($reader.ReadBytes($nameLength))
            $mode = [BitConverter]::ToUInt32($header, 38) -shr 16
            $expectedMode = if ($name -in @('BALL-A-RETRO.x86_64', 'UnityCrashHandler64') -or $name.EndsWith('.sh')) { 33261 } else { 33188 }
            if ($mode -ne $expectedMode) { throw "Incorrect Unix permissions for $name (expected $expectedMode, actual $mode)." }
            if ($name -eq 'BALL-A-RETRO.x86_64') { $foundPlayer = $true }
            if ($VerifyOnly) {
                if ($header[5] -ne 3) { throw "ZIP entry does not identify Unix attributes: $name" }
            } else {
                $stream.Position = $start + 5
                $stream.WriteByte(3)
            }
            $stream.Position = $next
        }
        if (!$foundPlayer -or $stream.Position -ne $directoryEnd) { throw 'Linux player or complete central directory is missing.' }
    } finally { $reader.Dispose() }
} finally { $stream.Dispose() }
if (!$VerifyOnly) { & $PSCommandPath -ArchivePath $path -VerifyOnly }
else { Write-Output "Verified Unix ZIP metadata: $count files; Linux player mode 0755." }
