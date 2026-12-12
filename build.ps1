param([string]$Destination = (Join-Path $PSScriptRoot 'dist\FontDesk.exe'), [switch]$Verify)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '需要 Windows 和 .NET Framework 4.x 编译器。' }
$native=Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'assets\native\checksums.json') | ConvertFrom-Json
if ((Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'native\ProcessFont.c')).Hash.ToLowerInvariant() -ne $native.source -or
    (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'assets\native\ProcessFont.x64.dll')).Hash.ToLowerInvariant() -ne $native.binary) {
    throw '进程字体组件与源码校验不一致，请先运行 build-native.ps1。'
}
$destinationPath = [IO.Path]::GetFullPath($Destination)
$nsudo=Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'assets\nsudo\source.json') | ConvertFrom-Json
if ((Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'assets\nsudo\NSudoAPI.x64.dll')).Hash.ToLowerInvariant() -ne $nsudo.binarySha256) {
    throw 'NSudo 组件校验失败。'
}
New-Item -ItemType Directory -Force -Path ([IO.Path]::GetDirectoryName($destinationPath)) | Out-Null
$arguments = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001',
    "/out:$destinationPath", "/win32manifest:$PSScriptRoot\src\app.manifest",
    "/win32icon:$PSScriptRoot\assets\FontDesk.ico",
    '/reference:System.Xaml.dll', '/reference:System.Net.Http.dll',
    '/reference:System.Xml.Linq.dll', '/reference:System.Web.Extensions.dll'
)
foreach ($name in @('Window.xaml', 'Glass.xaml', 'Dialog.xaml', 'AdvancedFontOptions.xaml')) {
    $arguments += "/resource:$PSScriptRoot\src\$name,$name"
}
$arguments += "/resource:$PSScriptRoot\assets\native\ProcessFont.x64.dll,ProcessFont.x64.dll"
$arguments += "/resource:$PSScriptRoot\assets\nsudo\NSudoAPI.x64.dll,NSudoAPI.x64.dll"
$arguments += "/resource:$PSScriptRoot\assets\nsudo\LICENSE.txt,NSudo.LICENSE"
foreach ($id in @('zcoolxiaowei', 'mashanzheng', 'notosanssc')) {
    $arguments += "/resource:$PSScriptRoot\assets\licenses\$id\OFL.txt,$id.OFL"
}
foreach ($name in @('PresentationFramework', 'PresentationCore', 'WindowsBase')) {
    $arguments += "/reference:$framework\WPF\$name.dll"
}
$sourceNames = @(
    'App.cs', 'FontLibrary.cs', 'Catalog.cs', 'SystemFonts.cs', 'VpsCatalog.cs',
    'GlassView.cs', 'SourceMenu.cs', 'WindowMotion.cs', 'EnhancedFonts.cs', 'FluentView.cs', 'SmoothScroll.cs',
    'FontJobs.cs', 'FontRegistrations.cs', 'ProcessFonts.cs', 'FontDiagnostics.cs', 'NSudoRuntime.cs'
)
$sources = $sourceNames | ForEach-Object { Join-Path $PSScriptRoot "src\$_" }
if ($Verify) {
    $arguments = @($arguments | Where-Object { $_ -ne '/target:winexe' })
    $arguments += '/target:exe', '/main:FontDesk.Smoke'
    $sources += Join-Path $PSScriptRoot 'tests\Smoke.cs'
}
& $compiler @arguments @sources
if ($LASTEXITCODE -ne 0) { throw "编译失败，退出代码 $LASTEXITCODE" }
Write-Output "已生成 $destinationPath"
