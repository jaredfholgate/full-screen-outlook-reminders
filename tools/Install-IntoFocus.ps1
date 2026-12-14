[CmdletBinding()]
param(
    [string]$Version,
    [switch]$NoStart,
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'
$Repository = 'jaredfholgate/into-focus'
$Executable = 'FullScreenOutlookReminders.exe'
$Manifest = 'FullScreenOutlookReminders-win-x64.sha256'
$Notice = 'THIRD-PARTY-NOTICES.txt'
$InstallDirectory = Join-Path $env:LOCALAPPDATA 'Programs\FullScreenOutlookReminders'
$Headers = @{
    Accept = 'application/vnd.github+json'
    'User-Agent' = 'IntoFocus-Installer'
}

function Read-Manifest([string]$Path, [string[]]$Required)
{
    $hashes = @{}
    foreach ($line in Get-Content -LiteralPath $Path)
    {
        if ($line -notmatch '^([0-9a-fA-F]{64})\s+\*?(.+)$')
        {
            throw "Invalid checksum manifest line: $line"
        }
        $hashes[$Matches[2]] = $Matches[1].ToUpperInvariant()
    }
    foreach ($name in $Required)
    {
        if (-not $hashes.ContainsKey($name))
        {
            throw "The checksum manifest is missing $name."
        }
    }
    return $hashes
}

function Assert-FileHash([string]$Path, [string]$Expected)
{
    $actual = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    if ($actual -ine $Expected)
    {
        throw "Checksum verification failed for $(Split-Path $Path -Leaf)."
    }
}

function Invoke-SelfTest
{
    $root = Join-Path ([System.IO.Path]::GetTempPath()) (
        'into-focus-installer-test-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path $root | Out-Null
    try
    {
        $executablePath = Join-Path $root $Executable
        $noticePath = Join-Path $root $Notice
        [System.IO.File]::WriteAllText($executablePath, 'executable fixture')
        [System.IO.File]::WriteAllText($noticePath, 'notice fixture')
        $executableHash = (Get-FileHash -LiteralPath $executablePath -Algorithm SHA256).Hash
        $noticeHash = (Get-FileHash -LiteralPath $noticePath -Algorithm SHA256).Hash
        $manifestPath = Join-Path $root $Manifest
        Set-Content -LiteralPath $manifestPath -Encoding Ascii -Value @(
            "$executableHash  $Executable"
            "$noticeHash  $Notice"
        )
        $parsed = Read-Manifest $manifestPath @($Executable, $Notice)
        Assert-FileHash $executablePath $parsed[$Executable]
        Assert-FileHash $noticePath $parsed[$Notice]
        $rejected = $false
        try
        {
            Assert-FileHash $noticePath $parsed[$Executable]
        }
        catch
        {
            $rejected = $true
        }
        if (-not $rejected)
        {
            throw 'The self-test did not reject a checksum mismatch.'
        }
        Write-Output 'Installer checksum self-test passed.'
    }
    finally
    {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}

function Get-Release
{
    if ([string]::IsNullOrWhiteSpace($Version))
    {
        $uri = "https://api.github.com/repos/$Repository/releases/latest"
    }
    else
    {
        $normalized = $Version.TrimStart('v', 'V')
        if ($normalized -notmatch '^\d+\.\d+\.\d+$')
        {
            throw 'Version must be X.Y.Z or vX.Y.Z.'
        }
        $uri = "https://api.github.com/repos/$Repository/releases/tags/v$normalized"
    }
    $release = Invoke-RestMethod -Uri $uri -Headers $Headers
    if ($release.prerelease -or $release.draft)
    {
        throw 'The selected release must be a published stable release.'
    }
    if ($release.tag_name -notmatch '^v\d+\.\d+\.\d+$')
    {
        throw "Release tag '$($release.tag_name)' is not supported."
    }
    return $release
}

if ($SelfTest)
{
    Invoke-SelfTest
    return
}

$release = Get-Release
$tag = $release.tag_name
$staging = Join-Path ([System.IO.Path]::GetTempPath()) (
    "into-focus-$tag-" + [Guid]::NewGuid().ToString('N'))
$backup = Join-Path $staging 'backup'
New-Item -ItemType Directory -Force -Path $backup | Out-Null

try
{
    $assetNames = @($Executable, $Manifest, $Notice)
    foreach ($name in $assetNames)
    {
        $expectedUrl =
            "https://github.com/$Repository/releases/download/$tag/$name"
        $asset = @($release.assets | Where-Object name -eq $name)
        if ($asset.Count -ne 1 -or $asset[0].browser_download_url -ine $expectedUrl)
        {
            throw "The release does not contain the trusted $name download URL."
        }
        Invoke-WebRequest -UseBasicParsing `
            -Uri $expectedUrl `
            -OutFile (Join-Path $staging $name)
    }
    if ((Get-Item -LiteralPath (Join-Path $staging $Executable)).Length -gt (250MB))
    {
        throw 'The downloaded executable is unexpectedly large.'
    }
    if ((Get-Item -LiteralPath (Join-Path $staging $Manifest)).Length -gt (64KB))
    {
        throw 'The downloaded checksum manifest is unexpectedly large.'
    }
    if ((Get-Item -LiteralPath (Join-Path $staging $Notice)).Length -gt (1MB))
    {
        throw 'The downloaded notice is unexpectedly large.'
    }

    $hashes = Read-Manifest (Join-Path $staging $Manifest) @($Executable, $Notice)
    Assert-FileHash (Join-Path $staging $Executable) $hashes[$Executable]
    Assert-FileHash (Join-Path $staging $Notice) $hashes[$Notice]

    $installedExecutable = Join-Path $InstallDirectory $Executable
    $running = @(Get-CimInstance Win32_Process -Filter "Name='$Executable'" |
        Where-Object { $_.ExecutablePath -ieq $installedExecutable })
    if ($running.Count -gt 0)
    {
        throw 'Exit Into Focus from the tray before running this installer.'
    }

    New-Item -ItemType Directory -Force -Path $InstallDirectory | Out-Null
    $hadExecutable = Test-Path -LiteralPath $installedExecutable
    $installedNotice = Join-Path $InstallDirectory $Notice
    $hadNotice = Test-Path -LiteralPath $installedNotice
    if ($hadExecutable)
    {
        Copy-Item -LiteralPath $installedExecutable -Destination (
            Join-Path $backup $Executable) -Force
    }
    if ($hadNotice)
    {
        Copy-Item -LiteralPath $installedNotice -Destination (
            Join-Path $backup $Notice) -Force
    }

    try
    {
        [System.IO.File]::Copy(
            (Join-Path $staging $Executable),
            $installedExecutable,
            $true)
        [System.IO.File]::Copy(
            (Join-Path $staging $Notice),
            $installedNotice,
            $true)
        Assert-FileHash $installedExecutable $hashes[$Executable]
        Assert-FileHash $installedNotice $hashes[$Notice]
        if (-not $NoStart)
        {
            $started = Start-Process -FilePath $installedExecutable `
                -ArgumentList '--background' -PassThru
            Start-Sleep -Seconds 5
            $started.Refresh()
            if ($started.HasExited -or -not $started.Responding)
            {
                throw 'The installed release did not remain responsive after starting.'
            }
        }
    }
    catch
    {
        if ($hadExecutable)
        {
            Copy-Item -LiteralPath (Join-Path $backup $Executable) `
                -Destination $installedExecutable -Force
        }
        elseif (Test-Path -LiteralPath $installedExecutable)
        {
            Remove-Item -LiteralPath $installedExecutable -Force
        }
        if ($hadNotice)
        {
            Copy-Item -LiteralPath (Join-Path $backup $Notice) `
                -Destination $installedNotice -Force
        }
        elseif (Test-Path -LiteralPath $installedNotice)
        {
            Remove-Item -LiteralPath $installedNotice -Force
        }
        throw
    }

    Write-Output "Installed Into Focus $tag at $InstallDirectory."
}
finally
{
    if (Test-Path -LiteralPath $staging)
    {
        Remove-Item -LiteralPath $staging -Recurse -Force
    }
}
