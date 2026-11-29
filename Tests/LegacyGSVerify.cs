using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace TitanServerStudio
{
    internal static class LegacyGSVerify
    {
        static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
        static string menu,temp;
        sealed class Fixture:IDisposable
        {
            internal readonly Process Process;
            internal readonly string Log;
            internal Fixture(string exe,string mode,char role,string directory){
                Log=Path.Combine(temp,Guid.NewGuid().ToString("N")+".log");
                var args=new[]{menu,mode,role.ToString(),directory,Log};
                Process=Process.Start(new ProcessStartInfo(exe,string.Join(" ",args.Select(v=>"\""+v+"\""))){
                    WorkingDirectory=directory,UseShellExecute=false,CreateNoWindow=true});
                for(int i=0;i<150 && !Process.HasExited;i++){
                    Process.Refresh();if(Process.MainWindowHandle!=IntPtr.Zero)return;Thread.Sleep(20);
                }
                throw new Exception("Fixture window failed: "+exe+" "+mode);
            }
            internal bool Sent(int id){return File.Exists(Log)&&File.ReadAllLines(Log).Contains(id.ToString());}
            public void Dispose(){if(!Process.HasExited){Process.CloseMainWindow();if(!Process.WaitForExit(2000))Process.Kill();}Process.Dispose();}
        }
        static void Dispatch(Profile p,int[] commands,bool yes,params Fixture[] windows){
            Commands.Dispatch(p,IntPtr.Zero,commands,()=>windows.Select(w=>Process.GetProcessById(w.Process.Id)).ToArray(),
                message=>{Check(message.Contains("PID ")&&message.Contains(p.Instance),"target confirmation");return yes;});
        }
        static void Reject(Action work){bool failed=false;try{work();}catch(IOException){failed=true;}catch(InvalidOperationException){failed=true;}catch(OperationCanceledException){failed=true;}Check(failed,"unsafe target accepted");}
        [STAThread]
        static int Main(string[] args){return TestDesktop.Run(args,()=>Test(args));}
        static int Test(string[] args)
        {
            menu=args[0];temp=args[1];
            var cfg=new Settings{ServerRoot=temp,Normal="普通服",Castle="城战服",CodePage=936};
            var normal=new Profile(cfg,'N');var castle=new Profile(cfg,'C');
            Directory.CreateDirectory(normal.Instance);Directory.CreateDirectory(castle.Instance);
            string normalExe=Path.Combine(normal.Instance,"GameServer.exe"),castleExe=Path.Combine(castle.Instance,"GameServerCS.exe");
            File.Copy(Path.Combine(temp,"Fixture.exe"),normalExe);File.Copy(normalExe,castleExe);
            int[] routes={32772,32775,32790,32820,32827,32828,32794,32795,32796,32818,32799,32800,32802,32803,32805,
                32824,32825,32826,32808,32809,32810,32811,32812,32813,32814,32815,32816,32817};
            using(var old=new Fixture(normalExe,"legacy",'N',normal.Instance)){
                Reject(()=>Dispatch(normal,routes,false,old));Check(!File.Exists(old.Log),"cancel dispatched native menu");
                Dispatch(normal,routes,true,old);Check(routes.All(old.Sent),"legacy normal native menu commands");
                Reject(()=>Dispatch(castle,new[]{32819},true,old));Check(!old.Sent(32819),"wrong role accepted");
                using(var another=new Fixture(normalExe,"legacy",'N',normal.Instance)){
                    Reject(()=>Dispatch(normal,new[]{32775},true,old,another));Check(!File.Exists(another.Log),"ambiguous processes");
                }
                using(var modern=new Fixture(castleExe,"modern",'N',normal.Instance)){
                    Dispatch(normal,new[]{32790},false,old,modern);Check(modern.Sent(132790),"authenticated modern host not preferred");
                    Action<string,string,int> selected=(key,rel,cmd)=>Commands.Dispatch(normal,IntPtr.Zero,new[]{cmd},
                        ()=>new[]{Process.GetProcessById(modern.Process.Id)},m=>false,
                        new ConfigFile{Id=key,PathName=Path.GetFullPath(Path.Combine(normal.Instance,rel))});
                    Reject(()=>selected("EventBag00",@"..\data\moved.txt",32775));
                    Check(!modern.Sent(132775),"rebound file dispatched reload");
                    selected("Shop00",@"..\data\商店\store.txt",32775);Check(modern.Sent(132775),"matched startup binding");
                    selected("data/lang/Message_eng.txt",@"..\data\lang\Message_eng.txt",32772);
                    Check(modern.Sent(132772),"derived message path");
                    Reject(()=>selected("data/lang/Message_chn.txt",@"..\elsewhere\Message_chn.txt",32820));
                    Reject(()=>selected("Data12",@"..\data\new.txt",32820));
                    Check(!modern.Sent(132820),"derived or empty slot dispatched reload");
                    selected("SCFData/SCF_Common.ini",@"..\SCFData\SCF_Common.ini",32820);
                    Check(modern.Sent(132820),"independent file should reload");
                    Action<Fixture,ConfigFile[]> batch=(target,resources)=>Commands.Dispatch(normal,IntPtr.Zero,new[]{32775,32772},
                        ()=>new[]{Process.GetProcessById(target.Process.Id)},m=>true,related:resources);
                    var store=new ConfigFile{Id="Shop00",PathName=Path.Combine(temp,@"data\商店\store.txt")};
                    var ext=new ConfigFile{Id="Shop29",PathName=Path.Combine(temp,@"data\extra.txt")};
                    var spawn=new ConfigFile{Id="Data10",PathName=Path.Combine(temp,@"data\spawn.txt")};
                    int before=File.ReadAllLines(modern.Log).Length;
                    Reject(()=>batch(modern,new[]{store,ext,new ConfigFile{Id="Data10",PathName=Path.Combine(temp,"moved.txt")}}));
                    Check(File.ReadAllLines(modern.Log).Length==before,"partial reload before last file failed preflight");
                    int oldCount=File.ReadAllLines(old.Log).Length;
                    Reject(()=>batch(old,new[]{ext,spawn}));
                    Check(File.ReadAllLines(old.Log).Length==oldCount,"legacy GS accepted extended shop");
                    batch(modern,new[]{store,ext,spawn});
                    Check(File.ReadAllLines(modern.Log).Length==before+2,"matched multi-file reload");
                }
            }
            using(var old=new Fixture(castleExe,"legacy",'C',castle.Instance)){
                Dispatch(castle,new[]{32819},true,old);Check(old.Sent(32819),"native castle handler");
            }
            foreach(string mode in new[]{"disabled","wrongmenu","unready"}){
                using(var bad=new Fixture(normalExe,mode,'N',normal.Instance)){
                    Reject(()=>Dispatch(normal,new[]{32772,32775},true,bad));Check(!File.Exists(bad.Log),"incorrect menu preflight "+mode);
                }
            }
            using(var wrong=new Fixture(castleExe,"legacy",'N',normal.Instance)){
                Reject(()=>Dispatch(normal,new[]{32790},true,wrong));Reject(()=>Dispatch(castle,new[]{32790},true,wrong));Check(!File.Exists(wrong.Log),"path or title mismatch");
            }
            Console.WriteLine("Verified both legacy editions with production menu resources on a private desktop, separate consent, role/path/window/menu/disabled checks, ambiguity handling and priority of the authenticated new host.");
            return 0;
        }
    }
}
