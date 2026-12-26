param(
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $csc)) {
    throw '未找到 .NET Framework C# 编译器（csc.exe）。'
}

$build = Join-Path $repoRoot 'build'
New-Item -ItemType Directory -Force -Path $build | Out-Null
$app = Join-Path $build 'KeymorraDesktop.exe'
$installer = Join-Path $build 'KeymorraDesktop-1.0.2.exe'

$desktopSources = @(
    'Core.cs',
    'DesktopApp.cs',
    'QrShareHub.cs',
    'RuntimePaths.cs',
    'Scanner.cs'
) | ForEach-Object { Join-Path $repoRoot ('src\desktop\src\' + $_) }

$optimize = if ($Configuration -ieq 'Release') { '/optimize+' } else { '/optimize-' }
& $csc /nologo /target:winexe $optimize /platform:anycpu `
    '/reference:System.dll' `
    '/reference:System.Core.dll' `
    '/reference:System.Drawing.dll' `
    '/reference:System.Security.dll' `
    '/reference:System.Windows.Forms.dll' `
    ("/resource:" + (Join-Path $repoRoot 'src\desktop\assets\qrcode.js') + ',KeymorraDesktop.qrcode.js') `
    ("/win32icon:" + (Join-Path $repoRoot 'src\desktop\assets\KeymorraDesktop.ico')) `
    ("/out:" + $app) `
    $desktopSources
if ($LASTEXITCODE -ne 0) {
    throw "桌面程序编译失败，退出码：$LASTEXITCODE"
}

& $csc /nologo /target:winexe $optimize /platform:anycpu `
    '/reference:System.dll' `
    '/reference:System.Core.dll' `
    '/reference:System.Drawing.dll' `
    '/reference:System.Windows.Forms.dll' `
    '/reference:Microsoft.CSharp.dll' `
    ("/resource:" + $app + ',KeymorraDesktop.Payload.exe') `
    ("/resource:" + (Join-Path $repoRoot 'src\desktop\assets\KeymorraDesktop.ico') + ',KeymorraDesktop.Payload.ico') `
    ("/resource:" + (Join-Path $repoRoot 'src\desktop\assets\fonts\HarmonyOS_Sans_SC_Regular.ttf') + ',KeymorraDesktop.Payload.regular.ttf') `
    ("/resource:" + (Join-Path $repoRoot 'src\desktop\assets\fonts\HarmonyOS_Sans_SC_Bold.ttf') + ',KeymorraDesktop.Payload.bold.ttf') `
    ("/win32icon:" + (Join-Path $repoRoot 'src\desktop\assets\KeymorraDesktop.ico')) `
    ("/win32manifest:" + (Join-Path $repoRoot 'src\desktop\installer\KeymorraDesktopSetup.manifest')) `
    ("/out:" + $installer) `
    (Join-Path $repoRoot 'src\desktop\installer\KeymorraDesktopSetup.cs')
if ($LASTEXITCODE -ne 0) {
    throw "安装器编译失败，退出码：$LASTEXITCODE"
}

Get-Item -LiteralPath $app, $installer | Select-Object FullName, Length, LastWriteTime
