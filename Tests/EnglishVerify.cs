using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal static class EnglishVerify
    {
        const string CashDirectory=@"SCFData\PointsShops\WzShop";
        static readonly UTF8Encoding Utf8Bom=new UTF8Encoding(true);
        static void Check(bool result,string message){if(!result)throw new InvalidOperationException(message);}
        static bool Han(string text){return Regex.IsMatch(text??"",@"[\u3400-\u9fff]");}
        static void EnglishLabel(string value){
            Check(!string.IsNullOrWhiteSpace(value)&&!Han(value),"Untranslated or empty UI label: "+value);
        }
        static void CatalogLabels(){
            foreach(string catalog in new[]{"Files","Schema","IniFields"}){
                using(var stream=typeof(Studio).Assembly.GetManifestResourceStream("Catalog."+catalog+".tsv"))
                using(var reader=new StreamReader(stream,Encoding.UTF8)){
                    string line;
                    while((line=reader.ReadLine())!=null){
                        string[] fields=line.Split('\t');
                        IEnumerable<string> labels=catalog=="Schema"?fields[2].Split('|'):
                            catalog=="Files"?new[]{fields[2],fields[3],fields.ElementAtOrDefault(7)}:fields.Skip(7);
                        foreach(string label in labels.Where(Han))EnglishLabel(UiText.Get(label));
                    }
                }
            }
        }
        static IEnumerable<Control> Inside(Control form){
            foreach(Control child in form.Controls){yield return child;foreach(var c in Inside(child))yield return c;}
        }
        static T One<T>(Control form) where T:Control{return Inside(form).OfType<T>().Single();}
        static ComboBox Language(Form form){return Inside(form).OfType<ComboBox>().Single(c=>c.Name=="interfaceLanguage");}
        static TreeNode Node(Form form,string key){
            return One<TreeView>(form).Nodes.Cast<TreeNode>().SelectMany(p=>p.Nodes.Cast<TreeNode>()).Single(n=>n.Tag is ConfigFile&&((ConfigFile)n.Tag).Id==key);
        }
        static void Select(Form form,string key){
            TreeNode node=Node(form,key);node.Parent.Expand();One<TreeView>(form).SelectedNode=node;Application.DoEvents();
        }
        static void Copy(string source,string dest){
            Directory.CreateDirectory(Path.GetDirectoryName(dest));File.Copy(source,dest);
        }
        static string Under(string root,string instance,string relative){
            string path=Path.GetFullPath(Path.Combine(instance,relative));
            Check(path.StartsWith(Path.GetFullPath(root).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase),"Test mapping outside fixture: "+relative);
            return path;
        }
        static string MessageFile(string temp){
            string server=Path.Combine(temp,"Server"),instance=Path.Combine(server,"GameServer");
            return Under(server,instance,Settings.ReadDataBindings(Path.Combine(instance,"SCF_Connect.ini"))["Data07"]);
        }
        static void Prepare(string runtime,string temp,string ini){
            string input=Path.Combine(runtime,"server"),src=Path.Combine(input,"GameServer");
            string server=Path.Combine(temp,"Server"),instance=Path.Combine(server,"GameServer");
            string client=Path.Combine(temp,"Client"),liveClient=Path.Combine(runtime,"client","Mu76573");
            string connect="SCF_Connect.ini";
            Copy(Path.Combine(src,connect),Path.Combine(instance,connect));
            var bindings=Settings.ReadDataBindings(Path.Combine(instance,connect));
            foreach(string key in new[]{"Data00","Data01","Data10","Data11","Shop00","EventBag00"})
                Copy(Under(input,src,bindings[key]),Under(server,instance,bindings[key]));
            Directory.CreateDirectory(Path.GetDirectoryName(MessageFile(temp)));
            File.WriteAllText(MessageFile(temp),"1\t2\t保存\r\n1\t3\t消息正文\r\n",Utf8Bom);
            foreach(string filename in Directory.GetFiles(Path.Combine(input,CashDirectory),"SCF_CashShop*"))
                Copy(filename,Path.Combine(server,CashDirectory,Path.GetFileName(filename)));
            foreach(string subdir in new[]{"InGameShopScript","InGameShopBanner"}){
                string directory=Path.Combine(liveClient,"Data",subdir);
                foreach(string s in Directory.GetFiles(directory,"IBS*.txt",SearchOption.AllDirectories))
                    Copy(s,Path.Combine(client,"Data",subdir,s.Substring(directory.Length+1)));
            }
            // A category can legitimately have the same name as a translated toolbar button.
            var catalog=new CashCatalog(server,client,instance);
            string categoryPath=catalog.ClientPath(CashKind.Category);
            var categories=catalog.Clients[(int)CashKind.Category];
            categories.Data.First().Values[1]="保存";
            File.WriteAllBytes(categoryPath,categories.Render());
            File.WriteAllText(ini,"; keep this comment\r\n[Workspace]\r\nServerRoot=Server\r\nClientRoot=Client\r\nCodePage=936\r\n[Unrelated]\r\nKey=保留\r\n",Utf8Bom);
        }
        static void Modal(Form owner,Button launcher,Func<Form,bool> match,Action<Form> inspect){
            bool seen=false;Exception failure=null;
            using(var timer=new System.Windows.Forms.Timer{Interval=50}){
                timer.Tick+=(s,e)=>{
                    Form window=Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f!=owner&&f.Visible&&match(f));
                    if(window==null)return;
                    timer.Stop();seen=true;try{inspect(window);}catch(Exception ex){failure=ex;}
                    finally{window.DialogResult=DialogResult.Cancel;window.Close();}
                };
                timer.Start();launcher.PerformClick();timer.Stop();
            }
            if(failure!=null)throw failure;
            Check(seen,"Expected modal window from "+launcher.Text);
        }
        static Button Special(Studio form){return (Button)typeof(Studio).GetField("open",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(form);}
        static void SpecialWindows(Studio form){
            foreach(string slot in new[]{"Shop00","EventBag00"}){
                Select(form,slot);
                Modal(form,Special(form),f=>f is StockEditorForm,window=>{
                    EnglishLabel(window.Text);
                    foreach(var b in Inside(window).OfType<Button>().Where(x=>x.Visible))EnglishLabel(b.Text);
                    foreach(var tab in Inside(window).OfType<TabPage>())EnglishLabel(tab.Text);
                    foreach(var grid in Inside(window).OfType<DataGridView>())
                        foreach(DataGridViewColumn col in grid.Columns)EnglishLabel(col.HeaderText);
                });
            }
            Select(form,CashDirectory.Replace('\\','/')+"/SCF_CashShop_Category.txt");
            Modal(form,Special(form),f=>f is CashWindow,window=>{
                EnglishLabel(window.Text);
                foreach(var b in Inside(window).OfType<Button>().Where(x=>x.Visible))EnglishLabel(b.Text);
                foreach(var tab in Inside(window).OfType<TabPage>())EnglishLabel(tab.Text);
                var rows=Inside(window).OfType<ListView>().Single(l=>l.Name=="cashRows0");
                foreach(ColumnHeader c in rows.Columns)EnglishLabel(c.Text);
                var row=rows.Items.Cast<ListViewItem>().First(r=>r.Tag is CashRow&&((CashRow)r.Tag).Title=="保存");
                Check(row.SubItems[1].Text=="保存","Cash Shop translated player-facing category text");
            });
        }
        static int Exercise(string runtime,string temp){
            FileBatch.History=Path.Combine(temp,"History");string ini=Path.Combine(temp,"LanguageTest.ini");
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            bool reopen=File.Exists(ini);
            if(!reopen)Prepare(runtime,temp,ini);
            using(var form=new Studio(Settings.Load(ini))){
                form.Show();Application.DoEvents();
                var choice=Language(form);
                if(reopen){
                    Check(choice.SelectedIndex==1&&UiText.English,"Fresh process lost the English preference");
                    EnglishLabel(Node(form,"Data11").Text);
                    choice.SelectedIndex=0;Application.DoEvents();Select(form,"Data07");
                    Check(Han(One<DataGridView>(form).Columns[2].HeaderText),"Switch back did not restore Chinese column header");
                    Check(Convert.ToString(One<DataGridView>(form).Rows[0].Cells[2].Value)=="关闭","Saved game text changed on restart");
                    Check(Settings.ReadIni(ini)["Interface/Language"].Equals("zh-CN",StringComparison.OrdinalIgnoreCase),"Chinese preference was not persisted");
                    Console.WriteLine("Fresh process restored English from the selected INI and switched back to Chinese.");return 0;
                }
                Check(choice.SelectedIndex==0&&!UiText.English,"Missing preference should default to Chinese");
                Select(form,"Data07");byte[] original=File.ReadAllBytes(MessageFile(temp));
                var grid=One<DataGridView>(form);
                Check(Han(Node(form,"Data07").Text)&&Han(grid.Columns[2].HeaderText),"Chinese entry or column header missing");
                grid.CurrentCell=grid.Rows[0].Cells[2];Check(grid.BeginEdit(true),"Cannot edit the message");
                ((TextBox)grid.EditingControl).Text="关闭";Check(grid.EndEdit(),"Cannot complete message edit");Application.DoEvents();
                choice.SelectedIndex=1;Application.DoEvents();
                Check(UiText.English&&((ConfigFile)One<TreeView>(form).SelectedNode.Tag).Id=="Data07","Switching locale lost the selected configuration");
                CatalogLabels();
                EnglishLabel(Node(form,"Data07").Text);EnglishLabel(Node(form,"Data07").Parent.Text);
                grid=One<DataGridView>(form);
                foreach(DataGridViewColumn col in grid.Columns)EnglishLabel(col.HeaderText);
                Check(Convert.ToString(grid.Rows[0].Cells[2].Value)=="关闭"&&Convert.ToString(grid.Rows[1].Cells[2].Value)=="消息正文","Switching locale changed the game text or discarded a draft");
                Check(original.SequenceEqual(File.ReadAllBytes(MessageFile(temp))),"Switching locale wrote the dirty game file");
                var preferences=Settings.ReadIni(ini);
                Check(preferences["Interface/Language"]=="en"&&preferences["Unrelated/Key"]=="保留"&&File.ReadAllText(ini).Contains("; keep this comment"),"Language preference or existing INI content lost");
                Inside(form).OfType<Button>().Single(b=>b.Visible&&b.Text=="Save").PerformClick();Application.DoEvents();
                Check(File.ReadAllText(MessageFile(temp)).Contains("1\t2\t关闭"),"Explicit Save did not persist the original game string");
                var roots=Inside(form).OfType<Button>().Single(b=>b.Visible&&Regex.IsMatch(b.Text,@"path|director|folder",RegexOptions.IgnoreCase)&&!Regex.IsMatch(b.Text,@"refresh",RegexOptions.IgnoreCase));
                Modal(form,roots,f=>!(f is Studio),window=>{
                    EnglishLabel(window.Text);foreach(var l in Inside(window).OfType<Label>())EnglishLabel(l.Text);
                    foreach(var b in Inside(window).OfType<Button>())EnglishLabel(b.Text);
                });
                SpecialWindows(form);
                Console.WriteLine("English navigation, headers, folder dialog, shop and Cash Shop windows passed. Switching preserved the draft, data language, and unrelated INI content.");
            }return 0;
        }
        [STAThread] static int Main(string[] args){
            int result=TestDesktop.Run(args,()=>Exercise(args[0],args[1]));
            return result==0&&args.Length==2?TestDesktop.Run(args,()=>Exercise(args[0],args[1])):result;
        }
    }
}
