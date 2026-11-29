using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal static class Commands
    {
        internal const int Option=32790, Monster=32772, Shop=32775;
        const uint WM_COMMAND=0x111;
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint RegisterWindowMessage(string name);
        [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SendMessageTimeout(IntPtr window,uint msg,UIntPtr w,IntPtr l,uint flags,uint ms,out UIntPtr result);
        [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
        [DllImport("user32.dll")]static extern IntPtr GetMenu(IntPtr w);
        [DllImport("user32.dll")]static extern int GetMenuState(IntPtr h,uint cmd,uint flags);
        [DllImport("user32.dll")]static extern int GetMenuItemCount(IntPtr menu);
        [DllImport("user32.dll")]static extern IntPtr GetSubMenu(IntPtr menu,int pos);
        [DllImport("user32.dll")]static extern uint GetMenuItemID(IntPtr menu,int pos);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetMenuString(IntPtr menu,uint item,StringBuilder text,int size,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr window,StringBuilder text,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr window,StringBuilder text,int size);
        delegate bool WindowCallback(IntPtr window,IntPtr data);
        [DllImport("user32.dll")]static extern bool EnumWindows(WindowCallback visitor,IntPtr data);
        [DllImport("user32.dll")]static extern bool IsWindowEnabled(IntPtr window);
        static readonly Dictionary<int,string> Names=new Dictionary<int,string>{
            {Option,"Option Reload"},{Shop,"Shop Reload"},{Monster,"Monster Position Reload"},{32820,"MapServer Info Reload"},{32819,"CastleSiege Reload"},
            {32827,"CrystalWall Info Load"},{32828,"CashShop Option Load"},{32794,"Reload All Event"},{32795,"Reload DevilSquare"},{32796,"Reload BloodCastle"},{32818,"Reload ChaosCastle"},
            {32799,"Reload GoldenTroop Attack"},{32800,"Reload WhiteMage Attack"},{32802,"Reload Love PangPang"},{32803,"Reload FireCracker"},{32805,"Reload Heart of Love"},
            {32824,"Reload Christmas Event"},{32825,"Reload Valentine Chocolate Box"},{32826,"Reload White Day Candy Box"},
            {32808,"Reload All ETC Option"},{32809,"Reload Create Character"},{32810,"Reload Guild"},{32811,"Reload Trade"},{32812,"Reload Personal Shop"},
            {32813,"Reload PK Item Drop"},{32814,"Reload Item Drop Rate"},{32815,"Reload Chaos Box"},{32816,"Reload SpeedHack"},{32817,"Reload GameGuard Checksum"},
            {111,"Reload Server List"},{112,"Reload Black List"},{113,"Reload Update Config"}};
        internal static string Name(int id){string n;return Names.TryGetValue(id,out n)?n:UiText.Get("启动或重连时生效");}
        static ulong Send(IntPtr h,uint m,int w,int l,uint timeout)
        {
            UIntPtr result;
            if(SendMessageTimeout(h,m,(UIntPtr)(uint)w,(IntPtr)l,3,timeout,out result)==IntPtr.Zero)
                throw new IOException(UiText.Get("目标服务未在超时时间内回应。请检查服务端日志再决定是否重试。"));
            return result.ToUInt64();
        }
        static bool EqualPath(string a,string b){return string.Equals(Path.GetFullPath(a).TrimEnd('\\'),Path.GetFullPath(b).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);}
        enum Channel { Probe, LegacyMenu, TitanMenu }
        sealed class Target
        {
            internal Channel Mode;
            internal int Pid;
            internal DateTime Started;
            internal IntPtr Window;
            internal string Image,Title;
        }
        static bool MenuItem(IntPtr menu,int id,string caption,bool enabled,bool ancestorDisabled=false)
        {
            const uint byPosition=0x400;
            for(int i=0;i<GetMenuItemCount(menu);i++){
                int state=GetMenuState(menu,(uint)i,byPosition);
                bool disabled=ancestorDisabled || (state&3)!=0;
                IntPtr child=GetSubMenu(menu,i);
                if(child!=IntPtr.Zero){if(MenuItem(child,id,caption,enabled,disabled))return true;continue;}
                if(GetMenuItemID(menu,i)!=(uint)id || enabled && disabled)continue;
                if(caption==null)return true;
                var text=new StringBuilder(180);GetMenuString(menu,(uint)i,text,text.Capacity,byPosition);
                string name=text.ToString().Split('\t')[0].Replace("&","").Trim();
                if(name.Equals(caption,StringComparison.OrdinalIgnoreCase))return true;
            }
            return false;
        }
        static string Caption(int id)
        {
            if(id==32825)return "Reload Valentine's Day Chocolate Box";
            if(id==32817)return "Reload GameGuard Checksum Check";
            return Name(id);
        }
        static Target Match(Profile p,IntPtr h,Process proc,bool hosted)
        {
            if(h==IntPtr.Zero)return null;
            uint pid;GetWindowThreadProcessId(h,out pid);if(pid!=proc.Id)return null;
            var target=new Target{Pid=proc.Id,Started=proc.StartTime.ToUniversalTime(),Window=h};
            var menu=GetMenu(h);
            if(p.Role=='T'){
                if(!EqualPath(proc.MainModule.FileName,Path.Combine(p.Instance,"TitanCS.exe")) || !MenuItem(menu,111,null,false))return null;
                target.Mode=Channel.TitanMenu;return target;
            }
            uint probe=RegisterWindowMessage("TitanServerStudio.GameServer.Profile.v1");
            ulong role=Send(h,probe,0,0,750);
            if(role!=0){
                if(role!=(ulong)(p.Role=='C'?2:1))return null;
                ulong len=Send(h,probe,1,0,750);if(len==0||len>32767)return null;
                var path=new StringBuilder((int)len);for(int i=0;i<(int)len;i++)path.Append((char)Send(h,probe,2,i,750));
                if(!EqualPath(path.ToString(),p.Instance) || Send(h,probe,3,0,750)!=1)return null;
                target.Mode=Channel.Probe;return target;
            }
            // A new host with an unavailable probe must never fall back to its legacy menu.
            if(hosted || menu==IntPtr.Zero || MenuItem(menu,32838,null,false) || !IsWindowEnabled(h))return null;
            target.Image=proc.MainModule.FileName;
            if(!EqualPath(target.Image,Path.Combine(p.Instance,p.Role=='C'?"GameServerCS.exe":"GameServer.exe")))return null;
            var cls=new StringBuilder(128);GetClassName(h,cls,cls.Capacity);
            if(!cls.ToString().Equals("GAMESERVER",StringComparison.OrdinalIgnoreCase))return null;
            var title=new StringBuilder(512);GetWindowText(h,title,title.Capacity);target.Title=title.ToString();
            // GameMain appends the castle marker and the three checksum values after initial data loading.
            if(!Regex.IsMatch(target.Title,@" \[\d+\]\[\d+\]\[\d+\]$") ||
                (target.Title.IndexOf("[CastleSiege]",StringComparison.OrdinalIgnoreCase)>=0)!=(p.Role=='C'))return null;
            if(!MenuItem(menu,Option,Caption(Option),false) || !MenuItem(menu,Shop,Caption(Shop),false)
                || !MenuItem(menu,Monster,Caption(Monster),false))return null;
            target.Mode=Channel.LegacyMenu;return target;
        }
        static Target Locate(Profile p,IntPtr hosted,Func<Process[]> candidates)
        {
            if(hosted!=IntPtr.Zero){
                using(var proc=Process.GetCurrentProcess()){
                    var t=Match(p,hosted,proc,true);if(t!=null)return t;
                }
                throw new IOException(UiText.Get("当前 GS 正在关闭或实例已变更。"));
            }
            var found=new List<Target>();
            // The embedded editor is also a top-level window in the GS process.
            // Process.MainWindowHandle can refer to it after it gains focus.
            var frames=new Dictionary<int,List<IntPtr>>();
            if(p.Role!='T')EnumWindows(delegate(IntPtr frame,IntPtr unused){
                var cls=new StringBuilder(64);GetClassName(frame,cls,cls.Capacity);
                if(!cls.ToString().Equals("GAMESERVER",StringComparison.OrdinalIgnoreCase))return true;
                uint pid;GetWindowThreadProcessId(frame,out pid);List<IntPtr> list;
                if(!frames.TryGetValue((int)pid,out list))frames[(int)pid]=list=new List<IntPtr>();
                list.Add(frame);return true;
            },IntPtr.Zero);
            foreach(var proc in candidates()){
                using(proc)try{
                    if(p.Role=='T' ? !proc.ProcessName.Equals("TitanCS",StringComparison.OrdinalIgnoreCase):
                        !proc.ProcessName.StartsWith("GameServer",StringComparison.OrdinalIgnoreCase))continue;
                    List<IntPtr> windows;
                    if(p.Role=='T')windows=new List<IntPtr>{proc.MainWindowHandle};
                    else if(!frames.TryGetValue(proc.Id,out windows))continue;
                    foreach(var w in windows){var t=Match(p,w,proc,false);if(t!=null)found.Add(t);}
                }catch(Exception ex) when(ex is IOException||ex is System.ComponentModel.Win32Exception||ex is InvalidOperationException||ex is ArgumentException){}
            }
            if(found.Any(t=>t.Mode==Channel.Probe))found=found.Where(t=>t.Mode==Channel.Probe).ToList();
            if(found.Count!=1)throw new IOException(found.Count==0?UiText.Get("未找到与当前实例匹配且可响应的服务窗口。请检查目录、角色、启动状态和运行权限。"):UiText.Get("多个运行窗口指向同一实例目录，无法确定目标。"));
            return found[0];
        }
        static void CheckMenu(Target target,IEnumerable<int> ids)
        {
            if(target.Mode==Channel.Probe)return;
            var menu=GetMenu(target.Window);
            foreach(int id in ids)if(!MenuItem(menu,id,target.Mode==Channel.LegacyMenu?Caption(id):null,true))
                throw new InvalidOperationException(UiText.Get("目标窗口缺少可用的原生命令：")+Name(id));
        }
        static int BoundSlot(ConfigFile file,out string child)
        {
            child=null;
            if(file==null || file.Id==null)return -1;
            if(file.Id.StartsWith("data/lang/Message_",StringComparison.OrdinalIgnoreCase)){
                child=Path.GetFileName(file.Id);return 7;
            }
            var m=Regex.Match(file.Id,@"^(Data|Shop|EventBag)([0-9]{2})$",RegexOptions.IgnoreCase);
            if(!m.Success)return -1;
            int index=int.Parse(m.Groups[2].Value);
            if(m.Groups[1].Value.Equals("Data",StringComparison.OrdinalIgnoreCase))return index<50?index:-1;
            if(m.Groups[1].Value.Equals("Shop",StringComparison.OrdinalIgnoreCase))return index<29?256+index:-1;
            return index<84?512+index:-1;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct FileIdentity {
            public uint attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME created,accessed,written;
            public uint volume,sizeHigh,sizeLow,links,indexHigh,indexLow;
        }
        [DllImport("kernel32.dll")]
        static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file,out FileIdentity info);
        static bool SameBinding(string a,string b)
        {
            if(EqualPath(a,b))return true;
            // Directory junctions, short names and hard links can have different
            // normalized spellings while referring to the same saved file.
            try{
                using(var left=File.Open(a,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var right=File.Open(b,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    FileIdentity x,y;
                    return GetFileInformationByHandle(left.SafeFileHandle,out x)&&GetFileInformationByHandle(right.SafeFileHandle,out y)&&
                        (x.indexHigh!=0||x.indexLow!=0)&&x.volume==y.volume&&x.indexHigh==y.indexHigh&&x.indexLow==y.indexLow;
                }
            }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        }
        static bool VerifyBinding(Profile profile,Target target,ConfigFile file,int slot,string child)
        {
            uint msg=RegisterWindowMessage("TitanServerStudio.GameServer.Binding.v1");
            ulong count=Send(target.Window,msg,slot,-1,750);
            if(count==0)return false; // A build predating startup binding queries.
            if(count>257)throw new IOException(UiText.Get("服务返回的启动路径无效。"));
            var text=new StringBuilder((int)count-1);
            for(int i=0;i<(int)count-1;i++)text.Append((char)Send(target.Window,msg,slot,i,750));
            string path=text.ToString();
            if(path.Length>0){
                path=Path.GetFullPath(Path.Combine(profile.Instance,path));
                if(child!=null)path=Path.Combine(Path.GetDirectoryName(path),child);
                if(!string.IsNullOrEmpty(file.PathName)&&SameBinding(path,file.PathName))return true;
            }
            throw new InvalidOperationException(UiText.Get("磁盘配置已保存。启动时绑定的路径与当前选择不同，改绑将在重启 GS 后生效。")+
                Environment.NewLine+UiText.Get("运行中    ")+(path.Length==0?UiText.Get("（未绑定）"):path)+Environment.NewLine+UiText.Get("当前文件    ")+file.PathName);
        }
        static bool IsExtension(ConfigFile file)
        {
            var m=Regex.Match(file.Id??"",@"^(Shop|EventBag)(\d+)$",RegexOptions.IgnoreCase);
            return m.Success && int.Parse(m.Groups[2].Value)>=(m.Groups[1].Value.Equals("Shop",StringComparison.OrdinalIgnoreCase)?29:84);
        }
        internal static void Reload(Profile profile,IntPtr hosted,IEnumerable<int> commands,ConfigFile file=null,IEnumerable<ConfigFile> related=null)
        {
            Dispatch(profile,hosted,commands,Process.GetProcesses,message=>MessageBox.Show(Form.ActiveForm,message,UiText.Get("旧版 GameServer · 核对运行目录"),
                MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes,file,related);
        }
        internal static void Dispatch(Profile profile,IntPtr hosted,IEnumerable<int> commands,Func<Process[]> candidates,Func<string,bool> confirmLegacy,ConfigFile file=null,IEnumerable<ConfigFile> related=null)
        {
            var ids=commands.Distinct().ToList();
            bool titan=profile.Role=='T';
            if(!(titan || profile.Role=='C' || profile.Role=='N') || ids.Count==0 ||
                ids.Any(n=>!Names.ContainsKey(n) || (n>=111 && n<=113)!=titan || n==32819 && profile.Role!='C'))
                throw new InvalidOperationException(UiText.Get("当前服务角色没有可用于这项配置的 Reload 命令。"));
            var target=Locate(profile,hosted,candidates);CheckMenu(target,ids);
            var files=(related??(file==null?new ConfigFile[0]:new[]{file})).ToArray();
            if(files.Any(IsExtension) && (target.Mode!=Channel.Probe ||
                Send(target.Window,RegisterWindowMessage("TitanServerStudio.GameServer.Binding.v1"),0,-1,750)==0))
                throw new InvalidOperationException(UiText.Get("此 GS 版本没有扩展商店与掉落袋读取器。扩展文件已保存，请使用配套新版 GS 载入。"));
            bool noBindingProbe=false;
            var boundPaths=new List<string>();
            foreach(var resource in files){
                string child;int slot=BoundSlot(resource,out child);if(slot<0)continue;
                boundPaths.Add(resource.PathName);
                if(hosted==IntPtr.Zero&&target.Mode==Channel.Probe&&!VerifyBinding(profile,target,resource,slot,child))noBindingProbe=true;
            }
            if(target.Mode==Channel.LegacyMenu || noBindingProbe){
                string message=string.Join(Environment.NewLine,new[]{UiText.Get("请根据启动器设置核对 GS 的工作目录，并确认已完成启动。"),
                    "",target.Title,"PID "+target.Pid+"    "+target.Image,UiText.Get("预期工作目录    ")+profile.Instance,
                    boundPaths.Count==0?"":UiText.Get("请核对 GS 启动时 SCF_Connect.ini 的文件映射：")+Environment.NewLine+string.Join(Environment.NewLine,boundPaths.Distinct()),
                    UiText.Get("命令    ")+string.Join(UiText.Get("、"),ids.Select(Name)),"",UiText.Get("确认工作目录一致，并向这个 GS 发送 Reload？")});
                if(!confirmLegacy(message))throw new OperationCanceledException(UiText.Get("已取消发送 Reload。"));
            }
            foreach(var id in ids){
                using(var proc=Process.GetProcessById(target.Pid)){
                    if(proc.StartTime.ToUniversalTime()!=target.Started)
                        throw new IOException(UiText.Get("服务进程或窗口已更换。请重新选择当前实例。"));
                    var now=Match(profile,target.Window,proc,hosted!=IntPtr.Zero);
                    if(now==null || now.Mode!=target.Mode)throw new IOException(UiText.Get("目标窗口或运行状态已变更。"));
                    CheckMenu(now,new[]{id});
                }
                if(target.Mode!=Channel.Probe)Send(target.Window,WM_COMMAND,id,0,60000);
                else if(Send(target.Window,RegisterWindowMessage("TitanServerStudio.GameServer.Reload.v1"),id,0,60000)!=1)
                    throw new InvalidOperationException(UiText.Get("GS 未接受 ")+Name(id)+UiText.Get("，请核对实例、启动状态和服务端日志。"));
            }
        }
    }
}
