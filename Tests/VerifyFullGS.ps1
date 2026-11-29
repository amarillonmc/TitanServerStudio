param([string] $Workspace,[string] $StudioAssembly)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
if(!$Workspace){$Workspace=Split-Path $repo -Parent}
if(!$StudioAssembly){$StudioAssembly=Join-Path $repo 'bin/Release/TitanServerStudio.exe'}
$assembly=(Resolve-Path -LiteralPath $StudioAssembly).Path
$server=Join-Path $Workspace 'TTBuild/runtime/server'
$bin=Join-Path $Workspace 'TTBuild/bin'
$vs=& (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe') -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath
$compiler=Join-Path $vs 'MSBuild/Current/Bin/Roslyn/csc.exe'
$base=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$leaf='TitanStudio-fullgs-'+[guid]::NewGuid().ToString('N')
$temp=[IO.Directory]::CreateDirectory((Join-Path $base $leaf)).FullName
function Write-IsolatedConnections([string]$fixture,[string]$instance,[int]$port) {
    # Generate the entire endpoint configuration. Only relative data filenames
    # are imported, after resolving to the private cloned root.
    $target='127.0.0.250'
    $lines=@('[Connect]','SCF_ServerPort=0','SCFGsUdpPort=0',
        'SCF_SCFRSOn=1','SCF_SCFESOn=1','SCF_SCFIOGSOn=0','SCF_SCFPostServerOn=0')
    foreach($key in 'SCF_JoinServer','SCF_DataServer','SCF_ExDb','SCF_ExServer','SCF_SCFPostServer','SCF_SCFIOGS','SCF_SCFExDB'){
        $lines+=$key+'IP='+$target
        $lines+=$key+'Port='+$port
    }
    $lines+='SCF_DataServerIP2='+$target
    $lines+='SCF_DataServerPort2='+$port
    $lines+='[Data]'
    foreach($line in [IO.File]::ReadAllLines((Join-Path $server 'GameServer/SCF_Connect.ini'))){
        if($line -notmatch '^\s*((?:Data|Shop|EventBag)\d{2})\s*=\s*(.*?)\s*$'){continue}
        $key=$Matches[1];$value=$Matches[2]
        $resolved=[IO.Path]::GetFullPath((Join-Path $instance $value))
        if([IO.Path]::IsPathRooted($value) -or !$resolved.StartsWith($fixture+'\',[StringComparison]::OrdinalIgnoreCase)){
            throw 'A data path would escape the temporary server copy.'
        }
        $lines+=$key+'='+$value
    }
    $lines|Set-Content -LiteralPath (Join-Path $instance 'SCF_Connect.ini') -Encoding Ascii
    @('[ConnectServerInfo]',"IP=$target","PORT=$port",'[GameServerInfo]','LootingTime=1') |
        Set-Content -LiteralPath (Join-Path $fixture 'data/lang/kor/commonloc.cfg') -Encoding Ascii
    @('[CashShopOption]','UseCashShop=0','ConnectShopServer=0',"ShopServerIP=$target","ShopServerPort=$port") |
        Set-Content -LiteralPath (Join-Path $fixture 'data/CashShop/CashShopOption.dat') -Encoding Ascii
}
try {
    $probe=Join-Path $temp 'FullServerProbe.exe'
    & $compiler /nologo /platform:x86 "/out:$probe" (Join-Path $PSScriptRoot 'GSHost/FullServerProbe.cs')
    if($LASTEXITCODE){throw 'Failed to compile full-server test client.'}
    foreach($role in 'Normal','Castle'){
        $fixture=[IO.Directory]::CreateDirectory((Join-Path $temp $role)).FullName
        foreach($sub in 'data','SCFData'){Copy-Item -LiteralPath (Join-Path $server $sub) -Destination $fixture -Recurse}
        $instance=[IO.Directory]::CreateDirectory((Join-Path $fixture 'GameServer')).FullName
        Copy-Item -LiteralPath (Join-Path $server 'GameServer/Data') -Destination $instance -Recurse
        Get-ChildItem -LiteralPath (Join-Path $server 'GameServer') -File |
            Where-Object {$_.Name -ne 'SCF_Connect.ini' -and $_.Extension -in '.ini','.txt','.dat'} |
            ForEach-Object {Copy-Item -LiteralPath $_.FullName -Destination $instance}
        $name=if($role -eq 'Castle'){'GameServerCS.exe'}else{'GameServer.exe'}
        Copy-Item -LiteralPath (Join-Path $bin $name) -Destination $instance
        Copy-Item -LiteralPath $assembly -Destination (Join-Path $instance 'TitanServerStudio.exe')
        Set-Content -LiteralPath (Join-Path $instance 'TitanServerStudio.ini') -Value '[Workspace]' -Encoding Ascii
        # A bound, non-listening TCP socket reserves the destination, so no
        # Join/Data/Ex process can receive a connection. Reserve UDP for CS, too.
        $tcp=[Net.Sockets.Socket]::new('InterNetwork','Stream','Tcp')
        $udp=[Net.Sockets.Socket]::new('InterNetwork','Dgram','Udp')
        try {
            $address=[Net.IPAddress]::Parse('127.0.0.250')
            $tcp.ExclusiveAddressUse=$true;$tcp.Bind([Net.IPEndPoint]::new($address,0))
            $port=$tcp.LocalEndPoint.Port
            $udp.ExclusiveAddressUse=$true;$udp.Bind([Net.IPEndPoint]::new($address,$port))
            Write-IsolatedConnections $fixture $instance $port
            & $probe (Join-Path $instance $name) $role
            if($LASTEXITCODE){throw "$role complete GS process integration failed ($LASTEXITCODE)."}
        } finally {$udp.Dispose();$tcp.Dispose()}
    }
} finally {
    if((Resolve-Path -LiteralPath $temp).Path -eq [IO.Path]::GetFullPath((Join-Path $base $leaf)) -and $leaf -match '^TitanStudio-fullgs-[a-f0-9]{32}$'){
        Remove-Item -LiteralPath $temp -Force -Recurse
    }
}
