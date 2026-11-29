using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TitanServerStudio
{
    internal enum StockKind { Shop, Moss, BasicBag, EventBag, Spawns }

    internal sealed class StockRow
    {
        internal int Section;
        internal string[] Values;
        internal Match[] Source;
        internal string[] Original;
        internal string Comment;
    }

    // Keep byte offsets even for the Korean annotations in this Chinese server package.
    internal sealed class StockScript
    {
        static readonly Encoding Bytes = Encoding.GetEncoding(28591);
        static readonly Regex Lines = new Regex(@"[^\r\n]*(?:\r\n|\n|\r|$)");
        static readonly Regex Lex = new Regex(@"//[^\r\n]*|""[^""\r\n]*""|[^\s/""]+");
        readonly string raw;
        readonly Encoding cp;
        readonly StockKind kind;
        readonly string nl;
        readonly List<StockRow> original = new List<StockRow>();
        readonly Dictionary<int,int> ends = new Dictionary<int,int>();
        internal readonly List<StockRow> Rows = new List<StockRow>();
        internal int UnknownLines;

        internal static readonly string[] ShopColumns={"组","组内号","等级","耐久","技能","幸运","追加","卓越位掩码"};
        internal static readonly string[] BasicColumns={"组","组内号","等级","选项1","选项2","选项3"};
        internal static readonly string[][] BagColumns={
            new[]{"地图或规则索引","掉落标记","最低等级","最高等级 / 怪物类"},
            new[]{"事件名","金币","事件物品组","物品号","等级","事件掉率","物品率","卓越率"},
            new[]{"组","组内号","最低等级","最高等级","技能","幸运","最大追加","最多卓越"}
        };
        internal static readonly string[] SpawnColumns={"NPC 类","地图","活动范围","X","Y","方向"};
        internal string[] Columns(int section) {
            if(kind==StockKind.EventBag)return BagColumns[section];
            if(kind==StockKind.BasicBag)return BasicColumns;
            if(kind==StockKind.Spawns)return SpawnColumns;
            return ShopColumns;
        }
        internal static readonly HashSet<int> Basic = new HashSet<int>(Enumerable.Range(0,16).Where(i=>i!=3).Concat(Enumerable.Range(59,10)).Concat(new[]{77}));
        internal StockScript(byte[] data, StockKind kind, Encoding encoding)
        {
            this.kind=kind; cp=encoding; raw=Bytes.GetString(data);nl=raw.Contains("\r\n")?"\r\n":raw.Contains("\n")?"\n":"\r\n";
            if(kind==StockKind.EventBag){ReadEventBag();return;}
            int section=-1;var pending=new List<Match>();
            foreach(Match line in Lines.Matches(raw)){
                if(line.Length==0)continue;
                var matches=new List<Match>();string comment="";
                foreach(Match t in Lex.Matches(raw,line.Index)){
                    if(t.Index>=line.Index+line.Length)break;
                    if(t.Value.StartsWith("//")){comment=Decode(t.Value.Substring(2)).Trim();break;}
                    matches.Add(t);
                }
                if(matches.Count==0)continue;
                if(kind==StockKind.Shop || kind==StockKind.BasicBag){
                    foreach(var t in matches.Where(t=>int.TryParse(t.Value,out _))){
                        pending.Add(t);
                        if(pending.Count==Columns(0).Length){Add(0,pending,comment);pending.Clear();}
                    }
                    continue;
                }
                if(matches.Count==1 && matches[0].Value=="end"){
                    if(section>=0)ends[section]=line.Index;
                    section=-1;continue;
                }
                if(section<0){
                    int n;
                    if(matches.Count==1 && int.TryParse(matches[0].Value,out n))section=n;
                    else UnknownLines++;
                    continue;
                }
                if((kind==StockKind.Spawns && section!=0) || (kind==StockKind.Moss && section>4))continue;
                if(matches.Count!=Columns(section).Length){UnknownLines++;continue;}
                Add(section,matches,comment);
            }
            if(pending.Count>0)UnknownLines++;
        }

        // CItemBagEx::LoadItem consumes tokens, so several rows can share a line
        // and a single row can continue past a comment or a newline.
        void ReadEventBag()
        {
            int section = -1;
            var pending = new List<Match>();
            foreach(Match line in Lines.Matches(raw)){
                if(line.Length==0)continue;
                var added = new List<StockRow>();
                foreach(Match token in Lex.Matches(raw,line.Index)){
                    if(token.Index>=line.Index+line.Length)break;
                    if(token.Value.StartsWith("//")){
                        string comment=Decode(token.Value.Substring(2)).Trim();
                        foreach(var row in added)row.Comment=comment;
                        break;
                    }
                    if(section<0){
                        if(!int.TryParse(token.Value,out section) || section<0){section=-1;UnknownLines++;}
                        continue;
                    }
                    if(token.Value=="end"){
                        if(pending.Count!=0){pending.Clear();UnknownLines++;}
                        int prefix=token.Index-line.Index;
                        ends[section]=string.IsNullOrWhiteSpace(line.Value.Substring(0,prefix))?line.Index:token.Index;
                        section=-1;
                        continue;
                    }
                    if(section>2)continue;
                    pending.Add(token);
                    if(pending.Count==BagColumns[section].Length){
                        Add(section,pending,"");
                        added.Add(Rows[Rows.Count-1]);
                        pending.Clear();
                    }
                }
            }
            if(pending.Count!=0 || section>=0)UnknownLines++;
        }
        void Add(int section,List<Match> matches,string comment)
        {
            var values=matches.Select(t=>Decode(t.Value.Trim('"'))).ToArray();
            var r=new StockRow{Section=section,Values=values,Original=(string[])values.Clone(),Source=matches.ToArray(),Comment=comment};
            Rows.Add(r);original.Add(r);
        }
        string Decode(string text){return cp.GetString(Bytes.GetBytes(text));}
        string Encode(string val){return Bytes.GetString(cp.GetBytes(val));}
        string Field(StockRow row,int index){
            string value=row.Values[index];
            if(kind==StockKind.EventBag && row.Section==1 && index==0){
                if(value=="end")throw new InvalidDataException(UiText.Get("事件名不能使用段结束标记 end。"));
                if(string.IsNullOrWhiteSpace(value) || value.IndexOfAny(new[]{'"','\r','\n','\0'})>=0 || cp.GetByteCount(value)>=50)
                    throw new InvalidDataException(UiText.Get("事件名须为 1–49 字节，不能含双引号或换行。"));
                return "\""+Encode(value)+"\"";
            }
            int n;if(!int.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out n))throw new InvalidDataException(UiText.Get(Columns(row.Section)[index])+UiText.Get(" 需要整数。"));
            return n.ToString(CultureInfo.InvariantCulture);
        }
        internal bool Dirty {get{return Rows.Count!=original.Count || Rows.Any(r=>r.Original==null||!r.Values.SequenceEqual(r.Original)) || original.Any(r=>!Rows.Contains(r));}}
        internal byte[] Render()
        {
            var edits=new List<Tuple<int,int,string>>();var live=new HashSet<StockRow>(Rows);
            foreach(var r in original){
                for(int i=0;i<r.Source.Length;i++){
                    var t=r.Source[i];
                    if(!live.Contains(r))edits.Add(Tuple.Create(t.Index,t.Length,""));
                    else if(r.Values[i]!=r.Original[i])edits.Add(Tuple.Create(t.Index,t.Length,Field(r,i)));
                }
            }
            var tail=new StringBuilder();
            foreach(var group in Rows.Where(r=>r.Source==null).GroupBy(r=>r.Section)){
                bool flat=kind==StockKind.Shop || kind==StockKind.BasicBag;
                int pos;bool existing=ends.TryGetValue(group.Key,out pos);
                var lines=new StringBuilder();
                if(!flat && !existing)lines.Append(group.Key).Append(nl);
                foreach(var r in group)lines.Append(string.Join("\t",r.Values.Select((v,i)=>Field(r,i)))).Append(nl);
                if(!flat && !existing)lines.Append("end").Append(nl);
                if(!flat && existing){
                    if(pos>0 && raw[pos-1]!='\r' && raw[pos-1]!='\n')lines.Insert(0,nl);
                    edits.Add(Tuple.Create(pos,0,lines.ToString()));
                }
                else tail.Append(lines);
            }
            if(tail.Length>0)edits.Add(Tuple.Create(raw.Length,0,(raw.Length>0 && !raw.EndsWith("\n") && !raw.EndsWith("\r")?nl:"")+tail));
            var result=new StringBuilder(raw);
            foreach(var e in edits.OrderByDescending(e=>e.Item1))result.Remove(e.Item1,e.Item2).Insert(e.Item1,e.Item3);
            return Bytes.GetBytes(result.ToString());
        }
    }
}
