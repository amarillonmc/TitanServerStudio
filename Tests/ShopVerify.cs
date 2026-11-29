using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

namespace TitanServerStudio
{
    internal static class ShopVerify
    {
        static readonly Encoding Cp=Encoding.GetEncoding(936);
        static void Check(bool value,string info){if(!value)throw new Exception(info);}
        static void Copy(string src,string dst){Directory.CreateDirectory(Path.GetDirectoryName(dst));File.Copy(src,dst,true);}
        static StockWorkspace Open(string instance,bool bag,int id,bool create=false){return new StockWorkspace(instance,bag,id,false,936,create);}
        [STAThread] static int Main(string[] args)
        {
            try{
                AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling",false);AppContext.SetSwitch("Switch.System.IO.BlockLongPaths",false);
                string source=Path.Combine(args[0],"GameServer"),fixture=Path.Combine(args[1],"GameServer");
                FileBatch.History=Path.Combine(args[1],"History");
                string ini="SCF_Connect.ini";
                var disk=new StockIni(File.ReadAllBytes(Path.Combine(source,ini)),Cp);Copy(Path.Combine(source,ini),Path.Combine(fixture,ini));
                Action<string> copyKey=k=>{string p=disk.Get("Data",k);Copy(Path.Combine(source,p),Path.Combine(fixture,p));};
                foreach(string k in new[]{"Data01","Data10","Data11","Shop00","Shop21","EventBag00","EventBag33","EventBag83"})copyKey(k);
                int n=0,rows=0;
                for(int t=0;t<2;t++)for(int i=0;i<(t==0?29:84);i++){
                    string key=StockWorkspace.KeyFor(t==1,i),p=Path.Combine(source,disk.Get("Data",key));
                    var bytes=File.ReadAllBytes(p);
                    var kind=t==0?(i==21?StockKind.Moss:StockKind.Shop):(StockWorkspace.BasicBag(i)?StockKind.BasicBag:StockKind.EventBag);
                    var script=new StockScript(bytes,kind,Cp);
                    Check(bytes.SequenceEqual(script.Render()),"Original byte round trip "+key);
                    if(i==21&&t==0)Check(script.Rows.Select(r=>r.Section).Distinct().Count()==5,"Moss five pools");
                    rows+=script.Rows.Count;n++;
                }
                var stock=Open(fixture,false,0);
                Check(stock.Stock.Rows[0].Values.SequenceEqual(new[]{"7","5","9","255","0","1","7","0"}),"continued shop row");
                Check(stock.Items.Count>100 && stock.Monsters.ContainsKey(251)&&stock.Positions().Any(),"active items, NPC and spawn lookup");
                var moss=Open(fixture,false,21);Check(moss.Stock.Rows.Select(r=>r.Section).Distinct().Count()==5,"Moss workspace");
                var basic=Open(fixture,true,0);Check(basic.Stock.Rows.Count>0&&basic.Stock.Rows.All(r=>r.Values.Length==6),"basic bag");
                const string merchant=" 铁匠 (新货); A.txt",bagName="珍宝 (周末); 甲.txt";
                foreach(string invalid in new[]{@"..\outside.txt","../outside.txt","C:shop.txt","CON.log.txt","com².txt","NUL .txt","good?.txt","bad\u0080.txt","shop.txt:ads"}){
                    try{StockWorkspace.SafeFile(invalid);throw new Exception("invalid filename accepted "+invalid);}catch(InvalidDataException){}
                }
                var shop=Open(fixture,false,29,true);shop.FileName=merchant;shop.Npc=229;shop.X=13;shop.Y=22;shop.CreateSpawn=true;
                Check(shop.Save().SequenceEqual(new[]{"Shop","Monster"}),"merchant and spawn reload routes");
                var reopened=Open(fixture,false,29);Check(reopened.Positions().Any(r=>r.Values[1]=="0"&&r.Values[3]=="13"&&r.Values[4]=="22"),"spawn tied to merchant");
                Check(reopened.FileName==merchant&&reopened.Stock.Rows.Count==1&&reopened.X==13&&File.ReadAllBytes(reopened.RegistryFile).Take(2).SequenceEqual(new byte[]{255,254}),"registered Unicode stock");
                reopened.Stock.Rows[0].Values[2]="1";Check(reopened.Save().SequenceEqual(new[]{"Shop"}),"existing stock-only save");
                var duplicate=Open(fixture,false,30,true);duplicate.Npc=229;duplicate.X=13;duplicate.Y=22;
                try{duplicate.Save();throw new Exception("duplicate NPC accepted");}catch(InvalidDataException){}
                var reward=Open(fixture,true,84,true);reward.FileName=bagName;reward.Monster=0;reward.Map=0;reward.Chance=8100;
                reward.Stock.Rows.Add(new StockRow{Section=0,Values=new[]{"0","1","1","250"}});
                Check(reward.Save().SequenceEqual(new[]{"Option"}),"new monster reward reload");
                var rb=Open(fixture,true,84);Check(rb.FileName==bagName&&rb.Monster==0&&rb.Map==0&&rb.Chance==8100&&rb.Stock.Rows.Select(r=>r.Section).Distinct().Count()==3,"bound Unicode extended bag");
                string longName=new string('甲',236)+".txt";var longBag=Open(fixture,true,85,true);longBag.FileName=longName;longBag.Save();
                Check(Open(fixture,true,85).FileName==longName,"240 character Unicode leaf");
                var unsafeBag=Open(fixture,true,86,true);unsafeBag.FileName=@"..\outside.txt";
                try{unsafeBag.Save();throw new Exception("directory traversal accepted");}catch(InvalidDataException){}
                Check(!File.Exists(Path.Combine(fixture,@"..\Data\outside.txt")),"path escape created a file");
                var before=File.ReadAllBytes(Open(fixture,true,83).PathName);var split=Open(fixture,true,33);
                split.ForkName="Separate Blue (33); A.txt";split.Stock.Rows.First(r=>r.Section==1).Values[1]="10001";split.Save();
                var ansi=Open(fixture,true,33);
                string unencodable=new string(new[]{(char)0xd83d,(char)0xde42})+".txt";
                try{Settings.GsAnsi.GetBytes(unencodable);}catch(EncoderFallbackException){
                    ansi.ForkName=unencodable;
                    try{ansi.Save();throw new Exception("ANSI encoder accepted unsupported filename");}
                    catch(InvalidDataException e){Check(e.Message.Contains(Settings.GsAnsi.CodePage.ToString()),"missing legacy ANSI code page");}
                }
                var other=Open(fixture,true,83);Check(File.ReadAllBytes(other.PathName).SequenceEqual(before),"shared original unchanged");
                Check(Open(fixture,true,33).PathName!=other.PathName&&Open(fixture,true,33).Stock.Rows.First(r=>r.Section==1).Values[1]=="10001","startup alias split");
                HostedContext.Bindings=new Dictionary<string,string>{{"EventBag33",disk.Get("Data","EventBag33")}};
                var hosted=new StockWorkspace(fixture,true,33,true,936);
                Check(hosted.PathName==other.PathName,"host startup binding");
                hosted.ForkName="Forbidden.txt";try{hosted.Save();throw new Exception("host changed startup mapping");}catch(InvalidOperationException){}
                var stale=Open(fixture,false,29);var competitor=Open(fixture,false,29);competitor.Stock.Rows[0].Values[2]="3";competitor.Save();
                stale.Stock.Rows[0].Values[2]="2";try{stale.Save();throw new Exception("stale shop overwrite");}catch(IOException){}
                Check(Open(fixture,false,29).Stock.Rows[0].Values[2]=="3","conflict retains external write");
                var guarded=Open(fixture,true,84);guarded.Stock.Rows.First(r=>r.Section==2).Values[3]="99";
                try{guarded.Save();throw new Exception("out-of-range drop accepted");}catch(InvalidDataException){}
                Console.WriteLine("PASS {0} slot mappings, {1} decoded rows, new store + spawn, new reward, alias fork, hosted binding and concurrent saves",n,rows);
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
