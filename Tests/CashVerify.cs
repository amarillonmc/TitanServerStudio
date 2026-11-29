using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal static class CashVerify
    {
        static void Check(bool yes,string message){if(!yes)throw new Exception(message);}
        static void Copy(string from,string to){Directory.CreateDirectory(Path.GetDirectoryName(to));File.Copy(from,to);}
        static IEnumerable<Control> All(Control c){return c.Controls.Cast<Control>().SelectMany(child=>new[]{child}.Concat(All(child)));}
        static void EditDelivery(CashCatalog c,CashRow pack){
            using(var f=new CashRecordEditor(c,pack))
            using(var timer=new Timer{Interval=35}){
                f.Show();Application.DoEvents();Exception error=null;
                timer.Tick+=(s,e)=>{
                    timer.Stop();var picker=Application.OpenForms.Cast<Form>().Single(w=>w.Text=="礼包实际发放清单");
                    try{
                        var offers=(ListBox)picker.Controls.Find("grantCatalog",true).Single();
                        var selected=(ListBox)picker.Controls.Find("grantSelection",true).Single();
                        var buttons=All(picker).OfType<Button>().ToList();
                        foreach(int index in new[]{0,0,1}){offers.SelectedIndex=index;buttons.Single(b=>b.Text=="加入组合 →").PerformClick();}
                        selected.SelectedIndex=2;buttons.Single(b=>b.Text=="上移").PerformClick();
                        buttons.Single(b=>b.Text=="应用购买及赠送清单").PerformClick();
                    }catch(Exception ex){error=ex;picker.DialogResult=DialogResult.Cancel;}
                };
                timer.Start();All(f).OfType<Button>().Single(b=>b.Text=="礼包发放清单…").PerformClick();
                if(error!=null)throw error;f.Close();
            }
        }
        static void ExerciseWindow(CashCatalog catalog)
        {
            int reloads=0;
            using(var form=new CashWindow(catalog,()=>reloads++))
            using(var timer=new Timer{Interval=40}){
                form.Show();Application.DoEvents();
                var tabs=(TabControl)form.Controls.Find("cashTabs",true).Single();
                tabs.SelectedIndex=1;Application.DoEvents();
                var list=(ListView)form.Controls.Find("cashRows1",true).Single();
                Check(list.Items.Count==136,"package tab");list.Items[0].Selected=true;
                var related=(ListView)form.Controls.Find("cashRelated",true).Single();
                Check(related.Items.Count>0,"visual package preview");
                tabs.SelectedIndex=2;Application.DoEvents();
                list=(ListView)form.Controls.Find("cashRows2",true).Single();Check(list.Items.Count==365,"product tab");
                var target=list.Items.Cast<ListViewItem>().First(i=>((CashRow)i.Tag).Server!=null);target.Selected=true;target.Focused=true;
                var row=(CashRow)target.Tag;string before=File.ReadAllText(catalog.ClientPath(CashKind.Product));
                Exception failure=null;
                timer.Tick+=(s,e)=>{
                    timer.Stop();var editor=Application.OpenForms.OfType<CashRecordEditor>().Single();
                    try{
                        var grid=(DataGridView)editor.Controls.Find("cashClientFields",true).Single();
                        grid.CurrentCell=grid[1,5];grid.BeginEdit(true);((TextBox)grid.EditingControl).Text="7777";
                        Check(grid.EndEdit(),"price validation");
                        All(editor).OfType<Button>().Single(b=>b.Text=="应用到草稿").PerformClick();
                    }catch(Exception ex){failure=ex;editor.DialogResult=DialogResult.Cancel;}
                };
                timer.Start();All(form).OfType<Button>().Single(b=>b.Text=="编辑…").PerformClick();
                if(failure!=null)throw failure;
                Check(row.Client.Values[5]=="7777" && row.Server.Values[2]=="7777","editing widget did not link both prices");
                Check(File.ReadAllText(catalog.ClientPath(CashKind.Product))==before,"draft wrote to disk");
                All(form).OfType<Button>().Single(b=>b.Text=="保存到两端").PerformClick();
                Check(reloads==0 && File.ReadAllText(catalog.ClientPath(CashKind.Product))!=before,"save and reload were coupled");
                All(form).OfType<Button>().Single(b=>b.Text=="保存到两端并重载").PerformClick();Check(reloads==1,"reload callback");
                form.Close();
            }
        }
        [STAThread]
        static int Main(string[] args)
        {return TestDesktop.Run(args,()=>Test(args));}
        static int Test(string[] args)
        {
            try{
                string source=args[0],temp=args[1],gs=Path.Combine(temp,"Server"),client=Path.Combine(temp,"Client");
                FileBatch.History=Path.Combine(temp,"History");
                string sdir=@"SCFData\PointsShops\WzShop",script=@"Data\InGameShopScript\512.2014.049",banner=@"Data\InGameShopBanner\583.2011.001";
                foreach(string name in new[]{"SCF_CashShop.ini","SCF_CashShop_Category.txt","SCF_CashShop_Package.txt","SCF_CashShop_Product.txt"})
                    Copy(Path.Combine(source,"server",sdir,name),Path.Combine(gs,sdir,name));
                foreach(string kind in new[]{"Category","Product","Package"})
                    Copy(Path.Combine(source,"client","Mu76573",script,"IBS"+kind+".txt"),Path.Combine(client,script,"IBS"+kind+".txt"));
                Copy(Path.Combine(source,"client","Mu76573",banner,"IBSBanner.txt"),Path.Combine(client,banner,"IBSBanner.txt"));
                string image="20110314VG0RO1MJ5IMOVFML.jpg",packed=Path.ChangeExtension(image,".OZJ");
                foreach(string asset in new[]{image,packed})Copy(Path.Combine(source,"client","Mu76573",banner,asset),Path.Combine(client,banner,asset));
                string inst=Directory.CreateDirectory(Path.Combine(gs,"GameServer")).FullName;
                var c=new CashCatalog(gs,client,inst);
                Check(c.BannerPreview(c.Of(CashKind.Banner).Single()).SequenceEqual(File.ReadAllBytes(Path.Combine(client,banner,image))),"banner image URL resolving");
                Check(c.Of(CashKind.Category).Count()==21 && c.Of(CashKind.Product).Count()==365 && c.Of(CashKind.Package).Count()==136,"active version or parsing");
                var originals=Directory.GetFiles(gs,"*",SearchOption.AllDirectories).Concat(Directory.GetFiles(client,"*",SearchOption.AllDirectories)).ToDictionary(p=>p,File.ReadAllBytes);
                c.Save();Check(originals.All(kv=>File.ReadAllBytes(kv.Key).SequenceEqual(kv.Value)),"no-op changed original bytes");
                Check(!File.Exists(c.Bundles.File.Path),"no-op migrated original hardcoded bundles");
                ExerciseWindow(c);
                var one=c.Of(CashKind.Product).First(p=>p.Server!=null && p.Client.Values[2]=="Quantity");
                using(var f=new CashRecordEditor(c,one)){f.CreateControl();}
                string days=one.Server.Values[7];CashCatalog.ClientEdit(one,3,"4",true);CashCatalog.ClientEdit(one,5,"1234",true);
                string key=one.Key;c.Save();
                c=new CashCatalog(gs,client,inst);one=c.Of(CashKind.Product).Single(p=>p.Key==key);Check(one.Server.Values[2]=="1234"&&one.Server.Values[6]=="4"&&one.Client.Values[5]=="1234"&&one.Server.Values[7]==days,"shared changes and server-only field");
                var cat=c.New(CashKind.Category);CashCatalog.ClientEdit(cat,1,"测试商店",true);c.Insert(cat);
                var product=c.New(CashKind.Product);CashCatalog.ClientEdit(product,1,"回归商品",true);CashCatalog.ClientEdit(product,13,"13",false);c.Insert(product);
                var pack=c.New(CashKind.Package);CashCatalog.ClientEdit(pack,0,cat.Key,false);CashCatalog.ClientEdit(pack,19,product.Client.Values[0]+"|",false);
                CashCatalog.ClientEdit(pack,23,product.Client.Values[6]+"|",false);CashCatalog.ClientEdit(pack,20,"13",false);CashCatalog.ClientEdit(pack,3,"本地买入",false);c.Insert(pack);
                c.Save(); string pkg=pack.Key;
                c=new CashCatalog(gs,client,inst);Check(c.Of(CashKind.Package).Single(p=>p.Key==pkg).Server.Values[3]==product.Client.Values[0],"new linked package");
                var custom=c.New(CashKind.Package);CashCatalog.ClientEdit(custom,5,"12",false);EditDelivery(c,custom);
                string newPack=custom.Key;Check(custom.Grant.Products.Length==3 && custom.Grant.Products[0]==custom.Grant.Products[2],"ordered duplicate grants");
                string[] spec=(string[])custom.Grant.Products.Clone();c.Insert(custom);c.Save();
                string[] grants=File.ReadAllText(c.Bundles.File.Path).Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                Check(grants.SequenceEqual(new[]{newPack,"252","3"}.Concat(spec.SelectMany(k=>k.Split('/')))),"server reward table");
                c=new CashCatalog(gs,client,inst);custom=c.Of(CashKind.Package).Single(r=>r.Key==newPack);
                Check(custom.Grant.Products.SequenceEqual(spec)&&custom.Client.Values[19]==string.Concat(spec.Select(g=>g.Split('/')[0]+"|"))&&
                    custom.Server.Values[5]=="12" && custom.Server.Values.Skip(6).All(v=>v=="0"),"client shopping pack and GS grant table disagree");
                string verifier=Environment.GetEnvironmentVariable("TITAN_CASH_BUNDLE_VERIFIER");
                if(!string.IsNullOrEmpty(verifier)){
                    using(var child=Process.Start(new ProcessStartInfo(verifier,"\""+Path.GetDirectoryName(c.Bundles.File.Path)+"\" "+newPack){
                        UseShellExecute=false,CreateNoWindow=true})){child.WaitForExit();Check(child.ExitCode==0,"native buy/gift of generated pack");}
                }
                CashGrant.Configure(custom,new CashRow[0]);c.Save();Check(File.ReadAllText(c.Bundles.File.Path).Trim()==newPack+"\t252\t0","disabled bundle");
                custom.Grant=null;c.Save();Check(File.ReadAllBytes(c.Bundles.File.Path).Length==0,"restore stock rule/clear file");
                var old=c.ClientPath(CashKind.Package);byte[] oldBytes=File.ReadAllBytes(old);
                var newBanner=c.New(CashKind.Banner);newBanner.BannerJpeg=File.ReadAllBytes(Path.Combine(client,banner,image));newBanner.BannerName="regression.jpg";
                CashCatalog.ClientEdit(newBanner,2,"https://example.test/images/regression.jpg",false);c.Insert(newBanner);
                c.Settings.Values[3]=50;c.Settings.Values[6]=2;c.Save();
                Check(File.Exists(c.ClientPath(CashKind.Package))&&File.ReadAllBytes(old).SequenceEqual(oldBytes),"new script version did not keep source");
                string dest=Path.GetDirectoryName(c.ClientPath(CashKind.Banner));
                foreach(string asset in new[]{image,packed})Check(File.ReadAllBytes(Path.Combine(dest,asset)).SequenceEqual(File.ReadAllBytes(Path.Combine(client,banner,asset))),"version folder lacks original image "+asset);
                Check(File.ReadAllBytes(Path.Combine(dest,"regression.OZJ")).Skip(24).SequenceEqual(File.ReadAllBytes(Path.Combine(dest,"regression.jpg"))),"packed banner image");
                c=new CashCatalog(gs,client,inst);Check(c.Settings.Version(false)=="512.2014.050","active version not persisted");
                c.Settings.Values[3]=51;string abandoned=c.ClientPath(CashKind.Category);
                bool locked=false;
                using(new FileStream(c.Servers[(int)CashKind.Product].File.Path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
                    try{c.Save();}catch(IOException){locked=true;}
                }
                Check(locked && !File.Exists(abandoned),"failed version was published");
                c.Settings.Values[3]=52;c.Save();
                Check(!File.Exists(abandoned) && File.Exists(c.ClientPath(CashKind.Category)),"revised retry published abandoned version");
                c.Remove(c.Of(CashKind.Product).Single(p=>p.Key==product.Key));bool blocked=false;try{c.Save();}catch(InvalidDataException){blocked=true;}Check(blocked,"unresolved package accepted");
                c=new CashCatalog(gs,client,inst);
                string current=c.ClientPath(CashKind.Product);byte[] preserved=File.ReadAllBytes(current);
                CashCatalog.ClientEdit(c.Of(CashKind.Product).First(p=>p.Server!=null),5,"456",true);
                File.AppendAllText(c.Servers[(int)CashKind.Product].File.Path,"\r\n// external",Encoding.ASCII);
                blocked=false;try{c.Save();}catch(IOException){blocked=true;}
                Check(blocked && File.ReadAllBytes(current).SequenceEqual(preserved),"concurrent external change overwritten");
                string blank=Path.Combine(temp,"EmptyServer"),blankClient=Path.Combine(temp,"EmptyClient");
                Copy(Path.Combine(gs,sdir,"SCF_CashShop.ini"),Path.Combine(blank,sdir,"SCF_CashShop.ini"));
                var empty=new CashCatalog(blank,blankClient,null);
                Check(empty.Dirty && !Directory.Exists(blankClient),"empty draft wrote to disk");
                var category=empty.New(CashKind.Category);empty.Insert(category);empty.Save();
                Check(File.Exists(empty.Servers[0].File.Path) && File.Exists(empty.ClientPath(CashKind.Category)),"empty tables not initialized");
                Console.WriteLine("Verified 21 categories, 136 packages, 365 client products, 361 server products, banner, visible controls on a private desktop, separate save and reload, byte-exact no-op, linked creation, version generation, reference and concurrency checks.");return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
