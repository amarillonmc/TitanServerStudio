using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace TitanServerStudio
{
    internal static class BotSections
    {
        const string BotFolder = "SCFData/SCFBots/";
        const string VipFolder = "SCFData/CrystalEdition/BotVipShop/";
        // Capacities of the bot[] arrays declared in the corresponding ObjBot headers.
        static readonly Dictionary<string,int> BotCounts = new Dictionary<string,int>{
            {"BotAlchemist",30},{"BotBuffer",30},{"BotPet",50},{"BotRacer",2},
            {"BotStore",50},{"BotTrader",10},{"BotVipShop",10},{"BotWarper",10}
        };

        internal static void Validate(TextDocument doc,Profile profile=null)
        {
            string id=doc.File.Id;
            if(doc.File.Kind!="table" || !(id.StartsWith(BotFolder,StringComparison.Ordinal)||id.StartsWith(VipFolder,StringComparison.Ordinal)))return;
            string name=Path.GetFileNameWithoutExtension(id).Substring("SCF_".Length);
            var sections=doc.Lines.Where(r=>r.Data&&!r.Removed).ToLookup(r=>r.Section);
            if(name=="VipShop"){
                foreach(var row in sections["1"].Where(r=>r.Changed)){
                    Range(row,0,0,15); Range(row,1,0,511);
                }
                return;
            }

            int maxBots;
            bool indexed=BotCounts.TryGetValue(name,out maxBots);
            var defined=new HashSet<int>();
            if(indexed)foreach(var row in sections["1"])defined.Add(Range(row,0,0,maxBots-1));
            foreach(var row in sections["2"]){
                if(indexed)RequireId(defined,row,0,"Bot");
                Range(row,indexed?1:0,0,8);
            }

            // Other fields are numeric in these readers. Lengths are in bytes, including space for the trailing NUL.
            foreach(var row in sections["1"].Where(r=>r.Changed)){
                int nameColumn;
                switch(name){
                    case "BotAlchemist": case "BotVipShop": nameColumn=3; break;
                    case "BotBuffer": case "BotStore": nameColumn=4; break;
                    case "BotRacer": case "BotTrader": nameColumn=2; break;
                    case "BotReward": case "BotHideAndSeek": nameColumn=1; break;
                    case "BotWarper": nameColumn=7; break;
                    default: continue;
                }
                TextSize(doc,row,nameColumn,10);
                if(name=="BotStore")TextSize(doc,row,5,10);
            }
            switch(name){
                case "BotRacer":
                    if(!sections["3"].Any()&&EventEnabled(profile,"SCF_Racer.ini","SCFRaceEnabled"))
                        throw new InvalidDataException(UiText.Get("赛跑活动已启用，请在第 3 段保留至少一条路线。"));
                    if(sections["3"].Any()&&!(defined.Contains(0)&&defined.Contains(1)))
                        throw new InvalidDataException(UiText.Get("赛跑路线需要在第 1 段定义编号 0 和 1 的角色。"));
                    Limit("3",sections["3"].Count(),50);
                    Limit("4",sections["4"].Count(),10);
                    foreach(var row in sections["3"].Where(r=>r.Changed)){
                        TextSize(doc,row,3,99); TextSize(doc,row,4,99);
                        Range(row,5,0,81); Range(row,6,0,255); Range(row,7,0,255);
                    }
                    break;
                case "BotReward":
                    Limit("1",sections["1"].Count(),1);
                    if(!sections["1"].Any()&&sections["2"].Any())
                        throw new InvalidDataException(UiText.Get("请先在第 1 段定义领奖角色，再为其配置装备。"));
                    break;
                case "BotHideAndSeek":
                    if(sections["1"].Any()&&(!sections["3"].Any()||!sections["4"].Any())&&EventEnabled(profile,"SCF_HideAndSeekEvent.ini","SCFHideAndSeekEnabled"))
                        throw new InvalidDataException(UiText.Get("捉迷藏活动已启用，请在第 3 段和第 4 段分别保留至少一个藏身区域和一项奖励。"));
                    Limit("3",sections["3"].Count(),100); Limit("4",sections["4"].Count(),50);
                    foreach(var row in sections["3"].Where(r=>r.Changed))TextSize(doc,row,5,99);
                    break;
                case "BotTrader":
                    var recipes=new HashSet<int>(sections["3"].Select(row=>Integer(row,0)));
                    Limit("3",sections["3"].Count(),1024);
                    foreach(var row in sections["3"].Where(r=>r.Changed))TextSize(doc,row,1,255);
                    foreach(string section in new[]{"4","5"}){
                        foreach(var row in sections[section])RequireId(recipes,row,0,UiText.Get("交易配方"));
                        LimitPerId(section,sections[section],64);
                    }
                    foreach(var row in sections["6"]){
                        RequireId(defined,row,0,"Bot"); RequireId(recipes,row,1,UiText.Get("交易配方"));
                    }
                    LimitPerId("6",sections["6"],50);
                    break;
                default:
                    foreach(var row in sections["3"].Concat(sections["4"]))RequireId(defined,row,0,"Bot");
                    if(name=="BotBuffer")LimitPerId("3",sections["3"],5);
                    if(name=="BotPet"){
                        LimitPerId("3",sections["3"],40);
                        foreach(var row in sections["3"].Where(r=>r.Changed)){
                            int skill=Integer(row,1);
                            if((skill>=27&&skill<=36)||(skill>=67&&skill<=72)||(skill>=200&&skill<=213)||(skill>=217&&skill<=222)
                                ||skill==48||skill==64||skill==77||skill==233||skill>=300)
                                throw new InvalidDataException(string.Format(UiText.Get("服务端不允许宠物学习技能 {0}。"),skill));
                        }
                    }
                    if(name=="BotStore")LimitPerId("3",sections["3"],32);
                    break;
            }
        }

        static bool EventEnabled(Profile profile,string filename,string key)
        {
            if(profile==null)return false;
            var path=Path.Combine(profile.Root,"SCFData","EventsConfig",filename);
            return Settings.GetPrivateProfileInt("Common",key,0,path)==1;
        }

        static string Location(Record row,int column)
        {
            return string.Format(CultureInfo.CurrentCulture,UiText.Get("第 {0} 段，第 {1} 列"),row.Section,column+1);
        }
        static int Integer(Record row,int column)
        {
            int value;
            if(column>=row.Fields.Count||!int.TryParse(row.Fields[column].Value,NumberStyles.Integer,CultureInfo.InvariantCulture,out value))
                throw new InvalidDataException(Location(row,column)+UiText.Get(" 需要整数。"));
            return value;
        }
        static int Range(Record row,int column,int min,int max)
        {
            int value=Integer(row,column);
            if(value<min||value>max)throw new InvalidDataException(Location(row,column)+string.Format(UiText.Get(" 的有效范围为 {0}–{1}。"),min,max));
            return value;
        }
        static void Limit(string section,int count,int max)
        {
            if(count>max)throw new InvalidDataException(string.Format(UiText.Get("第 {0} 段最多可读取 {1} 条记录。"),section,max));
        }
        static void LimitPerId(string section,IEnumerable<Record> rows,int max)
        {
            foreach(var group in rows.GroupBy(row=>Integer(row,0)))if(group.Count()>max)
                throw new InvalidDataException(string.Format(UiText.Get("第 {0} 段的编号 {1} 最多可读取 {2} 条记录。"),section,group.Key,max));
        }
        static void RequireId(HashSet<int> ids,Record row,int column,string target)
        {
            int id=Integer(row,column);
            if(!ids.Contains(id))throw new InvalidDataException(Location(row,column)+string.Format(UiText.Get(" 引用了未定义的 {0} 编号 {1}。"),target,id));
        }
        static void TextSize(TextDocument doc,Record row,int column,int maxBytes)
        {
            if(column>=row.Fields.Count||doc.ByteCount(row.Fields[column].Value??"")>maxBytes)
                throw new InvalidDataException(Location(row,column)+string.Format(UiText.Get(" 的文本最多为 {0} 字节。"),maxBytes));
        }
    }
}
