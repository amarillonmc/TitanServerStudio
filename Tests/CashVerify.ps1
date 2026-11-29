param([string]$RuntimeRoot=(Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'TTBuild/runtime'))
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
$tmp=[IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('TitanCashVerify-'+[guid]::NewGuid().ToString('N')))).FullName
$programs=[Environment]::GetFolderPath('ProgramFilesX86')
$vs=& (Join-Path $programs 'Microsoft Visual Studio/Installer/vswhere.exe') -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
$csc=Join-Path $vs 'MSBuild/Current/Bin/Roslyn/csc.exe'
$refs=Join-Path $programs 'Reference Assemblies/Microsoft/Framework/.NETFramework/v4.8'
$libs=foreach ($name in 'mscorlib','System','System.Core','System.Drawing','System.Windows.Forms','System.Xml','System.Xml.Linq'){ '/reference:'+(Join-Path $refs ($name+'.dll')) }
$sources=@((Get-ChildItem -LiteralPath $repo -Filter 'Cash*.cs').FullName)+(Join-Path $repo 'UiText.cs')+(Join-Path $repo 'FileBatch.cs')+(Join-Path $PSScriptRoot 'TestDesktop.cs')+(Join-Path $PSScriptRoot 'CashVerify.cs')
$exe=Join-Path $tmp 'CashVerify.exe'
& $csc /nologo /noconfig /nostdlib+ /platform:x86 /langversion:7.3 /main:TitanServerStudio.CashVerify "/out:$exe" $libs $sources
if($LASTEXITCODE){throw 'CashVerify failed to compile.'}
& $exe (Resolve-Path -LiteralPath $RuntimeRoot).Path $tmp
if($LASTEXITCODE){throw "CashVerify failed. Fixtures: $tmp"}
$resolved=(Resolve-Path -LiteralPath $tmp).Path
if($resolved -eq [IO.Path]::GetFullPath($tmp) -and [IO.Path]::GetFileName($resolved) -match '^TitanCashVerify-[0-9a-f]{32}$' -and (Split-Path -Parent $resolved) -eq ([IO.Path]::GetTempPath()).TrimEnd('\')){
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
