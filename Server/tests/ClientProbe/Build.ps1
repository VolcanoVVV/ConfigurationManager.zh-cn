param(
    [ValidateSet('4.0', '4.1')][string]$SptTarget = '4.1',
    [string]$GameRoot = ''
)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
if (!$GameRoot) { $GameRoot = Join-Path ([IO.Path]::GetFullPath((Join-Path $repo '..\..\..'))) "EFToffline - ${SptTarget}debug" }
$project = Join-Path $PSScriptRoot 'ClientProbe.csproj'
$buildOutput = Join-Path $PSScriptRoot "bin\$SptTarget"
& dotnet build $project -c Release "-p:SptTarget=$SptTarget" "-p:GameRoot=$GameRoot" -p:NuGetAudit=false -o $buildOutput --verbosity minimal
if ($LASTEXITCODE -ne 0) { throw 'Client probe build failed.' }
$package = Join-Path $repo "dist-client-probe\$SptTarget"
New-Item -ItemType Directory -Path $package -Force | Out-Null
# Copy only our assembly. Never redistribute game/framework/BepInEx/JSON assemblies.
Copy-Item -LiteralPath (Join-Path $buildOutput 'SimpleTranslator.ClientProbe.dll') -Destination $package -Force
Write-Output "Manual install artifact: $package\SimpleTranslator.ClientProbe.dll"
Get-FileHash -LiteralPath (Join-Path $package 'SimpleTranslator.ClientProbe.dll') -Algorithm SHA256
