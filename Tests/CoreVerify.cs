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
        static void Main(string[] args){
            TextCases();Transactions(args[2]);var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);int records=0;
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
                    Assert(b.SequenceEqual(d.Encode()),"roundtrip: "+f.PathName);records+=d.Lines.Count(r=>r.Data);
                }
                Console.WriteLine("Profile {0}: {1} entries",role,p.Files.Count);
            }
            Console.WriteLine("PASS: {0} on-disk tables, {1} records, byte-exact roundtrip; mixed reload fields, encodings and transaction rollback.",seen.Count,records);
        }
    }
}
