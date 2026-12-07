[CmdletBinding()]
param(
    [ValidateRange(0, 2147483647)]
    [int]$ProcessId = 0,
    [Parameter(Mandatory = $true)]
    [ValidateSet('Idle','Conversation','SpeechRecognition','SpeechSynthesis','CameraPreview','CameraRecording','ImageUnderstanding','BrowserAutomation','SkillSandbox','McpRequest','FileOperations')]
    [string]$Scenario,
    [ValidateRange(10, 3600)]
    [int]$DurationSeconds = 120,
    [ValidateRange(1, 10)]
    [int]$IntervalSeconds = 1,
    [string]$OutputDirectory,
    [string]$AppCommitSha = $env:GITHUB_SHA,
    [switch]$SelfTest
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not $SelfTest -and ($null -eq $AppCommitSha -or $AppCommitSha.Length -ne 40 -or $AppCommitSha -match '[^0-9a-fA-F]')) {
    throw "A full 40-character AppCommitSha is required for real captures. Pass -AppCommitSha from git rev-parse HEAD or use GITHUB_SHA in CI."
}
if (-not $SelfTest) {
    $AppCommitSha = $AppCommitSha.ToLowerInvariant()
}

function Get-LayalCpuPercent {
    param(
        [double]$CpuSecondsDelta,
        [double]$ElapsedSeconds,
        [int]$LogicalProcessorCount
    )

    if ($CpuSecondsDelta -lt 0 -or $ElapsedSeconds -le 0 -or $LogicalProcessorCount -le 0) {
        return [double]::NaN
    }
    if ($CpuSecondsDelta -eq 0) { return 0.0 }

    $percentage = ($CpuSecondsDelta / ($ElapsedSeconds * $LogicalProcessorCount)) * 100.0
    if ([double]::IsNaN($percentage) -or [double]::IsInfinity($percentage)) {
        return [double]::NaN
    }
    return [Math]::Min(100.0, [Math]::Max(0.0, $percentage))
}
function Get-LayalPercentile {
    param([double[]]$Values, [double]$Percentile)
    if ($null -eq $Values -or $Values.Count -eq 0) { return $null }
    $ordered = @($Values | Sort-Object)
    $index = [int][Math]::Ceiling($Percentile * $ordered.Count) - 1
    $index = [Math]::Max(0, [Math]::Min($ordered.Count - 1, $index))
    return [double]$ordered[$index]
}

if ($SelfTest) {
    $cpuOneCore = Get-LayalCpuPercent -CpuSecondsDelta 0.5 -ElapsedSeconds 1 -LogicalProcessorCount 1
    $cpuFourCores = Get-LayalCpuPercent -CpuSecondsDelta 1 -ElapsedSeconds 1 -LogicalProcessorCount 4
    $cpuClamped = Get-LayalCpuPercent -CpuSecondsDelta 9 -ElapsedSeconds 1 -LogicalProcessorCount 2
    $cpuInvalid = Get-LayalCpuPercent -CpuSecondsDelta -1 -ElapsedSeconds 1 -LogicalProcessorCount 4
    if ([Math]::Abs($cpuOneCore - 50.0) -gt 0.001) { throw 'CPU normalization test failed for one logical processor.' }
    if ([Math]::Abs($cpuFourCores - 25.0) -gt 0.001) { throw 'CPU normalization test failed for four logical processors.' }
    if ($cpuClamped -ne 100.0) { throw 'CPU upper-bound test failed.' }
    if (-not [double]::IsNaN($cpuInvalid)) { throw 'Invalid CPU deltas must remain untrusted.' }
    if ((Get-LayalPercentile -Values @(1, 2, 3, 4, 100) -Percentile 0.95) -ne 100.0) { throw 'P95 calculation test failed.' }
    Write-Output 'PASS: field performance collector calculation self-tests.'
    return
}

if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) { throw 'Field performance collection requires an interactive Windows device.' }

if ($ProcessId -eq 0) {
    $candidates = @(Get-Process -Name 'Layal' -ErrorAction SilentlyContinue)
    if ($candidates.Count -ne 1) {
        throw "Expected exactly one Layal process; found $($candidates.Count). Close extra windows or supply -ProcessId explicitly."
    }
    $ProcessId = $candidates[0].Id
}

$process = Get-Process -Id $ProcessId -ErrorAction Stop
if ($process.ProcessName -ne 'Layal') { throw "PID $ProcessId is not the Layal process." }
$executablePath = $process.MainModule.FileName
if ([IO.Path]::GetFileName($executablePath) -ne 'Layal.exe') { throw 'The selected process executable is not Layal.exe.' }
$executableFile = Get-Item -LiteralPath $executablePath
$applicationVersion = $executableFile.VersionInfo.ProductVersion
if ([string]::IsNullOrWhiteSpace($applicationVersion)) { $applicationVersion = $executableFile.VersionInfo.FileVersion }

$logicalProcessors = [Environment]::ProcessorCount
if ($logicalProcessors -lt 1) { throw 'Windows did not report a valid logical processor count.' }

$os = Get-CimInstance -ClassName Win32_OperatingSystem
$computer = Get-CimInstance -ClassName Win32_ComputerSystem
$processorInfo = Get-CimInstance -ClassName Win32_Processor | Select-Object -First 1
$videoControllers = @(Get-CimInstance -ClassName Win32_VideoController | ForEach-Object {
    [pscustomobject]@{
        name = $_.Name
        driverVersion = $_.DriverVersion
        reportedDedicatedAdapterBytes = if ($null -ne $_.AdapterRAM) { [int64]$_.AdapterRAM } else { $null }
    }
})

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $root "artifacts/field-performance/$stamp-$Scenario"
}
if (-not [IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory = Join-Path $root $OutputDirectory }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

$samples = [System.Collections.Generic.List[object]]::new()
$startedAt = [DateTimeOffset]::UtcNow
$stopwatch = [Diagnostics.Stopwatch]::StartNew()
$previousCpuSeconds = $process.CPU
$previousSampleSeconds = 0.0

Write-Output "Sampling only Layal.exe (PID $ProcessId) for $DurationSeconds seconds. Scenario: $Scenario"
while ($stopwatch.Elapsed.TotalSeconds -lt $DurationSeconds) {
    $remaining = $DurationSeconds - $stopwatch.Elapsed.TotalSeconds
    if ($remaining -gt 0) {
        Start-Sleep -Milliseconds ([int][Math]::Min($IntervalSeconds * 1000, [Math]::Ceiling($remaining * 1000)))
    }

    $process.Refresh()
    if ($process.HasExited -or $process.ProcessName -ne 'Layal') {
        throw 'Layal exited or the selected process identity changed during sampling; this capture is incomplete.'
    }

    $elapsedSeconds = $stopwatch.Elapsed.TotalSeconds
    $cpuSeconds = $process.CPU
    $cpuArgs = @{
        CpuSecondsDelta = ($cpuSeconds - $previousCpuSeconds)
        ElapsedSeconds = ($elapsedSeconds - $previousSampleSeconds)
        LogicalProcessorCount = $logicalProcessors
    }
    $cpuPercent = Get-LayalCpuPercent @cpuArgs
    $samples.Add([pscustomobject]@{
        capturedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
        elapsedSeconds = [Math]::Round($elapsedSeconds, 3)
        cpuPercentNormalized = if ([double]::IsNaN($cpuPercent)) { $null } else { [Math]::Round($cpuPercent, 2) }
        workingSetBytes = [int64]$process.WorkingSet64
        privateBytes = [int64]$process.PrivateMemorySize64
        threadCount = [int]$process.Threads.Count
        handleCount = [int]$process.HandleCount
    })
    $previousCpuSeconds = $cpuSeconds
    $previousSampleSeconds = $elapsedSeconds
}
$stopwatch.Stop()
if ($samples.Count -lt 2) { throw 'The capture produced fewer than two samples and is not usable.' }

$cpuValues = @($samples | Where-Object { $null -ne $_.cpuPercentNormalized } | ForEach-Object { [double]$_.cpuPercentNormalized })
$maxWorkingSet = [int64](($samples | Measure-Object -Property workingSetBytes -Maximum).Maximum)
$maxPrivateBytes = [int64](($samples | Measure-Object -Property privateBytes -Maximum).Maximum)
$maxThreads = [int](($samples | Measure-Object -Property threadCount -Maximum).Maximum)

$manifest = [pscustomobject]@{
    appCommitSha = $AppCommitSha
    schemaVersion = 1
    captureStatus = 'complete'
    scenario = $Scenario
    startedAtUtc = $startedAt.ToString('o')
    finishedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
    durationSeconds = [Math]::Round($stopwatch.Elapsed.TotalSeconds, 2)
    intervalSeconds = $IntervalSeconds
    sampleCount = $samples.Count
    application = [pscustomobject]@{
        processName = 'Layal'
        processId = $ProcessId
        productVersion = $applicationVersion
    }
    device = [pscustomobject]@{
        windowsCaption = $os.Caption
        windowsVersion = $os.Version
        windowsBuild = $os.BuildNumber
        computerManufacturer = $computer.Manufacturer
        computerModel = $computer.Model
        processorName = $processorInfo.Name
        logicalProcessorCount = $logicalProcessors
        totalPhysicalMemoryBytes = [int64]$computer.TotalPhysicalMemory
        videoControllers = $videoControllers
    }
    summary = [pscustomobject]@{
        cpuPercentP50 = Get-LayalPercentile -Values $cpuValues -Percentile 0.50
        cpuPercentP95 = Get-LayalPercentile -Values $cpuValues -Percentile 0.95
        cpuPercentMaximum = if ($cpuValues.Count -gt 0) { ($cpuValues | Measure-Object -Maximum).Maximum } else { $null }
        workingSetMaximumBytes = $maxWorkingSet
        privateBytesMaximum = $maxPrivateBytes
        threadCountMaximum = $maxThreads
    }
    explicitLimits = [pscustomobject]@{
        processGpuMemoryBytes = $null
        gpuUtilizationPercent = $null
        cpuTemperatureCelsius = $null
        firstTokenLatencyMilliseconds = $null
        speechWer = $null
        speechCer = $null
        speechMos = $null
        note = 'These values are not measured by this collector. Adapter dedicated memory is device capacity metadata, not Layal per-process VRAM usage.'
    }
    privacy = [pscustomobject]@{
        scope = 'Selected Layal.exe process only; no other process inventory, window titles, screen capture, prompts, transcripts, paths, usernames, serial numbers, or credentials.'
        storage = 'JSON and CSV are written locally. Nothing is uploaded.'
    }
}

$samplesPath = Join-Path $OutputDirectory 'samples.csv'
$manifestPath = Join-Path $OutputDirectory 'performance-capture.json'
$samples | Export-Csv -LiteralPath $samplesPath -NoTypeInformation -Encoding utf8
$manifest | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $manifestPath -Encoding utf8
Write-Output "Capture complete: $($samples.Count) samples."
Write-Output "Manifest: $manifestPath"
Write-Output "Samples: $samplesPath"
) {
    throw 'A full 40-character AppCommitSha is required for every real field performance capture. Pass -AppCommitSha (git rev-parse HEAD) or run inside a GitHub Actions job with GITHUB_SHA.'
}
if (-not $SelfTest) {
    $AppCommitSha = $AppCommitSha.ToLowerInvariant()
}

function Get-LayalCpuPercent {
    param(
        [double]$CpuSecondsDelta,
        [double]$ElapsedSeconds,
        [int]$LogicalProcessorCount
    )

    if ($CpuSecondsDelta -lt 0 -or $ElapsedSeconds -le 0 -or $LogicalProcessorCount -le 0) {
        return [double]::NaN
    }
    if ($CpuSecondsDelta -eq 0) { return 0.0 }

    $percentage = ($CpuSecondsDelta / ($ElapsedSeconds * $LogicalProcessorCount)) * 100.0
    if ([double]::IsNaN($percentage) -or [double]::IsInfinity($percentage)) {
        return [double]::NaN
    }
    return [Math]::Min(100.0, [Math]::Max(0.0, $percentage))
}

function Get-LayalPercentile {
    param([double[]]$Values, [double]$Percentile)
    if ($null -eq $Values -or $Values.Count -eq 0) { return $null }
    $ordered = @($Values | Sort-Object)
    $index = [int][Math]::Ceiling($Percentile * $ordered.Count) - 1
    $index = [Math]::Max(0, [Math]::Min($ordered.Count - 1, $index))
    return [double]$ordered[$index]
}

if ($SelfTest) {
    $cpuOneCore = Get-LayalCpuPercent -CpuSecondsDelta 0.5 -ElapsedSeconds 1 -LogicalProcessorCount 1
    $cpuFourCores = Get-LayalCpuPercent -CpuSecondsDelta 1 -ElapsedSeconds 1 -LogicalProcessorCount 4
    $cpuClamped = Get-LayalCpuPercent -CpuSecondsDelta 9 -ElapsedSeconds 1 -LogicalProcessorCount 2
    $cpuInvalid = Get-LayalCpuPercent -CpuSecondsDelta -1 -ElapsedSeconds 1 -LogicalProcessorCount 4
    if ([Math]::Abs($cpuOneCore - 50.0) -gt 0.001) { throw 'CPU normalization test failed for one logical processor.' }
    if ([Math]::Abs($cpuFourCores - 25.0) -gt 0.001) { throw 'CPU normalization test failed for four logical processors.' }
    if ($cpuClamped -ne 100.0) { throw 'CPU upper-bound test failed.' }
    if (-not [double]::IsNaN($cpuInvalid)) { throw 'Invalid CPU deltas must remain untrusted.' }
    if ((Get-LayalPercentile -Values @(1, 2, 3, 4, 100) -Percentile 0.95) -ne 100.0) { throw 'P95 calculation test failed.' }
    Write-Output 'PASS: field performance collector calculation self-tests.'
    return
}

if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) { throw 'Field performance collection requires an interactive Windows device.' }

if ($ProcessId -eq 0) {
    $candidates = @(Get-Process -Name 'Layal' -ErrorAction SilentlyContinue)
    if ($candidates.Count -ne 1) {
        throw "Expected exactly one Layal process; found $($candidates.Count). Close extra windows or supply -ProcessId explicitly."
    }
    $ProcessId = $candidates[0].Id
}

$process = Get-Process -Id $ProcessId -ErrorAction Stop
if ($process.ProcessName -ne 'Layal') { throw "PID $ProcessId is not the Layal process." }
$executablePath = $process.MainModule.FileName
if ([IO.Path]::GetFileName($executablePath) -ne 'Layal.exe') { throw 'The selected process executable is not Layal.exe.' }
$executableFile = Get-Item -LiteralPath $executablePath
$applicationVersion = $executableFile.VersionInfo.ProductVersion
if ([string]::IsNullOrWhiteSpace($applicationVersion)) { $applicationVersion = $executableFile.VersionInfo.FileVersion }

$logicalProcessors = [Environment]::ProcessorCount
if ($logicalProcessors -lt 1) { throw 'Windows did not report a valid logical processor count.' }

$os = Get-CimInstance -ClassName Win32_OperatingSystem
$computer = Get-CimInstance -ClassName Win32_ComputerSystem
$processorInfo = Get-CimInstance -ClassName Win32_Processor | Select-Object -First 1
$videoControllers = @(Get-CimInstance -ClassName Win32_VideoController | ForEach-Object {
    [pscustomobject]@{
        name = $_.Name
        driverVersion = $_.DriverVersion
        reportedDedicatedAdapterBytes = if ($null -ne $_.AdapterRAM) { [int64]$_.AdapterRAM } else { $null }
    }
})

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $root "artifacts/field-performance/$stamp-$Scenario"
}
if (-not [IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory = Join-Path $root $OutputDirectory }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

$samples = [System.Collections.Generic.List[object]]::new()
$startedAt = [DateTimeOffset]::UtcNow
$stopwatch = [Diagnostics.Stopwatch]::StartNew()
$previousCpuSeconds = $process.CPU
$previousSampleSeconds = 0.0

Write-Output "Sampling only Layal.exe (PID $ProcessId) for $DurationSeconds seconds. Scenario: $Scenario"
while ($stopwatch.Elapsed.TotalSeconds -lt $DurationSeconds) {
    $remaining = $DurationSeconds - $stopwatch.Elapsed.TotalSeconds
    if ($remaining -gt 0) {
        Start-Sleep -Milliseconds ([int][Math]::Min($IntervalSeconds * 1000, [Math]::Ceiling($remaining * 1000)))
    }

    $process.Refresh()
    if ($process.HasExited -or $process.ProcessName -ne 'Layal') {
        throw 'Layal exited or the selected process identity changed during sampling; this capture is incomplete.'
    }

    $elapsedSeconds = $stopwatch.Elapsed.TotalSeconds
    $cpuSeconds = $process.CPU
    $cpuArgs = @{
        CpuSecondsDelta = ($cpuSeconds - $previousCpuSeconds)
        ElapsedSeconds = ($elapsedSeconds - $previousSampleSeconds)
        LogicalProcessorCount = $logicalProcessors
    }
    $cpuPercent = Get-LayalCpuPercent @cpuArgs
    $samples.Add([pscustomobject]@{
        capturedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
        elapsedSeconds = [Math]::Round($elapsedSeconds, 3)
        cpuPercentNormalized = if ([double]::IsNaN($cpuPercent)) { $null } else { [Math]::Round($cpuPercent, 2) }
        workingSetBytes = [int64]$process.WorkingSet64
        privateBytes = [int64]$process.PrivateMemorySize64
        threadCount = [int]$process.Threads.Count
        handleCount = [int]$process.HandleCount
    })
    $previousCpuSeconds = $cpuSeconds
    $previousSampleSeconds = $elapsedSeconds
}
$stopwatch.Stop()
if ($samples.Count -lt 2) { throw 'The capture produced fewer than two samples and is not usable.' }

$cpuValues = @($samples | Where-Object { $null -ne $_.cpuPercentNormalized } | ForEach-Object { [double]$_.cpuPercentNormalized })
$maxWorkingSet = [int64](($samples | Measure-Object -Property workingSetBytes -Maximum).Maximum)
$maxPrivateBytes = [int64](($samples | Measure-Object -Property privateBytes -Maximum).Maximum)
$maxThreads = [int](($samples | Measure-Object -Property threadCount -Maximum).Maximum)

$manifest = [pscustomobject]@{
    schemaVersion = 1
    captureStatus = 'complete'
    scenario = $Scenario
    startedAtUtc = $startedAt.ToString('o')
    finishedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
    durationSeconds = [Math]::Round($stopwatch.Elapsed.TotalSeconds, 2)
    intervalSeconds = $IntervalSeconds
    sampleCount = $samples.Count
    application = [pscustomobject]@{
        processName = 'Layal'
        processId = $ProcessId
        productVersion = $applicationVersion
    }
    device = [pscustomobject]@{
        windowsCaption = $os.Caption
        windowsVersion = $os.Version
        windowsBuild = $os.BuildNumber
        computerManufacturer = $computer.Manufacturer
        computerModel = $computer.Model
        processorName = $processorInfo.Name
        logicalProcessorCount = $logicalProcessors
        totalPhysicalMemoryBytes = [int64]$computer.TotalPhysicalMemory
        videoControllers = $videoControllers
    }
    summary = [pscustomobject]@{
        cpuPercentP50 = Get-LayalPercentile -Values $cpuValues -Percentile 0.50
        cpuPercentP95 = Get-LayalPercentile -Values $cpuValues -Percentile 0.95
        cpuPercentMaximum = if ($cpuValues.Count -gt 0) { ($cpuValues | Measure-Object -Maximum).Maximum } else { $null }
        workingSetMaximumBytes = $maxWorkingSet
        privateBytesMaximum = $maxPrivateBytes
        threadCountMaximum = $maxThreads
    }
    explicitLimits = [pscustomobject]@{
        processGpuMemoryBytes = $null
        gpuUtilizationPercent = $null
        cpuTemperatureCelsius = $null
        firstTokenLatencyMilliseconds = $null
        speechWer = $null
        speechCer = $null
        speechMos = $null
        note = 'These values are not measured by this collector. Adapter dedicated memory is device capacity metadata, not Layal per-process VRAM usage.'
    }
    privacy = [pscustomobject]@{
        scope = 'Selected Layal.exe process only; no other process inventory, window titles, screen capture, prompts, transcripts, paths, usernames, serial numbers, or credentials.'
        storage = 'JSON and CSV are written locally. Nothing is uploaded.'
    }
}

$samplesPath = Join-Path $OutputDirectory 'samples.csv'
$manifestPath = Join-Path $OutputDirectory 'performance-capture.json'
$samples | Export-Csv -LiteralPath $samplesPath -NoTypeInformation -Encoding utf8
$manifest | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $manifestPath -Encoding utf8
Write-Output "Capture complete: $($samples.Count) samples."
Write-Output "Manifest: $manifestPath"
Write-Output "Samples: $samplesPath"
) {
    throw 'A full 40-character AppCommitSha is required for every real field performance capture. Pass -AppCommitSha (git rev-parse HEAD) or run inside a GitHub Actions job with GITHUB_SHA.'
}
if (-not $SelfTest) {
    $AppCommitSha = $AppCommitSha.ToLowerInvariant()
}

function Get-LayalCpuPercent {
    param(
        [double]$CpuSecondsDelta,
        [double]$ElapsedSeconds,
        [int]$LogicalProcessorCount
    )

    if ($CpuSecondsDelta -lt 0 -or $ElapsedSeconds -le 0 -or $LogicalProcessorCount -le 0) {
        return [double]::NaN
    }
    if ($CpuSecondsDelta -eq 0) { return 0.0 }

    $percentage = ($CpuSecondsDelta / ($ElapsedSeconds * $LogicalProcessorCount)) * 100.0
    if ([double]::IsNaN($percentage) -or [double]::IsInfinity($percentage)) {
        return [double]::NaN
    }
    return [Math]::Min(100.0, [Math]::Max(0.0, $percentage))
}

function Get-LayalPercentile {
    param([double[]]$Values, [double]$Percentile)
    if ($null -eq $Values -or $Values.Count -eq 0) { return $null }
    $ordered = @($Values | Sort-Object)
    $index = [int][Math]::Ceiling($Percentile * $ordered.Count) - 1
    $index = [Math]::Max(0, [Math]::Min($ordered.Count - 1, $index))
    return [double]$ordered[$index]
}

if ($SelfTest) {
    $cpuOneCore = Get-LayalCpuPercent -CpuSecondsDelta 0.5 -ElapsedSeconds 1 -LogicalProcessorCount 1
    $cpuFourCores = Get-LayalCpuPercent -CpuSecondsDelta 1 -ElapsedSeconds 1 -LogicalProcessorCount 4
    $cpuClamped = Get-LayalCpuPercent -CpuSecondsDelta 9 -ElapsedSeconds 1 -LogicalProcessorCount 2
    $cpuInvalid = Get-LayalCpuPercent -CpuSecondsDelta -1 -ElapsedSeconds 1 -LogicalProcessorCount 4
    if ([Math]::Abs($cpuOneCore - 50.0) -gt 0.001) { throw 'CPU normalization test failed for one logical processor.' }
    if ([Math]::Abs($cpuFourCores - 25.0) -gt 0.001) { throw 'CPU normalization test failed for four logical processors.' }
    if ($cpuClamped -ne 100.0) { throw 'CPU upper-bound test failed.' }
    if (-not [double]::IsNaN($cpuInvalid)) { throw 'Invalid CPU deltas must remain untrusted.' }
    if ((Get-LayalPercentile -Values @(1, 2, 3, 4, 100) -Percentile 0.95) -ne 100.0) { throw 'P95 calculation test failed.' }
    Write-Output 'PASS: field performance collector calculation self-tests.'
    return
}

if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) { throw 'Field performance collection requires an interactive Windows device.' }

if ($ProcessId -eq 0) {
    $candidates = @(Get-Process -Name 'Layal' -ErrorAction SilentlyContinue)
    if ($candidates.Count -ne 1) {
        throw "Expected exactly one Layal process; found $($candidates.Count). Close extra windows or supply -ProcessId explicitly."
    }
    $ProcessId = $candidates[0].Id
}

$process = Get-Process -Id $ProcessId -ErrorAction Stop
if ($process.ProcessName -ne 'Layal') { throw "PID $ProcessId is not the Layal process." }
$executablePath = $process.MainModule.FileName
if ([IO.Path]::GetFileName($executablePath) -ne 'Layal.exe') { throw 'The selected process executable is not Layal.exe.' }
$executableFile = Get-Item -LiteralPath $executablePath
$applicationVersion = $executableFile.VersionInfo.ProductVersion
if ([string]::IsNullOrWhiteSpace($applicationVersion)) { $applicationVersion = $executableFile.VersionInfo.FileVersion }

$logicalProcessors = [Environment]::ProcessorCount
if ($logicalProcessors -lt 1) { throw 'Windows did not report a valid logical processor count.' }

$os = Get-CimInstance -ClassName Win32_OperatingSystem
$computer = Get-CimInstance -ClassName Win32_ComputerSystem
$processorInfo = Get-CimInstance -ClassName Win32_Processor | Select-Object -First 1
$videoControllers = @(Get-CimInstance -ClassName Win32_VideoController | ForEach-Object {
    [pscustomobject]@{
        name = $_.Name
        driverVersion = $_.DriverVersion
        reportedDedicatedAdapterBytes = if ($null -ne $_.AdapterRAM) { [int64]$_.AdapterRAM } else { $null }
    }
})

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $root "artifacts/field-performance/$stamp-$Scenario"
}
if (-not [IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory = Join-Path $root $OutputDirectory }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

$samples = [System.Collections.Generic.List[object]]::new()
$startedAt = [DateTimeOffset]::UtcNow
$stopwatch = [Diagnostics.Stopwatch]::StartNew()
$previousCpuSeconds = $process.CPU
$previousSampleSeconds = 0.0

Write-Output "Sampling only Layal.exe (PID $ProcessId) for $DurationSeconds seconds. Scenario: $Scenario"
while ($stopwatch.Elapsed.TotalSeconds -lt $DurationSeconds) {
    $remaining = $DurationSeconds - $stopwatch.Elapsed.TotalSeconds
    if ($remaining -gt 0) {
        Start-Sleep -Milliseconds ([int][Math]::Min($IntervalSeconds * 1000, [Math]::Ceiling($remaining * 1000)))
    }

    $process.Refresh()
    if ($process.HasExited -or $process.ProcessName -ne 'Layal') {
        throw 'Layal exited or the selected process identity changed during sampling; this capture is incomplete.'
    }

    $elapsedSeconds = $stopwatch.Elapsed.TotalSeconds
    $cpuSeconds = $process.CPU
    $cpuArgs = @{
        CpuSecondsDelta = ($cpuSeconds - $previousCpuSeconds)
        ElapsedSeconds = ($elapsedSeconds - $previousSampleSeconds)
        LogicalProcessorCount = $logicalProcessors
    }
    $cpuPercent = Get-LayalCpuPercent @cpuArgs
    $samples.Add([pscustomobject]@{
        capturedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
        elapsedSeconds = [Math]::Round($elapsedSeconds, 3)
        cpuPercentNormalized = if ([double]::IsNaN($cpuPercent)) { $null } else { [Math]::Round($cpuPercent, 2) }
        workingSetBytes = [int64]$process.WorkingSet64
        privateBytes = [int64]$process.PrivateMemorySize64
        threadCount = [int]$process.Threads.Count
        handleCount = [int]$process.HandleCount
    })
    $previousCpuSeconds = $cpuSeconds
    $previousSampleSeconds = $elapsedSeconds
}
$stopwatch.Stop()
if ($samples.Count -lt 2) { throw 'The capture produced fewer than two samples and is not usable.' }

$cpuValues = @($samples | Where-Object { $null -ne $_.cpuPercentNormalized } | ForEach-Object { [double]$_.cpuPercentNormalized })
$maxWorkingSet = [int64](($samples | Measure-Object -Property workingSetBytes -Maximum).Maximum)
$maxPrivateBytes = [int64](($samples | Measure-Object -Property privateBytes -Maximum).Maximum)
$maxThreads = [int](($samples | Measure-Object -Property threadCount -Maximum).Maximum)

$manifest = [pscustomobject]@{
    appCommitSha = $AppCommitSha
    schemaVersion = 1
    captureStatus = 'complete'
    scenario = $Scenario
    startedAtUtc = $startedAt.ToString('o')
    finishedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
    durationSeconds = [Math]::Round($stopwatch.Elapsed.TotalSeconds, 2)
    intervalSeconds = $IntervalSeconds
    sampleCount = $samples.Count
    application = [pscustomobject]@{
        processName = 'Layal'
        processId = $ProcessId
        productVersion = $applicationVersion
    }
    device = [pscustomobject]@{
        windowsCaption = $os.Caption
        windowsVersion = $os.Version
        windowsBuild = $os.BuildNumber
        computerManufacturer = $computer.Manufacturer
        computerModel = $computer.Model
        processorName = $processorInfo.Name
        logicalProcessorCount = $logicalProcessors
        totalPhysicalMemoryBytes = [int64]$computer.TotalPhysicalMemory
        videoControllers = $videoControllers
    }
    summary = [pscustomobject]@{
        cpuPercentP50 = Get-LayalPercentile -Values $cpuValues -Percentile 0.50
        cpuPercentP95 = Get-LayalPercentile -Values $cpuValues -Percentile 0.95
        cpuPercentMaximum = if ($cpuValues.Count -gt 0) { ($cpuValues | Measure-Object -Maximum).Maximum } else { $null }
        workingSetMaximumBytes = $maxWorkingSet
        privateBytesMaximum = $maxPrivateBytes
        threadCountMaximum = $maxThreads
    }
    explicitLimits = [pscustomobject]@{
        processGpuMemoryBytes = $null
        gpuUtilizationPercent = $null
        cpuTemperatureCelsius = $null
        firstTokenLatencyMilliseconds = $null
        speechWer = $null
        speechCer = $null
        speechMos = $null
        note = 'These values are not measured by this collector. Adapter dedicated memory is device capacity metadata, not Layal per-process VRAM usage.'
    }
    privacy = [pscustomobject]@{
        scope = 'Selected Layal.exe process only; no other process inventory, window titles, screen capture, prompts, transcripts, paths, usernames, serial numbers, or credentials.'
        storage = 'JSON and CSV are written locally. Nothing is uploaded.'
    }
}

$samplesPath = Join-Path $OutputDirectory 'samples.csv'
$manifestPath = Join-Path $OutputDirectory 'performance-capture.json'
$samples | Export-Csv -LiteralPath $samplesPath -NoTypeInformation -Encoding utf8
$manifest | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $manifestPath -Encoding utf8
Write-Output "Capture complete: $($samples.Count) samples."
Write-Output "Manifest: $manifestPath"
Write-Output "Samples: $samplesPath"
) {
    throw 'A full 40-character AppCommitSha is required for every real field performance capture. Pass -AppCommitSha (git rev-parse HEAD) or run inside a GitHub Actions job with GITHUB_SHA.'
}
if (-not $SelfTest) {
    $AppCommitSha = $AppCommitSha.ToLowerInvariant()
}

function Get-LayalCpuPercent {
    param(
        [double]$CpuSecondsDelta,
        [double]$ElapsedSeconds,
        [int]$LogicalProcessorCount
    )

    if ($CpuSecondsDelta -lt 0 -or $ElapsedSeconds -le 0 -or $LogicalProcessorCount -le 0) {
        return [double]::NaN
    }
    if ($CpuSecondsDelta -eq 0) { return 0.0 }

    $percentage = ($CpuSecondsDelta / ($ElapsedSeconds * $LogicalProcessorCount)) * 100.0
    if ([double]::IsNaN($percentage) -or [double]::IsInfinity($percentage)) {
        return [double]::NaN
    }
    return [Math]::Min(100.0, [Math]::Max(0.0, $percentage))
}

function Get-LayalPercentile {
    param([double[]]$Values, [double]$Percentile)
    if ($null -eq $Values -or $Values.Count -eq 0) { return $null }
    $ordered = @($Values | Sort-Object)
    $index = [int][Math]::Ceiling($Percentile * $ordered.Count) - 1
    $index = [Math]::Max(0, [Math]::Min($ordered.Count - 1, $index))
    return [double]$ordered[$index]
}

if ($SelfTest) {
    $cpuOneCore = Get-LayalCpuPercent -CpuSecondsDelta 0.5 -ElapsedSeconds 1 -LogicalProcessorCount 1
    $cpuFourCores = Get-LayalCpuPercent -CpuSecondsDelta 1 -ElapsedSeconds 1 -LogicalProcessorCount 4
    $cpuClamped = Get-LayalCpuPercent -CpuSecondsDelta 9 -ElapsedSeconds 1 -LogicalProcessorCount 2
    $cpuInvalid = Get-LayalCpuPercent -CpuSecondsDelta -1 -ElapsedSeconds 1 -LogicalProcessorCount 4
    if ([Math]::Abs($cpuOneCore - 50.0) -gt 0.001) { throw 'CPU normalization test failed for one logical processor.' }
    if ([Math]::Abs($cpuFourCores - 25.0) -gt 0.001) { throw 'CPU normalization test failed for four logical processors.' }
    if ($cpuClamped -ne 100.0) { throw 'CPU upper-bound test failed.' }
    if (-not [double]::IsNaN($cpuInvalid)) { throw 'Invalid CPU deltas must remain untrusted.' }
    if ((Get-LayalPercentile -Values @(1, 2, 3, 4, 100) -Percentile 0.95) -ne 100.0) { throw 'P95 calculation test failed.' }
    Write-Output 'PASS: field performance collector calculation self-tests.'
    return
}

if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) { throw 'Field performance collection requires an interactive Windows device.' }

if ($ProcessId -eq 0) {
    $candidates = @(Get-Process -Name 'Layal' -ErrorAction SilentlyContinue)
    if ($candidates.Count -ne 1) {
        throw "Expected exactly one Layal process; found $($candidates.Count). Close extra windows or supply -ProcessId explicitly."
    }
    $ProcessId = $candidates[0].Id
}

$process = Get-Process -Id $ProcessId -ErrorAction Stop
if ($process.ProcessName -ne 'Layal') { throw "PID $ProcessId is not the Layal process." }
$executablePath = $process.MainModule.FileName
if ([IO.Path]::GetFileName($executablePath) -ne 'Layal.exe') { throw 'The selected process executable is not Layal.exe.' }
$executableFile = Get-Item -LiteralPath $executablePath
$applicationVersion = $executableFile.VersionInfo.ProductVersion
if ([string]::IsNullOrWhiteSpace($applicationVersion)) { $applicationVersion = $executableFile.VersionInfo.FileVersion }

$logicalProcessors = [Environment]::ProcessorCount
if ($logicalProcessors -lt 1) { throw 'Windows did not report a valid logical processor count.' }

$os = Get-CimInstance -ClassName Win32_OperatingSystem
$computer = Get-CimInstance -ClassName Win32_ComputerSystem
$processorInfo = Get-CimInstance -ClassName Win32_Processor | Select-Object -First 1
$videoControllers = @(Get-CimInstance -ClassName Win32_VideoController | ForEach-Object {
    [pscustomobject]@{
        name = $_.Name
        driverVersion = $_.DriverVersion
        reportedDedicatedAdapterBytes = if ($null -ne $_.AdapterRAM) { [int64]$_.AdapterRAM } else { $null }
    }
})

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $root "artifacts/field-performance/$stamp-$Scenario"
}
if (-not [IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory = Join-Path $root $OutputDirectory }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

$samples = [System.Collections.Generic.List[object]]::new()
$startedAt = [DateTimeOffset]::UtcNow
$stopwatch = [Diagnostics.Stopwatch]::StartNew()
$previousCpuSeconds = $process.CPU
$previousSampleSeconds = 0.0

Write-Output "Sampling only Layal.exe (PID $ProcessId) for $DurationSeconds seconds. Scenario: $Scenario"
while ($stopwatch.Elapsed.TotalSeconds -lt $DurationSeconds) {
    $remaining = $DurationSeconds - $stopwatch.Elapsed.TotalSeconds
    if ($remaining -gt 0) {
        Start-Sleep -Milliseconds ([int][Math]::Min($IntervalSeconds * 1000, [Math]::Ceiling($remaining * 1000)))
    }

    $process.Refresh()
    if ($process.HasExited -or $process.ProcessName -ne 'Layal') {
        throw 'Layal exited or the selected process identity changed during sampling; this capture is incomplete.'
    }

    $elapsedSeconds = $stopwatch.Elapsed.TotalSeconds
    $cpuSeconds = $process.CPU
    $cpuArgs = @{
        CpuSecondsDelta = ($cpuSeconds - $previousCpuSeconds)
        ElapsedSeconds = ($elapsedSeconds - $previousSampleSeconds)
        LogicalProcessorCount = $logicalProcessors
    }
    $cpuPercent = Get-LayalCpuPercent @cpuArgs
    $samples.Add([pscustomobject]@{
        capturedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
        elapsedSeconds = [Math]::Round($elapsedSeconds, 3)
        cpuPercentNormalized = if ([double]::IsNaN($cpuPercent)) { $null } else { [Math]::Round($cpuPercent, 2) }
        workingSetBytes = [int64]$process.WorkingSet64
        privateBytes = [int64]$process.PrivateMemorySize64
        threadCount = [int]$process.Threads.Count
        handleCount = [int]$process.HandleCount
    })
    $previousCpuSeconds = $cpuSeconds
    $previousSampleSeconds = $elapsedSeconds
}
$stopwatch.Stop()
if ($samples.Count -lt 2) { throw 'The capture produced fewer than two samples and is not usable.' }

$cpuValues = @($samples | Where-Object { $null -ne $_.cpuPercentNormalized } | ForEach-Object { [double]$_.cpuPercentNormalized })
$maxWorkingSet = [int64](($samples | Measure-Object -Property workingSetBytes -Maximum).Maximum)
$maxPrivateBytes = [int64](($samples | Measure-Object -Property privateBytes -Maximum).Maximum)
$maxThreads = [int](($samples | Measure-Object -Property threadCount -Maximum).Maximum)

$manifest = [pscustomobject]@{
    schemaVersion = 1
    captureStatus = 'complete'
    scenario = $Scenario
    startedAtUtc = $startedAt.ToString('o')
    finishedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
    durationSeconds = [Math]::Round($stopwatch.Elapsed.TotalSeconds, 2)
    intervalSeconds = $IntervalSeconds
    sampleCount = $samples.Count
    application = [pscustomobject]@{
        processName = 'Layal'
        processId = $ProcessId
        productVersion = $applicationVersion
    }
    device = [pscustomobject]@{
        windowsCaption = $os.Caption
        windowsVersion = $os.Version
        windowsBuild = $os.BuildNumber
        computerManufacturer = $computer.Manufacturer
        computerModel = $computer.Model
        processorName = $processorInfo.Name
        logicalProcessorCount = $logicalProcessors
        totalPhysicalMemoryBytes = [int64]$computer.TotalPhysicalMemory
        videoControllers = $videoControllers
    }
    summary = [pscustomobject]@{
        cpuPercentP50 = Get-LayalPercentile -Values $cpuValues -Percentile 0.50
        cpuPercentP95 = Get-LayalPercentile -Values $cpuValues -Percentile 0.95
        cpuPercentMaximum = if ($cpuValues.Count -gt 0) { ($cpuValues | Measure-Object -Maximum).Maximum } else { $null }
        workingSetMaximumBytes = $maxWorkingSet
        privateBytesMaximum = $maxPrivateBytes
        threadCountMaximum = $maxThreads
    }
    explicitLimits = [pscustomobject]@{
        processGpuMemoryBytes = $null
        gpuUtilizationPercent = $null
        cpuTemperatureCelsius = $null
        firstTokenLatencyMilliseconds = $null
        speechWer = $null
        speechCer = $null
        speechMos = $null
        note = 'These values are not measured by this collector. Adapter dedicated memory is device capacity metadata, not Layal per-process VRAM usage.'
    }
    privacy = [pscustomobject]@{
        scope = 'Selected Layal.exe process only; no other process inventory, window titles, screen capture, prompts, transcripts, paths, usernames, serial numbers, or credentials.'
        storage = 'JSON and CSV are written locally. Nothing is uploaded.'
    }
}

$samplesPath = Join-Path $OutputDirectory 'samples.csv'
$manifestPath = Join-Path $OutputDirectory 'performance-capture.json'
$samples | Export-Csv -LiteralPath $samplesPath -NoTypeInformation -Encoding utf8
$manifest | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $manifestPath -Encoding utf8
Write-Output "Capture complete: $($samples.Count) samples."
Write-Output "Manifest: $manifestPath"
Write-Output "Samples: $samplesPath"
