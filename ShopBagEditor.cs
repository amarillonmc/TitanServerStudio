using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal static class ShopBagEditor
    {
        internal static void Open(IWin32Window owner,string serverRoot,string instanceDir,string key,Action savedReload=null,bool embedded=false,Action<string> reloadKind=null,int codePage=936,bool castle=false,
            Action<StockWorkspace,string[],bool> saved=null,Action<StockWorkspace> reloadSelected=null)
        {
            bool bag=key.StartsWith("EventBag",StringComparison.OrdinalIgnoreCase);int id;
            Action<IWin32Window,int,bool> open=(window,i,create)=>{
                if(bag&&i>=40&&i<=42&&!castle)throw new InvalidOperationException(UiText.Get("此掉落袋仅在城战 GS 读取。"));
                var work=new StockWorkspace(instanceDir,bag,i,embedded,codePage,create);
                using(var editor=new StockEditorForm(work,embedded,savedReload,reloadKind,saved,reloadSelected))editor.ShowDialog(window);
            };
            if(int.TryParse(key.Substring(bag?8:4),out id)){open(owner,id,false);return;}
            using(var f=new Form{Text=bag?UiText.Get("活动掉落袋"):UiText.Get("NPC 商店"),Width=735,Height=580,StartPosition=FormStartPosition.CenterParent,MinimumSize=new Size(550,360)}){
                var list=new ListView{Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false};
                list.Columns.Add(UiText.Get("槽位"),105);list.Columns.Add(UiText.Get("文件"),275);list.Columns.Add(bag?UiText.Get("格式 / 触发"):UiText.Get("商品 / NPC"),255);
                var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=40,FlowDirection=FlowDirection.RightToLeft};
                var edit=Button(UiText.Get("编辑…"));var add=Button(bag?UiText.Get("新增掉落袋…"):UiText.Get("新增商店…"));bar.Controls.Add(edit);bar.Controls.Add(add);
                var lookup=new TextBox{Dock=DockStyle.Top};
                f.Controls.Add(list);f.Controls.Add(lookup);f.Controls.Add(bar);
                int first=bag?84:29, limit=bag?256:64;int free=-1;
                Action refresh=()=>{
                    var registry=Path.Combine(instanceDir,"StudioBindings.ini");
                    var ext=new StockIni(File.Exists(registry)?File.ReadAllBytes(registry):null,Settings.GsAnsi,true);
                    var map=Settings.ReadDataBindings(Path.Combine(instanceDir,"SCF_Connect.ini"));
                    list.BeginUpdate();list.Items.Clear();free=-1;
                    try {
                        for(int n=0;n<limit;n++){
                            if(bag&&n>=40&&n<=42&&!castle)continue;
                            string k=StockWorkspace.KeyFor(bag,n);string file,desc;
                            if(n<first){
                                string live;
                                file=embedded&&HostedContext.Bindings!=null&&HostedContext.Bindings.TryGetValue(k,out live)?live:(map.TryGetValue(k,out live)?live:"");
                                desc=bag?(StockWorkspace.BasicBag(n)?UiText.Get("基础掉落表"):UiText.Get("扩展掉落袋")):n==21?UiText.Get("Moss 随机商店"):UiText.Get("商人 ")+StockWorkspace.Npcs[n];
                            }else{
                                file=ext.Get(k,"File");if(file==""){if(free<0)free=n;continue;}
                                desc=bag?UiText.Get("击杀怪物 ")+ext.Get(k,"Monster")+UiText.Get(" · 地图 ")+ext.Get(k,"Map"):
                                    UiText.Get("商人 ")+ext.Get(k,"Npc")+UiText.Get(" · 地图 ")+ext.Get(k,"Map")+" ("+ext.Get(k,"X")+", "+ext.Get(k,"Y")+")";
                            }
                            if((k+" "+file+" "+desc).IndexOf(lookup.Text.Trim(),StringComparison.OrdinalIgnoreCase)<0)continue;
                            list.Items.Add(new ListViewItem(new[]{k,Path.GetFileName(file),desc}){Tag=n});
                        }
                        if(list.Items.Count!=0)list.Items[0].Selected=true;add.Enabled=free>=0;
                    } finally {list.EndUpdate();}
                };
                Action<bool> launch=create=>{
                    try{if(!create&&list.SelectedItems.Count==0)return;open(f,create?free:(int)list.SelectedItems[0].Tag,create);refresh();}
                    catch(Exception e){MessageBox.Show(f,e.Message,UiText.Get("打开配置"),MessageBoxButtons.OK,MessageBoxIcon.Warning);}
                };
                edit.Click+=(s,e)=>launch(false);add.Click+=(s,e)=>launch(true);list.DoubleClick+=(s,e)=>launch(false);lookup.TextChanged+=(s,e)=>refresh();
                refresh();f.ShowDialog(owner);
            }
        }
        internal static Button Button(string text){return new Button{Text=text,AutoSize=true,Height=28,Margin=new Padding(4)};}
    }

    internal sealed class StockEditorForm : Form
    {
        readonly StockWorkspace work;
        readonly bool embedded;
        readonly Action savedReload; readonly Action<string> reloadKind;
        readonly Action<StockWorkspace,string[],bool> saved;
        readonly TabControl tabs=new TabControl{Dock=DockStyle.Fill};
        readonly Dictionary<int,DataGridView> grids=new Dictionary<int,DataGridView>();
        readonly Dictionary<DataGridView,int> sections=new Dictionary<DataGridView,int>();
        readonly Label status=new Label{Dock=DockStyle.Bottom,Height=26,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
        readonly Label title=new Label{Dock=DockStyle.Top,Height=40,TextAlign=ContentAlignment.MiddleLeft};
        readonly ComboBox npc=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=176};
        readonly ComboBox monster=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=210};
        readonly TextBox filename=new TextBox{Width=170};
        readonly NumericUpDown map=Number(-1,81),x=Number(0,255),y=Number(0,255),chance=Number(0,10000);
        readonly CheckBox spawn=new CheckBox{Text=UiText.Get("缺少时新增 NPC 出生点"),AutoSize=true};
        readonly Panel canvas=new BufferedPanel{Dock=DockStyle.Fill,BackColor=Color.FromArgb(31,37,42)};
        readonly Label previewName=new Label{Dock=DockStyle.Top,Height=30,TextAlign=ContentAlignment.MiddleLeft};
        readonly Panel previewPanel=new Panel{Dock=DockStyle.Fill,Padding=new Padding(6)};
        readonly List<Tuple<Rectangle,StockRow>> layout=new List<Tuple<Rectangle,StockRow>>();
        readonly Dictionary<int,Bitmap> terrain=new Dictionary<int,Bitmap>();
        bool binding,accepted;
        const int Position=-1;
        sealed class BufferedPanel:Panel {internal BufferedPanel(){DoubleBuffered=true;}}
        sealed class Choice {internal int Id;internal string Name;public override string ToString(){return Id+"  "+Name;}}
        static NumericUpDown Number(int min,int max){return new NumericUpDown{Minimum=min,Maximum=max,Width=max>255?74:55};}
        static Label Label(string text){return new Label{Text=text,AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(7,8,2,3)};}
        internal StockEditorForm(StockWorkspace work,bool embedded,Action savedReload,Action<string> reloadKind,
            Action<StockWorkspace,string[],bool> saved=null,Action<StockWorkspace> reloadSelected=null)
        {
            this.work=work;this.embedded=embedded;this.savedReload=savedReload;this.reloadKind=reloadKind;this.saved=saved;
            Text=(work.New?UiText.Get("新增"):UiText.Get("编辑"))+(work.Bag?UiText.Get("掉落袋"):UiText.Get("商店"))+" · "+work.Key;
            Font=SystemFonts.MessageBoxFont;StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(1120,650);MinimumSize=new Size(850,540);
            var outer=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=5,ColumnCount=1,Padding=new Padding(8)};
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            foreach(int h in new[]{38,work.Custom?82:0,-1,30,42})outer.RowStyles.Add(h<0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));
            Controls.Add(outer);title.Text=work.Key+"    "+Path.GetFileName(work.PathName)+"    "+(work.Bag?"Option Reload":"Shop Reload");outer.Controls.Add(title,0,0);
            var links=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoScroll=true,WrapContents=true};
            outer.Controls.Add(links,0,1);
            if(work.Custom){
                links.Controls.Add(Label(UiText.Get("文件名")));links.Controls.Add(filename);filename.Text=work.FileName;
                if(work.Bag){
                    links.Controls.Add(Label(UiText.Get("击杀怪物")));links.Controls.Add(monster);
                    foreach(var kv in work.Monsters)monster.Items.Add(new Choice{Id=kv.Key,Name=kv.Value});
                    Choose(monster,work.Monster);links.Controls.Add(Label(UiText.Get("地图（-1 全部）")));links.Controls.Add(map);
                    links.Controls.Add(Label(UiText.Get("触发 / 万次")));links.Controls.Add(chance);chance.Value=work.Chance;
                }else{
                    map.Minimum=0;links.Controls.Add(Label(UiText.Get("商人")));links.Controls.Add(npc);
                    foreach(var actor in work.Monsters.Where(v=>StockWorkspace.IsNpc(v.Key)))npc.Items.Add(new Choice{Id=actor.Key,Name=actor.Value});
                    Choose(npc,work.Npc);links.Controls.Add(Label(UiText.Get("地图")));links.Controls.Add(map);
                    links.Controls.Add(Label("X"));links.Controls.Add(x);links.Controls.Add(Label("Y"));links.Controls.Add(y);links.Controls.Add(spawn);
                    x.Value=work.X;y.Value=work.Y;spawn.Checked=work.CreateSpawn;
                }
                map.Value=work.Map;
            }
            var middle=new SplitContainer{Dock=DockStyle.Fill,Size=new Size(1060,480),SplitterDistance=820,Panel2MinSize=165};
            middle.Panel1.Controls.Add(tabs);middle.Panel2.Controls.Add(previewPanel);previewPanel.Controls.Add(canvas);previewPanel.Controls.Add(previewName);
            outer.Controls.Add(middle,0,2);outer.Controls.Add(status,0,3);
            if(work.Bag&&!StockWorkspace.BasicBag(work.Id)){
                AddGrid(2,UiText.Get("掉落物品"));AddGrid(1,UiText.Get("活动与几率"));AddGrid(0,UiText.Get("地图条件"));
            }else if(!work.Bag&&work.Id==21){
                for(int i=0;i<5;i++)AddGrid(i,UiText.Get("候选组 ")+i+" · 13/"+(71+i));
            }else AddGrid(0,work.Bag?UiText.Get("掉落物品"):UiText.Get("商品"));
            if(!work.Bag)AddGrid(Position,UiText.Get("NPC 出生位置"));
            var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false};
            outer.Controls.Add(actions,0,4);var close=ShopBagEditor.Button(UiText.Get("关闭"));actions.Controls.Add(close);close.Click+=(s,e)=>Close();
            Button reload=null;
            if(embedded&&(saved!=null||savedReload!=null||reloadKind!=null)){reload=ShopBagEditor.Button(UiText.Get("保存并立即 Reload"));actions.Controls.Add(reload);reload.Click+=(s,e)=>Save(true);}
            if(!embedded&&reloadSelected!=null&&!work.New){
                var load=ShopBagEditor.Button(UiText.Get("Reload 已保存配置"));actions.Controls.Add(load);
                load.Click+=(s,e)=>UI.Try(this,()=>{
                    foreach(var grid in grids.Values)grid.EndEdit();ReadBinding();
                    if(work.Dirty)throw new InvalidOperationException(UiText.Get("请先保存当前修改。"));
                    reloadSelected(work);
                });
            }
            var save=ShopBagEditor.Button(UiText.Get("保存"));actions.Controls.Add(save);save.Click+=(s,e)=>Save(false);
            if(!work.Custom&&!embedded){var fork=ShopBagEditor.Button(UiText.Get("另存并改绑当前槽…"));actions.Controls.Add(fork);fork.Click+=(s,e)=>Fork();}
            tabs.SelectedIndexChanged+=(s,e)=>Preview();npc.SelectedIndexChanged+=(s,e)=>{if(npc.SelectedItem!=null){work.Npc=((Choice)npc.SelectedItem).Id;LoadGrid(Position);Preview();}};
            map.ValueChanged+=(s,e)=>Preview();x.ValueChanged+=(s,e)=>Preview();y.ValueChanged+=(s,e)=>Preview();
            canvas.Paint+=(s,e)=>PaintPreview(e.Graphics);canvas.MouseDown+=(s,e)=>CanvasClick(e.Location);
            foreach(int section in grids.Keys)LoadGrid(section);Preview();
            status.Text=work.New?UiText.Get("新配置将与注册信息一起保存。"):work.Stock.UnknownLines==0?work.PathName:UiText.Get("原文件有 ")+work.Stock.UnknownLines+UiText.Get(" 行非标准结构，将保留原字节。");
            if(work.Custom){
                string ready=status.Text;
                filename.TextChanged+=(s,e)=>{
                    string error=null;
                    try{StockWorkspace.SafeFile(filename.Text);}catch(InvalidDataException ex){error=ex.Message;}
                    save.Enabled=error==null;if(reload!=null)reload.Enabled=save.Enabled;
                    status.ForeColor=error==null?SystemColors.ControlText:Color.Firebrick;status.Text=error??ready;
                };
            }
            FormClosing+=(s,e)=>{if(accepted)return;try{ReadBinding();ActiveGrid()?.EndEdit();}catch{}
                if(work.Dirty&&MessageBox.Show(this,UiText.Get("放弃此窗口里的更改？"),Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)e.Cancel=true;};
        }
        static void Choose(ComboBox c,int id){c.SelectedItem=c.Items.Cast<Choice>().FirstOrDefault(v=>v.Id==id);}
        void AddGrid(int section,string name){
            var page=new TabPage(name);tabs.TabPages.Add(page);var grid=new DataGridView{Dock=DockStyle.Fill,AllowUserToAddRows=false,
                AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,MultiSelect=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,RowHeadersVisible=false};
            grid.RowTemplate.Height=24;var doc=section==Position?work.Spawns:work.Stock;bool products=IsProduct(section);
            var view=grid.Columns.Add("name",section==Position?UiText.Get("NPC 名称"):products?UiText.Get("物品名称"):UiText.Get("说明"));grid.Columns[view].ReadOnly=true;grid.Columns[view].FillWeight=205;
            foreach(string key in doc.Columns(section))grid.Columns.Add("v"+grid.Columns.Count,UiText.Get(key));
            foreach(DataGridViewColumn c in grid.Columns)c.SortMode=DataGridViewColumnSortMode.NotSortable;
            grids.Add(section,grid);sections.Add(grid,section);page.Controls.Add(grid);
            var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=40,WrapContents=false};
            page.Controls.Add(bar);var add=ShopBagEditor.Button(products?UiText.Get("选物品并添加…"):UiText.Get("新增行"));var del=ShopBagEditor.Button(UiText.Get("移除"));bar.Controls.Add(add);bar.Controls.Add(del);
            if(products){var change=ShopBagEditor.Button(UiText.Get("替换物品…"));bar.Controls.Add(change);change.Click+=(s,e)=>Add(section,true);}
            if(section==Position&&work.Custom){var use=ShopBagEditor.Button(UiText.Get("使用选中位置"));bar.Controls.Add(use);use.Click+=(s,e)=>UsePosition();}
            grid.CellEndEdit+=(s,e)=>{if(binding||e.RowIndex<0||e.ColumnIndex<1)return;var row=grid.Rows[e.RowIndex];var r=(StockRow)row.Tag;
                bool bound=section==Position&&IsBoundRow(r);
                r.Values[e.ColumnIndex-1]=Convert.ToString(row.Cells[e.ColumnIndex].Value);row.Cells[0].Value=Display(section,r);
                if(bound)UsePosition();Preview();};
            grid.SelectionChanged+=(s,e)=>{if(!binding)Preview();};
            add.Click+=(s,e)=>Add(section,false);del.Click+=(s,e)=>{var r=Current(section);if(r==null)return;doc.Rows.Remove(r);LoadGrid(section);Preview();};
        }
        bool IsProduct(int s){return s>=0&&(!work.Bag||StockWorkspace.BasicBag(work.Id)||s==2);}
        DataGridView ActiveGrid(){return tabs.SelectedTab==null?null:tabs.SelectedTab.Controls.OfType<DataGridView>().FirstOrDefault();}
        StockRow Current(int section){var g=grids[section];return g.CurrentRow==null?null:g.CurrentRow.Tag as StockRow;}
        string Display(int section,StockRow r){
            int g,n;GameItem item;
            if(IsProduct(section)&&int.TryParse(r.Values[0],out g)&&int.TryParse(r.Values[1],out n)&&work.Items.TryGetValue(g*512+n,out item))return item.Name;
            string name;if(section==Position&&int.TryParse(r.Values[0],out n)&&work.Monsters.TryGetValue(n,out name))return name;
            return r.Comment??"";
        }
        void LoadGrid(int section,StockRow selected=null){
            DataGridView grid;if(!grids.TryGetValue(section,out grid))return;binding=true;
            try{grid.Rows.Clear();var rows=section==Position?work.Positions():work.Stock.Rows.Where(r=>r.Section==section);
                foreach(var r in rows){int i=grid.Rows.Add(new[]{Display(section,r)}.Concat(r.Values).Cast<object>().ToArray());grid.Rows[i].Tag=r;
                    if(r==selected)grid.CurrentCell=grid.Rows[i].Cells[0];}
            }finally{binding=false;}
        }
        void Add(int section,bool replace){
            var data=section==Position?work.Spawns:work.Stock;StockRow r=replace?Current(section):null;
            if(replace&&r==null)return;
            var v=r==null?Enumerable.Repeat("0",data.Columns(section).Length).ToArray():(string[])r.Values.Clone();
            if(IsProduct(section)){
                var item=ItemPicker.Select(this,work.Items.Values,replace?v[0]+"/"+v[1]:null);
                if(item==null)return;v[0]=item.Group.ToString();v[1]=item.Number.ToString();
            }else if(section==Position)v=new[]{work.Npc.ToString(),work.Custom?map.Value.ToString():"0","0",work.Custom?x.Value.ToString():"125",work.Custom?y.Value.ToString():"125","1"};
            else if(section==1){v[0]="Event";v[6]="100";}
            else if(section==0){v[1]="1";v[3]="255";}
            if(r==null){r=new StockRow{Section=section==Position?0:section};data.Rows.Add(r);}r.Values=v;
            LoadGrid(section,r);Preview();
        }
        bool IsBoundRow(StockRow row){return work.Custom&&row.Values[0]==work.Npc.ToString()&&row.Values[1]==map.Value.ToString()&&row.Values[3]==x.Value.ToString()&&row.Values[4]==y.Value.ToString();}
        void UsePosition(){
            var row=Current(Position);if(row==null)return;var v=row.Values;int m,xx,yy;
            if(int.TryParse(v[1],out m)&&m>=0&&m<=map.Maximum&&int.TryParse(v[3],out xx)&&xx>=0&&xx<=255&&int.TryParse(v[4],out yy)&&yy>=0&&yy<=255){
                map.Value=m;x.Value=xx;y.Value=yy;spawn.Checked=false;
            }
        }
        void Fork(){
            using(var f=new Form{Text=UiText.Get("另存并改绑（重启生效）"),ClientSize=new Size(380,117),StartPosition=FormStartPosition.CenterParent}){
                var box=new TextBox{Text=work.Key+"_new.txt",Left=12,Top=35,Width=352};f.Controls.Add(new Label{Text=UiText.Get("新文件名"),Left=12,Top=10,AutoSize=true});f.Controls.Add(box);
                var ok=ShopBagEditor.Button(UiText.Get("使用此文件名"));ok.Left=230;ok.Top=72;f.Controls.Add(ok);ok.Click+=(s,e)=>{try{work.ForkName=StockWorkspace.SafeFile(box.Text);f.DialogResult=DialogResult.OK;}catch(Exception ex){MessageBox.Show(f,ex.Message);}};
                f.AcceptButton=ok;if(f.ShowDialog(this)==DialogResult.OK)status.Text=UiText.Get("保存时创建 ")+work.ForkName+UiText.Get(" 并更新启动路径，重启后生效。");
            }
        }
        void ReadBinding(){
            if(!work.Custom)return;
            work.FileName=filename.Text;work.Map=(int)map.Value;
            if(work.Bag){if(monster.SelectedItem!=null)work.Monster=((Choice)monster.SelectedItem).Id;work.Chance=(int)chance.Value;}
            else{work.Npc=((Choice)npc.SelectedItem).Id;work.X=(int)x.Value;work.Y=(int)y.Value;work.CreateSpawn=spawn.Checked;}
        }
        void Save(bool reload){
            try{
                foreach(var g in grids.Values)g.EndEdit();ReadBinding();
                if(reload&&work.ForkName!=null)throw new InvalidOperationException(UiText.Get("槽位路径在 GS 启动时读取，请保存后重启。"));
                if(reload&&saved==null&&reloadKind==null&&!work.Bag&&(work.CreateSpawn||work.Spawns.Dirty))throw new InvalidOperationException(UiText.Get("出生点更改需要怪物位置重载。请先保存，再使用 Monster Position Reload。"));
                var commands=work.Save();accepted=true;
                try{if(saved!=null)saved(work,commands,reload);
                    else if(reload){if(reloadKind!=null){foreach(string op in commands.DefaultIfEmpty(work.Bag?"Option":"Shop"))reloadKind(op);}else if(savedReload!=null)savedReload();}}
                catch(Exception ex){MessageBox.Show(this,UiText.Get("配置已保存。Reload 执行失败：")+ex.Message,Text);}
                DialogResult=DialogResult.OK;
            }catch(Exception ex){MessageBox.Show(this,ex.Message,UiText.Get("配置未保存"),MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        }
        void Preview(){if(previewPanel==null||tabs.SelectedTab==null)return;var g=ActiveGrid();if(g==null||!sections.ContainsKey(g))return;
            int s=sections[g];previewName.Text=s==Position?UiText.Get("NPC 出生位置"):!work.Bag&&work.Id!=21?UiText.Get("商品栏 8 × 15"):UiText.Get("当前配置");canvas.Invalidate();}
        Rectangle MapRect(){int n=Math.Max(1,Math.Min(canvas.ClientSize.Width-8,canvas.ClientSize.Height-40));return new Rectangle(4,12,n,n);}
        Bitmap Terrain(int id){
            Bitmap bmp;if(terrain.TryGetValue(id,out bmp))return bmp;
            try{var ini=Settings.ReadIni(Path.GetFullPath(Path.Combine(work.Instance,@"..\SCFData\SCF_Common.ini")),work.Cp.CodePage);
                var file=Settings.Value(ini,"Terrains","Map"+id.ToString("00"),"");if(file!=""){
                    bmp=MapPicker.ReadTerrain(Path.GetFullPath(Path.Combine(work.Instance,@"..\Data",file)));
                }
            }catch(IOException){}catch(InvalidDataException){}catch(UnauthorizedAccessException){}
            terrain[id]=bmp;return bmp;
        }
        void PaintPreview(Graphics gfx){
            var grid=ActiveGrid();if(grid==null||!sections.ContainsKey(grid))return;layout.Clear();int s=sections[grid];var selected=Current(s);gfx.Clear(canvas.BackColor);
            if(s==Position){
                int m; if(selected!=null&&int.TryParse(selected.Values[1],out m)){}else m=work.Custom?(int)map.Value:0;
                var rect=MapRect();var bmp=Terrain(m);if(bmp!=null)gfx.DrawImage(bmp,rect);else gfx.DrawRectangle(Pens.Gray,rect);
                foreach(var row in work.Positions().Where(r=>r.Values[1]==m.ToString())){int xx,yy;if(!int.TryParse(row.Values[3],out xx)||!int.TryParse(row.Values[4],out yy))continue;
                    int a=rect.X+xx*rect.Width/256,b=rect.Y+yy*rect.Height/256;gfx.FillEllipse(row==selected?Brushes.Gold:Brushes.LightSkyBlue,a-4,b-4,8,8);}
                gfx.DrawString(UiText.Get("地图 ")+m+UiText.Get(" · 点击定位选中行"),Font,Brushes.White,4,rect.Bottom+5);return;
            }
            if(!work.Bag&&work.Id!=21){
                int size=Math.Max(2,Math.Min((canvas.Width-8)/8,(canvas.Height-30)/15));var used=new bool[8,15];
                for(int gy=0;gy<15;gy++)for(int gx=0;gx<8;gx++)gfx.DrawRectangle(Pens.DimGray,3+gx*size,5+gy*size,size,size);
                foreach(var row in work.Stock.Rows){int g,n;GameItem it;if(!int.TryParse(row.Values[0],out g)||!int.TryParse(row.Values[1],out n)||!work.Items.TryGetValue(g*512+n,out it)||it.Width<1||it.Height<1)continue;
                    bool done=false;for(int gy=0;gy+it.Height<=15&&!done;gy++)for(int gx=0;gx+it.Width<=8&&!done;gx++){bool fits=true;for(int j=0;j<it.Height&&fits;j++)for(int k=0;k<it.Width;k++)if(used[gx+k,gy+j])fits=false;if(!fits)continue;
                        for(int j=0;j<it.Height;j++)for(int k=0;k<it.Width;k++)used[gx+k,gy+j]=true;
                        var r=new Rectangle(4+gx*size,6+gy*size,it.Width*size-2,it.Height*size-2);
                        gfx.FillRectangle(row==selected?Brushes.DarkGoldenrod:Brushes.DarkSlateGray,r);
                        TextRenderer.DrawText(gfx,it.Group+"/"+it.Number,Font,r,Color.White,TextFormatFlags.EndEllipsis|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                        layout.Add(Tuple.Create(r,row));done=true;}
                }
                return;
            }
            if(selected!=null){var t=work.Stock.Columns(s);string summary=Display(s,selected)+Environment.NewLine+Environment.NewLine+string.Join(Environment.NewLine,t.Select((k,i)=>k+"  "+selected.Values[i]));
                gfx.DrawString(summary,Font,Brushes.White,new RectangleF(8,10,Math.Max(1,canvas.Width-16),Math.Max(1,canvas.Height-20)));}
        }
        void CanvasClick(Point p){var grid=ActiveGrid();if(grid==null)return;int s=sections[grid];if(s==Position){
            var row=Current(s);var rect=MapRect();if(row==null||!rect.Contains(p))return;
            bool bound=IsBoundRow(row);row.Values[3]=((p.X-rect.X)*256/rect.Width).ToString();row.Values[4]=((p.Y-rect.Y)*256/rect.Height).ToString();LoadGrid(s,row);if(bound)UsePosition();Preview();
        }else{var hit=layout.FirstOrDefault(t=>t.Item1.Contains(p));if(hit==null)return;foreach(DataGridViewRow row in grid.Rows)if(row.Tag==hit.Item2)grid.CurrentCell=row.Cells[0];}}
        protected override void Dispose(bool disposing){if(disposing)foreach(var bmp in terrain.Values)if(bmp!=null)bmp.Dispose();base.Dispose(disposing);}
    }
}
