using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TitanServerStudio
{
    internal sealed class FieldValue
    {
        internal int Start,Length; internal string Value,Original; internal bool Quoted;
    }
    internal sealed class Record
    {
        internal string Raw="",Ending="",Section="",Hint="",Key="";
        internal SectionBlock Block;
        internal bool Header,End,Removed,Added;
        internal readonly List<FieldValue> Fields=new List<FieldValue>();
        internal bool Data {get{return !Header && !End && Fields.Count>0;}}
        internal bool Changed {get{return Added||Removed||Fields.Any(f=>f.Value!=f.Original);}}
    }
    internal sealed partial class TextDocument
    {
        static readonly Encoding Bytes=Encoding.GetEncoding(28591);
        static readonly Regex Tokens=new Regex("\"[^\"]*\"|[^\\s\"]+",RegexOptions.Compiled);
        static readonly Regex NumericToken=new Regex(@"\A-?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)\z",RegexOptions.Compiled);
        internal static bool ScriptNumber(string value){
            float number;
            return value!=null&&NumericToken.IsMatch(value)&&
                float.TryParse(value,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out number)&&!float.IsInfinity(number);
        }
        readonly Encoding enc;
        readonly byte[] bom;
        readonly bool wide;
        internal readonly ConfigFile File;
        internal readonly List<Record> Lines=new List<Record>();
        internal readonly List<SectionBlock> Blocks=new List<SectionBlock>();
        internal readonly SectionDefinition[] Sections;
        internal readonly string Newline;
        internal bool Dirty {get{return Lines.Any(l=>l.Changed);}}
        internal TextDocument(ConfigFile file,byte[] data,int codepage)
        {
            File=file;Sections=SectionCatalog.For(file);data=data??new byte[0];
            if(data.Take(3).SequenceEqual(new byte[]{239,187,191})){enc=new UTF8Encoding(false,true);bom=new byte[]{239,187,191};}
            else if(data.Take(2).SequenceEqual(new byte[]{255,254})){enc=new UnicodeEncoding(false,false,true);bom=new byte[]{255,254};wide=true;}
            else if(data.Take(2).SequenceEqual(new byte[]{254,255})){enc=new UnicodeEncoding(true,false,true);bom=new byte[]{254,255};wide=true;}
            else{
                bom=new byte[0];enc=Encoding.GetEncoding(codepage,EncoderFallback.ExceptionFallback,DecoderFallback.ReplacementFallback);
                if(data.Any(b=>b>=128)){try{var utf=new UTF8Encoding(false,true);utf.GetCharCount(data);enc=utf;}catch(DecoderFallbackException){}}
                else if(file.Kind=="message" && file.Id.EndsWith("Message_chn.txt",StringComparison.OrdinalIgnoreCase))enc=new UTF8Encoding(false,true);
            }
            string raw=(wide?enc:Bytes).GetString(data,bom.Length,data.Length-bom.Length);
            Newline=raw.Contains("\r\n")?"\r\n":raw.Contains("\n")?"\n":"\r\n";
            string section="",hint=""; bool outside=true, hasSections=Sections.Length>0 || raw.Split('\n','\r').Any(l=>Regex.IsMatch(l,@"^\s*end(?:\s|//|$)",RegexOptions.IgnoreCase));
            SectionBlock block=null;
            foreach(Match m in Regex.Matches(raw,@"([^\r\n]*)(\r\n|\r|\n|$)")){
                if(m.Length==0)continue;
                var row=new Record{Raw=m.Groups[1].Value,Ending=m.Groups[2].Value,Section=section,Block=block};
                Lines.Add(row);string s=row.Raw.Trim();
                if(s.Length==0)continue;
                if(s.StartsWith("//")||s.StartsWith(";")||s.StartsWith("#")){
                    string comment=Decode(s.TrimStart('/',';','#',' '));
                    if(comment.Length>0 && comment.Any(char.IsLetter))hint=comment;
                    continue;
                }
                if(file.Kind=="ini"){
                    if(s.StartsWith("[")&&s.IndexOf(']')>0){row.Header=true;section=Decode(s.Substring(1,s.IndexOf(']')-1));row.Section=section;hint="";continue;}
                    int eq=row.Raw.IndexOf('=');if(eq<1)continue;
                    row.Key=Decode(row.Raw.Substring(0,eq).Trim());int start=eq+1;
                    while(start<row.Raw.Length&&char.IsWhiteSpace(row.Raw[start]))start++;
                    int end=CutComment(row.Raw,start,true);while(end>start&&char.IsWhiteSpace(row.Raw[end-1]))end--;
                    AddField(row,start,end-start,false);
                }else if(file.Kind=="message"){
                    var parts=Regex.Match(row.Raw,@"^\s*(\d+)\s+(\d+)(?:[ \t]+(.*)|$)");
                    if(!parts.Success)continue;
                    for(int i=1;i<=3;i++){var g=parts.Groups[i];AddField(row,g.Success?g.Index:row.Raw.Length,g.Length,false);}
                }else{
                    string s2=row.Raw.Substring(0,CutComment(row.Raw,0,false));
                    var ms=Tokens.Matches(s2).Cast<Match>().ToArray();if(ms.Length==0)continue;
                    if(ms.Length==1&&ms[0].Value.Equals("end",StringComparison.OrdinalIgnoreCase)){
                        row.End=true;if(block!=null)block.End=row;block=null;section="";outside=true;hint="";continue;
                    }
                    if(outside && hasSections && ms.Length==1 && Regex.IsMatch(ms[0].Value,@"^\d+$")){
                        section=ms[0].Value;row.Header=true;row.Section=section;outside=false;
                        block=new SectionBlock{Section=section,Header=row};row.Block=block;Blocks.Add(block);continue;
                    }
                    outside=false;
                    foreach(var t in ms)AddField(row,t.Index,t.Length,t.Value.StartsWith("\"")&&t.Value.EndsWith("\""));
                }
                row.Section=section;row.Hint=hint;
            }
            if(Sections.Length>0)ReadPackedIfNeeded(raw);
        }
        static int CutComment(string raw,int start,bool ini)
        {
            bool quoted=false;
            for(int i=start;i<raw.Length;i++){
                char c=raw[i];if(c=='"'){quoted=!quoted;continue;}
                if(quoted || (i>0&&!char.IsWhiteSpace(raw[i-1])&&ini))continue;
                if(c=='/'&&i+1<raw.Length&&raw[i+1]=='/' || ini&&c==';')return i;
            }return raw.Length;
        }
        string Decode(string raw){return wide?raw:enc.GetString(Bytes.GetBytes(raw));}
        string EncodeText(string val){return wide?val:Bytes.GetString(enc.GetBytes(val));}
        internal int ByteCount(string value){return enc.GetByteCount(value);}
        internal SectionDefinition Definition(string section){return Sections.FirstOrDefault(d=>d.Id==section);}
        internal IEnumerable<Record> Rows(SectionBlock block){return Lines.Where(r=>r.Block==block&&r.Data&&!r.Removed);}
        internal SectionBlock AddBlock(string section,bool repeat=false)
        {
            var def=Definition(section);
            if(def==null)throw new InvalidDataException(UiText.Get("未知分段。"));
            var existing=Blocks.LastOrDefault(b=>!b.Header.Removed&&b.Section==section);
            if(existing!=null&&!repeat)return existing;
            if((File.Id=="Data34"||File.Id=="Data35")&&File.SharedItemEffects==true&&section!="0"&&!Blocks.Any(b=>b.Section=="0"&&!b.Header.Removed))
                InsertBlock(Definition("0"),null);
            if(def.Mode=="ordered"){
                // These native readers consume successive headers in a single pass.
                foreach(var d in Sections)if(!Blocks.Any(b=>!b.Header.Removed&&b.Section==d.Id))InsertBlock(d,null);
                return Blocks.First(b=>!b.Header.Removed&&b.Section==section);
            }
            return InsertBlock(def,existing);
        }
        SectionBlock InsertBlock(SectionDefinition def,SectionBlock previous)
        {
            int order=Array.IndexOf(Sections,def);
            var next=Blocks.FirstOrDefault(b=>!b.Header.Removed&&Array.FindIndex(Sections,d=>d.Id==b.Section)>order);
            int where=Lines.Count;
            if(previous!=null)where=AfterBlock(previous);
            else if(next!=null){
                where=Lines.IndexOf(next.Header);
                while(where>0&&Lines[where-1].Block==null&&!Lines[where-1].End&&!Lines[where-1].Data)where--;
            }else{
                // Some source files include an extra end outside the last numbered block.
                int eof=Lines.FindIndex(r=>r.End&&r.Block==null&&!r.Removed);
                if(eof>=0)where=eof;
            }
            var block=new SectionBlock{Section=def.Id};
            block.Header=new Record{Block=block,Header=true,Added=true,Section=def.Id,Raw=def.Id,Ending=Newline};
            block.End=new Record{Block=block,End=true,Added=true,Section=def.Id,Raw="end",Ending=Newline};
            Lines.Insert(where,block.Header);Lines.Insert(where+1,block.End);
            int index=Blocks.FindIndex(b=>Lines.IndexOf(b.Header)>where);
            Blocks.Insert(index<0?Blocks.Count:index,block);
            return block;
        }
        int AfterBlock(SectionBlock block){
            if(block.End==null)throw new InvalidDataException(block.Section+UiText.Get(" 段缺少 end。"));
            return Lines.IndexOf(block.End)+1;
        }
        internal void RemoveBlock(SectionBlock block){
            foreach(var row in Lines.Where(r=>r.Block==block))row.Removed=true;
        }
        internal void ValidateBlocks(){
            if(Sections.Length==0)return;
            if(unresolvedPacked)throw new InvalidDataException(UiText.Get("无法唯一确定紧凑排版中的记录边界。请检查字段数和 end 分隔符。"));
            int last=-1;
            foreach(var block in Blocks.Where(b=>!b.Header.Removed)){
                var def=Definition(block.Section);
                if(def==null)continue;
                if(block.End==null)throw new InvalidDataException(def.Caption+UiText.Get(" 段缺少 end。"));
                if(def.Mode=="ordered"){
                    int order=Array.IndexOf(Sections,def);
                    if(order<=last)throw new InvalidDataException(def.Caption+UiText.Get(" 不符合服务端的分段顺序。"));
                    last=order;
                }
                if(def.Mode=="group"){
                    var rows=Rows(block).ToList();
                    if(rows.Count==0||rows[0].Fields.Count!=def.Patterns[0].Length||
                       rows.Skip(1).Any(r=>!def.Patterns.Skip(1).Any(p=>p.Length==r.Fields.Count)))
                        throw new InvalidDataException(def.Caption+UiText.Get(" 需要一条主记录，随后填写本组的明细。"));
                }
            }
            if(Sections[0].Mode=="ordered")
                foreach(var missing in Sections.Where(d=>!Blocks.Any(b=>b.Section==d.Id&&!b.Header.Removed)).ToArray())AddBlock(missing.Id);
        }
        internal Record InsertInBlock(SectionBlock block,Record after,string pattern,bool clone)
        {
            if(after!=null&&(after.Block!=block||after.Removed||!after.Data))throw new InvalidOperationException();
            var row=new Record{Section=block.Section,Block=block,Added=true,Ending=Newline};
            for(int i=0;i<pattern.Length;i++){
                var prior=clone?after.Fields[i]:null;bool quoted=pattern[i]=='s';
                row.Fields.Add(new FieldValue{Quoted=quoted||prior!=null&&prior.Quoted,Value=clone?prior.Value:quoted?"":"0"});
            }
            int where=after==null?AfterBlock(block)-1:Lines.IndexOf(after)+1;
            Lines.Insert(where,row);return row;
        }
        void AddField(Record r,int start,int length,bool quoted)
        {
            string s=r.Raw.Substring(start,length);if(quoted&&s.Length>=2)s=s.Substring(1,s.Length-2);
            string val=Decode(s);r.Fields.Add(new FieldValue{Start=start,Length=length,Value=val,Original=val,Quoted=quoted});
        }
        internal Record Insert(Record after,string section,string key,int columns)
        {
            int where=after==null?-1:Lines.IndexOf(after);
            if(where<0){
                int end=Lines.FindIndex(r=>r.Section==section&&r.End);
                where=end>=0?end:Lines.FindLastIndex(r=>r.Section==section)+1;
                if(!Lines.Any(r=>r.Section==section))where=Lines.Count;
            }else where++;
            if(File.Kind=="ini"){
                if(string.IsNullOrWhiteSpace(key)||Regex.IsMatch(key,@"[\r\n=\[\]]")||Regex.IsMatch(section,@"[\r\n\[\]]"))throw new InvalidDataException(UiText.Get("请输入有效的节名和键名。"));
                if(Lines.Any(r=>!r.Removed&&r.Data&&Eq(r.Key,key)&&Eq(r.Section,section)))throw new InvalidDataException(UiText.Get("该节已有同名键。"));
                if(!Lines.Any(r=>r.Header&&Eq(r.Section,section)) && section.Length>0){
                    where=Lines.Count;Lines.Add(new Record{Section=section,Header=true,Added=true,Raw="["+EncodeText(section)+"]",Ending=Newline});where++;
                }
            }
            else if(section.Length>0 && !Lines.Any(r=>r.Section==section&&r.Header)){
                if(!Regex.IsMatch(section,@"^\d+$"))throw new InvalidDataException(UiText.Get("分段脚本使用非负整数作为分段号。"));
                where=Lines.Count;Lines.Add(new Record{Header=true,Added=true,Raw=section,Section=section,Ending=Newline});
                Lines.Add(new Record{End=true,Added=true,Raw="end",Section=section,Ending=Newline});where++;
            }
            var row=new Record{Section=section,Key=key,Added=true,Ending=Newline,Hint=after==null?"":after.Hint};
            for(int i=0;i<columns;i++){
                var old=after!=null&&i<after.Fields.Count?after.Fields[i]:null;
                row.Fields.Add(new FieldValue{Value=old==null?(File.Kind=="ini"?"":"0"):old.Value,Quoted=old!=null&&old.Quoted});
            }
            Lines.Insert(where,row);return row;
        }
        static bool Eq(string a,string b){return string.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        string RenderValue(FieldValue f)
        {
            string v=f.Value??"";if(v.IndexOfAny(new[]{'\r','\n','\0'})>=0)throw new InvalidDataException(UiText.Get("单个字段不能包含换行或空字符。"));
            if(File.Kind!="ini"&&File.Kind!="message"){
                if(v.Contains("\""))throw new InvalidDataException(UiText.Get("脚本字段内不能包含双引号。"));
                if(f.Quoted||v.Length==0||v.Any(char.IsWhiteSpace)||v.Contains("//"))v="\""+v+"\"";
            }
            return EncodeText(v);
        }
        internal byte[] Encode()
        {
            var sb=new StringBuilder();
            foreach(var row in Lines){
                if(row.Removed){
                    if(packed&&!row.Added)AppendRemovedTrivia(sb,row);
                    continue;
                }
                string raw=row.Raw;
                if(row.Data && row.Added){
                    raw=(File.Kind=="ini"?EncodeText(row.Key)+"=":"")+string.Join("\t",row.Fields.Select(RenderValue));
                } else if(row.Data && row.Changed){
                    var line=new StringBuilder(raw);
                    foreach(var f in row.Fields.AsEnumerable().Reverse().Where(f=>f.Value!=f.Original)){
                        string value=RenderValue(f);
                        if(File.Kind=="message"&&f.Length==0&&f.Start==raw.Length && raw.Length>0&&!char.IsWhiteSpace(raw.Last()))value="\t"+value;
                        line.Remove(f.Start,f.Length).Insert(f.Start,value);
                    }
                    raw=line.ToString();
                }
                if((!packed||row.Added)&&sb.Length>0&&sb[sb.Length-1]!='\n'&&sb[sb.Length-1]!='\r')sb.Append(Newline);
                sb.Append(raw).Append(row.Ending);
            }
            return bom.Concat((wide?enc:Bytes).GetBytes(sb.ToString())).ToArray();
        }
    }
}
