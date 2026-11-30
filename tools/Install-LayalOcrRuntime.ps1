# Installs the x64 Microsoft Visual C++ v14.50+ prerequisite on an ephemeral GitHub Actions Windows runner.
# The downloaded bootstrapper is executed only after Authenticode validation confirms Microsoft as signer.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

if ($env:GITHUB_ACTIONS -ne 'true') {
    throw 'This script is restricted to ephemeral GitHub Actions runners; it is not an end-user installer.'
}

function Test-RequiredVcRuntime {
    $registry = [Microsoft.Win32.RegistryKey]::OpenBaseKey(
        [Microsoft.Win32.RegistryHive]::LocalMachine,
        [Microsoft.Win32.RegistryView]::Registry64
    )
    try {
        $runtime = $registry.OpenSubKey('SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64')
        if ($null -eq $runtime) { return $false }
        try {
            $installed = [int]$runtime.GetValue('Installed', 0)
            $major = [int]$runtime.GetValue('Major', 0)
            $minor = [int]$runtime.GetValue('Minor', 0)
        }
        finally {
            $runtime.Close()
        }
    }
    finally {
        $registry.Close()
    }
    return ($installed -eq 1 -and (($major -gt 14) -or ($major -eq 14 -and $minor -ge 50)))
}

if (Test-RequiredVcRuntime) {
    Write-Host 'PASS: Microsoft Visual C++ v14 x64 Redistributable 14.50 or later is already installed.'
    exit 0
}

$downloadUri = 'https://aka.ms/vs/18/release/vc_redist.x64.exe'
$tempRoot = Join-Path $env:TEMP "Layal-Ocr-VcRuntime-$PID"
$installerPath = Join-Path $tempRoot 'vc_redist.x64.exe'
New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null

try {
    Write-Host 'Downloading the official Microsoft x64 Visual C++ v14 Redistributable.'
    Invoke-WebRequest -Uri $downloadUri -OutFile $installerPath

    $download = Get-Item -LiteralPath $installerPath
    if ($download.Length -lt 1MB) {
        throw "The downloaded Microsoft redistributable is unexpectedly small ($($download.Length) bytes)."
    }

    $signature = Get-AuthenticodeSignature -FilePath $installerPath
    if ($signature.Status -ne [System.Management.Automation.SignatureStatus]::Valid) {
        throw "Microsoft redistributable signature validation failed: $($signature.Status) $($signature.StatusMessage)"
    }
    if ($null -eq $signature.SignerCertificate -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') {
        throw "The redistributable signer is not Microsoft Corporation: $($signature.SignerCertificate.Subject)"
    }

    Write-Host "Verified Microsoft Authenticode signer: $($signature.SignerCertificate.Subject)"
    $process = Start-Process -FilePath $installerPath -ArgumentList '/install', '/quiet', '/norestart' -Wait -PassThru
    if ($process.ExitCode -notin @(0, 3010)) {
        throw "Microsoft Visual C++ Redistributable installation failed with exit code $($process.ExitCode)."
    }

    if (-not (Test-RequiredVcRuntime)) {
        throw 'The redistributable installer returned success, but version 14.50 or later was not detected in the 64-bit registry view.'
    }
    Write-Host 'PASS: Microsoft Visual C++ v14 x64 Redistributable 14.50 or later is installed and detected.'
}
finally {
    Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
}
