param(
    [string]$GameRoot = '',
    [string]$ManifestPath = (Join-Path $PSScriptRoot 'DEPENDENCIES.txt'),
    [switch]$CheckOnly
)
$ErrorActionPreference = 'Stop'
$taskManifest = Get-Content -LiteralPath $ManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
if ([string]::IsNullOrWhiteSpace($GameRoot)) {
    $GameRoot = if ($taskManifest.packageLayoutVersion -in 2, 3, 4, 5, 6, 7, 8) { [IO.Path]::GetDirectoryName($PSScriptRoot) } else { $PSScriptRoot }
}
$taskRoot = [IO.Path]::GetFullPath($GameRoot)
$taskExpected = $taskManifest.newtonsoft
$taskAssemblyName = if ($taskExpected.assemblyName) { [string]$taskExpected.assemblyName } else { 'ConfigurationManager.Json' }
$taskFileName = if ($taskExpected.fileName) { [string]$taskExpected.fileName } else { $taskAssemblyName + '.dll' }
function Test-JsonIdentity([string]$Path) {
    $taskName = [Reflection.AssemblyName]::GetAssemblyName($Path)
    $taskToken = ([BitConverter]::ToString($taskName.GetPublicKeyToken())).Replace('-', '').ToLowerInvariant()
    if ([string]::IsNullOrEmpty($taskToken)) { $taskToken = 'null' }
    $taskExpectedToken = if ($taskExpected.token) { [string]$taskExpected.token } else { 'null' }
    # identity values are normalized because unsigned AssemblyName tokens are empty byte arrays
    $taskMatches = ($taskName.Name -eq $taskAssemblyName -and $taskName.Version.ToString() -eq [string]$taskExpected.version -and $taskToken -eq $taskExpectedToken)
    if (!$taskMatches) {
        throw "Incompatible private JSON assembly at $Path. Expected $taskAssemblyName $($taskExpected.version), token $taskExpectedToken. Game Newtonsoft.Json and IL2CPP interop proxies are not interchangeable."
    }
}
$taskCandidates = @()
foreach ($taskFolder in @('BepInEx\core', 'BepInEx\plugins')) {
    $taskLocation = Join-Path $taskRoot $taskFolder
    if (Test-Path -LiteralPath $taskLocation -PathType Container) {
        $taskCandidates += @(Get-ChildItem -LiteralPath $taskLocation -Filter $taskFileName -File -Recurse | ForEach-Object { $_.FullName })
    }
}
foreach ($taskCandidate in $taskCandidates) { Test-JsonIdentity $taskCandidate }
if ($taskCandidates.Count -gt 0) {
    Write-Output ('Private JSON assembly is available; existing copies retained: ' + ($taskCandidates -join ', '))
    exit 0
}
if ($CheckOnly) { throw "$taskAssemblyName is missing. Run this script without -CheckOnly to install the bundled private JSON assembly." }
$taskPayloadPath = if ($taskManifest.payloadPath) { $taskManifest.payloadPath } else { 'Dependencies\ConfigurationManager.Json\ConfigurationManager.Json.dll' }
$taskPayload = [IO.Path]::GetFullPath((Join-Path $taskRoot $taskPayloadPath))
if (!$taskPayload.StartsWith($taskRoot.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Fallback path must stay inside GameRoot.' }
if (!(Test-Path -LiteralPath $taskPayload -PathType Leaf)) { throw 'Bundled private JSON assembly missing. Extract the complete release ZIP again.' }
Test-JsonIdentity $taskPayload
$taskHasher = [Security.Cryptography.SHA256]::Create()
try { $taskHash = ([BitConverter]::ToString($taskHasher.ComputeHash([IO.File]::ReadAllBytes($taskPayload)))).Replace('-', '').ToLowerInvariant() }
finally { $taskHasher.Dispose() }
if ($taskHash -ne $taskExpected.sha256) { throw 'Bundled private JSON assembly checksum mismatch; installation stopped.' }
$taskTargetDirectory = Join-Path $taskRoot 'BepInEx\plugins'
if (!(Test-Path -LiteralPath (Join-Path $taskRoot 'BepInEx') -PathType Container)) { throw 'GameRoot must contain BepInEx.' }
[void][IO.Directory]::CreateDirectory($taskTargetDirectory)
$taskTarget = Join-Path $taskTargetDirectory $taskFileName
# File.Copy(..., false) also prevents a concurrent install from being overwritten.
[IO.File]::Copy($taskPayload, $taskTarget, $false)
Write-Output ('Installed bundled private JSON assembly: ' + $taskTarget + '. Restart the game.')
