param([string]$NativeSource=(Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'TTBuild/work/gs/Source'))
$ErrorActionPreference='Stop'
$src=(Resolve-Path -LiteralPath $NativeSource).Path
$base=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$leaf='TitanCashBundle-'+[guid]::NewGuid().ToString('N')
$temp=[IO.Directory]::CreateDirectory((Join-Path $base $leaf)).FullName
$vs=& (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe') -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
Import-Module (Join-Path $vs 'Common7/Tools/Microsoft.VisualStudio.DevShell.dll')
Enter-VsDevShell -VsInstallPath $vs -Arch x86 -HostArch amd64 -SkipAutomaticLocation
$code=[IO.File]::ReadAllText((Join-Path $src 'MuItemShop.cpp'))
$begin=$code.IndexOf('namespace', $code.IndexOf('cMuItemShop MuItemShop;'))
$end=$code.IndexOf('void cMuItemShop::Reload()', $begin)
if($begin -lt 0 -or $end -lt $begin){throw 'Production bundle adapter not found.'}
[IO.File]::WriteAllText((Join-Path $temp 'CashAdapter.inc'),$code.Substring($begin,$end-$begin),[Text.Encoding]::ASCII)
Push-Location -LiteralPath $temp
try{
    & cl.exe /nologo /EHsc /O2 /MT "/I$src" "/I$temp" (Join-Path $PSScriptRoot 'CashBundleVerify.cpp') /link /OUT:CashBundleVerify.exe
    if($LASTEXITCODE){throw 'Bundle test compilation failed.'}
    & ./CashBundleVerify.exe
    if($LASTEXITCODE){throw 'Bundle delivery verification failed.'}
    $previousVerifier=$env:TITAN_CASH_BUNDLE_VERIFIER
    try{
        $env:TITAN_CASH_BUNDLE_VERIFIER=Join-Path $temp 'CashBundleVerify.exe'
        & (Join-Path $PSScriptRoot 'CashVerify.ps1')
    }finally{$env:TITAN_CASH_BUNDLE_VERIFIER=$previousVerifier}
}finally{Pop-Location}
$resolved=(Resolve-Path -LiteralPath $temp).Path
if($resolved -eq (Join-Path $base $leaf) -and [IO.Path]::GetFileName($resolved) -match '^TitanCashBundle-[0-9a-f]{32}$'){
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
