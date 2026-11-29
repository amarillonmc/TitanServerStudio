using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal static class SectionVerify
    {
        static void Check(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
        static IEnumerable<Control> Children(Control parent){
            foreach(Control c in parent.Controls){yield return c;foreach(var child in Children(c))yield return child;}
        }
        static void Click(Control parent,string caption){
            var button=Children(parent).OfType<Button>().Single(b=>b.Text==caption);
            Check(button.Visible&&button.Enabled,caption+" unavailable");button.PerformClick();
        }
        static void Documents(Profile[] profiles){
            foreach(var n in new[]{"0","-1","1.25",".5"})Check(TextDocument.ScriptNumber(n),"native number "+n);
            foreach(var n in new[]{"+1","1e3"," 1","1,2","NaN","\"3\""})Check(!TextDocument.ScriptNumber(n),"invalid native number "+n);
            var files=profiles.SelectMany(p=>p.Files).Where(f=>f.Kind=="table"&&File.Exists(f.PathName)).GroupBy(f=>f.Id).Select(g=>g.First());
            int layouts=0,sections=0,scripts=0,physical=0;
            foreach(var f in files){
                var raw=File.ReadAllBytes(f.PathName);
                var doc=new TextDocument(f,raw,936);
                Check(raw.SequenceEqual(doc.Encode()),f.Id+" byte-exact open");
                if(doc.Sections.Length==0){Check(doc.Blocks.Count==0,f.Id+" numbered file missing from audit");continue;}
                ScfSections.Normalize(doc);scripts++;physical+=doc.Blocks.Count;
                Check(doc.Sections.Select(s=>s.Id).Distinct().Count()==doc.Sections.Length,f.Id+" duplicate definition");
                foreach(var b in doc.Blocks){
                    var s=doc.Definition(b.Section);
                    Check(s!=null&&b.End!=null,f.Id+"/"+b.Section+" block coverage");
                    Check(doc.Rows(b).All(r=>s.Pattern(r.Fields.Count)!=null),f.Id+"/"+b.Section+" row width");
                }
                foreach(var s in doc.Sections){
                    sections++;
                    foreach(var pattern in s.Patterns){
                        layouts++;
                        var draft=new TextDocument(f,new byte[0],936);
                        var b=draft.AddBlock(s.Id);
                        if(s.Mode=="group"&&pattern!=s.Patterns[0])draft.InsertInBlock(b,null,s.Patterns[0],false);
                        var r=draft.InsertInBlock(b,null,pattern,false);
                        for(int i=0;i<pattern.Length;i++)r.Fields[i].Value=pattern[i]=='s'?"text // with spaces":(i+1).ToString();
                        draft.ValidateBlocks();
                        var again=new TextDocument(f,draft.Encode(),936);
                        var actual=again.Rows(again.Blocks.Single(x=>x.Section==s.Id)).Last();
                        Check(actual.Fields.Select(x=>x.Value).SequenceEqual(r.Fields.Select(x=>x.Value)),f.Id+"/"+s.Id+" new values");
                        Check(actual.Fields.Select(x=>x.Quoted).SequenceEqual(pattern.Select(c=>c=='s')),f.Id+"/"+s.Id+" writer quoting");
                    }
                }
            }
            Console.WriteLine("{0} source-defined numbered configurations, {1} sections, {2} row templates, {3} physical blocks.",scripts,sections,layouts,physical);
        }
        static void Forms(Profile p,string temp){
            var file=p.Files.Single(f=>f.Id.EndsWith("/SCF_BotRacer.txt"));
            string fixture=Path.Combine(temp,"BotRacer.txt");File.Copy(file.PathName,fixture);file.PathName=fixture;
            using(var form=new Form{Width=1150,Height=650})
            using(var edit=new TableEditor(p,file,()=>{})){
                form.Controls.Add(edit);form.Show();Application.DoEvents();
                var list=Children(edit).OfType<ListBox>().Single();
                var grid=Children(edit).OfType<DataGridView>().Single();
                var counts=new[]{2,12,2,1};var widths=new[]{3,6,8,19};
                for(int i=0;i<4;i++){
                    list.SelectedIndex=i;
                    Check(grid.Rows.Count==counts[i]&&grid.Columns.Count==widths[i],"BotRacer UI "+(i+1));
                    string caption=list.GetItemText(list.SelectedItem);
                    Check(caption.Length>3&&caption.StartsWith((i+1).ToString()),"BotRacer section name "+caption);
                    if(i==0)grid.Rows[0].Cells[2].Value="[Run]Gate";
                    if(i==1)grid.Rows[0].Cells[3].Value="47";
                    if(i==2){Click(edit,"新增");grid.CurrentRow.Cells[3].Value="Start // here";grid.CurrentRow.Cells[4].Value="Go east";}
                    if(i==3){Click(edit,"复制行");grid.CurrentRow.Cells[0].Value="12345";}
                }
                UiText.Use("en");edit.RefreshLanguage();
                Check(list.GetItemText(list.SelectedItem).Contains("reward")||list.GetItemText(list.SelectedItem).Contains("Reward"),"English section");
                edit.Save();
            }
            UiText.Use("zh-CN");
            var open=new TextDocument(file,File.ReadAllBytes(fixture),936);
            Check(open.Rows(open.Blocks[0]).First().Fields[2].Value=="[Run]Gate","saved bot");
            Check(open.Rows(open.Blocks[1]).First().Fields[3].Value=="47","saved equipment");
            Check(open.Rows(open.Blocks[2]).Any(r=>r.Fields[3].Quoted&&r.Fields[3].Value=="Start // here"),"saved route");
            Check(open.Rows(open.Blocks[3]).Any(r=>r.Fields[0].Value=="12345"),"saved reward");
            string partial="1\r\n0 17 \"Start\"\r\n1 81 \"Finish\"\r\nend";
            File.WriteAllText(fixture,partial,Encoding.ASCII);
            using(var form=new Form{Width=1150,Height=650})
            using(var edit=new TableEditor(p,file,()=>{})){
                form.Controls.Add(edit);form.Show();Application.DoEvents();
                var list=Children(edit).OfType<ListBox>().Single();list.SelectedItem="3";
                var grid=Children(edit).OfType<DataGridView>().Single();
                Check(!edit.Dirty&&grid.Rows.Count==0&&grid.Columns.Count==8&&File.ReadAllText(fixture)==partial,"empty route UI");
                Click(edit,"新增");grid.CurrentRow.Cells[3].Value="First route";edit.Save();
                var d=new TextDocument(file,File.ReadAllBytes(fixture),936);
                Check(d.Blocks.Select(b=>b.Section).SequenceEqual(new[]{"1","2","3","4"})&&d.Blocks.All(b=>b.End!=null),"missing ordered blocks after save");
                Check(!d.Rows(d.Blocks[1]).Any()&&d.Rows(d.Blocks[2]).Single().Fields[3].Value=="First route","insert into missing section");
            }
            var quest=p.Files.Single(f=>f.Id=="Data03");
            quest.PathName=Path.Combine(temp,"RepeatedQuest.txt");
            string original="1\r\n2\r\n0 -1 0 0 0 0 1\r\nend\r\n// second group\r\n1\r\n4\r\nend";
            File.WriteAllText(quest.PathName,original,Encoding.ASCII);
            using(var form=new Form{Width=1150,Height=650})
            using(var edit=new TableEditor(p,quest,()=>{})){
                form.Controls.Add(edit);form.Show();Application.DoEvents();
                var all=Children(edit).ToArray();all.OfType<ListBox>().Single().SelectedItem="1";
                var groups=all.OfType<ComboBox>().Single(c=>c.Name=="scriptBlocks");groups.SelectedIndex=1;
                all.OfType<ComboBox>().Single(c=>c.Items.Contains(7)).SelectedItem=7;
                Click(edit,"新增");edit.Save();
                var after=File.ReadAllText(quest.PathName);
                Check(after.StartsWith(original.Substring(0,original.LastIndexOf("end",StringComparison.Ordinal))),"unrelated quest was modified");
                var d=new TextDocument(quest,File.ReadAllBytes(quest.PathName),936);
                Check(d.Rows(d.Blocks[1]).Count()==2,"empty details belong to second quest");
            }
        }
        [STAThread] static int Main(string[] args){return TestDesktop.Run(args,()=>{
            var settings=new Settings{ServerRoot=args[0],Normal="GameServer",Castle="GameServerCS",CodePage=936};
            var profiles=new[]{new Profile(settings,'N'),new Profile(settings,'C')};
            Documents(profiles);FileBatch.History=Path.Combine(args[1],"history");Forms(profiles[0],args[1]);
            Console.WriteLine("Passed WinForms edit / save / reopen for BotRacer and repeated quest groups.");return 0;
        });}
    }
}
