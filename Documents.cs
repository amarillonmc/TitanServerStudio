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
        internal bool Header,End,Removed,Added;
        internal readonly List<FieldValue> Fields=new List<FieldValue>();
        internal bool Data {get{return !Header && !End && Fields.Count>0;}}
        internal bool Changed {get{return Added||Removed||Fields.Any(f=>f.Value!=f.Original);}}
    }
    internal sealed class TextDocument
    {
        static readonly Encoding Bytes=Encoding.GetEncoding(28591);
        static readonly Regex Tokens=new Regex("\"[^\"]*\"|[^\\s\"]+",RegexOptions.Compiled);
        readonly Encoding enc;
        readonly byte[] bom;
        readonly bool wide;
        internal readonly ConfigFile File;
        internal readonly List<Record> Lines=new List<Record>();
        internal readonly string Newline;
        internal bool Dirty {get{return Lines.Any(l=>l.Changed);}}
        internal TextDocument(ConfigFile file,byte[] data,int codepage)
        {
            File=file;data=data??new byte[0];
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
            string section="",hint=""; bool outside=true, hasSections=raw.Split('\n').Any(l=>Regex.IsMatch(l,@"^\s*end(?:\s|//|$)",RegexOptions.IgnoreCase));
            foreach(Match m in Regex.Matches(raw,@"([^\r\n]*)(\r\n|\r|\n|$)")){
                if(m.Length==0)continue;
                var row=new Record{Raw=m.Groups[1].Value,Ending=m.Groups[2].Value,Section=section};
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
                        row.End=true;row.Section=section;section="";outside=true;hint="";continue;
                    }
                    if(outside && hasSections && ms.Length==1 && Regex.IsMatch(ms[0].Value,@"^\d+$")){
                        section=ms[0].Value;row.Header=true;row.Section=section;outside=false;continue;
                    }
                    outside=false;
                    foreach(var t in ms)AddField(row,t.Index,t.Length,t.Value.StartsWith("\"")&&t.Value.EndsWith("\""));
                }
                row.Section=section;row.Hint=hint;
            }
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
            foreach(var row in Lines.Where(r=>!r.Removed)){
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
                if(sb.Length>0&&sb[sb.Length-1]!='\n'&&sb[sb.Length-1]!='\r')sb.Append(Newline);
                sb.Append(raw).Append(row.Ending);
            }
            return bom.Concat((wide?enc:Bytes).GetBytes(sb.ToString())).ToArray();
        }
    }
}
