using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TitanServerStudio
{
    internal sealed class StockIni
    {
        static readonly Encoding Bytes=Encoding.GetEncoding(28591);
        readonly Encoding cp;
        readonly Encoding wide;
        string raw;
        internal StockIni(byte[] data,Encoding cp,bool registry=false){
            data=data??new byte[0];
            this.cp=cp;
            if(data.Length>=2&&data[0]==0xff&&data[1]==0xfe){wide=Encoding.Unicode;raw=wide.GetString(data,2,data.Length-2);}
            else if(data.Length>=2&&data[0]==0xfe&&data[1]==0xff){wide=Encoding.BigEndianUnicode;raw=wide.GetString(data,2,data.Length-2);}
            else if(registry){wide=Encoding.Unicode;raw=cp.GetString(data);}
            else raw=Bytes.GetString(data);
        }
        internal byte[] Render(){return wide==null?Bytes.GetBytes(raw):wide.GetPreamble().Concat(wide.GetBytes(raw)).ToArray();}
        Match Section(string name){
            return Regex.Match(raw,@"(?im)^[ \t]*\["+Regex.Escape(name)+@"\][^\r\n]*(?:\r?\n|$)(?:(?!^[ \t]*\[)[\s\S])*");
        }
        static string KeyPattern(string name){return @"(?im)^([ \t]*"+Regex.Escape(name)+@"[ \t]*=[ \t]*)(""[^""\r\n]*""|[^\r\n]*)";}
        internal string Get(string section,string key,string fallback=""){
            var s=Section(section);if(!s.Success)return fallback;
            var m=Regex.Match(s.Value,KeyPattern(key));if(!m.Success)return fallback;
            string v=m.Groups[2].Value.Trim();
            if(v.Length>=2&&v[0]==v[v.Length-1]&&(v[0]=='"'||v[0]=='\''))v=v.Substring(1,v.Length-2);
            return wide!=null?v:cp.GetString(Bytes.GetBytes(v));
        }
        internal void Set(string section,string key,string value){
            if(value.IndexOfAny(new[]{'\n','\r','\0'})>=0)throw new InvalidDataException(UiText.Get("配置值含无效字符。"));
            string v=wide==null?Bytes.GetString(cp.GetBytes(value)):value;
            if(value.Contains(";")||value!=value.Trim()||value.StartsWith("'"))v="\""+v+"\"";
            var s=Section(section);string nl=raw.Contains("\n")&&!raw.Contains("\r\n")?"\n":"\r\n";
            if(!s.Success){raw+=(raw.Length>0&&!raw.EndsWith("\n")?nl:"")+"["+section+"]"+nl+key+"="+v+nl;return;}
            var m=Regex.Match(s.Value,KeyPattern(key));if(m.Success){var g=m.Groups[2];raw=raw.Remove(s.Index+g.Index,g.Length).Insert(s.Index+g.Index,v);return;}
            int end=s.Index+s.Length;raw=raw.Insert(end,(end>0&&raw[end-1]!='\n'?nl:"")+key+"="+v+nl);
        }
    }

    internal sealed class GameItem
    {
        internal int Group,Number,Width,Height;
        internal string Name;
        public override string ToString(){return Group+"/"+Number+"  "+Name;}
        internal static Dictionary<int,GameItem> Read(byte[] data,Encoding cp){
            var items=new Dictionary<int,GameItem>();
            int section=-1;
            foreach(string line in cp.GetString(data).Split('\n')){
                string body=line.Split(new[]{"//"},StringSplitOptions.None)[0].Trim();
                if(body=="end"){section=-1;continue;}
                if(body.Length==0)continue;
                if(section<0){int n;if(int.TryParse(body,out n)&&n>=0&&n<16)section=n;continue;}
                var fields=Regex.Matches(body,@"""[^""]*""|\S+").Cast<Match>().Select(m=>m.Value).ToArray();
                int index,w,h;
                if(fields.Length<9||!int.TryParse(fields[0],out index)||index<0||index>=512||
                   !int.TryParse(fields[3],out w)||!int.TryParse(fields[4],out h))continue;
                items[section*512+index]=new GameItem{Group=section,Number=index,Name=fields[8].Trim('"'),Width=w,Height=h};
            }
            return items;
        }
    }
    internal sealed class StockWorkspace
    {
        internal static readonly int[] Npcs={251,255,254,250,248,253,244,245,246,243,242,230,231,371,376,377,379,414,415,416,417,492,239,259,545,546,547,577,578};
        // The native gObjSetMonster classification determines which actors can receive NPC talk.
        internal static bool IsNpc(int id){
            return (id>=204&&id<=259)||(id>=367&&id<=371)||(id>=375&&id<=377)||(id>=379&&id<=385)||
                id==406||(id>=414&&id<=417)||(id>=450&&id<=453)||(id>=468&&id<=475)||id==465||
                id==478||id==479||id==492||id==522||(id>=540&&id<=548)||(id>=566&&id<=568)||(id>=577&&id<=579);
        }
        internal readonly string Instance,Key,PathName,RegistryFile,ConnectFile,SpawnPath;
        internal readonly bool Bag,Custom,New;
        internal readonly int Id;
        internal readonly Encoding Cp;
        internal readonly StockScript Stock,Spawns;
        internal readonly Dictionary<int,GameItem> Items;
        internal readonly SortedDictionary<int,string> Monsters=new SortedDictionary<int,string>();
        readonly FileBatch batch=new FileBatch();
        readonly StockIni registry,connect;
        readonly Dictionary<string,string> diskMappings;
        readonly bool embedded;
        internal string FileName, ForkName;
        internal string SavedPath {get;private set;}
        internal int Npc,Map,X,Y,Monster,Chance;
        internal bool CreateSpawn;
        readonly string originalBinding;
        internal static string KeyFor(bool bag,int id){return (bag?"EventBag":"Shop")+id.ToString("00");}
        internal static string Folder(bool bag){return bag?"EventItemBags":"Shops";}
        internal static bool IsBuiltin(bool bag,int id){return id<(bag?84:29);}
        internal static bool BasicBag(int id){return StockScript.Basic.Contains(id);}
        internal string ReadMap(string key){
            string v;
            if(embedded && HostedContext.Bindings!=null && HostedContext.Bindings.TryGetValue(key,out v))return v;
            return diskMappings.TryGetValue(key,out v)?v:"";
        }
        internal string Resolve(string raw){
            if(string.IsNullOrWhiteSpace(raw))throw new InvalidDataException(UiText.Get("实例缺少对应的 [Data] 路径。"));
            return Path.GetFullPath(Path.Combine(Instance,raw));
        }
        string FileAt(string name){
            string path=Path.Combine(Resolve(@"..\Data\"+Folder(Bag)),name);
            if(path.Length<260||path.StartsWith(@"\\?\"))return path;
            return path.StartsWith(@"\\")?@"\\?\UNC\"+path.Substring(2):@"\\?\"+path;
        }
        internal static string SafeFile(string name){
            if(string.IsNullOrEmpty(name)||name.Length>255||!name.EndsWith(".txt",StringComparison.OrdinalIgnoreCase)||
               name.Any(c=>char.IsControl(c)||"<>:\"/\\|?*".IndexOf(c)>=0))
                throw new InvalidDataException(UiText.Get("请输入单个 Windows .txt 文件名（最多 255 个字符），不能包含目录、控制字符或保留符号。"));
            string device=name.Split('.')[0].TrimEnd(' ');
            if(Regex.IsMatch(device,@"\A(?:CON|NUL|PRN|AUX|CONIN\$|CONOUT\$|COM[1-9¹²³]|LPT[1-9¹²³])\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))
                throw new InvalidDataException(UiText.Get("不能用 Windows 保留设备名作为文件名：")+device);
            return name;
        }
        static string LegacyPath(bool bag,string name){
            string path=@"..\Data\"+Folder(bag)+"\\"+name;
            try{
                byte[] encoded=Settings.GsAnsi.GetBytes(path);
                if(Settings.GsAnsi.GetString(encoded)!=path)throw new EncoderFallbackException();
                if(encoded.Length>255)throw new InvalidDataException(UiText.Get("原版 GS 的启动路径缓冲最多 255 字节，本路径在 Windows ANSI 代码页 ")+Settings.GsAnsi.CodePage+UiText.Get(" 下占 ")+encoded.Length+UiText.Get(" 字节。"));
            }catch(EncoderFallbackException){
                throw new InvalidDataException(UiText.Get("原版 GS 使用 Windows ANSI 代码页 ")+Settings.GsAnsi.CodePage+UiText.Get(" 读取启动路径，无法无损表示文件名「")+name+UiText.Get("」。扩展槽支持 Unicode 文件名。"));
            }
            return path;
        }
        byte[] Required(string file){var b=batch.Track(file);if(b==null)throw new FileNotFoundException(UiText.Get("找不到配置文件。"),file);return b;}
        internal StockWorkspace(string instance,bool bag,int id,bool embedded,int codePage,bool create=false)
        {
            Instance=Path.GetFullPath(instance);Bag=bag;Id=id;this.embedded=embedded;Key=KeyFor(bag,id);New=create;
            Custom=!IsBuiltin(bag,id);if(id<0 || id>(bag?255:63) || create&&!Custom)throw new InvalidDataException(UiText.Get("槽位超出此版 GS 的范围。"));
            Cp=Encoding.GetEncoding(codePage,EncoderFallback.ExceptionFallback,DecoderFallback.ReplacementFallback);
            ConnectFile=Path.Combine(Instance,"SCF_Connect.ini");RegistryFile=Path.Combine(Instance,"StudioBindings.ini");
            connect=new StockIni(Required(ConnectFile),Settings.GsAnsi);diskMappings=Settings.ReadDataBindings(ConnectFile);
            registry=new StockIni(batch.Track(RegistryFile),Settings.GsAnsi,true);
            FileName=Custom?registry.Get(Key,"File"):Path.GetFileName(ReadMap(Key));
            if(create){if(FileName.Length!=0)throw new IOException(UiText.Get("该槽位已使用。"));FileName="Studio"+Key+".txt";}
            if(Custom)SafeFile(FileName);
            PathName=Custom?FileAt(FileName):Resolve(ReadMap(Key));
            if(create && batch.Track(PathName)!=null)throw new IOException(UiText.Get("新文件已存在：")+PathName);
            StockKind format=!bag?(id==21?StockKind.Moss:StockKind.Shop):BasicBag(id)?StockKind.BasicBag:StockKind.EventBag;
            Stock=new StockScript(create?Cp.GetBytes(bag?"1\r\n\"StudioReward\"\t0\t0\t0\t0\t0\t100\t0\r\nend\r\n2\r\n14\t0\t0\t0\t0\t0\t0\t0\r\nend\r\n":"14\t0\t0\t0\t0\t0\t0\t0\r\n"):Required(PathName),format,Cp);
            Items=GameItem.Read(Required(Resolve(ReadMap("Data01"))),Cp);
            foreach(string line in Cp.GetString(Required(Resolve(ReadMap("Data11")))).Split('\n')){
                var m=Regex.Match(line,@"^\s*(\d+)\s+\d+\s+""([^""]*)""");if(m.Success)Monsters[int.Parse(m.Groups[1].Value)]=m.Groups[2].Value;
            }
            if(!bag){
                SpawnPath=Resolve(ReadMap("Data10"));Spawns=new StockScript(Required(SpawnPath),StockKind.Spawns,Cp);
            }
            Npc=Custom?RegInt("Npc",251):!bag?Npcs[id]:0;Map=RegInt("Map",bag?-1:0);X=RegInt("X",125);Y=RegInt("Y",125);
            Monster=RegInt("Monster",0);Chance=RegInt("Chance",10000);CreateSpawn=create&&!bag;
            originalBinding=Binding();
        }
        int RegInt(string k,int d){int n;return int.TryParse(registry.Get(Key,k),out n)?n:d;}
        string Binding(){return FileName+"|"+Npc+"|"+Map+"|"+X+"|"+Y+"|"+Monster+"|"+Chance;}
        internal bool Dirty{get{return New||Stock.Dirty||(Spawns!=null&&Spawns.Dirty)||Binding()!=originalBinding||CreateSpawn||ForkName!=null;}}
        internal IEnumerable<StockRow> Positions(){return Spawns.Rows.Where(r=>r.Values[0]==Npc.ToString());}
        internal static string Num(int v){return v.ToString(System.Globalization.CultureInfo.InvariantCulture);}
        internal static void Bounds(int n,int min,int max,string name){if(n<min||n>max)throw new InvalidDataException(UiText.Get(name)+UiText.Get(" 范围为 ")+min+"–"+max+UiText.Get("。"));}
        void ValidateRow(StockRow row,bool strict){
            bool settings=Bag && !BasicBag(Id) && row.Section==1;
            int[] max=!Bag?new[]{15,511,15,255,1,1,7,63}:BasicBag(Id)?new[]{15,511,15,255,255,255}:
                row.Section==2?new[]{15,511,15,15,1,1,7,6}:row.Section==1?new[]{0,int.MaxValue,15,511,15,10000,100,1000}:new[]{81,1,255,255};
            int[] values=new int[max.Length];
            for(int i=settings?1:0;i<max.Length;i++){
                if(!int.TryParse(row.Values[i],out values[i]))throw new InvalidDataException(UiText.Get(Stock.Columns(row.Section)[i])+UiText.Get(" 需要整数。"));
                if(strict || row.Original==null || row.Values[i]!=row.Original[i])Bounds(values[i],0,max[i],Stock.Columns(row.Section)[i]);
            }
            if((!Bag||BasicBag(Id)||row.Section==2) && (strict||row.Original==null||row.Values[0]!=row.Original[0]||row.Values[1]!=row.Original[1]) && !Items.ContainsKey(values[0]*512+values[1]))
                throw new InvalidDataException(UiText.Get("物品表中找不到 ")+values[0]+"/"+values[1]+UiText.Get("。"));
            if(Bag&&!BasicBag(Id)&&row.Section==2&&values[2]>values[3])throw new InvalidDataException(UiText.Get("最低等级超过最高等级。"));
            if(Custom&&Bag&&row.Section==0&&values[2]>values[3])throw new InvalidDataException(UiText.Get("地图规则的最低怪物等级超过最高怪物等级。"));
            if(Custom&&settings&&values[5]>0&&!Items.ContainsKey(values[2]*512+values[3]))throw new InvalidDataException(UiText.Get("物品表中找不到所选事件物品。"));
        }
        void ValidateStock(){
            foreach(var row in Stock.Rows.Where(r=>Custom||r.Original==null||!r.Values.SequenceEqual(r.Original)))ValidateRow(row,Custom);
            if(Bag){
                int n=Stock.Rows.Count(r=>BasicBag(Id)||r.Section==2);
                if(n>150||(!BasicBag(Id)&&n==0))throw new InvalidDataException(UiText.Get("掉落表容量为 150 件，扩展袋至少需要一件可掉落物品。"));
            }else if(Id==21){
                for(int i=0;i<5;i++){int n=Stock.Rows.Count(r=>r.Section==i);if(n<1||n>120)throw new InvalidDataException(UiText.Get("Moss 的五组各需 1–120 件商品。"));}
            }else if(Stock.Dirty||New){
                bool[,] used=new bool[8,15];
                foreach(var r in Stock.Rows){GameItem item;
                    if(!Items.TryGetValue(int.Parse(r.Values[0])*512+int.Parse(r.Values[1]),out item))throw new InvalidDataException(UiText.Get("未找到商品 ")+r.Values[0]+"/"+r.Values[1]);
                    bool placed=false;for(int y=0;y+item.Height<=15&&!placed;y++)for(int x=0;x+item.Width<=8&&!placed;x++){
                        bool fits=item.Width>0&&item.Height>0;for(int j=0;j<item.Height&&fits;j++)for(int k=0;k<item.Width;k++)if(used[x+k,y+j])fits=false;
                        if(fits){for(int j=0;j<item.Height;j++)for(int k=0;k<item.Width;k++)used[x+k,y+j]=true;placed=true;}
                    }
                    if(!placed)throw new InvalidDataException(item.Name+UiText.Get(" 无法放入该商店的 8×15 格商品栏。"));
                }
            }
        }
        internal string[] Save(){
            ValidateStock();
            if(ForkName!=null && embedded)throw new InvalidOperationException(UiText.Get("改绑既有槽文件路径须重启 GS。"));
            if(Custom){
                SafeFile(FileName);
                if(Bag){if(!Monsters.ContainsKey(Monster))throw new InvalidDataException(UiText.Get("请选择已定义的怪物。"));Bounds(Map,-1,81,UiText.Get("地图"));Bounds(Chance,0,10000,UiText.Get("触发率"));}
                else {
                    if(!IsNpc(Npc)||!Monsters.ContainsKey(Npc))throw new InvalidDataException(UiText.Get("请选择本版定义的可交互 NPC 类。"));
                    Bounds(Map,0,81,UiText.Get("地图"));Bounds(X,0,255,"X");Bounds(Y,0,255,"Y");
                    for(int i=29;i<64;i++){var k=KeyFor(false,i);if(i!=Id&&registry.Get(k,"File")!=""&&registry.Get(k,"Npc")==Num(Npc)&&registry.Get(k,"Map")==Num(Map)&&registry.Get(k,"X")==Num(X)&&registry.Get(k,"Y")==Num(Y))
                        throw new InvalidDataException(UiText.Get("此商人位置已绑定 ")+k+UiText.Get("。"));}
                    bool match=Positions().Any(r=>r.Values[1]==Num(Map)&&r.Values[3]==Num(X)&&r.Values[4]==Num(Y));
                    if(!match){
                        if(!CreateSpawn)throw new InvalidDataException(UiText.Get("刷怪表未配置该位置，请选择现有位置或勾选添加出生点。"));
                        Spawns.Rows.Add(new StockRow{Section=0,Values=new[]{Num(Npc),Num(Map),"0",Num(X),Num(Y),"1"}});
                    }
                }
            }
            if(Spawns!=null)foreach(var r in Spawns.Rows.Where(r=>r.Original==null||!r.Values.SequenceEqual(r.Original))){
                for(int i=0;i<6;i++){int n;if(!int.TryParse(r.Values[i],out n))throw new InvalidDataException(UiText.Get("出生点字段需要整数。"));Bounds(n,i==5?-1:0,new[]{65535,81,255,255,255,7}[i],StockScript.SpawnColumns[i]);}
            }
            var changed=new List<string>();string target=PathName;
            if(ForkName!=null){
                string name=SafeFile(ForkName),mapping=LegacyPath(Bag,name);target=FileAt(name);if(batch.Track(target)!=null)throw new IOException(UiText.Get("目标文件已存在：")+target);
                connect.Set("Data",Key,mapping);batch.Put(ConnectFile,connect.Render());
            }
            if(Custom && (New||Binding()!=originalBinding)){
                target=FileAt(FileName);if(!target.Equals(PathName,StringComparison.OrdinalIgnoreCase)&&batch.Track(target)!=null)throw new IOException(UiText.Get("目标文件已存在：")+target);
                registry.Set(Key,"File",FileName);registry.Set(Key,"Map",Num(Map));
                if(Bag){registry.Set(Key,"Monster",Num(Monster));registry.Set(Key,"Chance",Num(Chance));}
                else{registry.Set(Key,"Npc",Num(Npc));registry.Set(Key,"X",Num(X));registry.Set(Key,"Y",Num(Y));}
                batch.Put(RegistryFile,registry.Render());
            }
            if(New||Stock.Dirty||ForkName!=null||!target.Equals(PathName,StringComparison.OrdinalIgnoreCase))batch.Put(target,Stock.Render());
            if(New||Stock.Dirty||Binding()!=originalBinding)changed.Add(Bag?"Option":"Shop");
            if(Spawns!=null && Spawns.Dirty){batch.Put(SpawnPath,Spawns.Render());changed.Add("Monster");}
            batch.Commit();SavedPath=target;return changed.ToArray();
        }
    }
}
