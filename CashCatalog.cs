using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace TitanServerStudio
{
    internal sealed class CashRow
    {
        internal CashKind Kind;
        internal CashLine Client, Server;
        internal string BannerName;
        internal byte[] BannerJpeg;
        internal CashGrant Grant;
        internal bool Removed { get {return (Client==null||Client.Removed)&&(Server==null||Server.Removed);} }
        internal string Title
        {
            get
            {
                if(Client!=null)return Client.Values[Kind==CashKind.Package?3:1];
                return Kind==CashKind.Package?"#"+Server.Values[2]:Server.Values[Kind==CashKind.Product?8:1];
            }
        }
        internal string Key {get {return CashCatalog.Key(Kind,Client!=null,Client!=null?Client.Values:Server.Values);}}
    }

    internal sealed class CashCatalog
    {
        internal readonly CashSettings Settings;
        internal readonly CashBundleFile Bundles;
        internal readonly string ClientRoot,ServerRoot,Instance,ItemPath;
        internal readonly List<CashRow> Rows=new List<CashRow>();
        readonly FileBatch batch=new FileBatch();
        internal readonly CashTable[] Clients=new CashTable[4],Servers=new CashTable[3];
        readonly HashSet<string> baselineProblems;
        readonly HashSet<string> writtenVersions=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,byte[]> bannerAssets=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        internal bool Dirty;
        internal static readonly string[][] ClientLabels={
            new[]{"分类编号","分类名称","类型编码 1","类型编码 2","父分类编号","显示顺序","顶层分类（1/0）"},
            new[]{"分类编号","显示顺序","礼包编号","礼包名称","展示类型","礼包价格","商品说明（# 换行）","附加说明","展示编码 9","货币编码","上架时间","下架时间","展示编码 13","商品组数","货币名称","货币说明","展示编码 17","展示编码 18","展示编码 19","商品组 ID 列表","展示物品编号","币种编号","规格数","规格 ID 列表","展示编码 25","支付编码","展示编码 27"},
            new[]{"商品组 ID","商品名称","规格类型","规格值","单位","售价","规格 ID","展示编码 8","展示编码 9","展示编码 10","展示编码 11","展示编码 12","展示编码 13","物品编号","物品展示类型","规格展示类型","规格展示编码"},
            new[]{"横幅编号","标题","图片地址","显示顺序 / 参数 4","显示参数 5","开始日期","结束日期","点击打开的地址"}
        };
        internal static readonly string[][] ServerLabels={
            new[]{"分类编号","服务端分类名"},
            new[]{"分类编号","排序","礼包编号","主要商品组 ID","物品编号","套装价格","规格 1","规格 2","规格 3","规格 4"},
            new[]{"商品组 ID","规格 ID","售价","物品编号","有效时间（秒）","比率","数量","Days（服务端）","服务端商品名"}
        };

        internal CashCatalog(string root,string client,string instance,string itemPath=null)
        {
            ServerRoot=Path.GetFullPath(root);ClientRoot=Path.GetFullPath(client);
            Instance=string.IsNullOrWhiteSpace(instance)?Path.Combine(ServerRoot,"GameServer"):Path.GetFullPath(instance);
            if(!string.IsNullOrWhiteSpace(itemPath))ItemPath=Path.GetFullPath(Path.Combine(Instance,itemPath));
            string serverDir=Path.GetFullPath(Path.Combine(Instance,@"..\SCFData\PointsShops\WzShop"));
            string cfg=Path.Combine(serverDir,"SCF_CashShop.ini");
            Settings=new CashSettings(cfg,batch.Track(cfg));
            foreach(CashKind k in Enum.GetValues(typeof(CashKind)))
            {
                string cp=ClientPath(k);
                var ct=new CashTable(k,true,cp,batch.Track(cp));Clients[(int)k]=ct;
                writtenVersions.Add(cp);
                CashTable st=null;
                if(k!=CashKind.Banner)
                {
                    string sp=Path.Combine(serverDir,"SCF_CashShop_"+k+".txt");
                    st=new CashTable(k,false,sp,batch.Track(sp));Servers[(int)k]=st;
                }
                var paired=new Dictionary<string,CashRow>();
                foreach(var c in ct.Data)
                {
                    string id=Key(k,true,c.Values);if(paired.ContainsKey(id))throw new InvalidDataException(cp+UiText.Get(" 中有重复编号 ")+id);
                    var row=new CashRow{Kind=k,Client=c};paired.Add(id,row);Rows.Add(row);
                }
                if(st!=null)
                {
                    foreach(var s in st.Data)
                    {
                        string id=Key(k,false,s.Values);CashRow row;
                        if(!paired.TryGetValue(id,out row)){row=new CashRow{Kind=k};Rows.Add(row);paired.Add(id,row);}
                        if(row.Server!=null)throw new InvalidDataException(st.File.Path+UiText.Get(" 中有重复编号 ")+id);
                        row.Server=s;
                    }
                    if(ct.Missing||st.Missing)
                    {
                        foreach(var row in paired.Values)
                        {
                            // The active client includes four client-only test/reward products.
                            if(row.Server==null && k==CashKind.Product && !SupportedProduct(row.Client.Values))continue;
                            Complete(row);
                        }
                        Dirty=true;
                    }
                }
            }
            string bannerFolder=Path.GetDirectoryName(ClientPath(CashKind.Banner));
            if(Directory.Exists(bannerFolder))foreach(string path in Directory.EnumerateFiles(bannerFolder)){
                string ext=Path.GetExtension(path).ToLowerInvariant();
                if(ext!=".jpg"&&ext!=".jpeg"&&ext!=".ozj")continue;
                bannerAssets.Add(Path.GetFileName(path),batch.Track(path));writtenVersions.Add(path);
            }
            baselineProblems=ReferenceProblems();
            string bundlePath=Path.Combine(serverDir,"SCF_CashShop_Bundle.txt");
            Bundles=new CashBundleFile(bundlePath,batch.Track(bundlePath),Of(CashKind.Package));
        }

        internal static string ImageName(string reference)
        {
            Uri uri;
            string path=Uri.TryCreate(reference,UriKind.Absolute,out uri)?Uri.UnescapeDataString(uri.AbsolutePath):reference.Split('?','#')[0];
            string file=path.Replace('\\','/').Split('/').Last();
            return file.IndexOfAny(Path.GetInvalidFileNameChars())<0 ? file : "";
        }
        internal byte[] BannerPreview(CashRow row)
        {
            if(row==null||row.Client==null||row.Kind!=CashKind.Banner)return null;
            if(row.BannerJpeg!=null)return row.BannerJpeg;
            string file=ImageName(row.Client.Values[2]);byte[] data;
            if(bannerAssets.TryGetValue(file,out data) && !file.EndsWith(".ozj",StringComparison.OrdinalIgnoreCase))return data;
            string packed=Path.ChangeExtension(file,".ozj");
            return bannerAssets.TryGetValue(packed,out data) && data.Length>24 ? data.Skip(24).ToArray() : null;
        }
        internal void ApplyBanner(CashRow draft)
        {
            if(draft.BannerJpeg==null)return;
            string filename=draft.BannerName;
            bannerAssets[filename]=draft.BannerJpeg;
            bannerAssets[Path.ChangeExtension(filename,".OZJ")]=draft.BannerJpeg.Take(24).Concat(draft.BannerJpeg).ToArray();
            draft.BannerJpeg=null;Dirty=true;
        }

        internal string ClientPath(CashKind k)
        {
            bool banner=k==CashKind.Banner;
            return Path.Combine(ClientRoot,"Data",banner?"InGameShopBanner":"InGameShopScript",Settings.Version(banner),"IBS"+k+".txt");
        }

        internal static string Key(CashKind k,bool client,string[] v)
        {
            if(k==CashKind.Package)return v[2];
            if(k==CashKind.Product)return v[0]+"/"+v[client?6:1];
            return v[0];
        }
        static string[] Parts(string value){return value.Split(new[]{'|'},StringSplitOptions.RemoveEmptyEntries);}
        static string Joined(IEnumerable<string> ids){return string.Concat(ids.Where(i=>!string.IsNullOrWhiteSpace(i)&&i!="0").Select(i=>i+"|"));}
        internal static bool SupportedProduct(string[] c){return (c[2]=="Quantity"||c[2]=="Duration"||c[2]=="Rate") && int.TryParse(c[3],out _);}
        internal IEnumerable<CashRow> Of(CashKind k){return Rows.Where(r=>r.Kind==k && !r.Removed);}
        internal static string[] ClientDefaults(CashKind k)
        {
            if(k==CashKind.Category)return new[]{"1","新分类","200","201","1","1","1"};
            if(k==CashKind.Package)return new[]{"1","1","1","新礼包","170","0","","","182","185","0","0","177","1","W Coin(C)","W Coin(C)","181","200","0","1|","0","2","1","1|","0","508","669"};
            if(k==CashKind.Product)return new[]{"1","新商品","Quantity","1","EA","0","1","142","145","1","144","673","518","0","7","138","680"};
            return new[]{"1","新横幅","","1","66","0","0",""};
        }
        internal static string[] ServerFrom(CashKind k,string[] c)
        {
            if(k==CashKind.Category)return new[]{c[0],c[1]};
            if(k==CashKind.Package)
            {
                var variants=Parts(c[23]);
                if(variants.Length>4)throw new InvalidDataException(UiText.Get("本版 GS 的每个礼包最多支持四个购买规格。"));
                return new[]{c[0],c[1],c[2],Parts(c[19]).FirstOrDefault()??"0",c[20],c[5]}.Concat(variants.Concat(Enumerable.Repeat("0",4)).Take(4)).ToArray();
            }
            if(!SupportedProduct(c))throw new InvalidDataException(UiText.Get("服务端支持 Quantity、Duration 或 Rate，规格值须为整数。"));
            return new[]{c[0],c[6],c[5],c[13],c[2]=="Duration"?c[3]:"0",c[2]=="Rate"?c[3]:"0",c[2]=="Quantity"?c[3]:"0","0",c[1]};
        }
        static string[] ClientFrom(CashKind k,string[] s)
        {
            var c=ClientDefaults(k);
            if(k==CashKind.Category){c[0]=c[4]=s[0];c[1]=s[1];}
            else if(k==CashKind.Package)
            {
                c[0]=s[0];c[1]=s[1];c[2]=s[2];c[3]="#"+s[2];c[5]=s[5];c[19]=s[3]+"|";c[20]=s[4];c[23]=Joined(s.Skip(6));c[22]=Math.Max(1,Parts(c[23]).Length).ToString();
            }
            else
            {
                c[0]=s[0];c[6]=s[1];c[5]=s[2];c[13]=s[3];c[1]=s[8];
                string type=s[4]!="0"?"Duration":s[5]!="0"?"Rate":"Quantity";
                SetType(c,type);c[3]=s[type=="Duration"?4:type=="Rate"?5:6];
            }
            return c;
        }
        internal static void SetType(string[] c,string type)
        {
            c[2]=type;
            string[] v=type=="Duration"?new[]{"Sec.","10","140","386"}:type=="Rate"?new[]{"%","74","138","304"}:new[]{"EA","7","138","680"};
            c[4]=v[0];c[14]=v[1];c[15]=v[2];c[16]=v[3];
        }

        internal void Complete(CashRow r)
        {
            if(r.Kind==CashKind.Banner)return;
            if(r.Client==null)r.Client=Clients[(int)r.Kind].Add(ClientFrom(r.Kind,r.Server.Values));
            else if(r.Server==null)r.Server=Servers[(int)r.Kind].Add(ServerFrom(r.Kind,r.Client.Values));
            Dirty=true;
        }
        internal CashRow New(CashKind k,CashRow copy=null)
        {
            string[] c=copy!=null && copy.Client!=null?(string[])copy.Client.Values.Clone():copy!=null && copy.Server!=null?ClientFrom(k,copy.Server.Values):ClientDefaults(k);
            int key=k==CashKind.Package?2:k==CashKind.Product?6:0;
            var taken=new HashSet<string>(Of(k).Select(r=>r.Client!=null?r.Client.Values[key]:r.Server.Values[k==CashKind.Product?1:key]));
            int id=Enumerable.Range(1,k==CashKind.Category?255:65535).FirstOrDefault(n=>!taken.Contains(n.ToString()));
            if(id==0)throw new InvalidOperationException(UiText.Get("无可用编号。"));
            c[key]=id.ToString();
            if(k==CashKind.Category && c[6]=="1")c[4]=c[0];
            if(k==CashKind.Product && copy==null)
            {
                var groupIds=new HashSet<string>(Of(k).Select(r=>(r.Client??r.Server).Values[0]));
                c[0]=Enumerable.Range(1,65535).First(n=>!groupIds.Contains(n.ToString())).ToString();
            }
            if(k==CashKind.Package && copy==null)
            {
                var cat=Of(CashKind.Category).FirstOrDefault(r=>r.Client!=null && r.Client.Values[6]=="0")??Of(CashKind.Category).FirstOrDefault();
                var product=Of(CashKind.Product).FirstOrDefault(r=>r.Server!=null && r.Client!=null);
                if(cat!=null)c[0]=cat.Key;
                if(product!=null){var p=product.Server.Values;c[3]=product.Title;c[19]=p[0]+"|";c[23]=p[1]+"|";c[20]=p[3];c[5]=p[2];}
            }
            var result=new CashRow{Kind=k,Client=new CashLine{Values=c},Grant=copy==null||copy.Grant==null?null:copy.Grant.Copy()};
            if(k!=CashKind.Banner){
                var s=ServerFrom(k,c);
                if(copy!=null && copy.Server!=null){
                    s=(string[])copy.Server.Values.Clone();int sk=k==CashKind.Product?1:key;s[sk]=c[key];
                }
                result.Server=new CashLine{Values=s};
            }
            return result;
        }
        internal void Insert(CashRow draft)
        {
            ApplyBanner(draft);
            if(draft.Client!=null)draft.Client=Clients[(int)draft.Kind].Add(draft.Client.Values);
            if(draft.Server!=null)draft.Server=Servers[(int)draft.Kind].Add(draft.Server.Values);
            Rows.Add(draft);Dirty=true;
        }
        internal void Remove(CashRow r)
        {
            if(r.Client!=null)r.Client.Removed=true;
            if(r.Server!=null)r.Server.Removed=true;Dirty=true;
        }

        // Editing a shared cell writes through the confirmed format mapping. Client-only text and codes survive.
        internal static void ClientEdit(CashRow r,int i,string value,bool names)
        {
            var c=r.Client.Values;if(c[i]==value)return;c[i]=value;
            if(r.Kind==CashKind.Package && i==19)c[13]=Parts(value).Length.ToString();
            if(r.Kind==CashKind.Package && i==23)c[22]=Math.Max(1,Parts(value).Length).ToString();
            if(r.Kind==CashKind.Package && i==21 && r.Grant!=null)r.Grant.Wallet=CashGrant.WalletFor(value);
            if(r.Kind==CashKind.Product && i==2 && new[]{"Duration","Quantity","Rate"}.Contains(value))SetType(c,value);
            if(r.Server==null)return;
            var s=r.Server.Values;
            if(r.Kind==CashKind.Category){if(i==0 || (i==1 && names))s[i]=value;return;}
            if(r.Kind==CashKind.Package){
                if(i<=2)s[i]=value;
                else if(i==5)s[5]=value;
                else if(i==19)s[3]=Parts(value).FirstOrDefault()??"0";
                else if(i==20)s[4]=value;
                else if(i==23){
                    var opts=Parts(value);
                    if(opts.Length>4)throw new InvalidDataException(UiText.Get("此 GS 的一个礼包支持至多 4 个购买规格。"));
                    for(int j=0;j<4;j++)s[6+j]=j<opts.Length?opts[j]:"0";
                }
                return;
            }
            if(i==0)s[0]=value;
            else if(i==1 && names)s[8]=value;
            else if(i==5)s[2]=value;
            else if(i==6)s[1]=value;
            else if(i==13)s[3]=value;
            else if(i==2 || i==3)
            {
                int field=c[2]=="Duration"?4:c[2]=="Rate"?5:c[2]=="Quantity"?6:-1;
                if(field<0)throw new InvalidDataException(UiText.Get("服务端支持 Quantity、Rate、Duration 三种规格。"));
                for(int j=4;j<=6;j++)s[j]=j==field?c[3]:"0";
            }
        }
        internal static void ServerEdit(CashRow r,int i,string value,bool names)
        {
            var s=r.Server.Values;if(s[i]==value)return;s[i]=value;
            if(r.Client==null)return;
            var c=r.Client.Values;
            if(r.Kind==CashKind.Category){if(i==0 || names)c[i]=value;return;}
            if(r.Kind==CashKind.Package){
                if(i<=2)c[i]=value;
                else if(i==3){c[19]=Joined(new[]{value}.Concat(Parts(c[19]).Skip(1)));c[13]=Parts(c[19]).Length.ToString();}
                else if(i==4)c[20]=value;
                else if(i==5)c[5]=value;
                else {c[23]=Joined(s.Skip(6));c[22]=Math.Max(1,Parts(c[23]).Length).ToString();}
                return;
            }
            if(i==0)c[0]=value;
            else if(i==1)c[6]=value;
            else if(i==2)c[5]=value;
            else if(i==3)c[13]=value;
            else if(i==8 && names)c[1]=value;
            else if(i>=4 && i<=6 && ((i==4 && c[2]=="Duration")||(i==5 && c[2]=="Rate")||(i==6 && c[2]=="Quantity")))c[3]=value;
        }

        HashSet<string> ReferenceProblems()
        {
            var problems=new HashSet<string>();
            var categories=new HashSet<string>(Of(CashKind.Category).Where(r=>r.Server!=null).Select(r=>r.Server.Values[0]));
            var clientCategories=new HashSet<string>(Of(CashKind.Category).Where(r=>r.Client!=null).Select(r=>r.Client.Values[0]));
            var clientGroups=new HashSet<string>(Of(CashKind.Product).Where(r=>r.Client!=null).Select(r=>r.Client.Values[0]));
            var products=Of(CashKind.Product).Where(r=>r.Server!=null).Select(r=>r.Server.Values).ToList();
            foreach(var cat in Of(CashKind.Category).Where(r=>r.Client!=null))
            {
                var c=cat.Client.Values;
                if(c[6]=="0"&&!clientCategories.Contains(c[4]))problems.Add(UiText.Get("分类 ")+cat.Key+UiText.Get(" 指向缺失的父分类 ")+c[4]);
            }
            foreach(var row in Of(CashKind.Package))
            {
                if(row.Client!=null)
                {
                    var c=row.Client.Values;
                    if(!clientCategories.Contains(c[0]))problems.Add(UiText.Get("客户端礼包 ")+row.Key+UiText.Get(" 缺少分类 ")+c[0]);
                    foreach(string group in Parts(c[19]))if(!clientGroups.Contains(group))problems.Add(UiText.Get("客户端礼包 ")+row.Key+UiText.Get(" 缺少商品组 ")+group);
                }
                if(row.Server==null)continue;
                var s=row.Server.Values;string label=UiText.Get("服务端礼包 ")+row.Key;
                if(!categories.Contains(s[0]))problems.Add(label+UiText.Get(" 缺少分类 ")+s[0]);
                if(!products.Any(p=>p[0]==s[3]))problems.Add(label+UiText.Get(" 缺少主商品组 ")+s[3]);
                foreach(string option in s.Skip(6).Where(x=>x!="0"))
                    if(!products.Any(p=>p[0]==s[3] && p[1]==option && p[3]==s[4]))problems.Add(label+UiText.Get(" 缺少匹配的商品组/规格/物品 ")+s[3]+"/"+option+"/"+s[4]);
            }
            return problems;
        }
        static void Number(string val,int max,string field)
        {
            int n;if(!int.TryParse(val,NumberStyles.None,CultureInfo.InvariantCulture,out n)||n>max)throw new InvalidDataException(UiText.Get(field)+UiText.Get(" 须为 0–")+max+UiText.Get(" 的整数。"));
        }
        void Validate()
        {
            foreach(CashKind k in Enum.GetValues(typeof(CashKind)))
            {
                for(int side=0;side<2;side++)
                {
                    bool client=side==0;
                    if(k==CashKind.Banner && !client)continue;
                    var t=client?Clients[(int)k]:Servers[(int)k];var keys=new HashSet<string>();
                    foreach(var l in t.Data)
                    {
                        if(!keys.Add(Key(k,client,l.Values)))throw new InvalidDataException(k+UiText.Get(" 的编号重复：")+Key(k,client,l.Values));
                        for(int i=0;i<l.Values.Length;i++)
                        {
                            string v=l.Values[i];
                            if(l.Original!=null && l.Original[i]==v)continue;
                            if(v.IndexOfAny(new[]{'\r','\n','\0'})>=0 || (client && v.Contains("@")))throw new InvalidDataException(k+UiText.Get(" 含不能写入的分隔符或换行。"));
                            if(client)
                            {
                                if(k==CashKind.Package && (i==19||i==23)){foreach(string id in Parts(v))Number(id,65535,UiText.Get("商品/规格编号"));}
                                else if((k==CashKind.Category && i!=1)||(k==CashKind.Package && (i==0||i==1||i==2||i==5||i==20||i==13||i==22))||
                                    (k==CashKind.Product && (i==0||i==5||i==6||i==13)))Number(v,int.MaxValue,ClientLabels[(int)k][i]);
                                continue;
                            }
                            if((k==CashKind.Category && i==1)||(k==CashKind.Product&&i==8)){
                                if(v.Contains("\"")||t.File.ByteCount(v)>49)throw new InvalidDataException(UiText.Get("服务端名称最多 49 字节，并且不能包含双引号。"));
                            }
                            else {
                                int max=k==CashKind.Category?255:k==CashKind.Package?(i<2?255:i==5?int.MaxValue:65535):
                                    i==5||i==6?255:i==0||i==1||i==7?65535:int.MaxValue;
                                Number(v,max,ServerLabels[(int)k][i]);
                            }
                        }
                    }
                    if(!client && keys.Count>(k==CashKind.Category?256:512))throw new InvalidDataException(k+UiText.Get(" 超过当前 GS 容量。"));
                }
            }
            var broken=ReferenceProblems().Except(baselineProblems).FirstOrDefault();
            if(broken!=null)throw new InvalidDataException(broken+UiText.Get("。请先调整引用。"));
            var products=new HashSet<string>(Of(CashKind.Product).Where(r=>r.Server!=null && r.Client!=null && SupportedProduct(r.Client.Values)).Select(CashGrant.Identity));
            foreach(var pack in Of(CashKind.Package).Where(r=>r.Grant!=null)){
                var g=pack.Grant;
                if(pack.Server==null || pack.Client==null || g.Products.Length>45 || g.Wallet!=CashGrant.WalletFor(pack.Client.Values[21]) ||
                    g.Products.Any(id=>!CashGrant.ValidMember(id)||!products.Contains(id)))throw new InvalidDataException(UiText.Get("礼包 ")+pack.Key+UiText.Get(" 的发放清单或支付币种与双端有效商品不匹配。"));
            }
        }
        internal void Save()
        {
            Validate();
            batch.ClearPending();
            var writes=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
            writes.Add(Settings.File.Path,Settings.Render());
            var bundles=Bundles.Render(Of(CashKind.Package));if(bundles!=null)writes.Add(Bundles.File.Path,bundles);
            foreach(CashKind k in Enum.GetValues(typeof(CashKind)))
            {
                var c=Clients[(int)k];string target=ClientPath(k);
                if(k!=CashKind.Banner || !c.Missing || c.Data.Any())
                {
                    if(!writtenVersions.Contains(target) && batch.Track(target)!=null)throw new IOException(UiText.Get("此商城版本已存在，请选择未使用的版本号：")+target);
                    writes.Add(target,c.Render());
                }
                if(k!=CashKind.Banner){var s=Servers[(int)k];writes.Add(s.File.Path,s.Render());}
            }
            foreach(var image in bannerAssets){
                string path=Path.Combine(Path.GetDirectoryName(ClientPath(CashKind.Banner)),image.Key);
                if(!writtenVersions.Contains(path) && batch.Track(path)!=null)
                    throw new IOException(UiText.Get("目标中已有同名横幅资源，请核对横幅版本和图片名称：")+path);
                writes.Add(path,image.Value);
            }
            foreach(var kv in writes)batch.Put(kv.Key,kv.Value);
            batch.Commit();
            if(bundles!=null)Bundles.Published();
            foreach(var key in writes.Keys)writtenVersions.Add(key);
            Dirty=false;
        }
    }
}
