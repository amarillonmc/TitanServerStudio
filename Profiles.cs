using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace TitanServerStudio
{
    internal static class HostedContext
    {
        [ThreadStatic] internal static IDictionary<string,string> Bindings;
    }
    internal sealed class Settings
    {
        internal string Filename, ServerRoot, ClientRoot,Normal,Castle,Connect,Link;
        internal string Language="zh-CN";
        internal int CodePage;
        internal static string BesideAssembly(string name){return Path.Combine(Path.GetDirectoryName(typeof(Settings).Assembly.Location),name);}
        internal static Settings Load(string file)
        {
            file=Path.GetFullPath(file);
            var ini=ReadIni(file); var folder=Path.GetDirectoryName(file);
            Func<string,string,string> get=(k,d)=>Value(ini,"Workspace",k,d);
            Func<string,string> resolve=s=>string.IsNullOrWhiteSpace(s)?"":Path.GetFullPath(Path.Combine(folder,s));
            int cp;if(!int.TryParse(get("CodePage","936"),out cp))cp=936;
            return new Settings{Filename=file,Language=Value(ini,"Interface","Language","zh-CN"),ServerRoot=resolve(get("ServerRoot","")),ClientRoot=resolve(get("ClientRoot","")),
                Normal=get("Normal","GameServer"),Castle=get("Castle","GameServerCS"),Connect=get("Connect","TitanCS"),Link=get("Link","TitanLinkServer"),CodePage=cp};
        }
        internal string Instance(char role){return Path.GetFullPath(Path.Combine(ServerRoot,role=='C'?Castle:role=='T'?Connect:role=='L'?Link:Normal));}
        [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        static extern uint GetPrivateProfileString(string section,string key,string fallback,[System.Runtime.InteropServices.Out]char[] buffer,uint size,string file);
        [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        internal static extern uint GetPrivateProfileInt(string section,string key,int fallback,string filename);
        internal static readonly Encoding GsAnsi=Encoding.GetEncoding(Encoding.Default.CodePage,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback);
        internal static Dictionary<string,string> ReadDataBindings(string path)
        {
            var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            if(!File.Exists(path))return result;
            path=Path.GetFullPath(path);
            // Use the Win32 profile parser to honor quoting, literal semicolons and Unicode INI files.
            var names=new char[32768];
            int count=(int)GetPrivateProfileString("Data",null,"",names,(uint)names.Length,path);
            var value=new char[32768];
            foreach(string key in new string(names,0,count).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries)){
                int len=(int)GetPrivateProfileString("Data",key,"",value,(uint)value.Length,path);
                result[key]=new string(value,0,len);
            }
            return result;
        }
        internal static Dictionary<string,string> ReadIni(string file,int cp=936)
        {
            var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);if(!File.Exists(file))return values;
            string section="";
            foreach(string line in File.ReadAllLines(file,Encoding.GetEncoding(cp))){
                string s=line.Trim(); if(s.StartsWith("[")){int e=s.IndexOf(']');if(e>0)section=s.Substring(1,e-1);continue;}
                if(s.StartsWith(";") || s.StartsWith("//") || s.StartsWith("#"))continue;
                int eq=s.IndexOf('=');if(eq<1)continue;
                string key=section+"/"+s.Substring(0,eq).Trim(), val=s.Substring(eq+1).Trim();
                val=Regex.Replace(val,@"\s+(?://|;).*$","").Trim().Trim('"');
                if(!values.ContainsKey(key))values.Add(key,val);
            }return values;
        }
        internal static string Value(IDictionary<string,string> ini,string section,string key,string fallback)
        {string v;return ini.TryGetValue(section+"/"+key,out v)?v:fallback;}
        internal void SetLanguage(string language)
        {
            if(!string.IsNullOrEmpty(Filename)){
                var batch=new FileBatch();
                var doc=new TextDocument(new ConfigFile{Kind="ini"},batch.Track(Filename),CodePage);
                var row=doc.Lines.FirstOrDefault(r=>r.Data&&string.Equals(r.Section,"Interface",StringComparison.OrdinalIgnoreCase)
                    &&string.Equals(r.Key,"Language",StringComparison.OrdinalIgnoreCase));
                if(row==null)row=doc.Insert(null,"Interface","Language",1);
                row.Fields[0].Value=language;batch.Put(Filename,doc.Encode());batch.Commit();
            }
            Language=language;
        }
        internal void Write()
        {
            var b=new FileBatch();b.Track(Filename);
            string text="[Workspace]\r\nServerRoot="+ServerRoot+"\r\nClientRoot="+ClientRoot+"\r\nNormal="+Normal+"\r\nCastle="+Castle+
                "\r\nConnect="+Connect+"\r\nLink="+Link+"\r\nCodePage="+CodePage+"\r\n\r\n[Interface]\r\nLanguage="+Language+"\r\n";
            b.Put(Filename,new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray());b.Commit();
        }
    }
    internal sealed class ConfigFile
    {
        internal string Id,PathName,Kind,Editions,Gate;
        string group,title,note;
        internal string TitlePrefix;
        internal string Group {get{return UiText.Get(group);}set{group=value;}}
        internal string Title {get{return TitlePrefix==null?UiText.Get(title):UiText.Get(TitlePrefix)+title;}set{title=value;}}
        internal string Note {get{return UiText.Get(note);}set{note=value;}}
        internal int Command;
        internal bool Enabled=true;
        internal string SeasonOptionsPath;
        internal bool? SharedItemEffects;
        public override string ToString(){return Title;}
    }
    internal sealed class Profile
    {
        internal readonly Settings Settings;
        internal readonly char Role;
        internal readonly bool Embedded;
        readonly IntPtr window;
        internal readonly string Instance,Root;
        internal readonly Dictionary<string,string> Mapped=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        internal readonly List<ConfigFile> Files=new List<ConfigFile>();
        internal static readonly Dictionary<string,int> CommonKeys=Resource("CommonKeys").ToDictionary(a=>a[0],a=>int.Parse(a[1]),StringComparer.OrdinalIgnoreCase);
        static readonly ILookup<string,string[]> iniFields=Resource("IniFields").ToLookup(a=>a[0],StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string,string[]> definitions=iniFields.SelectMany(g=>g).GroupBy(a=>a[0]+"\t"+a[1]+"\t"+a[2],StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.First(),StringComparer.OrdinalIgnoreCase);
        internal static IEnumerable<string[]> FieldsFor(ConfigFile file){return iniFields[file.Id];}
        static bool Same(string a,string b){return string.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        internal static string[] Definition(ConfigFile file,string section,string key){
            string[] field;definitions.TryGetValue(file.Id+"\t"+section+"\t"+key,out field);return field;
        }
        static IEnumerable<string[]> Resource(string name){
            using(var stream=typeof(Profile).Assembly.GetManifestResourceStream("Catalog."+name+".tsv"))
            using(var read=new StreamReader(stream,Encoding.UTF8)){string s;while((s=read.ReadLine())!=null)yield return s.Split('\t');}
        }
        internal Profile(Settings settings,char role,string instance=null,bool embedded=false,IntPtr window=default(IntPtr))
        {
            Settings=settings;Role=role;Embedded=embedded;this.window=window;
            Instance=instance??(string.IsNullOrWhiteSpace(settings.ServerRoot)?"":settings.Instance(role));
            Root=Instance.Length==0?"":Path.GetFullPath(Path.Combine(Instance,".."));
            if(instance==null&&!Directory.Exists(settings.ServerRoot))return;
            if(role=='N'||role=='C'){
                if(embedded && HostedContext.Bindings!=null)foreach(var p in HostedContext.Bindings)Mapped[p.Key]=p.Value;
                else foreach(var p in Settings.ReadDataBindings(Path.Combine(Instance,"SCF_Connect.ini")))Mapped[p.Key]=p.Value;
            }
            foreach(var a in Resource("Files")){
                if(!a[5].Contains(role)||a[0]=="Quest001")continue;
                int cmd;int.TryParse(a.ElementAtOrDefault(6),out cmd);
                string path=a[1],id=a[0];
                if(Regex.IsMatch(id,@"^Data\d\d$")){Mapped.TryGetValue(id,out path);}
                else if(role=='T'||role=='L')path=Path.Combine(Instance,path);
                else if(path.StartsWith("GameServer/"))path=Path.Combine(Instance,path.Substring(11));
                else if(id.StartsWith("data/lang/Message_",StringComparison.OrdinalIgnoreCase)){
                    string baseMsg; path=Mapped.TryGetValue("Data07",out baseMsg)&&baseMsg.Length>0?Path.Combine(Path.GetDirectoryName(baseMsg)??"",Path.GetFileName(path)):null;
                }else path=Path.Combine(Root,path);
                Add(id,path,a[2],a[3],a[4],a[5],cmd,a.ElementAtOrDefault(7)??"");
            }
            if(role=='N'||role=='C'){
                for(int i=0;i<29;i++)AddSlot("Shop",i);
                for(int i=0;i<84;i++)if(role=='C'||i<40||i>42)AddSlot("EventBag",i);
                Add("Shops",null,"NPC 商店","商店注册与 NPC 位置","special","NC",32775,"");
                Add("EventBags",null,"活动掉落袋","新增掉落袋与怪物绑定","special","NC",32790,"");
                var quest=Settings.ReadIni(Path.Combine(Root,@"SCFData\SCF_CustomQuests.ini"),settings.CodePage);
                foreach(var v in quest.Where(v=>Regex.IsMatch(v.Key,@"^Path/Quest\d+$",RegexOptions.IgnoreCase)))
                    Add(v.Key.Substring(5),v.Value,"任务与消息",v.Key.Substring(5),"table","NC",32790,"由 SCF_CustomQuests.ini 的 [Path] 引用，启用自定义任务后读取。","自定义任务 ");
                if(!embedded)AddTerrains();
            }
        }
        void AddSlot(string prefix,int index)
        {
            string id=prefix+index.ToString("00"),path;Mapped.TryGetValue(id,out path);
            bool shop=prefix=="Shop";
            Add(id,path,shop?"NPC 商店":"活动掉落袋",id+"  "+Path.GetFileNameWithoutExtension(path),shop?"shop":"bag","NC",shop?32775:32790,"");
        }
        void AddTerrains()
        {
            var ini=Settings.ReadIni(Path.Combine(Root,@"SCFData\SCF_Common.ini"),Settings.CodePage);
            foreach(var v in ini.Where(k=>k.Key.StartsWith("Terrains/"))){
                string key=v.Key.Substring(9);
                if(!Regex.IsMatch(key,@"^Map\d+(?:_\w+)?$",RegexOptions.IgnoreCase))continue;
                int map;if(int.TryParse(key.Substring(3).Split('_')[0],out map)&&map>=82)continue;
                if(key.Contains("_")&&(Role=='C'?!key.StartsWith("Map35"):!key.StartsWith("Map40")))continue;
                string path=key.Contains("_")?v.Value:Path.Combine(Root,"data",v.Value);
                Add(key,path,"地图地形 · 启动读取",key+"  "+Path.GetFileNameWithoutExtension(v.Value),"terrain","NC",0,"地形在 GameMainInit 时载入。");
            }
        }
        void Add(string id,string path,string group,string name,string kind,string edition,int cmd,string note,string titlePrefix=null)
        {
            if(Embedded && cmd==0)return;
            var f=new ConfigFile{Id=id,PathName=string.IsNullOrWhiteSpace(path)?null:Path.GetFullPath(Path.Combine(Instance,path)),
                Group=group,Title=name,TitlePrefix=titlePrefix,Kind=kind,Editions=edition,Command=cmd,Note=note};
            if(id=="Data01" || id=="Data03")
                f.SeasonOptionsPath=Path.Combine(Root,@"SCFData\SCF_Common.ini");
            if(id=="Data34" || id=="Data35"){
                string other;
                f.SharedItemEffects=Mapped.TryGetValue(id=="Data34"?"Data35":"Data34",out other) &&
                    !string.IsNullOrWhiteSpace(other) && string.Equals(f.PathName,Path.GetFullPath(Path.Combine(Instance,other)),StringComparison.OrdinalIgnoreCase);
            }
            var gate=GateFor(id);if(gate!=null){
                string gateFile=gate[0]=="SCF_Connect.ini"?Path.Combine(Instance,gate[0]):Path.Combine(Root,"SCFData",gate[0]);
                var opts=Settings.ReadIni(gateFile,Settings.CodePage);
                f.Gate=gate[1]+" / "+gate[2]; f.Enabled=Settings.Value(opts,gate[1],gate[2],gate[3])=="1";
                if(id.EndsWith("SCF_RaklionEvent.dat")){
                    f.Gate+=" + SCFRaklionEventMobsLoad";f.Enabled&=Settings.Value(opts,"Common","SCFRaklionEventMobsLoad","1")=="1";
                }
                if(Regex.IsMatch(id,@"^Quest\d+$")){
                    int count,index;
                    int.TryParse(Settings.Value(opts,"Common","SCFCustomQuestsCount","0"),out count);
                    f.Gate+=" / SCFCustomQuestsCount";f.Enabled&=int.TryParse(id.Substring(5),out index)&&index>=1&&index<=count;
                }
                f.Enabled=ActiveNow(f);
                if(Embedded&&!f.Enabled)return;
            }
            Files.Add(f);
        }
        internal bool ActiveNow(ConfigFile file){
            return Embedded&&window!=IntPtr.Zero&&file.Gate!=null?
                LiveGates.Enabled(window,file.Id)??file.Enabled:file.Enabled;
        }
        static string[] GateFor(string id)
        {
            // Only child tables whose parser actually skips fopen when the switch is off.
            if(Regex.IsMatch(id,@"^Quest\d+$"))return new[]{"SCF_CustomQuests.ini","Common","SCFCustomQuestsEnabled","0"};
            if(id.Contains("/EventMobs/")){
                string stem=Path.GetFileNameWithoutExtension(id);
                string key=stem=="SCF_ImperialGuardian"?"SCFImperialGuardianEventEnabled":stem.Replace("_","")+"Enabled";
                return new[]{@"EventsConfig\"+stem+".ini",stem=="SCF_XMasEvent"?"SCF_XMas":"Common",key,"0"};
            }
            if(id.EndsWith("SCF_SkillTreeData.txt"))return new[]{"SCF_Common.ini","Version","SCFSeason6e2Enabled","0"};
            if(id.EndsWith("SCF_LuckyPenny.txt"))return new[]{@"EventsConfig\SCF_LuckyPenny.ini","Common","SCFLuckyPennyEnabled","0"};
            if(id.EndsWith("SCF_CherryBlossom.txt"))return new[]{@"EventsConfig\SCF_CherryBlossom.ini","Common","SCFCherryBlossomEnabled","0"};
            if(id.EndsWith("SCF_ItemDropRate.txt"))return new[]{@"Items\SCF_Items.ini","DropItem","SCFItemDropScriptEnabled","1"};
            if(id.EndsWith("SCF_GMSystem.txt"))return new[]{"SCF_Connect.ini","Common","SCFGMSystemEnabled","0"};
            if(id.Contains("/WzShop/")&&id.EndsWith(".txt"))return new[]{@"PointsShops\WzShop\SCF_CashShop.ini","Common","SCFIsCashShopEnabled","0"};
            if(id.EndsWith("SCF_VipShop.txt"))return new[]{@"CrystalEdition\BotVipShop\SCF_VipShop.ini","Common","SCFVipShopEnabled","0"};
            if(id.EndsWith("SCF_BotHideAndSeek.txt"))return new[]{@"EventsConfig\SCF_HideAndSeekEvent.ini","Common","SCFHideAndSeekEnabled","0"};
            if(id.EndsWith("SCF_SkillsAutoLearn.txt"))return new[]{@"Skills\SCF_Skills.ini","Common","SCFEnableSkillAutoLearn","0"};
            return null;
        }
        internal int FieldCommand(ConfigFile f,string section,string key)
        {
            var source=Definition(f,section,key);
            if(f.Kind=="ini"&&(source==null||source.Length>=7&&!source[6].Contains(Role)))return 0;
            if(f.Id=="Data00"){
                if(!Same(section,"GameServerInfo"))return 0;
                int v;if(CommonKeys.TryGetValue(key,out v))return v;
                var def=Definition(f,section,key);
                if(def!=null){
                    if(def[5].StartsWith("CastleSiege.cpp",StringComparison.OrdinalIgnoreCase))return Role=='C'?32819:0;
                    if(def[5].StartsWith("JewelOfHarmonySystem.cpp")||def[5].StartsWith("ItemSystemFor380.cpp"))return Commands.Option;
                }
                return 0;
            }
            if(f.Id=="CSConfig")return new[]{"FtpServerInfo","HttpServerInfo","GameServerInfo"}.Contains(section,StringComparer.OrdinalIgnoreCase)&&Definition(f,section,key)!=null?113:0;
            if(f.Id.EndsWith("/SCF_Connect.ini"))return section.Equals("Common",StringComparison.OrdinalIgnoreCase)&&
                new[]{"SCFConnectNotice","SCFGMSystemEnabled","SCFGMSystemAnnounceOnConnect"}.Contains(key,StringComparer.OrdinalIgnoreCase)?32790:0;
            if(f.Id.EndsWith("/SCF_Common.ini")&&section.Equals("Terrains",StringComparison.OrdinalIgnoreCase))return 0;
            if(f.Id=="Data08")return Same(section,"GameServerInfo")&&Same(key,"ConnectMemberLoad")?Commands.Option:0;
            if(f.Id=="Data06" && (!Same(key,"LootingTime")||Definition(f,section,key)==null))return 0;
            if(f.Id.EndsWith("/SCF_Ranking.ini")){
                if(section.Equals("Monsters",StringComparison.OrdinalIgnoreCase))return 0;
                if(key.Contains("Doppel"))return 32772;
            }
            return f.Command;
        }
        internal string FileTiming(ConfigFile f){
            if(f.Id=="CloseList")return UiText.Get("执行 Close Player 时读取");
            if(f.Command==0)return f.Id=="LinkConfig"?UiText.Get("按节在服务启动或数据库连接时读取"):UiText.Get("服务启动时读取");
            return Commands.Name(f.Command);
        }
    }
}
