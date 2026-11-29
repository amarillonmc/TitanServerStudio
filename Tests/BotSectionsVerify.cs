using System;
using System.IO;
using System.Linq;
using System.Text;

namespace TitanServerStudio
{
    internal static class BotSectionsVerify
    {
        static void Check(bool value,string message){if(!value)throw new InvalidDataException(message);}
        static void Reject(Action action,string message){
            try{action();}catch(InvalidDataException){return;}
            throw new Exception(message);
        }
        internal static int Main(string[] args)
        {
            string input=args[0],output=args[1];
            var files=Directory.GetFiles(Path.Combine(input,"SCFData","SCFBots"),"*.txt")
                .Concat(Directory.GetFiles(Path.Combine(input,"SCFData","CrystalEdition","BotVipShop"),"*.txt")).ToArray();
            int count=0;
            foreach(string path in files){
                string id=path.Substring(input.Length+1).Replace('\\','/');
                var file=new ConfigFile{Id=id,Kind="table"};
                byte[] original=File.ReadAllBytes(path);
                var doc=new TextDocument(file,original,936);
                Check(original.SequenceEqual(doc.Encode()),id+" byte round trip");
                var definitions=SectionCatalog.For(file);
                Check(definitions.Length>0&&definitions.Select(d=>d.Id).SequenceEqual(doc.Blocks.Select(b=>b.Section)),id+" source sections");
                foreach(var block in doc.Blocks){
                    var definition=doc.Definition(block.Section);
                    var pattern=definition.Patterns.Single();
                    foreach(var record in doc.Rows(block)){
                        Check(record.Fields.Count==pattern.Length,id+"/"+block.Section+" field count");
                        for(int i=0;i<pattern.Length;i++)Check(record.Fields[i].Quoted==(pattern[i]=='s'),id+"/"+block.Section+" field type "+(i+1));
                    }
                    // Replace the first row through the same draft operations the editor uses.
                    var first=doc.Rows(block).First();
                    var copy=doc.InsertInBlock(block,first,pattern,true);
                    first.Removed=true;
                    Check(copy.Fields.Select(f=>f.Value).SequenceEqual(first.Fields.Select(f=>f.Value)),id+" clone");
                    count++;
                }
                BotSections.Validate(doc);
                if(id.EndsWith("_BotRacer.txt"))ExerciseRace(doc,output);
                string target=Path.Combine(output,id);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.WriteAllBytes(target,doc.Encode());
                var reopened=new TextDocument(file,File.ReadAllBytes(target),936);
                Check(doc.Blocks.SelectMany(doc.Rows).SelectMany(r=>r.Fields).Select(f=>f.Value)
                    .SequenceEqual(reopened.Blocks.SelectMany(reopened.Rows).SelectMany(r=>r.Fields).Select(f=>f.Value)),id+" reread");
                BotSections.Validate(reopened);
            }
            Check(files.Length==11&&count==36,"expected 11 files / 36 sections");
            Console.WriteLine("Read, edited and reopened 36 sections across 11 Bot files.");
            return 0;
        }

        static void ExerciseRace(TextDocument doc,string output)
        {
            var bots=doc.Blocks.Single(b=>b.Section=="1");
            doc.Rows(bots).First().Fields[2].Value="[Studio]01";
            var equipment=doc.Rows(doc.Blocks.Single(b=>b.Section=="2")).First();
            equipment.Fields[1].Value="9";
            Reject(()=>BotSections.Validate(doc),"accepted equipment slot 9");
            equipment.Fields[1].Value="2"; equipment.Fields[3].Value="35";

            var routes=doc.Blocks.Single(b=>b.Section=="3");
            var route=doc.InsertInBlock(routes,null,doc.Definition("3").Patterns.Single(),false);
            var fields=new[]{"1","22","33","Meet at // start","Checkpoint!","4","44","55"};
            for(int i=0;i<fields.Length;i++)route.Fields[i].Value=fields[i];
            Check(route.Fields[3].Quoted&&route.Fields[4].Quoted,"new announcement fields must be quoted");
            var checkpoint=doc.Rows(bots).First(r=>r.Fields[0].Value=="1");
            checkpoint.Removed=true;
            Reject(()=>BotSections.Validate(doc),"accepted a route without the checkpoint bot");
            checkpoint.Removed=false;
            route.Fields[4].Value=new string('中',50);
            Reject(()=>BotSections.Validate(doc),"accepted oversized multibyte text");
            route.Fields[4].Value=fields[4];
            var rewards=doc.Blocks.Single(b=>b.Section=="4");
            var reward=doc.InsertInBlock(rewards,null,doc.Definition("4").Patterns.Single(),false);
            reward.Fields[0].Value="54321"; reward.Fields[2].Value="14"; reward.Fields[3].Value="13";
            reward.Fields[15].Value="7"; reward.Fields[16].Value="8";
            reward.Fields[17].Value="0"; reward.Fields[18].Value="1";
            BotSections.Validate(doc);
            var overflow=Enumerable.Range(0,11-doc.Rows(rewards).Count())
                .Select(i=>doc.InsertInBlock(rewards,null,doc.Definition("4").Patterns.Single(),false)).ToList();
            Reject(()=>BotSections.Validate(doc),"accepted an eleventh ranked reward");
            foreach(var row in overflow)row.Removed=true;

            var incomplete=new TextDocument(doc.File,Encoding.ASCII.GetBytes("// race definitions\r\n1\r\n0 17 \"[Start]\"\r\n1 81 \"[End]\"\r\nend"),936);
            var last=incomplete.AddBlock("4");
            incomplete.InsertInBlock(last,null,incomplete.Definition("4").Patterns.Single(),false);
            var complete=new TextDocument(doc.File,incomplete.Encode(),936);
            Check(complete.Blocks.Select(b=>b.Section).SequenceEqual(new[]{"1","2","3","4"})&&complete.Blocks.All(b=>b.End!=null),"missing intermediate empty sections");
            var profile=new Profile(new Settings{ServerRoot=output,Normal="GameServer",CodePage=936},'N');
            var config=Directory.CreateDirectory(Path.Combine(output,"SCFData","EventsConfig"));
            var ini=Path.Combine(config.FullName,"SCF_Racer.ini");
            File.WriteAllText(ini,"[Common]\r\nSCFRaceEnabled=0\r\n");
            BotSections.Validate(complete,profile);
            File.WriteAllText(ini,"[Common]\r\nSCFRaceEnabled=01\r\n");
            Reject(()=>BotSections.Validate(complete,profile),"enabled event accepted with no routes");
        }
    }
}
