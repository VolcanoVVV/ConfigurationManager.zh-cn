param([string]$OtherProject = '')
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$manifest = Get-Content -LiteralPath (Join-Path $taskRoot 'Shared/manifest.json') -Raw | ConvertFrom-Json
if (Test-Path -LiteralPath (Join-Path $taskRoot 'Server/Shared')) { throw 'Do not duplicate Shared under Server.' }
foreach ($project in 'ConfigurationManager.zh-cn.csproj','ConfigurationManager.zh-cn.IL2CPP.csproj','Server/SimpleTranslatorCS.csproj') {
    [xml]$xml = Get-Content -LiteralPath (Join-Path $taskRoot $project) -Raw
    $sources = @($xml.Project.ItemGroup.Compile.Include | Where-Object { $_ } | ForEach-Object {
        [IO.Path]::GetFullPath((Join-Path (Split-Path (Join-Path $taskRoot $project)) $_))
    })
    foreach ($file in $manifest.files.PSObject.Properties.Name) {
        if ($sources -notcontains [IO.Path]::GetFullPath((Join-Path $taskRoot "Shared/$file"))) {
            throw "$project does not use the shared source $file"
        }
    }
}
function Get-PortableSourceHash([string]$Path) {
    $bytes = [IO.File]::ReadAllBytes($Path)
    $text = [Text.Encoding]::UTF8.GetString($bytes).Replace("`r`n", "`n")
    $hash = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($hash.ComputeHash([Text.Encoding]::UTF8.GetBytes($text))).Replace('-', '') }
    finally { $hash.Dispose() }
}
foreach ($entry in $manifest.files.PSObject.Properties) {
    $path = Join-Path $taskRoot "Shared/$($entry.Name)"
    if ((Get-PortableSourceHash $path) -ne $entry.Value) { throw "Foundation changed without updating the manifest: $($entry.Name)" }
    if ($OtherProject -and (Get-PortableSourceHash (Join-Path $OtherProject "Shared/$($entry.Name)")) -ne $entry.Value) {
        throw "Foundation differs between projects: $($entry.Name)"
    }
}
Write-Output 'PASS: portable translation foundation hashes.'
