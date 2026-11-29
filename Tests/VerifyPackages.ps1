param([string]$NativeBin)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$repo=Split-Path $PSScriptRoot -Parent
if(!$NativeBin){$NativeBin=Join-Path (Split-Path $repo -Parent) 'TTBuild/bin'}
function Check-Archive($file,$entries){
    $zip=[IO.Compression.ZipFile]::OpenRead((Join-Path $repo "release/$file"))
    try{
        $actual=@{}
        foreach($entry in $zip.Entries){if($entry.Name){$actual[$entry.FullName.Replace('\','/')]=$entry}}
        if($actual.Count -ne $entries.Count){throw "$file entry count mismatch"}
        foreach($key in $entries.Keys){
            if(!$actual.ContainsKey($key)){throw "Missing $key in $file"}
            if(!$entries[$key]){continue}
            $expected=(Get-FileHash -Algorithm SHA256 -LiteralPath $entries[$key]).Hash
            $stream=$actual[$key].Open()
            try{$hash=(Get-FileHash -Algorithm SHA256 -InputStream $stream).Hash}finally{$stream.Dispose()}
            if($hash -ne $expected){throw "Content mismatch for $key in $file"}
        }
        Write-Output "$file verified ($($actual.Count) entries)"
    }finally{$zip.Dispose()}
}
$studio=Join-Path $repo 'bin/Release/TitanServerStudio.exe'
$normal=Join-Path $NativeBin 'GameServer.exe'
$castle=Join-Path $NativeBin 'GameServerCS.exe'
foreach($path in $studio,$normal,$castle){
    $data=[IO.File]::ReadAllBytes($path)
    $pe=[BitConverter]::ToInt32($data,0x3c)
    if([BitConverter]::ToUInt32($data,$pe) -ne 0x4550 -or [BitConverter]::ToUInt16($data,$pe+4) -ne 0x14c -or
        [BitConverter]::ToUInt16($data,$pe+24) -ne 0x10b -or [BitConverter]::ToUInt16($data,$pe+92) -ne 2){throw "$path is not a Win32 GUI executable"}
}
$readme=Join-Path $repo 'README.md'
Check-Archive 'TitanServerStudio-win32.zip' @{'TitanServerStudio.exe'=$studio;'TitanServerStudio.ini'=$null;'README.md'=$readme}
Check-Archive 'TitanGameServer-Studio-win32.zip' @{
    'GameServer/GameServer.exe'=$normal;'GameServer/TitanServerStudio.exe'=$studio;'GameServer/TitanServerStudio.ini'=$null
    'GameServerCS/GameServerCS.exe'=$castle;'GameServerCS/TitanServerStudio.exe'=$studio;'GameServerCS/TitanServerStudio.ini'=$null
    'README.md'=$readme
}
