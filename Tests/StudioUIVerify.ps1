param([string]$ServerRoot=(Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'TTBuild/runtime/server'),
      [string]$Screenshot=(Join-Path (Split-Path -Parent $PSScriptRoot) 'docs/Studio-Monsters.png'))
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
$base=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$leaf='TitanStudioUI-'+[guid]::NewGuid().ToString('N')
$temp=[IO.Directory]::CreateDirectory((Join-Path $base $leaf)).FullName
$root=Join-Path $temp 'Server'
foreach($dir in 'GameServer/Data','GameServerCS','TitanCS/Data','Data/Monsters'){
    [void][IO.Directory]::CreateDirectory((Join-Path $root $dir))
}
foreach($name in 'GameServer','GameServerCS'){
    $ini=Join-Path $ServerRoot "$name/SCF_Connect.ini"
    if(!(Test-Path -LiteralPath $ini)){$ini=Join-Path $ServerRoot 'GameServer/SCF_Connect.ini'}
    Copy-Item -LiteralPath $ini -Destination (Join-Path $root "$name/SCF_Connect.ini")
}
foreach($file in 'GameServer/Data/Serverinfo.dat','Data/Monsters/Monster.txt','Data/commonserver.cfg','TitanCS/Data/SCF_ServerList.cfg','TitanCS/Data/SCF_Config.ini','TitanCS/Data/SCF_BlackList.dat',
                  'SCFData/CrystalEdition/BotVipShop/SCF_BotVipShop.txt','SCFData/CrystalEdition/BotVipShop/SCF_VipShop.txt','SCFData/PointsShops/SCF_PCPoint.txt','SCFData/PointsShops/SCF_VIPBag.txt',
                  'SCFData/SCFBots/SCF_BotRacer.txt','SCFData/SCFBots/SCF_BotHideAndSeek.txt'){
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent (Join-Path $root $file)))
    Copy-Item -LiteralPath (Join-Path $ServerRoot $file) -Destination (Join-Path $root $file)
}
foreach($id in 'Data01','Data10','Data47'){
    $line=Get-Content (Join-Path $root 'GameServer/SCF_Connect.ini')|Where-Object {$_ -match ('^'+$id+'\s*=')}|Select-Object -First 1
    $relative=$line.Split('=')[1].Trim()
    $target=[IO.Path]::GetFullPath((Join-Path (Join-Path $root 'GameServer') $relative))
    if(!$target.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Test input is mapped outside isolated server.'}
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $target))
    Copy-Item -LiteralPath (Join-Path (Join-Path $ServerRoot 'GameServer') $relative) -Destination $target
}
$programs=[Environment]::GetFolderPath('ProgramFilesX86')
$vs=& (Join-Path $programs 'Microsoft Visual Studio/Installer/vswhere.exe') -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
$compiler=Join-Path $vs 'MSBuild/Current/Bin/Roslyn/csc.exe'
$exe=Join-Path $temp 'StudioUIVerify.exe'
$refs=foreach($name in 'System','System.Core','System.Drawing','System.Windows.Forms','System.Xml','System.Xml.Linq','System.Data','System.Web.Extensions','System.Numerics'){"/reference:$name.dll"}
$resources=foreach($r in (Get-ChildItem -LiteralPath (Join-Path $repo 'Catalog') -Filter '*.tsv')){"/resource:"+$r.FullName+",Catalog."+$r.Name}
$sources=(Get-ChildItem -LiteralPath $repo -Filter '*.cs').FullName
& $compiler /nologo /platform:x86 /langversion:7.3 /main:TitanServerStudio.StudioUIVerify "/out:$exe" $refs $resources $sources (Join-Path $PSScriptRoot 'StudioUIVerify.cs') (Join-Path $PSScriptRoot 'ItemPickerVerify.cs') (Join-Path $PSScriptRoot 'ShopFilenameUI.cs')
if($LASTEXITCODE){throw 'UI probe compilation failed'}
$proc=Start-Process -FilePath $exe -ArgumentList ('"'+$root+'" "'+[IO.Path]::GetFullPath($Screenshot)+'"') -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $temp 'output.log') -RedirectStandardError (Join-Path $temp 'error.log')
if(!$proc.WaitForExit(45000)){Stop-Process -Id $proc.Id;throw "UI probe timed out. Isolated fixtures: $temp"}
Get-Content (Join-Path $temp 'output.log'),(Join-Path $temp 'error.log')
if(Test-Path (Join-Path $root 'UIResult.log')){Get-Content (Join-Path $root 'UIResult.log')}
if($proc.ExitCode){throw "UI probe failed. Isolated fixtures: $temp"}
$resolved=(Resolve-Path -LiteralPath $temp).Path
if($resolved -eq (Join-Path $base $leaf) -and [IO.Path]::GetFileName($resolved) -match '^TitanStudioUI-[0-9a-f]{32}$'){
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
