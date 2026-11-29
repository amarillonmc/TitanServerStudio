using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal static class ScfSectionsVerify
    {
        static readonly Encoding Bytes = Encoding.ASCII;
        static void Check(bool valid, string message) { if (!valid) throw new Exception(message); }
        static void Series(string root, string temp)
        {
            var file = new ConfigFile { Id=ScfQuestDocument.SeriesId, Kind="table" };
            var original = File.ReadAllBytes(Path.Combine(root, file.Id));
            var doc = new ScfQuestDocument(file, original, 936, true);
            Check(doc.Groups.Count == 95 && doc.Groups.All(q=>q.Parts.Count==3),"95 grouped series quests");
            Check(original.SequenceEqual(doc.Encode()),"Series byte round trip");
            var before = doc.Groups[2].First.Raw;
            var selected = doc.Groups[1]; var reward = selected.Parts[2].Rows.Last();
            doc.AddRow(selected, selected.Parts[2], null, reward).Fields[3].Value = "9876543";
            var round = new ScfQuestDocument(file, doc.Encode(), 936, true);
            Check(round.Groups[2].First.Raw==before && round.Groups[1].Parts[2].Rows.Last().Fields[3].Value=="9876543", "Reward stayed in its own quest");
            int group = doc.AddGroup();
            doc.AddRow(doc.Groups[group],doc.Groups[group].Parts[1],null);
            round = new ScfQuestDocument(file, doc.Encode(), 936, true);
            Check(round.Groups.Count==96 && round.Groups.Last().Parts[1].Rows[0].Fields.Count==20,"New S6 group and requirement");
            doc.DeleteGroup(doc.Groups[group]);
            Check(new ScfQuestDocument(file,doc.Encode(),936,true).Groups.Count==95,"Delete only the selected group");
            int copy=doc.CloneGroup(doc.Groups[0]);
            var copyReq=doc.Groups[copy].Parts[1].Rows[0];
            var copyReward=doc.Groups[copy].Parts[2].Rows[0];
            Check(copyReq.Fields[0].Value==copyReward.Fields[0].Value && copyReq.Fields[0].Value!=doc.Groups[0].Parts[1].Rows[0].Fields[0].Value,"Cloned quest keys stay linked and distinct");
            var old = new ScfQuestDocument(file, new byte[0], 936, false);old.AddGroup();
            Check(old.AddRow(old.Groups[0],old.Groups[0].Parts[1],null).Fields.Count==19,"Pre-S6 condition");
            Check(new ScfQuestDocument(file,old.Encode(),936,false).Groups[0].Parts[2].Rows.Count==1,"Nonempty reward terminates group");
            bool refused=false;
            try{old.DeleteRow(old.Groups[0].Parts[2],old.Groups[0].Parts[2].Rows[0]);}catch(InvalidDataException){refused=true;}
            Check(refused,"Reject empty reward");
            foreach(string invalid in new[]{"+1"," 1","1 "})
            {
                old.Groups[0].Parts[1].Rows[0].Fields[0].Value=invalid;refused=false;
                try{old.Encode();}catch(InvalidDataException){refused=true;}
                Check(refused,"Reject nonnumeric GS token "+invalid);
            }
            file.PathName=Path.Combine(temp,"series.txt");File.WriteAllBytes(file.PathName,original);
            var profile=new Profile(new Settings{ServerRoot=root,Normal="GameServer",Castle="GameServerCS",Connect="TitanCS",Link="TitanLinkServer",CodePage=936},'N');
            using(var editor=new ScfQuestEditor(profile,file,()=>{}))
            {
                editor.CreateControl();
                var descendants=editor.Controls[0].Controls;
                var rows=descendants.OfType<DataGridView>().Single();
                var selectors=descendants.OfType<FlowLayoutPanel>().SelectMany(p=>p.Controls.OfType<ComboBox>()).ToArray();
                var groups=selectors.Single(c=>c.Items.Count==95);groups.SelectedIndex=1;
                var parts=selectors.Single(c=>c.Items.Count==3);parts.SelectedIndex=2;
                Check(rows.Columns.Count==13 && rows.Rows.Count>0,"UI exposes rewards belonging to group two");
                rows.Rows[0].Cells[3].Value="8765432";editor.Save();
                var saved=new ScfQuestDocument(file,File.ReadAllBytes(file.PathName),936,true);
                Check(saved.Groups[1].Parts[2].Rows[0].Fields[3].Value=="8765432","GUI save and reopen");
            }
        }
        static void Script(string root)
        {
            var file=new ConfigFile{Id="Quest001",Kind="table"};
            byte[] original=File.ReadAllBytes(Path.Combine(root,"SCFData/CustomQuests/cQuest001.txt"));
            var doc=new ScfQuestDocument(file,original,936,true);
            Check(doc.Groups.Single().Parts.Count==7 && doc.Encode().SequenceEqual(original),"Supplied custom quest with two stages");
            doc.AddStage(doc.Groups[0]);
            var stage=doc.Groups[0].Parts.Last();
            doc.AddRow(doc.Groups[0],stage,"TEXT").Fields[1].Value="Come back tomorrow";
            doc.AddRow(doc.Groups[0],doc.Groups[0].Parts.Single(p=>p.Stage==3 && p.Name==ScfQuestDocument.State),"MONSTER_KILL").Fields[2].Value="11";
            doc=new ScfQuestDocument(file,doc.Encode(),936,true);
            Check(doc.Groups[0].Parts.Last().Rows.Single().Fields[1].Value=="Come back tomorrow","Add alternate branch text");
            Check(doc.Groups[0].Parts.Single(p=>p.Stage==3&&p.Name==ScfQuestDocument.State).Rows.Single().Fields.Count==3,"Three-token kill command");
            doc.DeleteStage(doc.Groups[0],3);Check(doc.Encode().SequenceEqual(original),"Delete stage restores original bytes");
            doc=new ScfQuestDocument(file,Bytes.GetBytes("BEGIN_QUEST\nBEGIN_STATE\nEND_STATE\nEND_QUEST\n"),936,true);
            doc.AddRow(doc.Groups[0],doc.Groups[0].Parts[3],"TEXT").Fields[1].Value="Try again";
            doc=new ScfQuestDocument(file,doc.Encode(),936,true);
            Check(doc.Groups[0].Parts[2].Rows.Count==0&&doc.Groups[0].Parts[3].Rows.Count==1,"Materialize absent completion and failure markers");
        }
        static void JewelsAndBags(string root)
        {
            var file=new ConfigFile{Id="SCFData/CrystalEdition/SCF_CustomJewels.txt",Kind="table"};
            var original=File.ReadAllBytes(Path.Combine(root,file.Id));
            var doc=new TextDocument(file,original,936);
            ScfSections.Normalize(doc);
            Check(!doc.Dirty&&original.SequenceEqual(doc.Encode()),"Legacy jewels untouched until save");
            var rows=doc.Lines.Where(r=>r.Section=="1"&&r.Data).ToList();
            Check(rows.All(r=>r.Fields.Count==14 && r.Fields[12].Value=="0"),"Legacy maximum sockets defaults to no limit");
            var chances=rows.Select(r=>r.Fields[13].Value).ToArray();
            rows[0].Fields[12].Value="4";ScfSections.PrepareSave(doc);
            var saved=new TextDocument(file,doc.Encode(),936);
            var edited=saved.Lines.Where(r=>r.Section=="1"&&r.Data).ToList();
            Check(edited.All(r=>r.Fields.Count==14) && edited[0].Fields[12].Value=="4" && chances.SequenceEqual(edited.Select(r=>r.Fields[13].Value)),"Native 14-column layout preserves every success chance");
            string input="1 \"Event name\" 0 0\n0 0 10 99 0 end\n2 14 13 0 0 // item\n0 0 0 0   end\n";
            var bag=new StockScript(Bytes.GetBytes(input),StockKind.EventBag,Bytes);
            Check(bag.UnknownLines==0&&bag.Rows.Count==2&&Bytes.GetString(bag.Render())==input,"EventBag native token grammar and original bytes");
            bag.Rows.Add(new StockRow{Section=2,Values="14 14 0 0 0 0 0 0".Split()});
            var reload=new StockScript(bag.Render(),StockKind.EventBag,Bytes);
            Check(reload.Rows.Count(r=>r.Section==2)==2&&reload.Rows[1].Values[1]=="13"&&reload.Rows[2].Values[1]=="14","Insert in existing inline EventBag block");
        }
        static void Extended(string root)
        {
            var assembly=typeof(ScfSectionsVerify).Assembly;
            using(var reader=new StreamReader(assembly.GetManifestResourceStream("Catalog.ExtendedSections.tsv")))
            {
                var entries=reader.ReadToEnd().Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(line=>line.Split('\t'));
                int count=0;
                foreach(var file in entries.GroupBy(e=>e[0]))
                {
                    var config=new ConfigFile{Id=file.Key, Kind="table"};
                    byte[] input=File.ReadAllBytes(Path.Combine(root,file.Key));
                    var doc=new TextDocument(config,input,936);
                    ScfSections.Normalize(doc);
                    Check(input.SequenceEqual(doc.Encode()),"Unchanged bytes "+file.Key);
                    foreach(var entry in file)
                    {
                        var def=doc.Definition(entry[1]);
                        Check(def!=null && def.Chinese==entry[2],"Visible section "+file.Key+"/"+entry[1]);
                        var block=doc.Blocks.Single(b=>b.Section==entry[1]);
                        var rows=doc.Rows(block).ToList();
                        foreach(var row in rows)Check(def.Pattern(row.Fields.Count)!=null, file.Key+"/"+entry[1]+" existing column count");
                        var fresh=new TextDocument(config,input,936);ScfSections.Normalize(fresh);
                        var target=fresh.Blocks.Single(b=>b.Section==entry[1]);
                        bool fixedSocketCount=file.Key.EndsWith("SCF_SocketOptions.txt");
                        var sample=fresh.Rows(target).FirstOrDefault();
                        fresh.InsertInBlock(target,sample,def.Patterns[0],sample!=null);
                        if(fixedSocketCount)sample.Removed=true;
                        fresh.ValidateBlocks();ScfSections.PrepareSave(fresh);
                        var result=new TextDocument(config,fresh.Encode(),936);
                        Check(result.Rows(result.Blocks.Single(b=>b.Section==entry[1])).Count()==rows.Count+(fixedSocketCount?0:1),file.Key+"/"+entry[1]+" add/reopen");
                        count++;
                    }
                }
                Console.WriteLine("Verified "+count+" declared extended sections against local files.");
            }
        }
        static void GmTerminator(){
            var f=new ConfigFile{Id="GameServer/SCF_GMSystem.txt",Kind="table"};
            var doc=new TextDocument(f,new byte[0],936);
            var def=doc.Definition("1");
            var row=doc.InsertInBlock(doc.AddBlock("1"),null,def.Patterns[0],false);
            foreach(string name in new[]{"end","12345678901"}){
                row.Fields[0].Value=name;bool rejected=false;
                try{ScfSections.PrepareSave(doc);}catch(InvalidDataException){rejected=true;}
                Check(rejected,"invalid GM name "+name);
            }
            row.Fields[0].Value="End";ScfSections.PrepareSave(doc);
        }
        [STAThread] static void Main(string[] args)
        {
            FileBatch.History=Path.Combine(args[1],"History");
            Series(args[0],args[1]);Script(args[0]);JewelsAndBags(args[0]);Extended(args[0]);GmTerminator();
            Console.WriteLine("SCF series quests, nested custom quests, jewel migration and token-stream event bags passed.");
        }
    }
}
