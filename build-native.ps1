param([Parameter(Mandatory=$true)][string]$Compiler)
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot 'native\ProcessFont.c'
$binary=Join-Path $PSScriptRoot 'assets\native\ProcessFont.x64.dll'
& $Compiler -shared -o $binary $source -luser32 -lgdi32
if($LASTEXITCODE){throw 'Native font component build failed'}
@{
    source=(Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash.ToLowerInvariant()
    binary=(Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash.ToLowerInvariant()
    compiler='Tiny C Compiler 0.9.27 win64'
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'assets\native\checksums.json') -Encoding utf8
