using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TitanServerStudio
{
    internal enum CashKind { Category, Package, Product, Banner }

    internal sealed class CashLine
    {
        internal string Text, Newline;
        internal string[] Values, Original;
        internal bool Removed;
    }

    // Preserve the encoding, comments, original row order and newline of unchanged records.
    internal sealed class CashText
    {
        internal readonly string Path;
        readonly Encoding encoding;
        readonly byte[] bom;
        internal string Content;

        internal CashText(string path, byte[] data)
        {
            Path=path;
            data=data??new byte[0];
            bom=new byte[0];
            encoding=new UTF8Encoding(false,true);
            if(data.Length>=3 && data[0]==0xef && data[1]==0xbb && data[2]==0xbf) bom=new byte[]{0xef,0xbb,0xbf};
            if(data.Length>=2 && data[0]==0xff && data[1]==0xfe) { encoding=new UnicodeEncoding(false,false,true);bom=new byte[]{0xff,0xfe}; }
            try { Content=encoding.GetString(data,bom.Length,data.Length-bom.Length); }
            catch(DecoderFallbackException)
            {
                encoding=Encoding.GetEncoding(936,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback);
                try { Content=encoding.GetString(data); }
                catch(DecoderFallbackException) { encoding=Encoding.GetEncoding(1252,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback);Content=encoding.GetString(data); }
            }
            if(!data.SequenceEqual(Bytes(Content))) throw new InvalidDataException(UiText.Get("无法无损读取文本编码：")+path);
        }

        internal byte[] Bytes(string value) { return bom.Concat(encoding.GetBytes(value)).ToArray(); }
        internal int ByteCount(string value) {return encoding.GetByteCount(value);}
    }

    internal sealed class CashTable
    {
        static readonly Regex serverTokens=new Regex("\"([^\"\r\n]*)\"|[^\\s\"]+",RegexOptions.Compiled);
        internal readonly CashKind Kind;
        internal readonly bool Client;
        internal readonly CashText File;
        internal readonly List<CashLine> Lines=new List<CashLine>();
        internal readonly bool Missing;
        string newline="\r\n";
        int endIndex;
        internal IEnumerable<CashLine> Data {get{return Lines.Where(l=>l.Values!=null && !l.Removed);}}

        internal CashTable(CashKind kind,bool client,string path,byte[] data)
        {
            Kind=kind;Client=client; Missing=data==null;File=new CashText(path,data);
            string text=data==null && !client?"1\r\nend\r\n":File.Content;
            bool section=false,ended=false;
            foreach(Match m in Regex.Matches(text,@"([^\r\n]*)(\r\n|\r|\n|$)"))
            {
                if(m.Length==0)continue;
                var line=new CashLine{Text=m.Groups[1].Value,Newline=m.Groups[2].Value};
                if(line.Newline.Length>0) newline=line.Newline;
                string stripped=line.Text.Trim();
                if(!client && stripped=="1" && !section && !ended)section=true;
                else if(!client && stripped.StartsWith("end",StringComparison.OrdinalIgnoreCase) && section){section=false;ended=true;endIndex=Lines.Count;}
                else if(stripped.Length>0 && !stripped.StartsWith("//") && !stripped.StartsWith(";") && (client||section))
                {
                    if(client)line.Values=line.Text.Split('@');
                    else
                    {
                        var parts=new List<string>();
                        foreach(Match t in serverTokens.Matches(line.Text))
                        {
                            if(t.Value.StartsWith("//")||t.Value.StartsWith(";"))break;
                            parts.Add(t.Groups[1].Success?t.Groups[1].Value:t.Value);
                        }
                        line.Values=parts.ToArray();
                    }
                    if(line.Values.Length!=Columns(kind,client))
                        throw new InvalidDataException(string.Format(UiText.Get("{0} 第 {1} 行应有 {2} 列，实际有 {3} 列。"),path,Lines.Count+1,Columns(kind,client),line.Values.Length));
                    line.Original=(string[])line.Values.Clone();
                }
                else if(!client && stripped.Length>0 && !stripped.StartsWith("//") && !stripped.StartsWith(";"))
                    throw new InvalidDataException(path+UiText.Get(" 包含本版商城读取器不支持的分节。"));
                Lines.Add(line);
            }
            if(!client && !ended)throw new InvalidDataException(path+UiText.Get(" 缺少 1 / end 数据段。"));
            if(client)endIndex=Lines.Count;
        }

        internal static int Columns(CashKind kind,bool client)
        {
            if(kind==CashKind.Category)return client?7:2;
            if(kind==CashKind.Product)return client?17:9;
            if(kind==CashKind.Package)return client?27:10;
            return 8;
        }

        internal CashLine Add(string[] values)
        {
            var line=new CashLine{Values=(string[])values.Clone(),Newline=newline};
            if(endIndex>0 && Lines[endIndex-1].Newline.Length==0) Lines[endIndex-1].Newline=newline;
            Lines.Insert(endIndex++,line);return line;
        }

        internal byte[] Render()
        {
            var result=new StringBuilder();
            foreach(var line in Lines.Where(l=>!l.Removed))
            {
                if(line.Values==null || (line.Original!=null && line.Values.SequenceEqual(line.Original)))result.Append(line.Text);
                else if(Client)result.Append(string.Join("@",line.Values));
                else
                {
                    // Patch tokens in an existing file so inter-column spacing and inline comments survive.
                    var fields=(string[])line.Values.Clone();
                    int quote=Kind==CashKind.Category?1:Kind==CashKind.Product?8:-1;
                    if(quote>=0)fields[quote]="\""+fields[quote]+"\"";
                    if(line.Original==null)result.Append(string.Join("\t",fields));
                    else
                    {
                        int pos=0,idx=0;
                        foreach(Match token in serverTokens.Matches(line.Text))
                        {
                            if(idx==fields.Length)break;
                            result.Append(line.Text,pos,token.Index-pos);
                            result.Append(line.Original[idx]==line.Values[idx]?token.Value:fields[idx]);
                            pos=token.Index+token.Length;++idx;
                        }
                        result.Append(line.Text.Substring(pos));
                    }
                }
                result.Append(line.Newline);
            }
            return File.Bytes(result.ToString());
        }
    }

    internal sealed class CashSettings
    {
        internal static readonly string[] Sections={"Common","InGameShopScript","InGameShopScript","InGameShopScript","InGameShopBanner","InGameShopBanner","InGameShopBanner","WzShopExtraCBMix","WzShopExtraCBMix","WzShopExtraCBMix","WzShopExtraCBMix"};
        internal static readonly string[] Keys={"SCFIsCashShopEnabled","SCFValue1","SCFValue2","SCFValue3","SCFValue1","SCFValue2","SCFValue3","SCFIsAddGoblinShopPointsOnMixFail","SCFOnFailAddPercentsOfSuccessAsPointsDiv","SCFIsAddGoblinShopPointsOnMixSuccess","SCFOnSuccessAddPercentsOfSuccessAsPointsDiv"};
        internal static readonly string[] Labels={"启用道具商城","脚本版本 · 第一段","脚本版本 · 第二段","脚本版本 · 第三段","横幅版本 · 第一段","横幅版本 · 第二段","横幅版本 · 第三段","合成失败奖励哥布林点","失败奖励除数","合成成功奖励哥布林点","成功奖励除数"};
        internal readonly int[] Values={0,512,2011,47,583,2011,1,0,1,0,1};
        readonly int[] original;
        internal readonly CashText File;

        internal CashSettings(string path,byte[] bytes)
        {
            if(bytes==null)throw new FileNotFoundException(UiText.Get("找不到 WzShop 配置。"),path);
            File=new CashText(path,bytes);
            string section="";
            foreach(string raw in Regex.Split(File.Content,"\r\n|\n|\r"))
            {
                string s=raw.Trim();
                if(s.StartsWith("[")&&s.EndsWith("]")){section=s.Substring(1,s.Length-2);continue;}
                var m=Regex.Match(s,@"^([^=;]+?)\s*=\s*(\d+)");
                if(!m.Success)continue;
                for(int i=0;i<Keys.Length;i++)if(string.Equals(Keys[i],m.Groups[1].Value.Trim(),StringComparison.OrdinalIgnoreCase) && string.Equals(Sections[i],section,StringComparison.OrdinalIgnoreCase))
                    Values[i]=int.Parse(m.Groups[2].Value);
            }
            original=(int[])Values.Clone();
        }
        internal string Version(bool banner){int i=banner?4:1;return string.Format("{0:000}.{1:0000}.{2:000}",Values[i],Values[i+1],Values[i+2]);}
        internal byte[] Render()
        {
            string result=File.Content;
            for(int i=0;i<Keys.Length;i++)
            {
                if(Values[i]==original[i])continue;
                string nl=result.Contains("\r\n")?"\r\n":"\n";
                var sec=Regex.Match(result,"(?im)^\\s*\\["+Regex.Escape(Sections[i])+@"\][^\r\n]*(?:\r\n|\n|\r|$)");
                if(!sec.Success){result+=nl+"["+Sections[i]+"]"+nl+Keys[i]+"="+Values[i]+nl;continue;}
                int start=sec.Index+sec.Length;
                var next=Regex.Match(result.Substring(start),@"(?m)^\s*\[");
                int len=next.Success?next.Index:result.Length-start;
                var key=Regex.Match(result.Substring(start,len),"(?im)^[ \\t]*"+Keys[i]+@"[ \t]*=[ \t]*(\d+)");
                if(key.Success){int at=start+key.Groups[1].Index;result=result.Remove(at,key.Groups[1].Length).Insert(at,Values[i].ToString());}
                else result=result.Insert(start,Keys[i]+"="+Values[i]+nl);
            }
            return File.Bytes(result);
        }
    }
}
