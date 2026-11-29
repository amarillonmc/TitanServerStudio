using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace TitanServerStudio
{
    internal static class TestDesktop
    {
        [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr attributes);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Startup
        {
            public int Size; public string Reserved,Desktop,Title;
            public int X,Y,Width,Height,CharsX,CharsY,Fill,Flags;
            public short Show,Padding; public IntPtr Reserved2,Input,Output,Error;
        }
        [StructLayout(LayoutKind.Sequential)] struct ProcessInfo
        {public IntPtr Process,Thread;public int Id,ThreadId;}
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool CreateProcess(string app,StringBuilder command,IntPtr psa,IntPtr tsa,bool inherit,uint flags,
            IntPtr environment,string cwd,ref Startup startup,out ProcessInfo process);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle,uint millis);
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr handle,out int code);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

        internal static int Run(string[] args,Func<int> test)
        {
            string log=Path.Combine(args[1],"ui.log");
            if(args.Length==3) {
                using(var writer=new StreamWriter(log){AutoFlush=true})
                using(var timeout=new System.Threading.Timer(_=>{writer.WriteLine("UI test timed out.");Environment.Exit(2);},null,60000,-1)){
                    Console.SetError(writer);Console.SetOut(writer);
                    try{return test();} catch(Exception ex){writer.WriteLine(ex);return 1;}
                }
            }
            string name="TitanStudioTest"+Guid.NewGuid().ToString("N");
            IntPtr desktop=CreateDesktop(name,IntPtr.Zero,IntPtr.Zero,0,0x1ff,IntPtr.Zero);
            if(desktop==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
            try{
                string exe=Assembly.GetExecutingAssembly().Location;
                var line=new StringBuilder(string.Join(" ",new[]{exe}.Concat(args).Select(s=>"\""+s.TrimEnd('\\')+"\""))+" child");
                var startup=new Startup{Size=Marshal.SizeOf(typeof(Startup)),Desktop=name};ProcessInfo process;
                if(!CreateProcess(exe,line,IntPtr.Zero,IntPtr.Zero,false,0x08000000,IntPtr.Zero,null,ref startup,out process))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                try{
                    WaitForSingleObject(process.Process,70000);int code;GetExitCodeProcess(process.Process,out code);
                    if(File.Exists(log))Console.Write(File.ReadAllText(log));
                    return code;
                }finally{CloseHandle(process.Thread);CloseHandle(process.Process);}
            }finally{CloseDesktop(desktop);}
        }
    }
}
