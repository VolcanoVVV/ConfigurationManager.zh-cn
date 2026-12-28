param(
    [string]$Game40 = 'V:\EFToffline\EFToffline - 4.0debug',
    [string]$Game41 = 'V:\EFToffline\EFToffline - 4.1debug',
    [string]$NuGetRoot = "$env:USERPROFILE\.nuget\packages"
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'RuntimeProbe.csproj'
$samples = @(
    @{ Target = '4.0'; Dll = (Join-Path $NuGetRoot 'sptarkov.server.core\4.0.9\lib\net9.0\SPTarkov.Server.Core.dll'); Mode = 'uncached' },
    @{ Target = '4.0'; Dll = (Join-Path $Game40 'SPT\SPTarkov.Server.Core.dll'); Mode = 'uncached' },
    @{ Target = '4.1'; Dll = (Join-Path $NuGetRoot 'sptarkov.server.core\4.1.2\lib\net10.0\SPTarkov.Server.Core.dll'); Mode = 'uncached' },
    @{ Target = '4.1'; Dll = (Join-Path $Game41 'SPT_Runtime\SPTarkov.Server.Core.dll'); Mode = 'cached' },
    @{ Target = '4.1'; Dll = (Join-Path $Game41 'SPT_Runtime\SPTarkov.Server.Core.dll'); Mode = 'uncached' }
)
foreach ($sample in $samples) {
    if (!(Test-Path -LiteralPath $sample.Dll)) { throw "Missing reference: $($sample.Dll)" }
    & dotnet run --project $project "-p:SptTarget=$($sample.Target)" -p:NuGetAudit=false -- $sample.Dll $sample.Mode
    if ($LASTEXITCODE -ne 0) { throw "Runtime probe failed: $($sample.Dll) / $($sample.Mode)" }
}
