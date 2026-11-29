using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal static class CashShopEditor
    {
        internal static void Open(IWin32Window owner,string serverRoot,string clientRoot,Action savedReload=null,string instanceDir=null,string itemPath=null,string configId=null)
        {
            if(string.IsNullOrWhiteSpace(clientRoot)||!Directory.Exists(Path.Combine(clientRoot,"Data")))
                using(var chooser=new FolderBrowserDialog{Description=UiText.Get("选择包含 Data 文件夹的 MU 客户端根目录"),ShowNewFolderButton=false}){
                    if(chooser.ShowDialog(owner)!=DialogResult.OK)return;clientRoot=chooser.SelectedPath;
                }
            if(!Directory.Exists(Path.Combine(clientRoot,"Data")))throw new DirectoryNotFoundException(UiText.Get("所选目录中没有客户端 Data 文件夹。"));
            using(var window=new CashWindow(new CashCatalog(serverRoot,clientRoot,instanceDir,itemPath),savedReload,configId))window.ShowDialog(owner);
        }
    }

    internal static class CashUi
    {
        internal static readonly string[] Kinds={"分类","礼包","商品规格","商城横幅"};
        internal static Button Button(string title,Action action){
            var b=new Button{Text=title,AutoSize=true,MinimumSize=new Size(65,27),Margin=new Padding(2)};
            b.Click+=(s,e)=>{try{action();}catch(Exception ex){MessageBox.Show(b.FindForm(),ex.Message,UiText.Get("商城"),MessageBoxButtons.OK,MessageBoxIcon.Warning);}};return b;
        }
        internal static FlowLayoutPanel Bar(){return new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(1),Margin=Padding.Empty,AutoScroll=true,WrapContents=false};}
        internal static Label Label(string s){return new Label{Text=s,AutoSize=true,Margin=new Padding(6,7,4,0)};}
        internal static void GridStyle(DataGridView g){
            g.Dock=DockStyle.Fill;g.RowHeadersVisible=false;g.AllowUserToAddRows=false;g.AllowUserToDeleteRows=false;g.AllowUserToResizeRows=false;
            g.BackgroundColor=SystemColors.Window;g.EditMode=DataGridViewEditMode.EditOnEnter;g.SelectionMode=DataGridViewSelectionMode.CellSelect;
            g.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
        }
        internal static void Init(Form f,string title,int width,int height){
            f.Text=title;f.Font=new Font("Microsoft YaHei UI",9F);f.StartPosition=FormStartPosition.CenterParent;
            f.ClientSize=new Size(width,height);f.MinimumSize=new Size(Math.Min(810,width),Math.Min(480,height));f.ShowInTaskbar=false;
        }
    }

    internal sealed class CashWindow:Form
    {
        readonly CashCatalog catalog;readonly Action reload;
        readonly ComboBox category=new ComboBox{Width=145,DropDownStyle=ComboBoxStyle.DropDownList};
        readonly TextBox search=new TextBox{Width=180,Name="cashSearch"};
        readonly TabControl tabs=new TabControl{Dock=DockStyle.Fill,Name="cashTabs"};
        readonly ListView[] lists=new ListView[4];
        readonly Label status=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
        readonly Label cardTitle=new Label{Dock=DockStyle.Top,Height=30,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
        readonly TextBox cardText=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,BorderStyle=BorderStyle.None,BackColor=SystemColors.Window,ScrollBars=ScrollBars.Vertical};
        readonly PictureBox bannerImage=new PictureBox{Dock=DockStyle.Right,Width=190,SizeMode=PictureBoxSizeMode.Zoom,Visible=false};
        readonly ListView related=new ListView{Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,Name="cashRelated"};
        bool filling;
        CashKind Current{get{return (CashKind)Math.Max(0,tabs.SelectedIndex);}}
        CashRow Selected {get{var l=lists[(int)Current];return l.SelectedItems.Count==0?null:(CashRow)l.SelectedItems[0].Tag;}}
        internal CashWindow(CashCatalog catalog,Action reload,string configId=null)
        {
            this.catalog=catalog;this.reload=reload;CashUi.Init(this,UiText.Get("道具商城"),1080,670);
            var frame=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(9)};
            frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute,38));frame.RowStyles.Add(new RowStyle(SizeType.Absolute,38));
            frame.RowStyles.Add(new RowStyle(SizeType.Percent,100));frame.RowStyles.Add(new RowStyle(SizeType.Absolute,34));Controls.Add(frame);
            var top=CashUi.Bar();frame.Controls.Add(top,0,0);
            top.Controls.Add(CashUi.Button(UiText.Get("商城设置和版本…"),Settings));top.Controls.Add(CashUi.Button(UiText.Get("保存到两端"),()=>Save(false)));
            if(reload!=null)top.Controls.Add(CashUi.Button(UiText.Get("保存到两端并重载"),()=>Save(true)));
            top.Controls.Add(CashUi.Button(UiText.Get("核对当前文件…"),Paths));
            var filters=CashUi.Bar();filters.Controls.Add(CashUi.Label(UiText.Get("查找")));filters.Controls.Add(search);filters.Controls.Add(CashUi.Label(UiText.Get("礼包分类")));filters.Controls.Add(category);
            filters.Controls.Add(CashUi.Button(UiText.Get("新增…"),()=>Edit(null,false)));filters.Controls.Add(CashUi.Button(UiText.Get("编辑…"),()=>{if(Selected!=null)Edit(Selected,false);}));
            filters.Controls.Add(CashUi.Button(UiText.Get("复制…"),()=>{if(Selected!=null)Edit(Selected,true);}));filters.Controls.Add(CashUi.Button(UiText.Get("移除"),Remove));
            filters.Controls.Add(CashUi.Button(UiText.Get("补齐另一端"),Complete));frame.Controls.Add(filters,0,1);
            for(int i=0;i<4;i++){
                var page=new TabPage(UiText.Get(CashUi.Kinds[i]));var list=new ListView{Dock=DockStyle.Fill,View=View.Details,MultiSelect=false,FullRowSelect=true,HideSelection=false,Name="cashRows"+i};
                foreach(var col in new[]{UiText.Get("编号"),UiText.Get("名称"),UiText.Get("关联 / 规格"),UiText.Get("价格"),UiText.Get("来源")})list.Columns.Add(col);
                int[] widths={110,250,340,80,110};for(int j=0;j<widths.Length;j++)list.Columns[j].Width=widths[j];
                lists[i]=list;page.Controls.Add(list);tabs.TabPages.Add(page);
                list.DoubleClick+=(s,e)=>{if(Selected!=null)Edit(Selected,false);};
                list.SelectedIndexChanged+=(s,e)=>{if(!filling && list==lists[(int)Current])ShowPreview();};
                list.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter && Selected!=null){Edit(Selected,false);e.SuppressKeyPress=true;}};
            }
            var central=new SplitContainer{Dock=DockStyle.Fill,Orientation=Orientation.Horizontal,Size=new Size(1020,525),FixedPanel=FixedPanel.Panel2,Panel1MinSize=95,Panel2MinSize=92,SplitterDistance=358};
            central.Panel1.Controls.Add(tabs);
            var card=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,BackColor=SystemColors.Window,Padding=new Padding(9)};
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,53));card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,47));
            var detail=new Panel{Dock=DockStyle.Fill};cardTitle.Font=new Font(Font,FontStyle.Bold);detail.Controls.Add(cardText);detail.Controls.Add(bannerImage);detail.Controls.Add(cardTitle);card.Controls.Add(detail,0,0);
            related.Columns.Add(UiText.Get("关联条目"),200);related.Columns.Add(UiText.Get("规格 / 排序"),105);related.Columns.Add(UiText.Get("价格"),72);
            related.DoubleClick+=(s,e)=>{
                if(related.SelectedItems.Count==0)return;
                var target=related.SelectedItems[0].Tag as CashRow;
                if(target==null)return;
                search.Clear();category.SelectedIndex=0;tabs.SelectedIndex=(int)target.Kind;RefreshRows(target);
            };
            card.Controls.Add(related,1,0);central.Panel2.Controls.Add(card);
            frame.Controls.Add(central,0,2);frame.Controls.Add(status,0,3);
            search.TextChanged+=(s,e)=>RefreshRows(null);category.SelectedIndexChanged+=(s,e)=>{if(!filling)RefreshRows(null);};
            tabs.SelectedIndexChanged+=(s,e)=>RefreshRows(null);
            KeyPreview=true;KeyDown+=(s,e)=>{if(e.Control && e.KeyCode==Keys.S){Save(false);e.SuppressKeyPress=true;}};
            FormClosing+=(s,e)=>{
                if(!catalog.Dirty)return;
                var result=MessageBox.Show(this,UiText.Get("商城有待保存的修改。关闭前保存到两端？"),UiText.Get("道具商城"),MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
                if(result==DialogResult.Cancel || result==DialogResult.Yes && !Save(false))e.Cancel=true;
            };
            Shown+=(s,e)=>{
                string file=Path.GetFileName(configId??"").ToLowerInvariant();
                tabs.SelectedIndex=file.EndsWith("_product.txt")?2:file.EndsWith("_package.txt")||file.EndsWith("_bundle.txt")?1:0;
                FillCategories();RefreshRows(null);
                if(file.EndsWith("cashshop.ini"))BeginInvoke(new Action(Settings));
            };
        }
        void FillCategories(){
            filling=true;string prev=category.SelectedItem as string;
            category.Items.Clear();category.Items.Add(UiText.Get("全部分类"));
            foreach(var r in catalog.Of(CashKind.Category))category.Items.Add(r.Key+"  "+r.Title);
            category.SelectedIndex=Math.Max(0,prev==null?0:category.Items.IndexOf(prev));filling=false;
        }
        void RefreshRows(CashRow select)
        {
            if(filling||tabs.SelectedIndex<0)return;
            var k=Current;var list=lists[(int)k];if(list==null)return;
            category.Enabled=k==CashKind.Package;
            string filter=category.SelectedIndex>0?((string)category.SelectedItem).Split(' ')[0]:null;
            string find=search.Text.Trim();list.BeginUpdate();
            try{
                list.Items.Clear();
                foreach(var r in catalog.Of(k))
                {
                    var c=r.Client==null?null:r.Client.Values;var s=r.Server==null?null:r.Server.Values;
                    if(k==CashKind.Package&&filter!=null && (c??s)[0]!=filter)continue;
                    string info="",price="";
                    if(k==CashKind.Category)info=c==null?"":(c[6]=="1"?UiText.Get("顶层分类"):UiText.Get("父分类 ")+c[4])+UiText.Get("    排序 ")+c[5];
                    else if(k==CashKind.Package){info=UiText.Get("分类 ")+(c??s)[0]+UiText.Get("    商品组 ")+(c==null?s[3]:c[19])+UiText.Get("    物品 ")+(c==null?s[4]:c[20]);price=c==null?s[5]:c[5];}
                    else if(k==CashKind.Product){info=(c==null?"":c[2]+"  "+c[3]+" "+c[4])+UiText.Get("    物品 ")+(c==null?s[3]:c[13]);price=c==null?s[2]:c[5];}
                    else info=c[2];
                    if(find.Length>0 && string.Join(" ",new[]{r.Key,r.Title,info,s!=null?s[s.Length-1]:""}).IndexOf(find,StringComparison.OrdinalIgnoreCase)<0)continue;
                    var row=new ListViewItem(new[]{r.Key,r.Title,info,price,c==null?UiText.Get("仅服务端"):s==null?UiText.Get("仅客户端"):UiText.Get("双端")}){Tag=r};list.Items.Add(row);
                    if(r==select){row.Selected=true;row.Focused=true;row.EnsureVisible();}
                }
            }finally{list.EndUpdate();}
            if(list.SelectedItems.Count==0&&list.Items.Count>0)list.Items[0].Selected=true;
            ShowPreview();
            Text=UiText.Get("道具商城  ·  ")+catalog.Settings.Version(false)+(catalog.Dirty?"  *":"");
            status.Text=list.Items.Count+UiText.Get(" 条")+(catalog.Dirty?UiText.Get("    有待保存的修改"):"")+"    "+Activation();
        }
        void ShowPreview()
        {
            var r=Selected;related.BeginUpdate();
            try{
                related.Items.Clear();cardTitle.Text="";cardText.Clear();ClearImage();if(r==null)return;
                var c=r.Client==null?null:r.Client.Values;
                var s=r.Server==null?null:r.Server.Values;
                cardTitle.Text=r.Title+"     #"+r.Key;
                IEnumerable<CashRow> links=Enumerable.Empty<CashRow>();
                if(r.Kind==CashKind.Package){
                    if(c!=null){
                        cardTitle.Text+="     "+c[5]+" "+c[14];
                        cardText.Text=c[6].Replace("#",Environment.NewLine);
                        var order=c[19].Split(new[]{'|'},StringSplitOptions.RemoveEmptyEntries);
                        var groups=new HashSet<string>(order);
                        var variants=new HashSet<string>(c[23].Split(new[]{'|'},StringSplitOptions.RemoveEmptyEntries));
                        links=catalog.Of(CashKind.Product).Where(p=>p.Client!=null && groups.Contains(p.Client.Values[0])
                            && (p.Client.Values[0]!=order.FirstOrDefault() || variants.Count==0 || variants.Contains(p.Client.Values[6])))
                            .OrderBy(p=>Array.IndexOf(order,p.Client.Values[0]));
                        int item,id;
                        if(r.Grant!=null){
                            cardText.AppendText(Environment.NewLine+UiText.Get("实际发放 ")+r.Grant.Products.Length+UiText.Get(" 件 · 新版 GS"));
                            var products=catalog.Of(CashKind.Product).Where(p=>p.Server!=null).ToDictionary(CashGrant.Identity);
                            links=r.Grant.Products.Where(products.ContainsKey).Select(key=>products[key]);
                        }else if(order.Length>1 || int.TryParse(c[20],out item) && int.TryParse(c[2],out id) &&
                            ((item>=14*512+134 && item<=14*512+139) || item==13*512+124 && id>=144 && id<=146))
                            cardText.AppendText(Environment.NewLine+UiText.Get("沿用原 GS 发放规则。可在“礼包发放清单”设置具体商品。"));
                    }
                }else if(r.Kind==CashKind.Product){
                    if(c!=null)cardText.Text=c[2]+"    "+c[3]+" "+c[4]+Environment.NewLine+UiText.Get("售价 ")+c[5]+UiText.Get("     物品 #")+c[13];
                    if(s!=null)cardText.AppendText(Environment.NewLine+UiText.Get("服务端发放    时长 ")+s[4]+UiText.Get(" 秒    比率 ")+s[5]+UiText.Get("    数量 ")+s[6]);
                    string group=(c??s)[0];links=catalog.Of(CashKind.Package).Where(p=>p.Client!=null && p.Client.Values[19].Split('|').Contains(group));
                }else if(r.Kind==CashKind.Category){
                    links=catalog.Of(CashKind.Category).Where(p=>p!=r&&p.Client!=null&&p.Client.Values[4]==r.Key)
                        .Concat(catalog.Of(CashKind.Package).Where(p=>(p.Client??p.Server).Values[0]==r.Key));
                    cardText.Text=c==null?UiText.Get("仅服务端分类"):c[6]=="1"?UiText.Get("顶层商城分类"):UiText.Get("父分类    #")+c[4];
                }else if(c!=null){
                    cardText.Text=c[5]+" — "+c[6]+Environment.NewLine+c[2]+Environment.NewLine+c[7];
                    try{
                        byte[] data=catalog.BannerPreview(r);
                        if(data!=null)using(var stream=new MemoryStream(data))using(var img=Image.FromStream(stream)){
                            bannerImage.Image=new Bitmap(img);bannerImage.Visible=true;
                        }
                    }catch(Exception ex) when(ex is ArgumentException || ex is OutOfMemoryException || ex is IOException){
                        cardText.AppendText(Environment.NewLine+UiText.Get("本地横幅图片无法预览。"));
                    }
                }
                foreach(var l in links){
                    var v=l.Client==null?null:l.Client.Values;
                    string mode=v==null?"":l.Kind==CashKind.Product?v[3]+" "+v[4]:l.Kind==CashKind.Package?v[1]:UiText.Get("分类");
                    string price=v!=null && l.Kind!=CashKind.Category?v[5]:"";
                    related.Items.Add(new ListViewItem(new[]{l.Title,mode,price}){Tag=l});
                }
            }finally{related.EndUpdate();}
        }
        void ClearImage(){var old=bannerImage.Image;bannerImage.Image=null;bannerImage.Visible=false;if(old!=null)old.Dispose();}
        protected override void Dispose(bool disposing){if(disposing)ClearImage();base.Dispose(disposing);}
        void Edit(CashRow original,bool clone)
        {
            try{
                bool adding=original==null||clone;
                var draft=adding?catalog.New(Current,original):new CashRow{Kind=Current,Client=Copy(original.Client),Server=Copy(original.Server),Grant=original.Grant==null?null:original.Grant.Copy()};
                using(var f=new CashRecordEditor(catalog,draft)){if(f.ShowDialog(this)!=DialogResult.OK)return;}
                if(adding)catalog.Insert(draft);
                else{
                    bool changed=(original.Client!=null && !original.Client.Values.SequenceEqual(draft.Client.Values))||
                        (original.Server!=null && !original.Server.Values.SequenceEqual(draft.Server.Values))||!CashGrant.Equal(original.Grant,draft.Grant);
                    original.Grant=draft.Grant;
                    catalog.ApplyBanner(draft);if(original.Client!=null)original.Client.Values=draft.Client.Values;
                    if(original.Server!=null)original.Server.Values=draft.Server.Values;catalog.Dirty|=changed;
                }
                FillCategories();RefreshRows(adding?draft:original);
            }catch(Exception ex){MessageBox.Show(this,ex.Message,UiText.Get("商城"));}
        }
        static CashLine Copy(CashLine x){return x==null?null:new CashLine{Values=(string[])x.Values.Clone()};}
        void Complete(){var r=Selected;if(r==null||r.Kind==CashKind.Banner||r.Server!=null&&r.Client!=null)return;catalog.Complete(r);RefreshRows(r);}
        void Remove(){var r=Selected;if(r==null)return;if(MessageBox.Show(this,UiText.Get("从当前商城草稿移除 ")+r.Title+UiText.Get("？"),UiText.Get("移除"),MessageBoxButtons.OKCancel)!=DialogResult.OK)return;catalog.Remove(r);FillCategories();RefreshRows(null);}
        bool Save(bool requestReload)
        {
            try{catalog.Save();RefreshRows(null);status.Text=UiText.Get("已保存到指定的客户端、服务端目录。");
                if(requestReload){reload();status.Text+=UiText.Get(" 已请求本 GS 重载。");}status.Text+=" "+Activation();return true;}
            catch(Exception ex){MessageBox.Show(this,ex.Message,UiText.Get("商城"),MessageBoxButtons.OK,MessageBoxIcon.Warning);return false;}
        }
        string Activation()
        {
            return catalog.Settings.Values[0]==1 ? UiText.Get("商城开启 · 新版 GS 重载商城及礼包发放清单。客户端部署文件并重新进入角色读取版本。")
                : UiText.Get("商城关闭 · GS 重载读取设置，跳过商城数据表。");
        }
        void Settings(){
            using(var f=new Form()){
                CashUi.Init(f,UiText.Get("商城设置和版本"),630,525);
                var frame=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=CashSettings.Keys.Length+2,Padding=new Padding(12),AutoScroll=true};
                frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,55));frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,45));f.Controls.Add(frame);
                var inputs=new NumericUpDown[CashSettings.Keys.Length];
                for(int i=0;i<inputs.Length;i++){
                    int max=i>=1&&i<=6?65535:i==8||i==10?100:1;
                    inputs[i]=new NumericUpDown{Maximum=max,Minimum=0,Value=Math.Max(0,Math.Min(max,catalog.Settings.Values[i])),Dock=DockStyle.Fill};
                    frame.Controls.Add(CashUi.Label(UiText.Get(CashSettings.Labels[i])),0,i);frame.Controls.Add(inputs[i],1,i);
                }
                var note=CashUi.Label(UiText.Get("版本号用于客户端文件夹。请将生成的文件部署到玩家客户端，重新进入角色时接收版本号。"));
                frame.Controls.Add(note,0,inputs.Length);frame.SetColumnSpan(note,2);
                var yes=CashUi.Button(UiText.Get("应用"),()=>f.DialogResult=DialogResult.OK);frame.Controls.Add(yes,1,inputs.Length+1);
                if(f.ShowDialog(this)!=DialogResult.OK)return;
                for(int i=0;i<inputs.Length;i++){int n=(int)inputs[i].Value;if(catalog.Settings.Values[i]!=n){catalog.Settings.Values[i]=n;catalog.Dirty=true;}}
                RefreshRows(null);
            }
        }
        void Paths(){
            string text=string.Join(Environment.NewLine,new[]{catalog.Settings.File.Path,catalog.Bundles.File.Path}.Concat(catalog.Servers.Select(t=>t.File.Path))
                .Concat(Enum.GetValues(typeof(CashKind)).Cast<CashKind>().Select(k=>catalog.ClientPath(k))));
            MessageBox.Show(this,text,UiText.Get("商城使用的文件"));
        }
    }

    internal sealed class CashRecordEditor:Form
    {
        readonly CashCatalog catalog;readonly CashRow row;
        readonly CheckBox names=new CheckBox{Text=UiText.Get("联动双端名称"),AutoSize=true,Checked=true,Margin=new Padding(8,7,6,0)};
        readonly TabControl tabs=new TabControl{Dock=DockStyle.Fill};
        readonly DataGridView[] fields=new DataGridView[2];
        bool updating;
        internal CashRecordEditor(CashCatalog catalog,CashRow row)
        {
            this.catalog=catalog;this.row=row;CashUi.Init(this,UiText.Get(CashUi.Kinds[(int)row.Kind])+"  ·  "+row.Title,835,640);
            var frame=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=3,ColumnCount=1,Padding=new Padding(8)};
            frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));frame.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
            frame.RowStyles.Add(new RowStyle(SizeType.Percent,100));frame.RowStyles.Add(new RowStyle(SizeType.Absolute,40));Controls.Add(frame);
            var bar=CashUi.Bar();frame.Controls.Add(bar,0,0);bar.Controls.Add(names);
            if(row.Kind==CashKind.Package||row.Kind==CashKind.Product)bar.Controls.Add(CashUi.Button(UiText.Get("选择物品…"),PickItem));
            if(row.Kind==CashKind.Package){bar.Controls.Add(CashUi.Button(UiText.Get("选择分类…"),PickCategory));bar.Controls.Add(CashUi.Button(UiText.Get("选择商品规格…"),PickProducts));
                if(row.Client!=null && row.Server!=null)bar.Controls.Add(CashUi.Button(UiText.Get("礼包发放清单…"),PickGroupList));bar.Controls.Add(CashUi.Button(UiText.Get("币种…"),PickCurrency));}
            if(row.Kind==CashKind.Category && row.Client!=null)bar.Controls.Add(CashUi.Button(UiText.Get("选择父分类…"),PickCategory));
            if(row.Kind==CashKind.Product)bar.Controls.Add(CashUi.Button(UiText.Get("规格类型…"),PickType));
            if(row.Kind==CashKind.Banner)bar.Controls.Add(CashUi.Button(UiText.Get("导入横幅 JPG…"),PickBanner));
            AddPage(true);AddPage(false);frame.Controls.Add(tabs,0,1);
            var footer=CashUi.Bar();footer.FlowDirection=FlowDirection.RightToLeft;
            var cancel=CashUi.Button(UiText.Get("取消"),()=>DialogResult=DialogResult.Cancel);CancelButton=cancel;footer.Controls.Add(cancel);
            footer.Controls.Add(CashUi.Button(UiText.Get("应用到草稿"),()=>{foreach(var g in fields)if(g!=null&&!g.EndEdit())return;DialogResult=DialogResult.OK;}));frame.Controls.Add(footer,0,2);
            Fill();
        }
        void AddPage(bool c)
        {
            if((c?row.Client:row.Server)==null)return;
            int side=c?0:1;var grid=new DataGridView{Name=c?"cashClientFields":"cashServerFields"};CashUi.GridStyle(grid);fields[side]=grid;
            string[] labels=(c?CashCatalog.ClientLabels:CashCatalog.ServerLabels)[(int)row.Kind];
            grid.Columns.Add("field",UiText.Get("字段"));grid.Columns.Add("value",UiText.Get("值"));grid.Columns[0].FillWeight=46;grid.Columns[0].ReadOnly=true;
            foreach(string title in labels)grid.Rows.Add(UiText.Get(title),"");
            grid.CellValidating+=(s,e)=>{
                if(updating||e.RowIndex<0||e.ColumnIndex!=1)return;
                string value=Convert.ToString(e.FormattedValue)??"";
                var cvalues=row.Client==null?null:(string[])row.Client.Values.Clone();var svalues=row.Server==null?null:(string[])row.Server.Values.Clone();
                try{
                    if(c)CashCatalog.ClientEdit(row,e.RowIndex,value,names.Checked);else CashCatalog.ServerEdit(row,e.RowIndex,value,names.Checked);
                    if(IsHandleCreated)BeginInvoke(new Action(()=>{if(!IsDisposed)Fill();}));
                }catch(Exception ex){
                    if(cvalues!=null)row.Client.Values=cvalues;if(svalues!=null)row.Server.Values=svalues;e.Cancel=true;
                    MessageBox.Show(this,ex.Message,UiText.Get("商城字段"));
                }
            };
            var page=new TabPage(c?UiText.Get("客户端展示与关联"):UiText.Get("服务端售价与发放"));page.Controls.Add(grid);tabs.TabPages.Add(page);
        }
        void Fill()
        {
            updating=true;
            try{for(int i=0;i<2;i++){
                var g=fields[i];if(g==null)continue;var v=(i==0?row.Client:row.Server).Values;
                for(int j=0;j<v.Length;j++){var cell=g[1,j];if(g.CurrentCell==cell&&cell.IsInEditMode)continue;if(!Equals(cell.Value,v[j]))cell.Value=v[j];}
            }}finally{updating=false;}
        }
        void PickCategory()
        {
            var options=catalog.Of(CashKind.Category).Where(r=>row.Kind!=CashKind.Category||r.Key!=row.Key).Select(r=>new Choice{Text=r.Key+"   "+r.Title,Value=r.Key});
            var pick=Choices(UiText.Get("选择分类"),options,false);if(pick==null)return;
            if(row.Kind==CashKind.Category){CashCatalog.ClientEdit(row,4,pick[0],false);CashCatalog.ClientEdit(row,6,"0",false);}
            else if(row.Client!=null)CashCatalog.ClientEdit(row,0,pick[0],false);else CashCatalog.ServerEdit(row,0,pick[0],false);
            Fill();
        }
        void PickBanner()
        {
            using(var pick=new OpenFileDialog{Title=UiText.Get("选择横幅图片"),Filter=UiText.Get("JPEG 图片 (*.jpg;*.jpeg)|*.jpg;*.jpeg")}){
                if(pick.ShowDialog(this)!=DialogResult.OK)return;
                byte[] data=File.ReadAllBytes(pick.FileName);
                if(data.Length<24 || data[0]!=0xff || data[1]!=0xd8)throw new InvalidDataException(UiText.Get("请选择 JPEG 横幅图片。"));
                using(var stream=new MemoryStream(data))using(var img=Image.FromStream(stream,true,true)){
                    if(img.Width<=0||img.Height<=0)throw new InvalidDataException(UiText.Get("图片尺寸无效。"));
                }
                string filename=Path.GetFileName(pick.FileName);
                if(filename.Contains("@")||filename.Contains("#"))throw new InvalidDataException(UiText.Get("横幅文件名不能包含 @ 或 #。"));
                string source=row.Client.Values[2];Uri old;
                string reference=Uri.TryCreate(source,UriKind.Absolute,out old)&&(old.Scheme=="https"||old.Scheme=="http")
                    ?new Uri(old,Uri.EscapeDataString(filename)).AbsoluteUri:filename;
                row.BannerJpeg=data;row.BannerName=filename;CashCatalog.ClientEdit(row,2,reference,false);Fill();
            }
        }
        void PickType()
        {
            if(row.Client==null)throw new InvalidOperationException(UiText.Get("请先补齐客户端记录。"));
            var opts=new[]{new Choice{Text=UiText.Get("数量  Quantity"),Value="Quantity"},new Choice{Text=UiText.Get("时长（秒） Duration"),Value="Duration"},new Choice{Text=UiText.Get("比率  Rate"),Value="Rate"}};
            var p=Choices(UiText.Get("选择规格类型"),opts,false);if(p==null)return;CashCatalog.ClientEdit(row,2,p[0],false);Fill();
        }
        void PickCurrency(){
            if(row.Client==null)throw new InvalidOperationException(UiText.Get("请先补齐客户端记录。"));
            var examples=catalog.Of(CashKind.Package).Where(r=>r.Client!=null).Select(r=>r.Client.Values)
                .GroupBy(c=>c[21]).Select(g=>g.First()).ToList();
            var p=Choices(UiText.Get("选择客户端已有的支付方式"),examples.Select(c=>new Choice{Text=c[14]+"   #"+c[21],Value=c[21]}),false);if(p==null)return;
            var source=examples.First(c=>c[21]==p[0]);foreach(int i in new[]{9,14,15,21,25})CashCatalog.ClientEdit(row,i,source[i],false);Fill();
        }
        void PickProducts()
        {
            var products=catalog.Of(CashKind.Product).Where(r=>r.Server!=null && r.Client!=null).ToList();
            var opts=products.Select(r=>new Choice{Text=r.Key+"    "+r.Title+"    "+r.Client.Values[3]+" "+r.Client.Values[4]+UiText.Get("   售价 ")+r.Client.Values[5],Value=r.Key});
            var p=Choices(UiText.Get("选择同一商品组的购买规格（最多 4 项）"),opts,true);if(p==null)return;
            var found=p.Select(key=>products.First(r=>r.Key==key)).ToList();
            var first=found[0].Server.Values;
            if(found.Count>4||found.Any(r=>r.Server.Values[0]!=first[0]||r.Server.Values[3]!=first[3]))
                throw new InvalidOperationException(UiText.Get("同一礼包的购买规格须属于同一商品组和物品，最多四种。"));
            if(row.Client!=null){
                var others=row.Client.Values[19].Split(new[]{'|'},StringSplitOptions.RemoveEmptyEntries).Skip(1).Where(g=>g!=first[0]);
                CashCatalog.ClientEdit(row,19,string.Join("|",new[]{first[0]}.Concat(others))+"|",false);CashCatalog.ClientEdit(row,20,first[3],false);
                CashCatalog.ClientEdit(row,23,string.Concat(found.Select(r=>r.Server.Values[1]+"|")),false);
                CashCatalog.ClientEdit(row,5,first[2],false);
            }else{
                CashCatalog.ServerEdit(row,3,first[0],false);CashCatalog.ServerEdit(row,4,first[3],false);CashCatalog.ServerEdit(row,5,first[2],false);
                for(int i=0;i<4;i++)CashCatalog.ServerEdit(row,i+6,i<found.Count?found[i].Server.Values[1]:"0",false);
            }
            Fill();
        }
        void PickGroupList()
        {
            var products=catalog.Of(CashKind.Product).Where(p=>p.Client!=null && p.Server!=null && CashCatalog.SupportedProduct(p.Client.Values)).ToDictionary(CashGrant.Identity);
            var all=products.Select(kv=>new Choice{Value=kv.Key,Text=kv.Value.Title+"   "+kv.Value.Client.Values[3]+" "+kv.Value.Client.Values[4]+"    "+kv.Key}).ToList();
            var ids=row.Grant==null?new string[0]:row.Grant.Products;
            using(var f=new Form()){
                CashUi.Init(f,UiText.Get("礼包实际发放清单"),850,460);
                var frame=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(8),ColumnCount=2,RowCount=4};
                frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
                foreach(int h in new[]{35,0,40,40})frame.RowStyles.Add(h==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));
                f.Controls.Add(frame);var search=new TextBox{Width=160};var bar=CashUi.Bar();bar.Controls.Add(CashUi.Label(UiText.Get("查找商品组")));bar.Controls.Add(search);
                frame.Controls.Add(bar,0,0);frame.Controls.Add(CashUi.Label(UiText.Get("每行占一个仓库格，可重复加入同一规格")),1,0);
                var available=new ListBox{Dock=DockStyle.Fill,Name="grantCatalog"};var chosen=new ListBox{Dock=DockStyle.Fill,Name="grantSelection"};
                frame.Controls.Add(available,0,1);frame.Controls.Add(chosen,1,1);
                foreach(var id in ids)chosen.Items.Add(all.FirstOrDefault(v=>v.Value==id)??new Choice{Value=id,Text=id+UiText.Get("   缺少规格")});
                Action filter=()=>{available.Items.Clear();available.Items.AddRange(all.Where(v=>v.Text.IndexOf(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0).Cast<object>().ToArray());};
                search.TextChanged+=(s,e)=>filter();filter();
                Action add=()=>{var item=available.SelectedItem as Choice;if(item!=null&&chosen.Items.Count<45)chosen.SelectedIndex=chosen.Items.Add(item);};
                var left=CashUi.Bar();left.Controls.Add(CashUi.Button(UiText.Get("加入组合 →"),add));available.DoubleClick+=(s,e)=>add();frame.Controls.Add(left,0,2);
                var right=CashUi.Bar();frame.Controls.Add(right,1,2);
                Action<int> move=offset=>{
                    int i=chosen.SelectedIndex,j=i+offset;if(i<0||j<0||j>=chosen.Items.Count)return;
                    var item=chosen.Items[i];chosen.Items.RemoveAt(i);chosen.Items.Insert(j,item);chosen.SelectedIndex=j;
                };
                right.Controls.Add(CashUi.Button(UiText.Get("上移"),()=>move(-1)));right.Controls.Add(CashUi.Button(UiText.Get("下移"),()=>move(1)));
                right.Controls.Add(CashUi.Button(UiText.Get("移除"),()=>{int i=chosen.SelectedIndex;if(i>=0)chosen.Items.RemoveAt(i);}));
                var footer=CashUi.Bar();frame.Controls.Add(footer,0,3);frame.SetColumnSpan(footer,2);
                bool original=false;
                footer.Controls.Add(CashUi.Label(row.Grant==null?UiText.Get("当前沿用原 GS 规则"):UiText.Get("当前使用自定义清单")));
                footer.Controls.Add(CashUi.Button(UiText.Get("沿用原规则"),()=>{original=true;f.DialogResult=DialogResult.OK;}));
                footer.Controls.Add(CashUi.Button(UiText.Get("应用购买及赠送清单"),()=>{
                    if(chosen.Items.Count==0 && MessageBox.Show(f,UiText.Get("应用空发放清单会暂停此礼包的购买和赠送，确定？"),UiText.Get("空礼包"),MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                    f.DialogResult=DialogResult.OK;
                }));
                if(f.ShowDialog(this)!=DialogResult.OK)return;
                if(original)row.Grant=null;
                else CashGrant.Configure(row,chosen.Items.Cast<Choice>().Select(c=>products[c.Value]));
                Fill();
            }
        }
        void PickItem()
        {
            var opts=new List<Choice>();
            string file=catalog.ItemPath;
            if(string.IsNullOrWhiteSpace(file)){
                string iniPath=Path.Combine(catalog.Instance,"SCF_Connect.ini");
                var ini=new CashText(iniPath,File.ReadAllBytes(iniPath)).Content;
                var pathMatch=Regex.Match(ini,@"(?mi)^\s*Data01\s*=\s*([^;\r\n]+)");
                if(!pathMatch.Success)throw new InvalidDataException(UiText.Get("SCF_Connect.ini 缺少 Data01 物品路径。"));
                file=Path.GetFullPath(Path.Combine(catalog.Instance,pathMatch.Groups[1].Value.Trim()));
            }
            int group=-1;
            foreach(string raw in new CashText(file,File.ReadAllBytes(file)).Content.Split('\n'))
            {
                string line=raw.Trim();if(line.StartsWith("//")||line.Length==0)continue;
                int number;if(int.TryParse(line,out number)){group=number;continue;}if(line.StartsWith("end")){group=-1;continue;}
                var m=Regex.Match(line,"^(\\d+)\\s+[^\\\"]*\\\"([^\\\"]*)\\\"");
                if(!m.Success||group<0||group>15||!int.TryParse(m.Groups[1].Value,out number)||number>=512)continue;
                string id=(group*512+number).ToString();
                opts.Add(new Choice{Text=group+"/"+number+"     "+m.Groups[2].Value+"      #"+id,Value=id});
            }
            var picked=Choices(UiText.Get("从服务端物品表选择"),opts,false);if(picked==null)return;
            if(row.Client!=null)CashCatalog.ClientEdit(row,row.Kind==CashKind.Package?20:13,picked[0],false);
            else CashCatalog.ServerEdit(row,row.Kind==CashKind.Package?4:3,picked[0],false);
            Fill();
        }
        internal sealed class Choice {internal string Value,Text; public override string ToString(){return Text;}}
        string[] Choices(string title,IEnumerable<Choice> choices,bool many)
        {
            var all=choices.ToArray();
            using(var f=new Form()){
                CashUi.Init(f,title,640,470);
                var panel=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=3,ColumnCount=1,Padding=new Padding(8)};
                panel.RowStyles.Add(new RowStyle(SizeType.Absolute,36));panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));panel.RowStyles.Add(new RowStyle(SizeType.Absolute,40));panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));f.Controls.Add(panel);
                var top=CashUi.Bar();top.Controls.Add(CashUi.Label(UiText.Get("名称或编号")));var query=new TextBox{Width=280};top.Controls.Add(query);panel.Controls.Add(top,0,0);
                var list=new ListBox{Dock=DockStyle.Fill,SelectionMode=many?SelectionMode.MultiExtended:SelectionMode.One};panel.Controls.Add(list,0,1);
                Action filter=()=>{list.BeginUpdate();try{list.Items.Clear();list.Items.AddRange(all.Where(v=>v.Text.IndexOf(query.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0).Cast<object>().ToArray());}finally{list.EndUpdate();}};
                query.TextChanged+=(s,e)=>filter();filter();
                Action done=()=>{if(list.SelectedItems.Count>0)f.DialogResult=DialogResult.OK;};
                var footer=CashUi.Bar();if(many)footer.Controls.Add(CashUi.Label(UiText.Get("Ctrl / Shift 可多选")));var ok=CashUi.Button(UiText.Get("选取"),done);footer.Controls.Add(ok);panel.Controls.Add(footer,0,2);
                f.AcceptButton=ok;list.DoubleClick+=(s,e)=>done();
                return f.ShowDialog(this)==DialogResult.OK?list.SelectedItems.Cast<Choice>().Select(x=>x.Value).ToArray():null;
            }
        }
    }
}
