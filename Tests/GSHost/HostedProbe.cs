using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace TitanServerStudio
{
    public static class HostedEditor
    {
        [DllImport("user32", CharSet=CharSet.Unicode)]
        static extern uint RegisterWindowMessage(string name);
        [DllImport("user32")]
        static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr wp, IntPtr lp);
        [DllImport("user32")]
        static extern bool PostThreadMessage(uint id, uint msg, IntPtr wp, IntPtr lp);
        [DllImport("user32")]
        static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("kernel32")]
        static extern uint GetCurrentThreadId();
        static int Count;

        public static int Run(string arguments)
        {
            string[] lines = arguments.Split('\n');
            var owner = new IntPtr(unchecked((int)uint.Parse(lines[0])));
            uint pid;
            uint thread = GetWindowThreadProcessId(owner, out pid);
            try {
                if (Interlocked.Increment(ref Count) != 1 || pid != (uint)Process.GetCurrentProcess().Id ||
                    thread == GetCurrentThreadId() || Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
                    throw new Exception("The editor must run once, on a separate STA in the GS process.");
                if (lines.Length != 7 || !lines[2].EndsWith(" "+lines[1]) ||
                    !File.Exists(Path.Combine(lines[2],"instance-marker.txt")) ||
                    !lines[4].Equals(@"Data01=..\data\item=fixture.txt") ||
                    !lines[5].StartsWith("Shop00=") || !lines[6].StartsWith("EventBag00="))
                    throw new Exception("Incorrect fixture instance or bindings: "+string.Join(" | ",lines)+" (cwd "+Environment.CurrentDirectory+").");
                uint profile = RegisterWindowMessage("TitanServerStudio.GameServer.Profile.v1");
                uint reload = RegisterWindowMessage("TitanServerStudio.GameServer.Reload.v1");
                uint binding = RegisterWindowMessage("TitanServerStudio.GameServer.Binding.v1");
                Func<uint,int,int,int> ask = (msg,wp,lp) => SendMessage(owner,msg,new IntPtr(wp),new IntPtr(lp)).ToInt32();
                foreach(var slot in new[]{0,1,256,512}){
                    int length=ask(binding,slot,-1)-1;
                    var chars=new char[length];
                    for(int i=0;i<length;++i)chars[i]=(char)ask(binding,slot,i);
                    string expected=slot==0?lines[3]:slot==1?lines[4]:slot==256?lines[5]:lines[6];
                    if(expected.Substring(expected.IndexOf('=')+1)!=new string(chars))throw new Exception("Binding IPC snapshot mismatch.");
                }
                if(ask(binding,511,-1)!=0)throw new Exception("Out-of-range slot was exposed.");
                var text = new char[ask(profile,1,0)];
                for (int i = 0; i < text.Length; ++i) text[i] = (char)ask(profile,2,i);
                bool castle = lines[1] == "Castle";
                string blue = "SCFData/EventMobs/SCF_BlueEvent.dat";
                if (LiveGates.Enabled(owner,blue) != false ||
                    LiveGates.Enabled(owner,"SCFData/EventMobs/SCF_SwampEvent.dat") != castle ||
                    LiveGates.Enabled(owner,"SCFData/EventsConfig/SCF_LuckyPenny.txt") != null)
                    throw new Exception("Initial per-instance event gates were incorrect.");
                if (new string(text) != lines[2] || ask(profile,3,0) != 1 || ask(profile,0,0) != (castle?2:1) ||
                    ask(reload,32775,0) != 1 || ask(reload,32819,0) != (castle?1:0) ||
                    ask(reload,0xffff,0) != 0 || ask(reload,32798,0) != 0 || ask(reload,32789,0) != 0)
                    throw new Exception("The native profile or guarded reload acknowledgement was incorrect.");
                if(LiveGates.Enabled(owner,blue) != true || LiveGates.Enabled(owner,"SCFData/EventMobs/SCF_RaklionEvent.dat") != false)
                    throw new Exception("Changed native event gates were not read live.");
                PostThreadMessage(thread, 0x8000+551, new IntPtr(1), IntPtr.Zero);
            }
            catch(Exception ex) {
                Console.Error.WriteLine(ex);
                PostThreadMessage(thread, 0x8000+551, IntPtr.Zero, IntPtr.Zero);
            }
            return 0;
        }
    }
}
