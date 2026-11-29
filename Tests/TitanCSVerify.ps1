param([string]$TitanCS)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
if(!$TitanCS){$TitanCS=Join-Path (Split-Path $repo -Parent) 'TTBuild/bin/TitanCS.exe'}
$base=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$leaf='TitanCS-verify-'+[guid]::NewGuid().ToString('N')
$temp=[IO.Directory]::CreateDirectory((Join-Path $base $leaf)).FullName
$finder=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe'
$csc=& $finder -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild/Current/Bin/Roslyn/csc.exe' | Select-Object -First 1
$sources=foreach($name in 'UiText.cs','Profiles.cs','Documents.cs','PackedSections.cs','SectionCatalog.cs','CoreSections.cs','LiveGates.cs','Commands.cs','FileBatch.cs'){Join-Path $repo $name}
$resources=Get-ChildItem -LiteralPath (Join-Path $repo 'Catalog') -Filter '*.tsv' | ForEach-Object {'/resource:'+$_.FullName+',Catalog.'+$_.Name}
$exe=Join-Path $temp 'TitanCSVerify.exe'
& $csc /nologo /platform:x86 /langversion:7.3 /r:System.Windows.Forms.dll "/out:$exe" $resources $sources (Join-Path $PSScriptRoot 'TestDesktop.cs') (Join-Path $PSScriptRoot 'TitanCSVerify.cs')
if($LASTEXITCODE){throw 'TitanCS verification test compilation failed'}
& $exe (Resolve-Path -LiteralPath $TitanCS).Path $temp
if($LASTEXITCODE){throw "TitanCS test failed in $temp"}
if((Resolve-Path -LiteralPath $temp).Path -eq (Join-Path $base $leaf) -and $leaf -match '^TitanCS-verify-[0-9a-f]{32}$'){
    Remove-Item -LiteralPath $temp -Recurse -Force
}
