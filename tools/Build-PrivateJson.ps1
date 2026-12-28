param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)
$ErrorActionPreference = 'Stop'
$source = Join-Path $Root 'Dependencies\Newtonsoft.Json\Newtonsoft.Json.dll'
$directory = Join-Path $Root 'Dependencies\ConfigurationManager.Json'
$target = Join-Path $directory 'ConfigurationManager.Json.dll'
$project = Join-Path $Root 'tools\JsonAssemblyRewrite\JsonAssemblyRewrite.csproj'
if (!(Test-Path -LiteralPath $source -PathType Leaf)) { throw "Source Json.NET assembly missing: $source" }
[void][IO.Directory]::CreateDirectory($directory)
& dotnet run --project $project -c Release -- $source $target ConfigurationManager.Json
if ($LASTEXITCODE -ne 0) { throw 'Json assembly rewrite failed.' }
Copy-Item -LiteralPath (Join-Path $Root 'Dependencies\Newtonsoft.Json\LICENSE.md') -Destination (Join-Path $directory 'LICENSE.md') -Force
$hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
[ordered]@{
    packageVersion = '13.0.1'
    assemblyName = 'ConfigurationManager.Json'
    fileName = 'ConfigurationManager.Json.dll'
    version = '13.0.0.0'
    token = 'null'
    framework = '.NETStandard,Version=v2.0'
    sha256 = $hash
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $directory 'manifest.json') -Encoding utf8
Write-Output "Built $target with SHA256 $hash"
