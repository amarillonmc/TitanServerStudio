using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal static class StudioUIVerify
    {
        [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,uint flags,uint access,IntPtr security);
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Startup{
            internal int cb;internal string reserved,desktop,title;internal int x,y,width,height,xc,yc,fill,flags;
            internal short show,reservedSize;internal IntPtr reservedBytes,input,output,error;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Child{internal IntPtr process,thread;internal uint pid,tid;}
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool CreateProcess(string app,System.Text.StringBuilder cmd,IntPtr pa,IntPtr ta,bool inherit,int flags,IntPtr env,string cwd,ref Startup startup,out Child child);
        [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(IntPtr h,uint time);
        [DllImport("kernel32.dll")]static extern bool GetExitCodeProcess(IntPtr p,out uint code);
        [DllImport("kernel32.dll")]static extern bool TerminateProcess(IntPtr p,uint code);
        [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
        [DllImport("user32.dll")]static extern bool CloseDesktop(IntPtr h);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int RegisterWindowMessage(string msg);
        sealed class Host : Form
        {
            internal readonly List<int> Calls=new List<int>();
            readonly string instance;
            readonly int probe=RegisterWindowMessage("TitanServerStudio.GameServer.Profile.v1");
            readonly int reload=RegisterWindowMessage("TitanServerStudio.GameServer.Reload.v1");
            internal Host(string path){instance=path;}
            protected override void WndProc(ref Message m){
                if(m.Msg==probe){
                    int k=m.WParam.ToInt32();
                    m.Result=(IntPtr)(k==1?instance.Length:k==2?(int)instance[m.LParam.ToInt32()]:1);
                }else if(m.Msg==reload){Calls.Add(m.WParam.ToInt32());m.Result=(IntPtr)1;}
                else base.WndProc(ref m);
            }
        }
        static void Check(bool c,string why){if(!c)throw new InvalidOperationException(why);}
        static IEnumerable<Control> Inside(Control c){foreach(Control child in c.Controls){yield return child;foreach(var inner in Inside(child))yield return inner;}}
        static T One<T>(Control c) where T:Control{return Inside(c).OfType<T>().Single();}
        static Button Button(Form form,string label){return Inside(form).OfType<Button>().Single(b=>b.Text==label);}
        static void AggregateSave(Form main){
            Select(main,"EventBags");
            Check(!Button(main,"Reload 已保存配置").Enabled,"unselected aggregate reload");
            using(var tick=new System.Windows.Forms.Timer{Interval=50}){
                int phase=0;Exception failure=null;
                tick.Tick+=(s,e)=>{
                    var all=Application.OpenForms.Cast<Form>().ToArray();
                    var list=all.FirstOrDefault(f=>f.Text=="活动掉落袋");
                    var edit=all.OfType<StockEditorForm>().FirstOrDefault();
                    try {
                        if(phase==0&&list!=null){
                            phase=1;
                            var item=One<ListView>(list).Items.Cast<ListViewItem>().Single(v=>v.Text=="EventBag84");
                            item.Selected=true;item.Focused=true;Button(list,"编辑…").PerformClick();
                        }else if(phase==1&&edit!=null){
                            phase=2;
                            Check(!Inside(edit).OfType<Button>().Any(b=>b.Text=="保存并立即 Reload"),"combined action on standalone stock form");
                            Check(Button(edit,"Reload 已保存配置").Enabled,"explicit stock reload is missing");
                            var name=Inside(edit).OfType<TextBox>().Single(t=>t.Text=="周末 奖励 (84);.txt");
                            name.Text="新的 活动奖励.txt";Button(edit,"保存").PerformClick();
                        }else if(phase==2&&edit==null&&list!=null){phase=3;tick.Stop();list.Close();}
                    }catch(Exception ex){failure=ex;tick.Stop();if(edit!=null)edit.Close();if(list!=null)list.Close();}
                };
                tick.Start();Button(main,"打开可视化编辑器…").PerformClick();
                if(failure!=null)throw failure;
                Check(phase==3 && Button(main,"Reload 已保存配置").Enabled,"saved aggregate slot not retained");
                Select(main,"Data00");Select(main,"EventBags");
                Check(Button(main,"Reload 已保存配置").Enabled,"navigation discarded saved aggregate slot");
            }
        }
        static List<TreeNode> Nodes(Form form){return One<TreeView>(form).Nodes.Cast<TreeNode>().SelectMany(n=>n.Nodes.Cast<TreeNode>()).ToList();}
        static void Select(Form form,string key){
            var node=Nodes(form).Single(n=>((ConfigFile)n.Tag).Id==key);
            node.Parent.Expand();One<TreeView>(form).SelectedNode=node;Application.DoEvents();
        }
        static void SetHp(DataGridView grid,int hp){
            grid.CurrentCell=grid.Rows[0].Cells[4];Check(grid.BeginEdit(true),"could not begin real grid edit");
            ((TextBox)grid.EditingControl).Text=hp.ToString();Check(grid.EndEdit(),"could not finish real grid edit");Application.DoEvents();
        }
        static void Capture(Form f,string path){
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using(var bitmap=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(bitmap,new Rectangle(Point.Empty,f.Size));bitmap.Save(path,ImageFormat.Png);}
        }
        [STAThread] static int Main(string[] args){
            try{
                if(args.Length==2){
                    string name="TitanStudioTest-"+Guid.NewGuid().ToString("N");
                    IntPtr desktop=CreateDesktop(name,IntPtr.Zero,IntPtr.Zero,0,0x1ff,IntPtr.Zero);
                    if(desktop==IntPtr.Zero)throw new Win32Exception();
                    try{
                        string exe=Process.GetCurrentProcess().MainModule.FileName;
                        var launch=new Startup{cb=Marshal.SizeOf(typeof(Startup)),desktop=name};
                        var line=new System.Text.StringBuilder("\""+exe+"\" \""+args[0]+"\" \""+args[1]+"\" child");
                        Child child;
                        if(!CreateProcess(exe,line,IntPtr.Zero,IntPtr.Zero,true,0,IntPtr.Zero,null,ref launch,out child))throw new Win32Exception();
                        try{
                            if(WaitForSingleObject(child.process,38000)!=0){TerminateProcess(child.process,2);throw new TimeoutException("Test UI did not complete");}
                            uint result;GetExitCodeProcess(child.process,out result);return (int)result;
                        }finally{CloseHandle(child.process);CloseHandle(child.thread);}
                    }finally{CloseDesktop(desktop);}
                }
                string log=Path.Combine(args[0],"UIResult.log");
                var writer=new StreamWriter(log){AutoFlush=true};Console.SetOut(writer);Console.SetError(writer);
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                var s=new Settings{CodePage=936,ServerRoot=args[0],Normal="GameServer",Castle="GameServerCS",Connect="TitanCS",Link="TitanLinkServer"};
                FileBatch.History=Path.Combine(args[0],"History");string originalHp;
                using(var form=new Studio(s)){
                    form.Show();Application.DoEvents();
                    ItemPickerVerify.Run(form,new Profile(s,'N'));
                    Select(form,"SCFData/SCFBots/SCF_BotRacer.txt");
                    One<ListBox>(form).SelectedItem="4";
                    var rewards=One<DataGridView>(form);
                    rewards.CurrentCell=rewards.Rows[0].Cells[1];rewards.CurrentCell.Value="777";
                    Button(form,"保存").PerformClick();Application.DoEvents();
                    rewards=One<DataGridView>(form);
                    Check((string)One<ListBox>(form).SelectedItem=="4"&&rewards.CurrentCell.ColumnIndex==1&&
                        Convert.ToString(rewards.CurrentCell.Value)=="777","Save did not reopen the same BotRacer section, column and value");
                    ShopFilenameUI.Run(form,s.Instance('N'));
                    Check(!Button(form,"保存并立即 Reload").Visible,"combined action on standalone form");
                    AggregateSave(form);
                    var selector=Inside(form).OfType<ComboBox>().Single(c=>c.Items.Contains("普通 GameServer"));
                    Check(!Nodes(form).Any(n=>((ConfigFile)n.Tag).Id=="EventBag40"),"normal includes castle-only bag");
                    selector.SelectedIndex=1;Application.DoEvents();
                    Check(Nodes(form).Any(n=>((ConfigFile)n.Tag).Id=="EventBag40"),"no castle bag");
                    selector.SelectedIndex=2;Application.DoEvents();
                    Check(Nodes(form).Select(n=>((ConfigFile)n.Tag).Id).OrderBy(k=>k).SequenceEqual(new[]{"CSBlock","CSConfig","CSList"}),"TitanCS reload surfaces");
                    Select(form,"CSList");Check(One<DataGridView>(form).Rows.Count>0,"TitanCS rows");
                    selector.SelectedIndex=0;Select(form,"Data11");var grid=One<DataGridView>(form);originalHp=Convert.ToString(grid.Rows[0].Cells[4].Value);
                    Capture(form,args[1]);
                    SetHp(grid,int.Parse(originalHp)+1);Check(!Button(form,"Reload 已保存配置").Enabled,"dirty table can reload");
                    Button(form,"保存").PerformClick();Application.DoEvents();
                    Select(form,"Data00");Select(form,"Data11");Check(Convert.ToString(One<DataGridView>(form).Rows[0].Cells[4].Value)==(int.Parse(originalHp)+1).ToString(),"saved HP not reloaded from disk");
                    form.Close();
                }
                string instance=s.Instance('N');
                HostedContext.Bindings=Settings.ReadIni(Path.Combine(instance,"SCF_Connect.ini")).Where(v=>v.Key.StartsWith("Data/"))
                    .ToDictionary(v=>v.Key.Substring(5),v=>v.Value,StringComparer.OrdinalIgnoreCase);
                using(var host=new Host(instance))using(var form=new Studio(s,'N',instance,host.Handle)){
                    form.Show();Application.DoEvents();
                    Select(form,"Data08");
                    var serverInfo=One<DataGridView>(form);
                    Check(serverInfo.Rows.Cast<DataGridViewRow>().Select(r=>Convert.ToString(r.Cells[0].Value)).SequenceEqual(new[]{"ConnectMemberLoad"}),"hosted Serverinfo should only show ConnectMemberLoad");
                    Select(form,"GameServer/SCF_Connect.ini");var editor=One<TableEditor>(form);
                    var sections=Inside(editor).OfType<ComboBox>().Single(c=>c.Items.Contains("Common"));
                    Check(!sections.Items.Contains("Data")&&!sections.Items.Contains("Connect"),"host exposes startup sections");
                    Select(form,"Data11");SetHp(One<DataGridView>(form),int.Parse(originalHp)+2);
                    Button(form,"Reload 已保存配置").PerformClick();Application.DoEvents();
                    Check(host.Calls.Count==0,"pending edit sent reload");
                    Button(form,"保存并立即 Reload").PerformClick();Application.DoEvents();
                    Check(host.Calls.SequenceEqual(new[]{Commands.Monster}),"wrong host reload command or count");
                    Select(form,"Data00");var trade=One<DataGridView>(form).Rows.Cast<DataGridViewRow>().Single(r=>Convert.ToString(r.Cells[0].Value)=="Trade");
                    trade.Cells[1].Value=Convert.ToString(trade.Cells[1].Value)=="1"?"0":"1";
                    Button(form,"保存").PerformClick();Select(form,"Data11");Select(form,"Data00");
                    Button(form,"Reload 已保存配置").PerformClick();Application.DoEvents();
                    Check(host.Calls.SequenceEqual(new[]{Commands.Monster,32811}),"saved INI lost its field-specific route after switching pages");form.Close();
                }
                Console.WriteLine("PASS real WinForms controls: Normal, Castle, TitanCS, shop, bot equipment and reward item pickers, Unicode shop and bag names, traversal rejected, Data11 persisted, hosted startup filter and guarded native message. Screenshot "+args[1]);return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
