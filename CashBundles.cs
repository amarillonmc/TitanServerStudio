using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TitanServerStudio
{
    internal sealed class CashGrant
    {
        internal int Wallet;
        internal string[] Products;
        internal CashGrant Copy(){return new CashGrant{Wallet=Wallet,Products=(string[])Products.Clone()};}
        internal static string Identity(CashRow product)
        {
            var s=product.Server.Values;return s[0]+"/"+s[1]+"/"+s[3];
        }
        internal static bool ValidMember(string member)
        {
            var parts=member.Split('/');if(parts.Length!=3)return false;
            for(int i=0;i<3;i++){
                int n;if(!int.TryParse(parts[i],NumberStyles.None,CultureInfo.InvariantCulture,out n) || n>(i==2?8191:65535))return false;
            }
            return true;
        }
        internal static int WalletFor(string currency)
        {
            switch(currency){case "2":return 252;case "3":return 253;case "1":return 0;}
            throw new InvalidDataException(UiText.Get("请为自定义发放礼包选择当前 MAIN 可识别的支付币种。"));
        }
        internal static bool Equal(CashGrant a,CashGrant b)
        {
            return a==b || a!=null&&b!=null&&a.Wallet==b.Wallet&&a.Products.SequenceEqual(b.Products);
        }
        internal static void Configure(CashRow package,IEnumerable<CashRow> products)
        {
            if(package.Client==null || package.Server==null)throw new InvalidOperationException(UiText.Get("请先为礼包补齐双端记录。"));
            var list=products.ToArray();
            if(list.Length>45)throw new InvalidDataException(UiText.Get("本版商城仓库共 45 格。"));
            if(list.Any(p=>p.Server==null || p.Client==null || !CashCatalog.SupportedProduct(p.Client.Values)))
                throw new InvalidDataException(UiText.Get("发放的每项商品必须在两端具备有效规格。"));
            var grant=new CashGrant{Wallet=WalletFor(package.Client.Values[21]),Products=list.Select(Identity).ToArray()};
            if(grant.Products.Any(s=>!ValidMember(s)))throw new InvalidDataException(UiText.Get("发放商品须具备有效的服务端商品组、规格号和物品号。"));
            if(list.Length>0){
                CashCatalog.ClientEdit(package,19,string.Concat(list.Select(p=>p.Server.Values[0]+"|")),false);
                CashCatalog.ClientEdit(package,23,"",false);
            }
            package.Grant=grant;
        }
    }

    internal sealed class CashBundleFile
    {
        internal readonly CashText File;
        bool existed;
        internal void Published(){existed=true;}
        sealed class Line{internal string Text,Newline,Key;internal CashGrant Grant;}
        readonly List<Line> lines=new List<Line>();
        internal CashBundleFile(string path,byte[] data,IEnumerable<CashRow> packages)
        {
            File=new CashText(path,data);existed=data!=null;
            var map=packages.ToDictionary(r=>r.Key);
            foreach(Match raw in Regex.Matches(File.Content,@"([^\r\n]*)(\r\n|\n|\r|$)")){
                if(raw.Length==0)continue;
                var line=new Line{Text=raw.Groups[1].Value,Newline=raw.Groups[2].Value};lines.Add(line);
                string content=line.Text.Split(new[]{"//"},StringSplitOptions.None)[0].Trim();if(content.Length==0)continue;
                var v=Regex.Split(content,@"\s+");int[] n;
                try{n=v.Select(s=>int.Parse(s,NumberStyles.None,CultureInfo.InvariantCulture)).ToArray();}
                catch(Exception ex) when(ex is FormatException || ex is OverflowException){throw Bad(lines.Count);}
                if(n.Length<3 || n[0]>65535 || n[1]!=252&&n[1]!=253&&n[1]!=0 || n[2]>45 || n.Length!=3+3*n[2])throw Bad(lines.Count);
                line.Key=n[0].ToString();CashRow package;
                if(!map.TryGetValue(line.Key,out package) || package.Grant!=null || package.Server==null)throw Bad(lines.Count);
                var parts=new List<string>();
                for(int i=3;i<n.Length;i+=3){
                    if(n[i]>65535||n[i+1]>65535||n[i+2]>8191)throw Bad(lines.Count);
                    parts.Add(n[i]+"/"+n[i+1]+"/"+n[i+2]);
                }
                line.Grant=new CashGrant{Wallet=n[1],Products=parts.ToArray()};package.Grant=line.Grant.Copy();
            }
        }
        InvalidDataException Bad(int n){return new InvalidDataException(File.Path+UiText.Get(" 第 ")+n+UiText.Get(" 行的礼包编号、支付方式或发放规格无效。"));}
        static string Format(string key,CashGrant grant)
        {
            return string.Join("\t",new[]{key,grant.Wallet.ToString(),grant.Products.Length.ToString()}.Concat(grant.Products.SelectMany(x=>x.Split('/'))));
        }
        internal byte[] Render(IEnumerable<CashRow> packages)
        {
            var grants=packages.Where(r=>r.Grant!=null).ToDictionary(r=>r.Key,r=>r.Grant);
            if(!existed && grants.Count==0)return null;
            var text=new StringBuilder();string nl=lines.Select(l=>l.Newline).FirstOrDefault(s=>s.Length>0)??"\r\n";
            foreach(var line in lines){
                CashGrant grant;
                if(line.Key==null)text.Append(line.Text).Append(line.Newline);
                else if(grants.TryGetValue(line.Key,out grant)){
                    if(CashGrant.Equal(line.Grant,grant))text.Append(line.Text);
                    else{
                        text.Append(Format(line.Key,grant));int comment=line.Text.IndexOf("//",StringComparison.Ordinal);
                        if(comment>=0)text.Append("  ").Append(line.Text.Substring(comment));
                    }
                    text.Append(line.Newline);grants.Remove(line.Key);
                }
            }
            if(grants.Count>0 && text.Length>0 && text[text.Length-1]!='\r' && text[text.Length-1]!='\n')text.Append(nl);
            foreach(var pair in grants)text.Append(Format(pair.Key,pair.Value)).Append(nl);
            return File.Bytes(text.ToString());
        }
    }
}
