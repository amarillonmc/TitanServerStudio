using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Operates only on a new private desktop and the PID it starts there. No live
// service/window discovery, global input automation, or online accounts.
internal static class FullServerProbe
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Startup {
        public int cb; public string reserved,desktop,title;
        public int x,y,cx,cy,xchars,ychars,attr,flags;
        public short show,bytes;
        public IntPtr padding,input,output,error;
    }
    [StructLayout(LayoutKind.Sequential)] struct ProcessInfo {public IntPtr process,thread;public int pid,tid;}
    delegate bool Enumerate(IntPtr window, IntPtr arg);
    [DllImport("user32",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateDesktop(string name,string dev,IntPtr mode,int flags,uint access,IntPtr security);
    [DllImport("user32")] static extern bool CloseDesktop(IntPtr desk);
    [DllImport("user32")] static extern bool EnumDesktopWindows(IntPtr desk,Enumerate callback,IntPtr arg);
    [DllImport("user32")] static extern bool EnumChildWindows(IntPtr window,Enumerate callback,IntPtr arg);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,StringBuilder name,int count);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,StringBuilder text,int count);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h,uint msg,IntPtr wp,IntPtr lp,uint flags,int ms,out UIntPtr value);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32")] static extern bool PostMessage(IntPtr window,uint msg,IntPtr wp,IntPtr lp);
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateProcess(string app,string cmd,IntPtr sa,IntPtr ta,bool inherit,uint flags,IntPtr env,string cwd,ref Startup startup,out ProcessInfo info);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool WritePrivateProfileString(string section,string key,string value,string file);
    static uint profile,gate,reload;
    static string Binding(IntPtr window,int slot) {
        uint msg=RegisterWindowMessage("TitanServerStudio.GameServer.Binding.v1");
        UIntPtr len;
        if(SendMessageTimeout(window,msg,(IntPtr)slot,(IntPtr)(-1),3,1000,out len)==IntPtr.Zero ||
                len.ToUInt64()<1 || len.ToUInt64()>257)throw new Exception("Invalid native binding length.");
        var chars=new char[(int)len.ToUInt32()-1];
        for(int i=0;i<chars.Length;i++){
            UIntPtr code;
            if(SendMessageTimeout(window,msg,(IntPtr)slot,(IntPtr)i,3,1000,out code)==IntPtr.Zero)throw new Exception("Slot lookup timeout.");
            chars[i]=(char)code.ToUInt32();
        }
        return new string(chars);
    }
    static int Ask(IntPtr w,uint msg,int wp,int timeout=1000) {
        UIntPtr result;
        return SendMessageTimeout(w,msg,(IntPtr)wp,IntPtr.Zero,3,timeout,out result)==IntPtr.Zero?-1:(int)result.ToUInt32();
    }
    static string Caption(IntPtr w,bool name=false) {
        var s=new StringBuilder(512);
        if(name)GetClassName(w,s,s.Capacity);else GetWindowText(w,s,s.Capacity);
        return s.ToString();
    }
    static List<IntPtr> Windows(IntPtr desk,int pid) {
        var result=new List<IntPtr>();
        EnumDesktopWindows(desk,delegate(IntPtr w,IntPtr ignore){int p;GetWindowThreadProcessId(w,out p);if(p==pid)result.Add(w);return true;},IntPtr.Zero);
        return result;
    }
    static void Ini(string file,string section,string key,string value) {
        if(!WritePrivateProfileString(section,key,value,file))throw new Win32Exception();
    }
    static void Configure(string cwd,bool castle) {
        string root=Directory.GetParent(cwd).FullName,cfg=Path.Combine(root,@"data\commonserver.cfg");
        Ini(cfg,"GameServerInfo","EventChipServerIp","127.0.0.250");Ini(cfg,"GameServerInfo","DevilSquareEventServer","127.0.0.250");
        // The historical sample has an expired one-shot siege override.
        if(castle)foreach(string key in new[]{"CastleSpecificState","CastleCycleStartYear","CastleCycleStartMonth",
                "CastleCycleStartDay","CastleStateStartYear","CastleStateStartMonth","CastleStateStartDay",
                "CastleStateStartHour","CastleStateStartMinute"})Ini(cfg,"GameServerInfo",key,"0");
        Ini(Path.Combine(cwd,@"Data\Serverinfo.dat"),"GameServerInfo","ServerCode",castle?"19":"1");
        Ini(Path.Combine(root,@"SCFData\EventsConfig\SCF_BlueEvent.ini"),"Common","SCFBlueEventEnabled","1");
    }
    static int Main(string[] args) {
        try { return Run(args); } catch(Exception ex) {Console.Error.WriteLine(ex.Message);return 1;}
    }
    static int Run(string[] args) {
        if(args.Length!=2)return 2;
        string exe=Path.GetFullPath(args[0]),cwd=Path.GetDirectoryName(exe);
        bool castle=args[1]=="Castle";
        Configure(cwd,castle);
        string name="TitanServerStudio-Test-"+Guid.NewGuid().ToString("N");
        IntPtr desk=CreateDesktop(name,null,IntPtr.Zero,0,0x1ff,IntPtr.Zero);
        if(desk==IntPtr.Zero)throw new Win32Exception();
        try {
            var start=new Startup{desktop=name,flags=1,show=0};start.cb=Marshal.SizeOf(start);
            ProcessInfo info;
            if(!CreateProcess(exe,"\""+exe+"\"",IntPtr.Zero,IntPtr.Zero,false,0,IntPtr.Zero,cwd,ref start,out info))throw new Win32Exception();
            CloseHandle(info.thread);CloseHandle(info.process);
            using(var owned=Process.GetProcessById(info.pid))try {
                profile=RegisterWindowMessage("TitanServerStudio.GameServer.Profile.v1");
                gate=RegisterWindowMessage("TitanServerStudio.GameServer.EventGate.v1");
                reload=RegisterWindowMessage("TitanServerStudio.GameServer.Reload.v1");
                IntPtr main=IntPtr.Zero;
                var timer=Stopwatch.StartNew();
                bool opened=false;
                string originalShop=null;
                var seen=new HashSet<IntPtr>();
                while(timer.ElapsedMilliseconds<60000 && !owned.HasExited) {
                    foreach(var w in Windows(desk,owned.Id)) {
                        string cls=Caption(w,true),title=Caption(w);
                        if(cls=="#32770" && seen.Add(w)) {
                            // GS can display its ordinary offline dependency notices.
                            // Do not interact with other windows or confirmation dialogs.
                            var children=new List<string>();
                            EnumChildWindows(w,delegate(IntPtr child,IntPtr unused){if(Caption(child,true)=="Static")children.Add(Caption(child));return true;},IntPtr.Zero);
                            string content=string.Join(" ",children);
                            Console.WriteLine("Fixture dialog: "+title+" / "+content);
                            if(content.IndexOf("connect",StringComparison.OrdinalIgnoreCase)>=0||
                               content.IndexOf("offline",StringComparison.OrdinalIgnoreCase)>=0)PostMessage(w,0x111,(IntPtr)1,IntPtr.Zero);
                        }
                        if(!opened && Ask(w,profile,0,100)==(castle?2:1)) {
                            main=w;
                            if(Ask(main,gate,3)!=2)throw new Exception("Initial BlueEvent gate should be enabled.");
                            originalShop=Binding(main,256);
                            if(string.IsNullOrEmpty(originalShop))throw new Exception("Missing initial Shop00 binding.");
                            Ini(Path.Combine(cwd,"SCF_Connect.ini"),"Data","Shop00",@"..\Data\Shops\renamed-test-only.txt");
                            // A save to the private fixture cannot change its in-memory gate.
                            Ini(Path.Combine(Directory.GetParent(cwd).FullName,@"SCFData\EventsConfig\SCF_BlueEvent.ini"),"Common","SCFBlueEventEnabled","0");
                            if(Ask(main,gate,3)!=2)throw new Exception("An un-reloaded disk edit changed the live state.");
                            if(!PostMessage(main,0x111,(IntPtr)32838,IntPtr.Zero))throw new Win32Exception();
                            opened=true;
                        }
                        if(opened && w!=main && title.StartsWith("Titan Server Studio") && title.Contains("GS")) {
                            PostMessage(w,0x10,IntPtr.Zero,IntPtr.Zero);
                            if(Ask(main,reload,32790,30000)!=1 || Ask(main,gate,3)!=1)throw new Exception("Option Reload did not update the runtime switch.");
                            if(Binding(main,256)!=originalShop)throw new Exception("Hot reload changed the immutable startup binding.");
                            Console.WriteLine(args[1]+": real GS executable opened same-PID editor, retained its startup path, preserved saved-only state and applied Option Reload.");
                            return 0;
                        }
                    }
                    Thread.Sleep(100);
                }
                throw new Exception("Full server fixture did not present an editor. Started="+opened+", exited="+owned.HasExited);
            } finally {if(!owned.HasExited){owned.Kill();owned.WaitForExit(10000);}}
        } finally {CloseDesktop(desk);}
    }
}
