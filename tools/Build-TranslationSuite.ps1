param(
    [switch]$Package,
    [switch]$SkipTests,
    [string]$ReleaseName = ('suite-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Invoke-SuiteStep([string]$Tool, [string[]]$Arguments) {
    & $Tool @Arguments
    if ($LASTEXITCODE) { throw "$Tool failed with exit code $LASTEXITCODE" }
}
Push-Location $root
try {
    & "$PSScriptRoot/Verify-Foundation.ps1"
    Invoke-SuiteStep dotnet @('build', 'ConfigurationManager.zh-cn.sln', '-c', 'Release', '-p:NuGetAudit=false', '-v:q')
    foreach ($target in '4.0','4.1','5.0be') {
        $step = if ($SkipTests) { @('build','Server/SimpleTranslatorCS.csproj') }
                else { @('test','Server/tests/SimpleTranslatorCS.Tests/SimpleTranslatorCS.Tests.csproj') }
        Invoke-SuiteStep dotnet ($step + @('-c','Release',"-p:SptTarget=$target",'-p:NuGetAudit=false','-v:minimal'))
    }
    if (!$SkipTests) {
        foreach ($target in '4.0','4.1') {
            $game = Join-Path $root "../../EFToffline - ${target}debug"
            Invoke-SuiteStep dotnet @('build','ConfigurationManager.zh-cn.csproj','-c','Release',
                "-p:MonoGamePath=$game","-p:OutputPath=bin/Matrix/$target/","-p:IntermediateOutputPath=obj/Matrix/$target/",'-v:q')
        }
        foreach ($project in 'tests/RegressionTests.csproj','tests/Il2CppApiSmoke/Il2CppApiSmoke.csproj') {
            Invoke-SuiteStep dotnet @('run','--project',$project,'-c','Release','-p:NuGetAudit=false')
        }
        & "$root/tests/Verify-DrawerLayout.ps1"
    }
    if ($Package) {
        if ($ReleaseName -notmatch '^[a-zA-Z0-9][a-zA-Z0-9._-]*$') { throw 'Invalid release name' }
        Invoke-SuiteStep python @('-X','utf8','tools/package_suite.py','--output',"releases/$ReleaseName")
    }
} finally { Pop-Location }
