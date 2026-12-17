[CmdletBinding()]
param(
    [string]$Version,
    [string]$DataDirectory,
    [switch]$NoStart,
    [switch]$DesktopShortcut,
    [switch]$StartMenuShortcut,
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'
$Repository = 'jaredfholgate/into-focus'
$Executable = 'IntoFocus.exe'
$Notice = 'THIRD-PARTY-NOTICES.txt'
$Readme = 'README.md'
$InstallDirectory = Join-Path $env:LOCALAPPDATA 'Programs\IntoFocus'
$DataLocationFile = 'data-location.txt'
$PackageLimits = @{
    $Executable = 200MB
    $Notice = 1MB
    $Readme = 1MB
}

function Get-RuntimeIdentifier(
    [string]$NativeArchitecture = $env:PROCESSOR_ARCHITEW6432,
    [string]$ProcessArchitecture = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString())
{
    $architecture = if ([string]::IsNullOrWhiteSpace($NativeArchitecture)) {
        $ProcessArchitecture
    } else {
        $NativeArchitecture
    }
    switch ($architecture.ToUpperInvariant())
    {
        'ARM64' { return 'win-arm64' }
        'AMD64' { return 'win-x64' }
        'X64' { return 'win-x64' }
        default { throw "Into Focus does not publish an archive for Windows $architecture." }
    }
}

function Normalize-DataDirectory([string]$Value)
{
    if ([string]::IsNullOrWhiteSpace($Value) -or
        -not [System.IO.Path]::IsPathRooted($Value) -or
        $Value.IndexOfAny([char[]]"`r`n") -ge 0)
    {
        throw 'The data directory must be an absolute path.'
    }
    return [System.IO.Path]::GetFullPath($Value.Trim())
}

function Resolve-DataDirectory(
    [string]$Requested,
    [string]$Destination,
    [string]$LocationFile = $DataLocationFile)
{
    if (-not [string]::IsNullOrWhiteSpace($Requested))
    {
        return Normalize-DataDirectory $Requested
    }
    $configuration = Join-Path $Destination $LocationFile
    if (Test-Path -LiteralPath $configuration -PathType Leaf)
    {
        if ((Get-Item -LiteralPath $configuration).Length -gt 4096)
        {
            throw 'The saved data directory configuration is too large.'
        }
        return Normalize-DataDirectory (
            [System.IO.File]::ReadAllText($configuration))
    }
    return Normalize-DataDirectory $Destination
}

function Assert-DataDirectoryWritable([string]$Path)
{
    $normalized = Normalize-DataDirectory $Path
    New-Item -ItemType Directory -Force -Path $normalized | Out-Null
    if (-not (Test-Path -LiteralPath $normalized -PathType Container))
    {
        throw "The data directory is not a folder: $normalized"
    }
    $probe = Join-Path $normalized (
        '.write-test-' + [Guid]::NewGuid().ToString('N') + '.tmp')
    try
    {
        [System.IO.File]::WriteAllBytes($probe, [byte[]]::new(1))
    }
    finally
    {
        Remove-Item -LiteralPath $probe -Force -ErrorAction SilentlyContinue
    }
}

function Initialize-JobProbe
{
    if ('IntoFocusJobProbe' -as [type])
    {
        return
    }
    Add-Type -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

public static class IntoFocusJobProbe
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool IsProcessInJob(
        IntPtr processHandle,
        IntPtr jobHandle,
        out bool result);

    public static bool IsInJob(int processId)
    {
        Process process = Process.GetProcessById(processId);
        try
        {
            bool result;
            if (!IsProcessInJob(process.Handle, IntPtr.Zero, out result))
            {
                throw new System.ComponentModel.Win32Exception(
                    Marshal.GetLastWin32Error());
            }
            return result;
        }
        finally
        {
            process.Dispose();
        }
    }
}
'@
}

function Test-ProcessInJob([int]$ProcessId)
{
    Initialize-JobProbe
    return [IntoFocusJobProbe]::IsInJob($ProcessId)
}

function ConvertTo-WindowsArgument([string]$Argument)
{
    if ($Argument.Length -gt 0 -and $Argument -notmatch '[\s"]')
    {
        return $Argument
    }
    $result = '"'
    $backslashes = 0
    foreach ($character in $Argument.ToCharArray())
    {
        if ($character -eq '\')
        {
            $backslashes++
        }
        elseif ($character -eq '"')
        {
            $result += '\' * ($backslashes * 2 + 1)
            $result += '"'
            $backslashes = 0
        }
        else
        {
            $result += '\' * $backslashes
            $result += $character
            $backslashes = 0
        }
    }
    $result += '\' * ($backslashes * 2)
    return $result + '"'
}

function ConvertTo-WindowsCommandLine([string[]]$Arguments)
{
    return (($Arguments | ForEach-Object {
        ConvertTo-WindowsArgument $_
    }) -join ' ')
}

function Test-ProcessStartedByTaskScheduler([int]$ProcessId)
{
    $current = $ProcessId
    for ($depth = 0; $depth -lt 8; $depth++)
    {
        $process = Get-CimInstance Win32_Process `
            -Filter "ProcessId=$current" -ErrorAction SilentlyContinue
        if ($null -eq $process)
        {
            break
        }
        $parent = [int]$process.ParentProcessId
        $scheduler = Get-CimInstance Win32_Service `
            -Filter "ProcessId=$parent" -ErrorAction SilentlyContinue |
            Where-Object Name -eq 'Schedule'
        if ($null -ne $scheduler)
        {
            return $true
        }
        if ($parent -eq $PID)
        {
            return $false
        }
        $current = $parent
    }
    return $false
}

function Stop-ProcessTree([int]$ProcessId)
{
    $children = @(Get-CimInstance Win32_Process `
        -Filter "ParentProcessId=$ProcessId" -ErrorAction SilentlyContinue)
    foreach ($child in $children)
    {
        Stop-ProcessTree ([int]$child.ProcessId)
    }
    Stop-Process -Id $ProcessId -Force -ErrorAction SilentlyContinue
}

function Start-IndependentProcess(
    [string]$FilePath,
    [string[]]$Arguments)
{
    $commandLine = ConvertTo-WindowsCommandLine $Arguments
    if (-not (Test-ProcessInJob $PID))
    {
        return Start-Process -FilePath $FilePath `
            -ArgumentList $commandLine -PassThru
    }

    $taskName = 'IntoFocus-Launch-' + [Guid]::NewGuid().ToString('N')
    $registeredTask = $null
    $startedProcessId = $null
    try
    {
        $service = New-Object -ComObject Schedule.Service
        $service.Connect()
        $folder = $service.GetFolder('\')
        $definition = $service.NewTask(0)
        $definition.RegistrationInfo.Description =
            'Temporary Into Focus supervised launch'
        $definition.Principal.LogonType = 3
        $definition.Principal.RunLevel = 0
        $definition.Settings.AllowDemandStart = $true
        $definition.Settings.ExecutionTimeLimit = 'PT0S'
        $definition.Settings.MultipleInstances = 1
        $action = $definition.Actions.Create(0)
        $action.Path = $FilePath
        $action.Arguments = $commandLine
        $action.WorkingDirectory = [System.IO.Path]::GetDirectoryName($FilePath)
        $registeredTask = $folder.RegisterTaskDefinition(
            $taskName,
            $definition,
            6,
            $null,
            $null,
            3,
            $null)
        $runningTask = $registeredTask.Run($null)
        $deadline = (Get-Date).AddSeconds(10)
        do
        {
            Start-Sleep -Milliseconds 100
            $startedProcessId = [int]$runningTask.EnginePID
        }
        while ($startedProcessId -le 0 -and (Get-Date) -lt $deadline)
        if ($startedProcessId -le 0)
        {
            throw 'Task Scheduler did not start the independent application process.'
        }
        $startedProcess = Get-Process -Id $startedProcessId -ErrorAction Stop
        if (-not (Test-ProcessStartedByTaskScheduler $startedProcessId))
        {
            throw 'Task Scheduler did not own the independent application process.'
        }
        $folder.DeleteTask($taskName, 0)
        $registeredTask = $null
        return $startedProcess
    }
    catch
    {
        $launchFailure = $_.Exception.Message
        if ($startedProcessId -gt 0)
        {
            Stop-ProcessTree $startedProcessId
        }
        if ($null -ne $registeredTask)
        {
            try
            {
                $folder.DeleteTask($taskName, 0)
                $registeredTask = $null
            }
            catch
            {
                $cleanupFailure = $_.Exception.Message
                throw (
                    'The installed application could not be launched independently: ' +
                    "$launchFailure The temporary task also could not be removed: " +
                    $cleanupFailure)
            }
        }
        throw "The installed application could not be launched independently: $launchFailure"
    }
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
        $name = $Matches[2]
        if ($hashes.ContainsKey($name))
        {
            throw "The checksum manifest repeats $name."
        }
        $hashes[$name] = $Matches[1].ToUpperInvariant()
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

function Expand-VerifiedPackage(
    [string]$ArchivePath,
    [string]$Destination,
    [hashtable]$Hashes,
    [switch]$LegacyManifest)
{
    Add-Type -AssemblyName System.IO.Compression
    New-Item -ItemType Directory -Force -Path $Destination | Out-Null
    $seen = @{}
    $stream = [System.IO.File]::OpenRead($ArchivePath)
    try
    {
        $zip = [System.IO.Compression.ZipArchive]::new(
            $stream,
            [System.IO.Compression.ZipArchiveMode]::Read)
        try
        {
            if ($zip.Entries.Count -ne $PackageLimits.Count)
            {
                throw 'The release archive does not contain the expected files.'
            }
            foreach ($entry in $zip.Entries)
            {
                $name = $entry.FullName
                if (-not $PackageLimits.ContainsKey($name) -or
                    [System.IO.Path]::IsPathRooted($name) -or
                    $name.Contains('/') -or
                    $name.Contains('\'))
                {
                    throw 'The release archive contains an unexpected path.'
                }
                if ($seen.ContainsKey($name))
                {
                    throw "The release archive repeats $name."
                }
                $fileType = ($entry.ExternalAttributes -shr 16) -band 0xF000
                if ($fileType -eq 0xA000)
                {
                    throw 'The release archive contains a symbolic link.'
                }
                if ($entry.Length -gt $PackageLimits[$name] -or $entry.Length -lt 0)
                {
                    throw "The release archive entry $name is too large."
                }
                $seen[$name] = $true
                $target = Join-Path $Destination $name
                $input = $entry.Open()
                $output = [System.IO.File]::Create($target)
                try
                {
                    $buffer = [byte[]]::new(81920)
                    $copied = 0
                    while (($read = $input.Read($buffer, 0, $buffer.Length)) -gt 0)
                    {
                        $copied += $read
                        if ($copied -gt $PackageLimits[$name])
                        {
                            throw "The release archive entry $name is too large."
                        }
                        $output.Write($buffer, 0, $read)
                    }
                }
                finally
                {
                    $output.Dispose()
                    $input.Dispose()
                }
            }
        }
        finally
        {
            $zip.Dispose()
        }
    }
    finally
    {
        $stream.Dispose()
    }
    foreach ($name in $PackageLimits.Keys)
    {
        if (-not $seen.ContainsKey($name))
        {
            throw "The release archive is missing $name."
        }
        if ($Hashes.ContainsKey($name))
        {
            Assert-FileHash (Join-Path $Destination $name) $Hashes[$name]
        }
        elseif (-not $LegacyManifest -or $name -ne $Readme)
        {
            throw "The checksum manifest is missing $name."
        }
    }
}

function Install-StagedFiles(
    [string]$Source,
    [string]$Destination,
    [string]$Backup,
    [hashtable]$Hashes,
    [scriptblock]$AfterInstall)
{
    New-Item -ItemType Directory -Force -Path $Destination, $Backup | Out-Null
    $hadFiles = @{}
    foreach ($name in $PackageLimits.Keys)
    {
        $target = Join-Path $Destination $name
        $hadFiles[$name] = Test-Path -LiteralPath $target
        if ($hadFiles[$name])
        {
            Copy-Item -LiteralPath $target `
                -Destination (Join-Path $Backup $name) -Force
        }
        Copy-Item -LiteralPath (Join-Path $Source $name) `
            -Destination "$target.installing" -Force
        if ($Hashes.ContainsKey($name))
        {
            Assert-FileHash "$target.installing" $Hashes[$name]
        }
    }
    try
    {
        foreach ($name in $PackageLimits.Keys)
        {
            Move-Item -LiteralPath (
                Join-Path $Destination "$name.installing") `
                -Destination (Join-Path $Destination $name) -Force
        }
        foreach ($name in $PackageLimits.Keys)
        {
            if ($Hashes.ContainsKey($name))
            {
                Assert-FileHash (Join-Path $Destination $name) $Hashes[$name]
            }
        }
        if ($null -ne $AfterInstall)
        {
            & $AfterInstall
        }
    }
    catch
    {
        foreach ($name in $PackageLimits.Keys)
        {
            $target = Join-Path $Destination $name
            $previous = Join-Path $Backup $name
            if ($hadFiles[$name])
            {
                Copy-Item -LiteralPath $previous -Destination $target -Force
            }
            elseif (Test-Path -LiteralPath $target)
            {
                Remove-Item -LiteralPath $target -Force
            }
            Remove-Item -LiteralPath "$target.installing" -Force `
                -ErrorAction SilentlyContinue
        }
        throw
    }
}

function Set-IntoFocusShortcut(
    [string]$Path,
    [string]$TargetPath,
    [string]$Arguments)
{
    if (-not (Test-Path -LiteralPath $TargetPath -PathType Leaf))
    {
        throw "The shortcut target does not exist: $TargetPath"
    }
    $directory = Split-Path -Parent $Path
    New-Item -ItemType Directory -Force -Path $directory | Out-Null
    $temporaryPath = Join-Path $directory (
        '.into-focus-shortcut-' + [Guid]::NewGuid().ToString('N') + '.lnk')
    try
    {
        $shell = New-Object -ComObject WScript.Shell
        $shortcut = $shell.CreateShortcut($temporaryPath)
        $shortcut.TargetPath = $TargetPath
        $shortcut.Arguments = $Arguments
        $shortcut.WorkingDirectory = Split-Path -Parent $TargetPath
        $shortcut.IconLocation = "$TargetPath,0"
        $shortcut.Description = 'Into Focus'
        $shortcut.Save()
        Move-Item -LiteralPath $temporaryPath -Destination $Path -Force
    }
    finally
    {
        Remove-Item -LiteralPath $temporaryPath -Force `
            -ErrorAction SilentlyContinue
    }
}

function Update-IntoFocusShortcuts(
    [string]$TargetPath,
    [switch]$CreateDesktopShortcut,
    [string]$DesktopDirectory,
    [switch]$CreateStartMenuShortcut,
    [string]$StartMenuProgramsDirectory)
{
    $requests = @()
    if ($CreateDesktopShortcut)
    {
        if ([string]::IsNullOrWhiteSpace($DesktopDirectory))
        {
            throw 'The current-user Desktop folder is unavailable.'
        }
        $requests += [pscustomobject]@{
            Path = Join-Path $DesktopDirectory 'Into Focus.lnk'
        }
    }
    if ($CreateStartMenuShortcut)
    {
        if ([string]::IsNullOrWhiteSpace($StartMenuProgramsDirectory))
        {
            throw 'The current-user Start menu folder is unavailable.'
        }
        $requests += [pscustomobject]@{
            Path = Join-Path $StartMenuProgramsDirectory 'Into Focus.lnk'
        }
    }
    if ($requests.Count -eq 0)
    {
        return
    }

    $states = @()
    try
    {
        foreach ($request in $requests)
        {
            $backup = $null
            $existed = Test-Path -LiteralPath $request.Path -PathType Leaf
            if ($existed)
            {
                $backup = $request.Path + '.backup-' +
                    [Guid]::NewGuid().ToString('N')
                Copy-Item -LiteralPath $request.Path `
                    -Destination $backup -Force
            }
            $states += [pscustomobject]@{
                Path = $request.Path
                Existed = $existed
                Backup = $backup
            }
        }
        foreach ($request in $requests)
        {
            Set-IntoFocusShortcut `
                $request.Path `
                $TargetPath `
                '--supervisor'
        }
    }
    catch
    {
        foreach ($state in $states)
        {
            if ($state.Existed)
            {
                Copy-Item -LiteralPath $state.Backup `
                    -Destination $state.Path -Force
            }
            else
            {
                Remove-Item -LiteralPath $state.Path -Force `
                    -ErrorAction SilentlyContinue
            }
        }
        throw
    }
    finally
    {
        foreach ($state in $states)
        {
            if ($null -ne $state.Backup)
            {
                Remove-Item -LiteralPath $state.Backup -Force `
                    -ErrorAction SilentlyContinue
            }
        }
    }
}

function New-TestArchive(
    [string]$Path,
    [string[]]$Entries,
    [int]$FinalEntryAttributes = 0)
{
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $stream = [System.IO.File]::Create($Path)
    try
    {
        $zip = [System.IO.Compression.ZipArchive]::new(
            $stream,
            [System.IO.Compression.ZipArchiveMode]::Create)
        try
        {
            foreach ($name in $Entries)
            {
                $entry = $zip.CreateEntry($name)
                if ($entry.FullName -eq $Entries[-1])
                {
                    $entry.ExternalAttributes = $FinalEntryAttributes
                }
                $writer = [System.IO.StreamWriter]::new($entry.Open())
                try
                {
                    $writer.Write($name)
                }
                finally
                {
                    $writer.Dispose()
                }
            }
        }
        finally
        {
            $zip.Dispose()
        }
    }
    finally
    {
        $stream.Dispose()
    }
}

function Assert-ArchiveRejected(
    [string]$ArchivePath,
    [string]$Destination,
    [hashtable]$Hashes)
{
    try
    {
        Expand-VerifiedPackage $ArchivePath $Destination $Hashes
        throw 'The self-test did not reject the unsafe archive.'
    }
    catch
    {
        if ($_.Exception.Message -eq 'The self-test did not reject the unsafe archive.')
        {
            throw
        }
    }
}

function Invoke-SelfTest
{
    $root = Join-Path ([System.IO.Path]::GetTempPath()) (
        'into-focus-installer-test-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path $root | Out-Null
    try
    {
        if ((Get-RuntimeIdentifier -NativeArchitecture 'ARM64' -ProcessArchitecture 'X64') -ne
            'win-arm64' -or
            (Get-RuntimeIdentifier -NativeArchitecture '' -ProcessArchitecture 'X64') -ne
            'win-x64')
        {
            throw 'The architecture selection self-test failed.'
        }
        $trustedRedirect = [Uri](
            'https://github.com/jaredfholgate/into-focus/releases/tag/v1.2.3')
        if ((Resolve-ReleaseTag $trustedRedirect) -ne 'v1.2.3')
        {
            throw 'The latest-release redirect self-test failed.'
        }
        try
        {
            Resolve-ReleaseTag (
                [Uri]'https://example.test/jaredfholgate/into-focus/releases/tag/v1.2.3')
            throw 'The self-test did not reject an untrusted release redirect.'
        }
        catch
        {
            if ($_.Exception.Message -eq
                'The self-test did not reject an untrusted release redirect.')
            {
                throw
            }
        }
        $defaultInstall = Join-Path $root 'default-install'
        $customData = Join-Path $root 'custom-data'
        if ((Resolve-DataDirectory '' $defaultInstall) -ne $defaultInstall -or
            (Resolve-DataDirectory $customData $defaultInstall) -ne $customData)
        {
            throw 'The data-directory selection self-test failed.'
        }
        New-Item -ItemType Directory -Force -Path $defaultInstall | Out-Null
        [System.IO.File]::WriteAllText(
            (Join-Path $defaultInstall $DataLocationFile),
            $customData)
        if ((Resolve-DataDirectory '' $defaultInstall) -ne $customData)
        {
            throw 'The saved custom data directory was not retained.'
        }
        Assert-DataDirectoryWritable $customData
        try
        {
            Resolve-DataDirectory 'relative-data' $defaultInstall
            throw 'The self-test did not reject a relative data directory.'
        }
        catch
        {
            if ($_.Exception.Message -eq
                'The self-test did not reject a relative data directory.')
            {
                throw
            }
        }
        $source = Join-Path $root 'source'
        New-Item -ItemType Directory -Force -Path $source | Out-Null
        foreach ($name in $PackageLimits.Keys)
        {
            [System.IO.File]::WriteAllText((Join-Path $source $name), "$name fixture")
        }
        $archive = Join-Path $root 'IntoFocus-win-x64.zip'
        Compress-Archive -Path (
            $PackageLimits.Keys | ForEach-Object { Join-Path $source $_ }) `
            -DestinationPath $archive
        $manifest = Join-Path $root 'manifest.sha256'
        $hashLines = @(
            "$((Get-FileHash $archive -Algorithm SHA256).Hash)  $(Split-Path $archive -Leaf)"
        )
        foreach ($name in $PackageLimits.Keys)
        {
            $hashLines += "$((Get-FileHash (Join-Path $source $name) -Algorithm SHA256).Hash)  $name"
        }
        Set-Content -LiteralPath $manifest -Encoding Ascii -Value $hashLines
        $parsed = Read-Manifest $manifest @(
            (Split-Path $archive -Leaf),
            $Executable,
            $Notice,
            $Readme)
        Assert-FileHash $archive $parsed[(Split-Path $archive -Leaf)]
        $extracted = Join-Path $root 'extracted'
        Expand-VerifiedPackage $archive $extracted $parsed
        $legacyHashes = @{}
        foreach ($name in @($Executable, $Notice))
        {
            $legacyHashes[$name] = $parsed[$name]
        }
        Expand-VerifiedPackage $archive (Join-Path $root 'legacy-extracted') `
            $legacyHashes -LegacyManifest

        $installed = Join-Path $root 'installed'
        New-Item -ItemType Directory -Force -Path $installed | Out-Null
        foreach ($name in $PackageLimits.Keys)
        {
            [System.IO.File]::WriteAllText(
                (Join-Path $installed $name),
                "$name previous")
        }
        $preservedData = Join-Path $installed 'settings.json'
        [System.IO.File]::WriteAllText($preservedData, 'existing settings')
        try
        {
            Install-StagedFiles $source $installed (Join-Path $root 'rollback') $parsed {
                throw 'Simulated post-install failure.'
            }
            throw 'The self-test did not exercise installer rollback.'
        }
        catch
        {
            if ($_.Exception.Message -eq 'The self-test did not exercise installer rollback.')
            {
                throw
            }
        }
        foreach ($name in $PackageLimits.Keys)
        {
            if ([System.IO.File]::ReadAllText((Join-Path $installed $name)) -ne
                "$name previous")
            {
                throw "Installer rollback did not restore $name."
            }
        }
        if ([System.IO.File]::ReadAllText($preservedData) -ne
            'existing settings')
        {
            throw 'Installer rollback changed files outside the package.'
        }
        Install-StagedFiles $source $installed (
            Join-Path $root 'successful-reinstall') $parsed
        if ([System.IO.File]::ReadAllText($preservedData) -ne
            'existing settings')
        {
            throw 'Successful reinstall changed files outside the package.'
        }
        $shortcutExecutable = Join-Path $installed $Executable
        $desktop = Join-Path $root 'redirected-desktop'
        $startMenuPrograms = Join-Path $root 'start-menu\Programs'
        Update-IntoFocusShortcuts `
            $shortcutExecutable `
            -DesktopDirectory $desktop `
            -StartMenuProgramsDirectory $startMenuPrograms
        if ((Test-Path -LiteralPath $desktop) -or
            (Test-Path -LiteralPath $startMenuPrograms))
        {
            throw 'Shortcuts were created without opt-in switches.'
        }
        Update-IntoFocusShortcuts `
            $shortcutExecutable `
            -CreateDesktopShortcut `
            -DesktopDirectory $desktop `
            -StartMenuProgramsDirectory $startMenuPrograms
        $desktopShortcut = Join-Path $desktop 'Into Focus.lnk'
        $startMenuShortcut = Join-Path $startMenuPrograms 'Into Focus.lnk'
        if (-not (Test-Path -LiteralPath $desktopShortcut -PathType Leaf) -or
            (Test-Path -LiteralPath $startMenuShortcut))
        {
            throw 'Desktop and Start menu shortcut switches were not independent.'
        }
        Set-IntoFocusShortcut $startMenuShortcut `
            $shortcutExecutable '--background'
        Update-IntoFocusShortcuts `
            $shortcutExecutable `
            -CreateDesktopShortcut `
            -DesktopDirectory $desktop `
            -StartMenuProgramsDirectory $startMenuPrograms
        $shell = New-Object -ComObject WScript.Shell
        if ($shell.CreateShortcut($startMenuShortcut).Arguments -ne
            '--background')
        {
            throw 'Updating only the Desktop shortcut changed the Start menu shortcut.'
        }
        Update-IntoFocusShortcuts `
            $shortcutExecutable `
            -CreateDesktopShortcut `
            -DesktopDirectory $desktop `
            -CreateStartMenuShortcut `
            -StartMenuProgramsDirectory $startMenuPrograms
        foreach ($shortcutPath in @($desktopShortcut, $startMenuShortcut))
        {
            $shortcut = $shell.CreateShortcut($shortcutPath)
            if ($shortcut.TargetPath -ine $shortcutExecutable -or
                $shortcut.Arguments -ne '--supervisor' -or
                $shortcut.WorkingDirectory -ine $installed)
            {
                throw "The shortcut target or arguments are incorrect: $shortcutPath"
            }
        }
        $probeProcess = Start-IndependentProcess (
            [System.Diagnostics.Process]::GetCurrentProcess().MainModule.FileName
        ) @('-NoProfile', '-NonInteractive', '-Command', 'Start-Sleep -Seconds 15')
        try
        {
            Start-Sleep -Seconds 2
            $probeProcess.Refresh()
            if ($probeProcess.HasExited)
            {
                throw 'The independent process launch self-test exited early.'
            }
        }
        finally
        {
            Stop-ProcessTree $probeProcess.Id
        }

        $unsafe = Join-Path $root 'unsafe.zip'
        New-TestArchive $unsafe @('../outside.txt', $Executable, $Notice)
        Assert-ArchiveRejected $unsafe (Join-Path $root 'unsafe-output') $parsed

        $absolute = Join-Path $root 'absolute.zip'
        New-TestArchive $absolute @('/absolute.txt', $Executable, $Notice)
        Assert-ArchiveRejected $absolute (Join-Path $root 'absolute-output') $parsed

        $duplicate = Join-Path $root 'duplicate.zip'
        New-TestArchive $duplicate @($Executable, $Readme, $Readme)
        Assert-ArchiveRejected $duplicate (Join-Path $root 'duplicate-output') $parsed

        $symlink = Join-Path $root 'symlink.zip'
        $unsignedAttributes = [uint32]::Parse(
            'A1FF0000',
            [System.Globalization.NumberStyles]::HexNumber)
        $symlinkAttributes = [System.BitConverter]::ToInt32(
            [System.BitConverter]::GetBytes($unsignedAttributes),
            0)
        New-TestArchive $symlink @($Executable, $Notice, $Readme) `
            $symlinkAttributes
        Assert-ArchiveRejected $symlink (Join-Path $root 'symlink-output') $parsed

        $oversizedSource = Join-Path $root 'oversized-source'
        New-Item -ItemType Directory -Force -Path $oversizedSource | Out-Null
        [System.IO.File]::WriteAllText(
            (Join-Path $oversizedSource $Executable),
            'executable')
        [System.IO.File]::WriteAllText(
            (Join-Path $oversizedSource $Notice),
            'notice')
        [System.IO.File]::WriteAllBytes(
            (Join-Path $oversizedSource $Readme),
            [byte[]]::new(1MB + 1))
        $oversized = Join-Path $root 'oversized.zip'
        Compress-Archive -Path (
            $PackageLimits.Keys |
                ForEach-Object { Join-Path $oversizedSource $_ }) `
            -DestinationPath $oversized
        Assert-ArchiveRejected $oversized (Join-Path $root 'oversized-output') $parsed

        $tampered = Join-Path $root 'tampered.zip'
        Copy-Item $archive $tampered
        $badHashes = @{} + $parsed
        $badHashes[(Split-Path $tampered -Leaf)] = ('0' * 64)
        try
        {
            Assert-FileHash $tampered $badHashes[(Split-Path $tampered -Leaf)]
            throw 'The self-test did not reject a checksum mismatch.'
        }
        catch
        {
            if ($_.Exception.Message -eq 'The self-test did not reject a checksum mismatch.')
            {
                throw
            }
        }
        Write-Output 'Installer architecture, archive, extraction, checksum, rollback, and independent launch self-tests passed.'
    }
    finally
    {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}

function Resolve-ReleaseTag([System.Uri]$Location)
{
    if ($null -eq $Location -or
        $Location.Scheme -ne 'https' -or
        $Location.Host -ine 'github.com' -or
        -not $Location.IsDefaultPort -or
        -not [string]::IsNullOrEmpty($Location.UserInfo) -or
        -not [string]::IsNullOrEmpty($Location.Query) -or
        -not [string]::IsNullOrEmpty($Location.Fragment) -or
        $Location.AbsolutePath -notmatch
            '^/jaredfholgate/into-focus/releases/tag/(v\d+\.\d+\.\d+)$')
    {
        throw 'GitHub latest-release redirect is not trusted.'
    }
    return $Matches[1]
}

function Get-ReleaseTag
{
    if (-not [string]::IsNullOrWhiteSpace($Version))
    {
        $normalized = $Version.TrimStart('v', 'V')
        if ($normalized -notmatch '^\d+\.\d+\.\d+$')
        {
            throw 'Version must be X.Y.Z or vX.Y.Z.'
        }
        return "v$normalized"
    }
    $handler = [System.Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $false
    $client = [System.Net.Http.HttpClient]::new($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(60)
    $client.DefaultRequestHeaders.UserAgent.ParseAdd('IntoFocus-Installer')
    try
    {
        $responseTask = $client.GetAsync(
            "https://github.com/$Repository/releases/latest",
            [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead)
        $response = $responseTask.GetAwaiter().GetResult()
        try
        {
            $status = [int]$response.StatusCode
            if ($status -eq 404)
            {
                throw 'No published stable release is available yet.'
            }
            if ($status -lt 300 -or $status -ge 400)
            {
                throw "GitHub latest-release check failed ($status)."
            }
            return Resolve-ReleaseTag $response.Headers.Location
        }
        finally
        {
            $response.Dispose()
        }
    }
    finally
    {
        $client.Dispose()
    }
}

if ($SelfTest)
{
    Invoke-SelfTest
    return
}

$tag = Get-ReleaseTag
$rid = Get-RuntimeIdentifier
$resolvedDataDirectory = Resolve-DataDirectory $DataDirectory $InstallDirectory
Assert-DataDirectoryWritable $resolvedDataDirectory
$archive = "IntoFocus-$rid.zip"
$manifest = "IntoFocus-$rid.sha256"
$staging = Join-Path ([System.IO.Path]::GetTempPath()) (
    "into-focus-$tag-" + [Guid]::NewGuid().ToString('N'))
$backup = Join-Path $staging 'backup'
$contents = Join-Path $staging 'contents'
New-Item -ItemType Directory -Force -Path $backup, $contents | Out-Null

try
{
    foreach ($name in @($archive, $manifest))
    {
        $expectedUrl =
            "https://github.com/$Repository/releases/download/$tag/$name"
        Invoke-WebRequest -UseBasicParsing `
            -Uri $expectedUrl `
            -OutFile (Join-Path $staging $name)
    }
    if ((Get-Item -LiteralPath (Join-Path $staging $archive)).Length -gt (200MB))
    {
        throw 'The downloaded release archive is unexpectedly large.'
    }
    if ((Get-Item -LiteralPath (Join-Path $staging $manifest)).Length -gt (64KB))
    {
        throw 'The downloaded checksum manifest is unexpectedly large.'
    }

    $hashes = Read-Manifest (Join-Path $staging $manifest) @(
        $Executable,
        $Notice)
    $releaseVersion = [Version]($tag.TrimStart('v', 'V'))
    $legacyManifest = -not $hashes.ContainsKey($archive) -or
        -not $hashes.ContainsKey($Readme)
    if ($legacyManifest)
    {
        if ($rid -ne 'win-x64' -or $releaseVersion -gt [Version]'0.3.0')
        {
            throw 'The release archive is missing a complete checksum manifest.'
        }
        Expand-VerifiedPackage (Join-Path $staging $archive) $contents `
            $hashes -LegacyManifest
    }
    else
    {
        Assert-FileHash (Join-Path $staging $archive) $hashes[$archive]
        Expand-VerifiedPackage (Join-Path $staging $archive) $contents $hashes
    }

    $installedExecutable = Join-Path $InstallDirectory $Executable
    $running = @(Get-CimInstance Win32_Process -Filter "Name='$Executable'" |
        Where-Object { $_.ExecutablePath -ieq $installedExecutable })
    if ($running.Count -gt 0)
    {
        throw 'Exit Into Focus from the tray before running this installer.'
    }

    $dataLocation = Join-Path $InstallDirectory $DataLocationFile
    $hadDataLocation = Test-Path -LiteralPath $dataLocation -PathType Leaf
    $previousDataLocation = if ($hadDataLocation)
    {
        [System.IO.File]::ReadAllText($dataLocation)
    }
    else
    {
        $null
    }
    try
    {
        Install-StagedFiles $contents $InstallDirectory $backup $hashes {
            [System.IO.File]::WriteAllText(
                $dataLocation,
                $resolvedDataDirectory,
                [System.Text.UTF8Encoding]::new($false))
            if (-not $NoStart)
            {
                $started = Start-IndependentProcess `
                    $installedExecutable @('--supervisor')
                Start-Sleep -Seconds 5
                $started.Refresh()
                $supervisedChild = Get-CimInstance Win32_Process `
                    -Filter "ParentProcessId=$($started.Id)" |
                    Where-Object Name -eq $Executable
                if ($started.HasExited -or $null -eq $supervisedChild)
                {
                    if (-not $started.HasExited)
                    {
                        Stop-ProcessTree $started.Id
                    }
                    throw 'The installed release did not remain responsive after starting.'
                }
            }
        }
    }
    catch
    {
        if ($hadDataLocation)
        {
            [System.IO.File]::WriteAllText(
                $dataLocation,
                $previousDataLocation,
                [System.Text.UTF8Encoding]::new($false))
        }
        elseif (Test-Path -LiteralPath $dataLocation)
        {
            Remove-Item -LiteralPath $dataLocation -Force
        }
        throw
    }

    $desktopDirectory =
        [Environment]::GetFolderPath(
            [Environment+SpecialFolder]::DesktopDirectory)
    $startMenuDirectory =
        [Environment]::GetFolderPath(
            [Environment+SpecialFolder]::StartMenu)
    $startMenuProgramsDirectory = if (
        -not [string]::IsNullOrWhiteSpace($startMenuDirectory))
    {
        Join-Path $startMenuDirectory 'Programs'
    }
    else
    {
        $null
    }
    Update-IntoFocusShortcuts `
        $installedExecutable `
        -CreateDesktopShortcut:$DesktopShortcut `
        -DesktopDirectory $desktopDirectory `
        -CreateStartMenuShortcut:$StartMenuShortcut `
        -StartMenuProgramsDirectory $startMenuProgramsDirectory

    Write-Output "Installed Into Focus $tag for $rid at $InstallDirectory with data at $resolvedDataDirectory."
}
finally
{
    if (Test-Path -LiteralPath $staging)
    {
        Remove-Item -LiteralPath $staging -Recurse -Force
    }
}
