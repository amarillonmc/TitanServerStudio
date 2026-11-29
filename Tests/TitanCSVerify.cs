using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Diagnostics;

namespace TitanServerStudio
{
    internal static class TitanCSVerify
    {
        [STAThread] static int Main(string[] args){return TestDesktop.Run(args,()=>Run(args));}
        static int Entries(string folder,string key){
            int n=0;foreach(string f in Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories)){
                using(var s=new FileStream(f,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var reader=new StreamReader(s))while(!reader.EndOfStream){if(reader.ReadLine().Contains(key))n++;}
            }return n;
        }
        static int Run(string[] args){
            var cfg=new Settings{ServerRoot=args[1],Connect="TitanCS",CodePage=936};var p=new Profile(cfg,'T');
            var log=Path.Combine(p.Instance,"Log");Directory.CreateDirectory(log);
            var exe=Path.Combine(p.Instance,"TitanCS.exe");File.Copy(args[0],exe);
            var ini=p.Files.Single(f=>f.Id=="CSConfig");Directory.CreateDirectory(Path.GetDirectoryName(ini.PathName));
            File.WriteAllText(ini.PathName,"[General]\r\nSCFGenerateLogs=1\r\nSCFTCPPort=0\r\nSCFUDPPort=0\r\n[GameServerInfo]\r\nSCFClientVersion=1.04.04\r\n",Encoding.ASCII);
            File.WriteAllText(p.Files.Single(f=>f.Id=="CSList").PathName,"0 1 \"127.0.0.1\" 55901 \"SHOW\"\r\nend\r\n",Encoding.ASCII);
            File.WriteAllText(p.Files.Single(f=>f.Id=="CSBlock").PathName,"\"127.0.0.9\"\r\nend\r\n",Encoding.ASCII);
            using(var process=Process.Start(new ProcessStartInfo(exe){WorkingDirectory=p.Instance,UseShellExecute=false})){
                try{
                    if(!SpinWait.SpinUntil(()=>{process.Refresh();return process.HasExited||process.MainWindowTitle.Contains("Titan ConnectServer Port");},10000)||process.HasExited)
                        throw new IOException("Isolated TitanCS failed to start "+(process.HasExited?process.ExitCode.ToString():process.MainWindowTitle));
                    foreach(var sample in new[]{new{Id=111,Key="[ServerList]"},new{Id=112,Key="[BlackList]"},new{Id=113,Key="[UpdateConfig]"}}){
                        Commands.Dispatch(p,IntPtr.Zero,new[]{sample.Id},()=>new[]{Process.GetProcessById(process.Id)},s=>false);
                    }
                    if(!process.CloseMainWindow()||!process.WaitForExit(10000))throw new IOException("Isolated TitanCS failed to close");
                    foreach(string key in new[]{"[ServerList]","[BlackList]","[UpdateConfig]"})
                        if(Entries(log,key)!=2)throw new IOException("Expected startup and one reload in native log "+key);
                    Console.WriteLine("PASS: private TitanCS loaded all three native Reload handlers, with one native log receipt per command.");
                }finally{if(!process.HasExited){process.Kill();process.WaitForExit();}}
            }return 0;
        }
    }
}
