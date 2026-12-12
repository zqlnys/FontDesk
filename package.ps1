$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$dist = Join-Path $PSScriptRoot 'dist'
$exe = Join-Path $dist 'FontDesk.exe'
& (Join-Path $PSScriptRoot 'build.ps1') -Destination $exe
$version = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
if ($version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') { throw 'Invalid program version' }
$zip = Join-Path $dist "FontDesk-$version.zip"
$stage = Join-Path $dist ([Guid]::NewGuid().ToString('N') + '.tmp')
$licenses = Join-Path $PSScriptRoot 'assets\licenses'
$files = [ordered]@{'FontDesk.exe' = $exe; 'README.md' = (Join-Path $PSScriptRoot 'README.md')}
foreach ($folder in 'mashanzheng','notosanssc','zcoolxiaowei','NSudo-8.2','NSudo-9.0-Preview1') {
    $names = if ($folder.StartsWith('NSudo-')) {
        @('License.txt','People.txt','THIRD-PARTY-NOTICES.txt','EPL-2.0.txt')
    } else { 'OFL.txt' }
    foreach ($name in $names) { $files["licenses/$folder/$name"] = Join-Path $licenses "$folder\$name" }
}
try {
    $archive = [IO.Compression.ZipFile]::Open($stage, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in $files.GetEnumerator()) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.Value, $file.Key) | Out-Null
        }
    } finally { $archive.Dispose() }
    $archive = [IO.Compression.ZipFile]::OpenRead($stage)
    try {
        if ($archive.Entries.Count -ne $files.Count) { throw 'Unexpected archive contents' }
        foreach ($file in $files.GetEnumerator()) {
            $stream = $archive.GetEntry($file.Key).Open()
            try {
                $digest = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
                if ($digest -ne (Get-FileHash -LiteralPath $file.Value).Hash) { throw "Archive mismatch in $($file.Key)" }
            } finally { $stream.Dispose() }
        }
    } finally { $archive.Dispose() }
    Move-Item -LiteralPath $stage -Destination $zip -Force
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage }
}
$lines = foreach ($file in $exe,$zip) {
    (Get-FileHash -LiteralPath $file).Hash.ToLowerInvariant() + '  ' + [IO.Path]::GetFileName($file)
}
$lines | Set-Content -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Encoding ASCII
$lines
