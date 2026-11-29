using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

namespace TitanServerStudio
{
    internal static class CoreVerify
    {
        static void Assert(bool value,string message){if(!value)throw new InvalidOperationException(message);}
        static ConfigFile Find(Profile p,string id){return p.Files.Single(f=>f.Id==id);}
        static void TextCases(){
            var ini=new ConfigFile{Kind="ini",Id="test"};
            foreach(var enc in new Encoding[]{Encoding.GetEncoding(936),new UTF8Encoding(true),new UnicodeEncoding(false,true),new UnicodeEncoding(true,true)}){
                string prior="; 中文\r\n[节]\r\n名字 = 值  ; 注释";
                var bytes=enc.GetPreamble().Concat(enc.GetBytes(prior)).ToArray();var doc=new TextDocument(ini,bytes,936);
                Assert(doc.Encode().SequenceEqual(bytes),"INI bytes "+enc.WebName);
                var row=doc.Lines.Single(r=>r.Data);row.Fields[0].Value="单项";
                Assert(doc.Encode().SequenceEqual(enc.GetPreamble().Concat(enc.GetBytes(prior.Replace("值","单项")))),"INI patch "+enc.WebName);
                doc.Insert(null,"追加","开关",1).Fields[0].Value="1";
                var check=new TextDocument(ini,doc.Encode(),936);
                Assert(check.Lines.Single(r=>r.Data&&r.Key=="开关").Section=="追加","new INI section");
            }
            var script=new ConfigFile{Kind="table",Id="sample"};
            var s=new TextDocument(script,Encoding.ASCII.GetBytes("0\n1 \"name a\" 3  // keep\nend"),936);
            var r1=s.Lines.Single(r=>r.Data);r1.Fields[1].Value="name b";
            Assert(Encoding.ASCII.GetString(s.Encode())=="0\n1 \"name b\" 3  // keep\nend","script trivia");
            var clone=s.Insert(r1,r1.Section,"",3);clone.Fields[0].Value="2";
            var verify=new TextDocument(script,s.Encode(),936);Assert(verify.Lines.Count(r=>r.Data)==2 && verify.Lines.Last().End,"script insert before end");
            clone.Removed=true;Assert(Encoding.ASCII.GetString(s.Encode())=="0\n1 \"name b\" 3  // keep\nend","remove inserted");
            var msg=new TextDocument(new ConfigFile{Kind="message",Id="test"},Encoding.ASCII.GetBytes("2 3\r\n2 5 old // rest"),936);
            msg.Lines[0].Fields[2].Value="new text";Assert(Encoding.ASCII.GetString(msg.Encode())=="2 3\tnew text\r\n2 5 old // rest","empty message edited");
        }
        static void Transactions(string temp){
            FileBatch.History=Path.Combine(temp,"history");
            var a=Path.Combine(temp,"a");var b=Path.Combine(temp,"b");File.WriteAllText(a,"old");
            var operation=new FileBatch();operation.Track(a);operation.Put(a,new byte[]{1});File.AppendAllText(a," external");
            bool failed=false;try{operation.Commit();}catch(IOException){failed=true;}
            Assert(failed&&File.ReadAllText(a)=="old external","external edit conflict");
            var rollback=new FileBatch();rollback.Put(b,new byte[]{3});rollback.Put(a,new byte[]{4});
            using(File.Open(a,FileMode.Open,FileAccess.Read,FileShare.Read)){
                failed=false;try{rollback.Commit();}catch(IOException){failed=true;}
                Assert(failed&&!File.Exists(b)&&File.ReadAllText(a)=="old external","restore first file after second fails");
            }
            rollback.Commit();Assert(File.ReadAllBytes(a).Single()==4&&File.ReadAllBytes(b).Single()==3,"retry batch");
            FileBatch.Recover();Assert(!Directory.EnumerateFiles(temp,"pending.xml",SearchOption.AllDirectories).Any(),"clean journal");
        }
        static TextDocument CoreTable(string id,string body){
            return new TextDocument(new ConfigFile{Kind="table",Id=id},Encoding.ASCII.GetBytes(body),936);
        }
        static void CoreSectionCases(string temp){
            PackedCases();
            var castle=CoreTable("Data20","0\n7\nend\n// NPCs\n2\nend");
            Assert(castle.Sections.Length==10,"castle siege reader sections");
            var up=castle.AddBlock("7");
            var upgrade=castle.InsertInBlock(up,null,castle.Definition("7").Patterns.Single(),false);
            upgrade.Fields[0].Value="2";upgrade.Fields[1].Value="6";upgrade.Fields[2].Value="100000";
            CoreSections.Validate(castle);
            var saved=new TextDocument(castle.File,castle.Encode(),936);
            Assert(saved.Blocks.Select(b=>b.Section).SequenceEqual(new[]{"0","2","7"}) &&
                saved.Rows(saved.Blocks.Last()).Single().Fields[2].Value=="100000","source-only castle upgrade section");
            for(int i=0;i<3;i++)castle.InsertInBlock(up,null,"nnn",false);
            RejectCore(castle,"castle upgrade capacity");

            var lottery=CoreTable("Data49","0\n3 0 1000 0 0 0 0\nend\n1\n// Disabled\nend\n2\nend");
            Assert(lottery.Sections.Length==20 && lottery.Definition("1").Patterns.Single()=="nnn" &&
                lottery.Definition("2").Patterns.Single()=="nnn","lottery probability pools");
            lottery.InsertInBlock(lottery.AddBlock("19"),null,lottery.Definition("19").Patterns.Single(),false);
            CoreSections.Validate(lottery);
            Assert(Encoding.ASCII.GetString(lottery.Encode()).EndsWith("19\n0\t0\t0\t0\t0\t0\t0\t0\nend\n"),"source-only lottery group 19");

            var quest=CoreTable("Data03","1\n1\nend\n// another quest\n1\n2\nend");
            var condition=quest.InsertInBlock(quest.Blocks[1],null,quest.Definition("1").Patterns[1],false);
            condition.Fields[0].Value="-1";
            var reopened=new TextDocument(quest.File,quest.Encode(),936);
            Assert(reopened.Rows(reopened.Blocks[0]).Count()==1 && reopened.Rows(reopened.Blocks[1]).Count()==2,"condition in second quest");
            CoreSections.Validate(reopened);
            reopened.Rows(reopened.Blocks[1]).First().Fields[0].Value="7";
            RejectCore(reopened,"quest index bound");

            string options=Path.Combine(temp,"season.ini");
            var item=new ConfigFile{Kind="table",Id="Data01",SeasonOptionsPath=options};
            var templates=SectionCatalog.For(item).First(d=>d.Id=="0").Patterns;
            foreach(bool rf in new[]{true,false}){
                File.WriteAllText(options,"[Version]\r\nSCFSeason6e1Enabled="+(rf?"1":"0")+"\r\n",Encoding.ASCII);
                Assert(templates.Where(t=>CoreSections.Accepts(item,"0",t)).Single().Length==(rf?30:29),"season-specific weapon columns");
            }
            var effects=new ConfigFile{Kind="table",Id="Data35",SharedItemEffects=true};
            var shared=new TextDocument(effects,new byte[0],936);
            shared.InsertInBlock(shared.AddBlock("2"),null,"nnnnnnn",false);
            Assert(shared.Blocks.Select(b=>b.Section).SequenceEqual(new[]{"0","2"}),"380 terminator before item effects");
            CoreSections.Validate(shared);
            shared.RemoveBlock(shared.Blocks[0]);
            RejectCore(shared,"380 section must come first");
            effects.SharedItemEffects=false;
            Assert(SectionCatalog.For(effects).Select(d=>d.Id).SequenceEqual(new[]{"1","2"}),"separate effect file");
        }
        static void PackedCases(){
            string body="// 配置\r\n0  15   5 // 时间\r\n 20 end  2  0 33 7 8 9 10 11  end // 尾\r\n";
            foreach(var enc in new Encoding[]{Encoding.GetEncoding(936),new UTF8Encoding(true),new UnicodeEncoding(false,true)}){
                var file=new ConfigFile{Id="Data13",Kind="table"};
                Func<string,byte[]> bytes=s=>enc.GetPreamble().Concat(enc.GetBytes(s)).ToArray();
                var doc=new TextDocument(file,bytes(body),936);
                Assert(doc.Blocks.Select(b=>b.Section).SequenceEqual(new[]{"0","2"}) && doc.Encode().SequenceEqual(bytes(body)),"packed source / "+enc.WebName);
                var timer=doc.Rows(doc.Blocks[0]).Single();timer.Fields[2].Value="21";
                Assert(doc.Encode().SequenceEqual(bytes(body.Replace("20 end","21 end"))),"packed single-field diff / "+enc.WebName);
                var boss=doc.Rows(doc.Blocks[1]).Single();doc.InsertInBlock(doc.Blocks[1],boss,"nnnnnnn",true);
                timer.Removed=true;
                var output=doc.Encode();
                var reread=new TextDocument(file,output,936);
                Assert(!reread.Rows(reread.Blocks[0]).Any() && reread.Rows(reread.Blocks[1]).Count()==2 &&
                    enc.GetString(output).Contains("// 时间\r\n") && enc.GetString(output).Contains("// 尾\r\n"),"packed clone / remove preserves comments");
            }
            var quest=CoreTable("Data03","1\n0 -1 -1 2 3 4 5\n6\nend");
            Assert(quest.Rows(quest.Blocks[0]).Select(r=>r.Fields.Count).SequenceEqual(new[]{1,7}),"split records with misleading physical widths");
            var map=CoreTable("Data09","0 1 0 1 S127.0.0.2 55901 end 1 1 0 30 19 end");
            Assert(map.Rows(map.Blocks[0]).Single().Fields[3].Value=="S127.0.0.2","bare native string token");
            var jewels=CoreTable("SCFData/CrystalEdition/SCF_CustomJewels.txt","1 "+string.Join(" ",Enumerable.Repeat("3",13))+" end 2 end 3 end");
            Assert(jewels.Rows(jewels.Blocks[0]).Single().Fields.Count==13,"packed legacy jewel fields retained for migration");
            var simple=CoreTable("Data03","0 1 2 3 \"http://npc // quest\" end 1 1 end");
            Assert(simple.Rows(simple.Blocks[0]).Single().Fields[3].Value=="http://npc // quest","quoted comment markers in packed quest names");
            var ambiguous=CoreTable("Data03","0 1 2 3 \"Quest\" "+string.Join(" ",Enumerable.Repeat("0",22*23))+" end");
            try{ambiguous.ValidateBlocks();}catch(InvalidDataException){return;}
            throw new InvalidOperationException("ambiguous packed season must not guess row boundaries");
        }
        static void RejectCore(TextDocument document,string message){
            try {CoreSections.Validate(document);}
            catch(InvalidDataException){return;}
            throw new InvalidOperationException(message);
        }
        static void CheckMappedSections(TextDocument doc){
            if(!doc.File.Id.StartsWith("Data",StringComparison.Ordinal)||doc.Sections.Length==0)return;
            foreach(var block in doc.Blocks){
                var definition=doc.Definition(block.Section);
                Assert(definition!=null,"missing source section "+doc.File.Id+" / "+block.Section);
                foreach(var row in doc.Rows(block)){
                    var pattern=definition.Pattern(row.Fields.Count);
                    string source=doc.File.Id+" / "+block.Section+" / "+row.Fields.Count;
                    Assert(pattern!=null,"incorrect source row width "+source);
                    for(int index=0;index<pattern.Length;index++){
                        decimal number;
                        if(pattern[index]=='n')
                            Assert(decimal.TryParse(row.Fields[index].Value,System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture,out number),"incorrect numeric column "+source+" / "+index);
                    }
                }
            }
            CoreSections.Validate(doc);
        }
        static void Main(string[] args){
            TextCases();CoreSectionCases(args[2]);Transactions(args[2]);var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);int records=0;
            foreach(char role in "NCTL"){
                var cfg=new Settings{Normal="GameServer",Castle="GameServerCS",Connect="TitanCS",Link="TitanLinkServer",CodePage=936,ServerRoot=role=='C'?args[1]:args[0]};
                var p=new Profile(cfg,role);
                Assert(p.Files.Select(f=>f.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()==p.Files.Count,"unique ids "+role);
                if(role=='N'||role=='C'){
                    Assert(p.Files.Count(f=>f.Kind=="shop")==29 && p.Files.Count(f=>f.Kind=="bag")==(role=='C'?84:81),"GS slots");
                    Assert(Find(p,"Data34").PathName==Find(p,"Data35").PathName,"shared path");
                    var hosted=new Profile(cfg,role,p.Instance,true);
                    Assert(hosted.Files.All(f=>f.Command!=0 && f.Enabled),"immediate entries only");
                    Assert(p.FieldCommand(Find(p,"Data08"),"GameServerInfo","ConnectMemberLoad")==Commands.Option &&
                        p.FieldCommand(Find(p,"Data08"),"GameServerInfo","ServerCode")==0,"identity timing");
                    Assert(p.FieldCommand(Find(p,"Data00"),"GameServerInfo","Trade")==32811,"specific reload");
                    Assert(p.FieldCommand(Find(p,"Data00"),"GameServerInfo","CastleSiegeRun")==(role=='C'?32819:0),"castle-only field");
                    var news=Find(p,"GameServer/SCF_News.ini");
                    Assert(Profile.FieldsFor(news).Count()==103&&p.FieldCommand(news,"obsolete","News_00")==0,"dynamic and unknown INI keys");
                    Assert(!hosted.Files.Any(f=>f.Kind=="terrain")&&p.Files.Any(f=>f.Kind=="terrain"),"startup terrain");
                    Assert(Find(p,"SCFData/EventsConfig/SCF_SkyEvent.ini").Command!=0,"disabled event controls reachable");
                    var snapshot=Settings.ReadIni(Path.Combine(p.Instance,"SCF_Connect.ini")).Where(x=>x.Key.StartsWith("Data/"))
                        .ToDictionary(x=>x.Key.Substring(5),x=>x.Value,StringComparer.OrdinalIgnoreCase);
                    snapshot["Data11"]=Path.Combine(args[2],"memory-monster.txt");
                    try{HostedContext.Bindings=snapshot;var other=new Profile(cfg,role,p.Instance,true);
                        var resolved=Path.GetFullPath(snapshot["Data11"]);
                        Assert(string.Equals(Find(other,"Data11").PathName,resolved,StringComparison.OrdinalIgnoreCase)&&!string.Equals(Find(p,"Data11").PathName,resolved,StringComparison.OrdinalIgnoreCase),"in-memory bindings: "+Find(other,"Data11").PathName+" / "+resolved);
                    }finally{HostedContext.Bindings=null;}
                }
                if(role=='T'){Assert(p.Files.Count==3,"TitanCS reloads");var f=Find(p,"CSConfig");
                    Assert(p.FieldCommand(f,"FtpServerInfo","SCFPort")==113 && p.FieldCommand(f,"General","SCFTCPPort")==0 && p.FieldCommand(f,"FtpServerInfo","invented")==0,"TitanCS mixed timing");}
                if(role=='L')Assert(p.Files.All(f=>f.Command==0),"Link startup");
                foreach(var f in p.Files.Where(f=>new[]{"ini","message","table"}.Contains(f.Kind) && File.Exists(f.PathName))){
                    if(!seen.Add(f.PathName))continue;var b=File.ReadAllBytes(f.PathName);var d=new TextDocument(f,b,cfg.CodePage);
                    Assert(b.SequenceEqual(d.Encode()),"roundtrip: "+f.PathName);CheckMappedSections(d);records+=d.Lines.Count(r=>r.Data);
                }
                Console.WriteLine("Profile {0}: {1} entries",role,p.Files.Count);
            }
            Console.WriteLine("PASS: {0} on-disk tables, {1} records, byte-exact roundtrip; mixed reload fields, encodings and transaction rollback.",seen.Count,records);
        }
    }
}
