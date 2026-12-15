[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$RepositoryRoot = [System.IO.Path]::GetFullPath(
    (Join-Path $PSScriptRoot '..'))
$OutputDirectory = Join-Path $RepositoryRoot 'artifacts\pages-source'
$ReadmePath = Join-Path $RepositoryRoot 'README.md'
$SettingsPath = Join-Path $RepositoryRoot 'docs\settings.md'
$ConfigPath = Join-Path $RepositoryRoot 'pages\_config.yml'
$IncludesPath = Join-Path $RepositoryRoot 'pages\_includes'
$FaviconPath = Join-Path $RepositoryRoot 'assets\AppIcon.ico'

if (Test-Path -LiteralPath $OutputDirectory)
{
    Remove-Item -LiteralPath $OutputDirectory -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
Copy-Item -LiteralPath $ConfigPath `
    -Destination (Join-Path $OutputDirectory '_config.yml')
Copy-Item -LiteralPath $IncludesPath `
    -Destination (Join-Path $OutputDirectory '_includes') -Recurse
Copy-Item -LiteralPath $FaviconPath `
    -Destination (Join-Path $OutputDirectory 'favicon.ico')

$readme = [System.IO.File]::ReadAllText($ReadmePath)
$readme = $readme.Replace(
    'https://github.com/jaredfholgate/into-focus/blob/main/docs/settings.md',
    'settings/')
$frontMatter = @'
---
layout: default
title: Into Focus
permalink: /
---

'@
[System.IO.File]::WriteAllText(
    (Join-Path $OutputDirectory 'index.md'),
    $frontMatter + $readme,
    [System.Text.UTF8Encoding]::new($false))

$settingsFrontMatter = @'
---
layout: default
title: Settings
permalink: /settings/
---

'@
[System.IO.File]::WriteAllText(
    (Join-Path $OutputDirectory 'settings.md'),
    $settingsFrontMatter + [System.IO.File]::ReadAllText($SettingsPath),
    [System.Text.UTF8Encoding]::new($false))

$imagePaths = @()
foreach ($match in [System.Text.RegularExpressions.Regex]::Matches(
    $readme,
    '!\[[^\]]*\]\((?<path>[^)\s]+)'))
{
    $imagePaths += $match.Groups['path'].Value
}
foreach ($match in [System.Text.RegularExpressions.Regex]::Matches(
    $readme,
    '<img\b[^>]*\bsrc\s*=\s*["''](?<path>[^"'']+)["'']',
    [System.Text.RegularExpressions.RegexOptions]::IgnoreCase))
{
    $imagePaths += $match.Groups['path'].Value
}

$rootPrefix = $RepositoryRoot.TrimEnd(
    [System.IO.Path]::DirectorySeparatorChar) +
    [System.IO.Path]::DirectorySeparatorChar
$copied = [System.Collections.Generic.HashSet[string]]::new(
    [System.StringComparer]::OrdinalIgnoreCase)
foreach ($imagePath in $imagePaths)
{
    if ($imagePath -match '^(?:[a-z][a-z0-9+.-]*:|//|/)' -or
        $imagePath.Contains('?') -or
        $imagePath.Contains('#'))
    {
        continue
    }
    $sourcePath = [System.IO.Path]::GetFullPath(
        (Join-Path $RepositoryRoot $imagePath.Replace(
            '/',
            [System.IO.Path]::DirectorySeparatorChar)))
    if (-not $sourcePath.StartsWith(
            $rootPrefix,
            [System.StringComparison]::OrdinalIgnoreCase))
    {
        throw "README image path escapes the repository: $imagePath"
    }
    if (-not (Test-Path -LiteralPath $sourcePath -PathType Leaf))
    {
        throw "README image is missing: $imagePath"
    }
    if (-not $copied.Add($sourcePath))
    {
        continue
    }
    $destinationPath = Join-Path $OutputDirectory $imagePath.Replace(
        '/',
        [System.IO.Path]::DirectorySeparatorChar)
    New-Item -ItemType Directory -Force `
        -Path (Split-Path $destinationPath -Parent) | Out-Null
    Copy-Item -LiteralPath $sourcePath -Destination $destinationPath
}

Write-Output "Generated Pages source with $($copied.Count) referenced image assets and a favicon."
