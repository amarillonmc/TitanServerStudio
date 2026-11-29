param([string]$ServerRoot=(Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'TTBuild/runtime/server'))
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
$base=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$leaf='TitanShopVerify-'+[guid]::NewGuid().ToString('N')
$temp=[IO.Directory]::CreateDirectory((Join-Path $base $leaf)).FullName
$programs=[Environment]::GetFolderPath('ProgramFilesX86')
$vs=& (Join-Path $programs 'Microsoft Visual Studio/Installer/vswhere.exe') -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
$compiler=Join-Path $vs 'MSBuild/Current/Bin/Roslyn/csc.exe'
$sources=foreach ($name in 'FileBatch.cs','ShopScripts.cs','ShopWorkspace.cs','UiText.cs','Profiles.cs','Documents.cs','PackedSections.cs','SectionCatalog.cs','CoreSections.cs','LiveGates.cs','Commands.cs') { Join-Path $repo $name }
$exe=Join-Path $temp 'ShopVerify.exe'
[IO.File]::WriteAllText(($exe+'.config'),'<configuration><startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.8"/></startup><runtime><AppContextSwitchOverrides value="Switch.System.IO.UseLegacyPathHandling=false;Switch.System.IO.BlockLongPaths=false"/></runtime></configuration>')
& $compiler /nologo /platform:x86 /langversion:7.3 /r:System.Windows.Forms.dll /main:TitanServerStudio.ShopVerify "/out:$exe" $sources (Join-Path $PSScriptRoot 'ShopVerify.cs')
if($LASTEXITCODE){throw 'Shop verification compile failed.'}
& $exe (Resolve-Path -LiteralPath $ServerRoot).Path $temp
if($LASTEXITCODE){throw "Shop verification failed. Fixture $temp"}
$resolved=(Resolve-Path -LiteralPath $temp).Path
if($resolved -eq (Join-Path $base $leaf) -and [IO.Path]::GetFileName($resolved) -match '^TitanShopVerify-[0-9a-f]{32}$'){
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
