# Verifies that a missing native OCR runtime warns the user but never blocks Layal installation.
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$installerPath = Join-Path $PSScriptRoot '..\installer\Layal.iss'
$installerPath = [IO.Path]::GetFullPath($installerPath)
if (-not (Test-Path -LiteralPath $installerPath -PathType Leaf)) {
    throw "Inno Setup source was not found: $installerPath"
}

$source = Get-Content -LiteralPath $installerPath -Raw -Encoding utf8
$start = $source.IndexOf('function InitializeSetup: Boolean;', [StringComparison]::Ordinal)
if ($start -lt 0) {
    throw 'InitializeSetup was not found in installer/Layal.iss.'
}

$setupSource = $source.Substring($start)
$endMatch = [regex]::Match($setupSource, '(?m)^end;\s*$')
if (-not $endMatch.Success) {
    throw 'Could not isolate the complete InitializeSetup function.'
}
$setupSource = $setupSource.Substring(0, $endMatch.Index + $endMatch.Length)

if ($setupSource -notmatch '(?i)Result\s*:=\s*True\s*;') {
    throw 'InitializeSetup must explicitly allow Layal setup to continue.'
}
if ($setupSource -match '(?i)Result\s*:=\s*False\s*;|\bAbort\s*\(') {
    throw 'InitializeSetup must not abort or return False when the OCR runtime is missing.'
}
if ($setupSource -notmatch '(?i)if\s+not\s+HasRequiredVcRuntime\s+then') {
    throw 'InitializeSetup must retain the Visual C++ runtime prerequisite check.'
}
if ($setupSource -notmatch '(?i)MsgBox\s*\(' -or $setupSource -notmatch '(?i)ShellExec\s*\(') {
    throw 'A missing runtime must produce a user-facing warning and offer the official Microsoft guidance.'
}
if ($setupSource -notmatch 'https://learn\.microsoft\.com/en-us/cpp/windows/latest-supported-vc-redist') {
    throw 'The runtime warning must point to Microsoft official download guidance.'
}
if ($setupSource -notmatch '(?i)Only local OCR' -or $setupSource -notmatch '(?i)used normally') {
    throw 'The warning must explain that OCR is affected while other Layal features remain usable.'
}

$servicePath = Join-Path $PSScriptRoot '..\src\Layal.Desktop\Services\DocumentTextExtractionService.cs'
$servicePath = [IO.Path]::GetFullPath($servicePath)
if (-not (Test-Path -LiteralPath $servicePath -PathType Leaf)) {
    throw "OCR extraction service was not found: $servicePath"
}
$serviceSource = Get-Content -LiteralPath $servicePath -Raw -Encoding utf8
if ($serviceSource -notmatch '(?i)restart Layal before retrying OCR' -or
    $serviceSource -notmatch '(?i)Other Layal features remain available') {
    throw 'The OCR runtime error must explain the recovery step and confirm that other Layal features remain available.'
}

Write-Host 'PASS: missing Visual C++ OCR runtime warns the user without blocking Layal installation, and the OCR error explains how to recover.'
