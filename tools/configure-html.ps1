param(
    [Parameter(Mandatory = $true)]
    [string]$Template,
    [Parameter(Mandatory = $true)]
    [string]$Config,
    [Parameter(Mandatory = $true)]
    [string]$Output
)

$ErrorActionPreference = 'Stop'

function Replace-ExactOnce {
    param(
        [string]$Text,
        [string]$Old,
        [string]$New,
        [string]$Label
    )

    $matches = ([regex]::Matches($Text, [regex]::Escape($Old))).Count
    if ($matches -ne 1) {
        throw "模板校验失败：$Label 预期出现 1 次，实际出现 $matches 次。"
    }
    return $Text.Replace($Old, $New)
}

function Escape-HtmlText {
    param([string]$Value)
    return [System.Net.WebUtility]::HtmlEncode($Value)
}

$templatePath = (Resolve-Path -LiteralPath $Template).Path
$configPath = (Resolve-Path -LiteralPath $Config).Path
$outputPath = [System.IO.Path]::GetFullPath($Output)

if ($outputPath -eq $templatePath) {
    throw '输出文件不能覆盖输入模板。请为新文件指定 Output。'
}

$settings = Get-Content -LiteralPath $configPath -Raw -Encoding UTF8 | ConvertFrom-Json
$allowed = @('$schema', 'defaultTheme', 'autoLockMinutes', 'authorName', 'authorUrl', 'creditText')
foreach ($property in $settings.PSObject.Properties.Name) {
    if ($allowed -notcontains $property) {
        throw "配置包含不支持的字段：$property"
    }
}

if (@('system', 'light', 'dark') -notcontains [string]$settings.defaultTheme) {
    throw 'defaultTheme 只能是 system、light 或 dark。'
}

$minutes = 0
if (-not [int]::TryParse([string]$settings.autoLockMinutes, [ref]$minutes) -or $minutes -lt 1 -or $minutes -gt 1440) {
    throw 'autoLockMinutes 必须是 1 到 1440 的整数。'
}

$authorName = [string]$settings.authorName
$authorUrl = [string]$settings.authorUrl
$creditText = [string]$settings.creditText
if ([string]::IsNullOrWhiteSpace($authorName) -or $authorName.Length -gt 80 -or $authorName -match '[<>\r\n]') {
    throw 'authorName 不能为空，不能换行，且不能包含尖括号。'
}
if ($authorUrl -notmatch '^https://[^\s<>"'']+$' -or $authorUrl.Length -gt 500) {
    throw 'authorUrl 必须是长度不超过 500 的 HTTPS 地址。'
}
if ([string]::IsNullOrWhiteSpace($creditText) -or $creditText.Length -gt 120 -or $creditText -match '[<>\r\n]') {
    throw 'creditText 不能为空，不能换行，且不能包含尖括号。'
}

$html = [System.IO.File]::ReadAllText($templatePath, [System.Text.Encoding]::UTF8)

$themeExpression = '((s==="dark"||s==="light")?s:(matchMedia("(prefers-color-scheme: dark)").matches?"dark":"light"))'
switch ([string]$settings.defaultTheme) {
    'system' { $themeReplacement = $themeExpression }
    'light' { $themeReplacement = '((s==="dark"||s==="light")?s:"light")' }
    'dark' { $themeReplacement = '((s==="dark"||s==="light")?s:"dark")' }
}

$html = Replace-ExactOnce $html $themeExpression $themeReplacement '默认主题表达式'
$html = Replace-ExactOnce $html '30*60*1000' ("$minutes*60*1000") '自动锁定时间'
$html = Replace-ExactOnce $html 'href="https://github.com/ZhiyePeng"' ('href="' + (Escape-HtmlText $authorUrl) + '"') '作者链接'
$html = Replace-ExactOnce $html 'aria-label="Open ZhiyePeng''s GitHub profile"' ('aria-label="Open ' + (Escape-HtmlText $authorName) + '''s GitHub profile"') '作者链接无障碍名称'
$html = Replace-ExactOnce $html 'Crafted with care, refined through many iterations. v2.0.0' (Escape-HtmlText $creditText) '产品署名'

$requiredMarkers = @('crypto.subtle', 'localStorage', 'PBKDF2', 'AES-GCM')
foreach ($marker in $requiredMarkers) {
    if ($html.IndexOf($marker, [System.StringComparison]::Ordinal) -lt 0) {
        throw "生成结果缺少必要标记：$marker"
    }
}

$parent = [System.IO.Path]::GetDirectoryName($outputPath)
if ($parent) {
    [System.IO.Directory]::CreateDirectory($parent) | Out-Null
}
[System.IO.File]::WriteAllText($outputPath, $html, (New-Object System.Text.UTF8Encoding($false)))

$hash = (Get-FileHash -LiteralPath $outputPath -Algorithm SHA256).Hash.ToLowerInvariant()
$size = (Get-Item -LiteralPath $outputPath).Length
Write-Output "已生成：$outputPath"
Write-Output "大小：$size bytes"
Write-Output "SHA-256：$hash"
