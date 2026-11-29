using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal interface IEditor
    {
        bool Dirty {get;}
        void Finish();
        void RefreshLanguage();
        int[] Routes();
        void Save();
    }
    internal sealed class EditorPosition
    {
        internal string Section,Search;
        internal int Group,Format,Row,Column;
        internal void Locate(DataGridView grid){
            if(Row>=0&&Row<grid.Rows.Count&&Column>=0&&Column<grid.Columns.Count)grid.CurrentCell=grid.Rows[Row].Cells[Column];
        }
    }
    internal interface ISectionNavigation
    {
        EditorPosition CapturePosition();
        void RestoreSelection(EditorPosition position);
    }
    internal static class TableColumns
    {
        static readonly Dictionary<string,string[]> schemas=Load();
        static Dictionary<string,string[]> Load(){
            var d=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
            var s=typeof(TableColumns).Assembly.GetManifestResourceStream("Catalog.Schema.tsv");
            if(s!=null)using(var r=new StreamReader(s)){
                string line;while((line=r.ReadLine())!=null){var a=line.TrimEnd().Split('\t');if(a.Length==3)d[a[0]+"#"+a[1]]=a[2].Split('|');}
            }
            return d;
        }
        internal static string[] For(ConfigFile f,string section,int count,IEnumerable<Record> sample)
        {
            if(f.Kind=="message")return new[]{UiText.Get("消息组"),UiText.Get("消息号"),UiText.Get("消息文本")};
            if(f.Id=="CSList")return new[]{UiText.Get("组号"),UiText.Get("子服号"),UiText.Get("地址"),UiText.Get("端口"),UiText.Get("可见性")};
            if(f.Id=="CSBlock"||f.Id=="LinkAllow"||f.Id.EndsWith("BlackList.dat")||f.Id.EndsWith("/Iplist.dat"))return new[]{UiText.Get("地址")};
            if(f.Id=="Data46")return new[]{UiText.Get("认证索引")};
            if(f.Id=="Data38")return new[]{UiText.Get("会员账号")};
            if(f.Id=="CloseList")return new[]{UiText.Get("账号")};
            string key=(Regex.IsMatch(f.Id,@"^Quest\d+$")?"Quest001":f.Id)+"#",sec=string.IsNullOrEmpty(section)?"-":section;
            foreach(string k in new[]{sec+"@"+count,sec,"*@"+count,"*"}){
                string[] names;if(schemas.TryGetValue(key+k,out names))return UiText.English?names.Select(UiText.Get).ToArray():names;
            }
            foreach(var row in sample.Where(r=>!string.IsNullOrEmpty(r.Hint))){
                var words=Regex.Split(row.Hint.Trim().TrimEnd('/'),@"\s{2,}|\t+").Select(s=>s.Trim(' ','/','[',']')).Where(s=>s.Length>0).ToArray();
                if(words.Length!=count)words=Regex.Split(row.Hint.Trim(),@"\s+");
                if(words.Length==count && count>1 && words.All(w=>w.Length>0&&w.Length<40))return words;
            }
            return new string[0];
        }
    }
    internal sealed class TableEditor : UserControl,IEditor,ISectionNavigation
    {
        static readonly HashSet<string> toggles=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
            "ConnectMemberLoad","SCFCustomQuestsEnabled","SCFSkyEventEnabled","SCFBlueEventEnabled","SCFBossAttackEnabled",
            "SCFImperialGuardianEventEnabled","SCFRaklionEventEnabled","SCFRaklionEventMobsLoad","SCFSummerEventEnabled",
            "SCFSwampEventEnabled","SCFXMasEventEnabled","SCFCherryBlossomEnabled","SCFLuckyPennyEnabled","SCFHideAndSeekEnabled",
            "SCFEnableSkillAutoLearn","SCFSeason6e2Enabled","SCFItemDropScriptEnabled","SCFGMSystemEnabled","SCFVipShopEnabled"};
        readonly Profile profile;
        readonly ConfigFile file;
        readonly TextDocument doc;
        readonly FileBatch batch;
        readonly DataGridView grid=new DataGridView();
        readonly ComboBox sections=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=130};
        readonly ListBox sectionList=new ListBox{Name="scriptSections",Dock=DockStyle.Left,Width=174,IntegralHeight=false,FormattingEnabled=true,HorizontalScrollbar=true};
        readonly ComboBox blocks=new ComboBox{Name="scriptBlocks",DropDownStyle=ComboBoxStyle.DropDownList,Width=220,FormattingEnabled=true};
        readonly Button addBlock,removeBlock,copyRow;
        readonly ComboBox formats=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=76};
        readonly TextBox search=new TextBox{Width=144};
        readonly Label hint=new Label{Dock=DockStyle.Fill,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
        readonly Action changed;
        readonly Button map,item;
        bool binding;
        string Section {get{return (doc.Sections.Length>0?sectionList.SelectedItem:sections.SelectedItem) as string??"";}}
        SectionBlock CurrentBlock {get{return blocks.SelectedItem as SectionBlock;}}
        internal TableEditor(Profile profile,ConfigFile file,Action changed)
        {
            this.profile=profile;this.file=file;this.changed=changed;Dock=DockStyle.Fill;
            if(string.IsNullOrWhiteSpace(file.PathName))throw new IOException(UiText.Get("启动配置中未绑定此文件。"));
            batch=new FileBatch();byte[] bytes=batch.Track(file.PathName);
            doc=new TextDocument(file,bytes,profile.Settings.CodePage);
            ScfSections.Normalize(doc);
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=3,ColumnCount=1,Margin=Padding.Empty};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,39));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,36));Controls.Add(layout);
            var bar=UI.Bar();layout.Controls.Add(bar,0,0);
            if(doc.Sections.Length==0){bar.Controls.Add(UI.Label("分段"));bar.Controls.Add(sections);}
            bar.Controls.Add(blocks);
            addBlock=UI.Button(bar,"新增组",()=>UI.Try(this,AddGroup));removeBlock=UI.Button(bar,"删除组",()=>UI.Try(this,RemoveGroup));
            bar.Controls.Add(formats);formats.FormattingEnabled=true;formats.Format+=(s,e)=>{
                var d=doc.Definition(Section);
                if(d!=null&&d.Mode=="group")e.Value=UiText.Get((int)e.ListItem==d.Patterns[0].Length?"主记录":"明细")+" ("+e.ListItem+")";
                else e.Value=e.ListItem+UiText.Get(" 列");
            };
            formats.SelectedIndexChanged+=(s,e)=>{if(!binding)RefreshGrid();};
            bar.Controls.Add(UI.Label("查找"));bar.Controls.Add(search);
            UI.Button(bar,"新增",()=>UI.Try(this,()=>Insert(false)));
            if(file.Kind!="ini")copyRow=UI.Button(bar,"复制行",()=>UI.Try(this,()=>Insert(true)));
            UI.Button(bar,"删除行",()=>UI.Try(this,Remove));
            if(file.Kind=="ini")UI.Button(bar,"从字段清单添加…",()=>UI.Try(this,ChooseField));
            item=UI.Button(bar,"选择物品…",()=>UI.Try(this,()=>{
                Finish();var r=Selected;if(ItemPicker.Edit(this,profile,file,r)){RefreshGrid(r);changed();}
            }));
            map=UI.Button(bar,"在地图上选择…",()=>UI.Try(this,()=>{
                Finish();var r=Selected;if(MapPicker.Edit(this,profile,file,r)){RefreshGrid(r);changed();}
            }));
            grid.Dock=DockStyle.Fill;grid.BorderStyle=BorderStyle.FixedSingle;grid.BackgroundColor=Color.White;
            grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;grid.AllowUserToOrderColumns=false;grid.MultiSelect=false;
            grid.RowHeadersWidth=46;grid.SelectionMode=DataGridViewSelectionMode.CellSelect;grid.ClipboardCopyMode=DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText;
            grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.None;grid.EditMode=DataGridViewEditMode.EditOnKeystrokeOrF2;
            var tables=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};
            tables.Controls.Add(grid);
            if(doc.Sections.Length>0)tables.Controls.Add(sectionList);
            layout.Controls.Add(tables,0,1);layout.Controls.Add(hint,0,2);
            grid.CellValueChanged+=(s,e)=>{if(binding||e.RowIndex<0||e.ColumnIndex<0)return;
                var r=grid.Rows[e.RowIndex].Tag as Record;if(r==null)return;
                int i=file.Kind=="ini"?e.ColumnIndex-1:e.ColumnIndex;if(file.Kind=="ini"&&i!=0 || i<0||i>=r.Fields.Count)return;
                r.Fields[i].Value=Convert.ToString(grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value);
                changed();};
            grid.SelectionChanged+=(s,e)=>ShowHint();
            grid.CurrentCellDirtyStateChanged+=(s,e)=>{if(!binding&&grid.IsCurrentCellDirty&&grid.CurrentCell is DataGridViewComboBoxCell)grid.CommitEdit(DataGridViewDataErrorContexts.Commit);};
            sections.SelectedIndexChanged+=(s,e)=>{if(!binding)RefreshGrid();};
            sectionList.SelectedIndexChanged+=(s,e)=>{if(!binding)SelectBlock(null);};
            sectionList.Format+=(s,e)=>{var d=doc.Definition((string)e.ListItem);if(d!=null)e.Value=d.Caption;};
            blocks.SelectedIndexChanged+=(s,e)=>{if(!binding)RefreshGrid();};
            blocks.Format+=(s,e)=>{
                var b=e.ListItem as SectionBlock;if(b==null)return;
                var first=doc.Rows(b).FirstOrDefault();string name=first==null?"":string.Join(" ",first.Fields.Take(4).Select(f=>f.Value));
                e.Value=(blocks.Items.IndexOf(b)+1)+".  "+name;
            };
            sections.Format+=(s,e)=>{if(string.IsNullOrEmpty(e.ListItem as string))e.Value=UiText.Get("默认");};
            sections.FormattingEnabled=true;
            search.TextChanged+=(s,e)=>{if(!binding)RefreshGrid();};
            var available=doc.Lines.Where(r=>(r.Data&&VisibleRow(r)) || r.Header&&(!profile.Embedded||file.Kind!="ini")).Select(r=>r.Section).Distinct().ToList();
            if(doc.Sections.Length>0){
                sectionList.Items.AddRange(doc.Sections.Select(d=>d.Id).ToArray());sectionList.SelectedIndex=0;
            }else{
                blocks.Visible=false;addBlock.Visible=false;removeBlock.Visible=false;
                if(available.Count==0)available.Add("");
                sections.Items.AddRange(available.Cast<object>().ToArray());sections.SelectedIndex=0;
            }
        }
        void SelectBlock(SectionBlock prefer){
            Finish();binding=true;
            try{
                var items=doc.Blocks.Where(b=>b.Section==Section&&!b.Header.Removed).ToArray();
                blocks.Items.Clear();blocks.Items.AddRange(items);
                if(items.Length>0)blocks.SelectedItem=prefer!=null&&items.Contains(prefer)?prefer:items[0];
                var d=doc.Definition(Section);bool grouped=d!=null&&(d.Mode=="group"||d.Mode=="repeat");
                blocks.Visible=items.Length>1||grouped;addBlock.Visible=grouped;removeBlock.Visible=grouped;removeBlock.Enabled=items.Length>0;
                formats.Items.Clear();
            }finally{binding=false;}
            RefreshGrid();
        }
        void AddGroup(){
            Finish();var d=doc.Definition(Section);var block=doc.AddBlock(Section,true);
            if(d.Mode=="group"){var row=doc.InsertInBlock(block,null,d.Patterns[0],false);SelectRow(row);}
            else{SelectBlock(block);changed();}
        }
        void RemoveGroup(){
            Finish();var b=CurrentBlock;if(b==null)return;
            if(MessageBox.Show(this,UiText.Get("移除本组及其全部明细？"),UiText.Get("删除组"),MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            doc.RemoveBlock(b);SelectBlock(null);changed();
        }
        bool VisibleRow(Record r){return !profile.Embedded||file.Kind!="ini"||profile.FieldCommand(file,r.Section,r.Key)!=0;}
        internal void RefreshGrid(Record selected=null)
        {
            Finish();binding=true;grid.SuspendLayout();
            try{
                grid.Rows.Clear();grid.Columns.Clear();
                var scope=doc.Lines.Where(r=>r.Data&&!r.Removed&&r.Section==Section&&(CurrentBlock==null||r.Block==CurrentBlock)&&VisibleRow(r)).ToList();
                var def=doc.Definition(Section);
                var widths=(def==null?Enumerable.Empty<int>():def.Patterns.Where(p=>CoreSections.Accepts(file,Section,p)).Select(s=>s.Length)).Concat(scope.Select(r=>r.Fields.Count)).Distinct().ToArray();
                int chosen=selected!=null?selected.Fields.Count:formats.SelectedItem is int?(int)formats.SelectedItem:0;
                formats.Items.Clear();formats.Items.AddRange(widths.Cast<object>().ToArray());
                if(widths.Length>0)formats.SelectedItem=widths.Contains(chosen)?chosen:widths[0];
                bool mixed=file.Kind!="ini"&&widths.Length>1;formats.Visible=mixed;
                if(mixed)scope=scope.Where(r=>r.Fields.Count==(int)formats.SelectedItem).ToList();
                int columns=widths.Length>0?(int)formats.SelectedItem:1;
                string[] labels=file.Kind=="ini"?new[]{UiText.Get("配置键"),UiText.Get("值"),UiText.Get("生效方式")}:Labels(def,Section,columns,scope);
                if(file.Kind=="ini")columns=3;else columns=Math.Max(columns,labels.Length);
                for(int i=0;i<columns;i++){
                    string title=i<labels.Length?labels[i]:UiText.Get("字段 ")+(i+1);
                    var col=new DataGridViewTextBoxColumn{HeaderText=title,Name="f"+i,SortMode=DataGridViewColumnSortMode.NotSortable};
                    col.Width=file.Kind=="ini"?(i==0?245:i==1?210:185):file.Kind=="message"&&i==2?600:Math.Max(79,Math.Min(240,title.Length*13+10));
                    if(file.Kind=="ini")col.ReadOnly=i!=1;
                    grid.Columns.Add(col);
                }
                foreach(var r in scope){
                    if(search.Text!="" && (r.Key+" "+string.Join(" ",r.Fields.Select(x=>x.Value))).IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)<0)continue;
                    var vals=file.Kind=="ini"?new[]{r.Key,r.Fields[0].Value,Timing(r)}:r.Fields.Select(f=>f.Value).ToArray();
                    int i=grid.Rows.Add(vals);var gr=grid.Rows[i];gr.Tag=r;gr.HeaderCell.Value=(i+1).ToString();
                    if(file.Kind=="ini"&&toggles.Contains(r.Key)&&(vals[1]=="0"||vals[1]=="1")){
                        var toggle=new DataGridViewComboBoxCell{ValueType=typeof(string),FlatStyle=FlatStyle.Flat};
                        toggle.Items.AddRange("0","1");toggle.Value=vals[1];toggle.ToolTipText=UiText.Get("0 关闭，1 开启");gr.Cells[1]=toggle;
                    }
                    if(file.Id=="CSList"&&vals.Length==5&&new[]{"SHOW","HIDE"}.Contains(vals[4],StringComparer.OrdinalIgnoreCase)){
                        var visibility=new DataGridViewComboBoxCell{ValueType=typeof(string),FlatStyle=FlatStyle.Flat};
                        visibility.Items.AddRange("SHOW","HIDE");visibility.Value=vals[4].ToUpperInvariant();gr.Cells[4]=visibility;
                    }
                    for(int j=vals.Length;j<columns;j++){gr.Cells[j].ReadOnly=true;gr.Cells[j].Style.BackColor=SystemColors.Control;}
                    if(r==selected)grid.CurrentCell=gr.Cells[file.Kind=="ini"?1:0];
                }
            }finally{grid.ResumeLayout();binding=false;ShowHint();}
        }
        string[] Labels(SectionDefinition def,string section,int width,IEnumerable<Record> rows){
            if(def!=null){
                var names=def.Names(width);if(names!=null)return names;
                if((file.Id=="Data01"||file.Id=="Data03")&&def.Pattern(width)!=null&&def.Pattern(width+1)!=null)
                    return TableColumns.For(file,section,width+1,rows).Take(width).ToArray();
            }
            return TableColumns.For(file,section,width,rows);
        }
        public EditorPosition CapturePosition(){
            return new EditorPosition{Section=Section,Group=blocks.SelectedIndex,Format=formats.SelectedItem as int? ?? 0,Search=search.Text,
                Row=grid.CurrentCellAddress.Y,Column=grid.CurrentCellAddress.X};
        }
        public void RestoreSelection(EditorPosition p){
            if(doc.Sections.Length>0){if(sectionList.Items.Contains(p.Section))sectionList.SelectedItem=p.Section;}
            else if(sections.Items.Contains(p.Section))sections.SelectedItem=p.Section;
            if(p.Group>=0&&p.Group<blocks.Items.Count)blocks.SelectedIndex=p.Group;
            if(formats.Items.Contains(p.Format))formats.SelectedItem=p.Format;
            search.Text=p.Search??"";p.Locate(grid);
        }
        public void RefreshLanguage(){
            var selected=Selected;
            binding=true;try{int index=sections.SelectedIndex;sections.SelectedIndex=-1;sections.SelectedIndex=index;
                var ids=sectionList.Items.Cast<string>().ToArray();int si=sectionList.SelectedIndex;
                sectionList.Items.Clear();sectionList.Items.AddRange(ids);sectionList.SelectedIndex=si;}
            finally{binding=false;}
            RefreshGrid(selected);
        }
        string Timing(Record r){int cmd=profile.FieldCommand(file,r.Section,r.Key);
            if(cmd!=0)return Commands.Name(cmd);
            var def=Profile.Definition(file,r.Section,r.Key);
            if(def==null)return UiText.Get("本版无已确认读取点");
            if(def.Length>=7&&!def[6].Contains(profile.Role))return UiText.Get("适用于其他服务实例");
            if(file.Id=="LinkConfig"&&r.Section.Equals("MySQL",StringComparison.OrdinalIgnoreCase))return UiText.Get("数据库连接或重连时");
            if(file.Id=="Data06"&&r.Section.Equals("ConnectServerInfo",StringComparison.OrdinalIgnoreCase))return UiText.Get("启动 · 初始化 UDP 通信");
            if(file.Id.EndsWith("/SCF_Ranking.ini")&&r.Section.Equals("Monsters",StringComparison.OrdinalIgnoreCase))return UiText.Get("本版未调用读取器");
            if(file.Id=="Data08")return UiText.Get("实例启动 / 重新注册");
            return UiText.Get("服务启动时");}
        Record Selected {get{return grid.CurrentRow==null?null:grid.CurrentRow.Tag as Record;}}
        void ShowHint(){
            if(binding)return;var r=Selected;
            map.Visible=MapPicker.Supports(file,r);
            item.Visible=ItemPicker.Supports(file,r);
            var spec=doc.Definition(Section);
            if(copyRow!=null)copyRow.Enabled=r!=null&&(spec==null||spec.Mode!="group"||doc.Rows(r.Block).FirstOrDefault()!=r);
            var def=r==null||file.Kind!="ini"?null:Profile.Definition(file,r.Section,r.Key);
            hint.Text=grid.Rows.Count+UiText.Get(" 条记录")+(r==null?"":"     "+(r.Hint.Length>0?r.Hint:r.Key))+
                (def==null?"":"     "+def[5]+(def.Length>7&&def[7].Length>0?"    "+UiText.Get(def[7]):""));
        }
        void ChooseField(){
            Finish();
            var present=new HashSet<string>(doc.Lines.Where(r=>r.Data&&!r.Removed).Select(r=>r.Section+"\t"+r.Key),StringComparer.OrdinalIgnoreCase);
            var options=Profile.FieldsFor(file).Where(a=>(a.Length<7||a[6].Contains(profile.Role))&&!present.Contains(a[1]+"\t"+a[2])&&
                (!profile.Embedded||profile.FieldCommand(file,a[1],a[2])!=0)).OrderBy(a=>a[1]).ThenBy(a=>a[2]).ToArray();
            if(options.Length==0){MessageBox.Show(this,UiText.Get("文件中已列出清单里的所有适用字段。"),UiText.Get("配置字段"));return;}
            using(var picker=new Form{Text=UiText.Get("添加本版读取的配置字段"),StartPosition=FormStartPosition.CenterParent,Size=new Size(720,440),MinimumSize=new Size(480,300)}){
                var find=new TextBox{Dock=DockStyle.Top};var list=new ListView{Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false};
                list.Columns.Add(UiText.Get("配置节"),130);list.Columns.Add(UiText.Get("配置键"),250);list.Columns.Add(UiText.Get("默认值"),100);list.Columns.Add(UiText.Get("读取位置"),175);
                var ok=new Button{Text=UiText.Get("加入草稿"),Dock=DockStyle.Bottom,Height=34,DialogResult=DialogResult.OK};
                picker.Controls.Add(list);picker.Controls.Add(find);picker.Controls.Add(ok);picker.AcceptButton=ok;
                Action populate=()=>{list.BeginUpdate();try{list.Items.Clear();foreach(var a in options.Where(x=>(x[1]+" "+x[2]).IndexOf(find.Text,StringComparison.OrdinalIgnoreCase)>=0))
                    list.Items.Add(new ListViewItem(new[]{a[1],a[2],a[4],a[5]}){Tag=a});if(list.Items.Count>0)list.Items[0].Selected=true;}finally{list.EndUpdate();}};
                find.TextChanged+=(s,e)=>populate();list.DoubleClick+=(s,e)=>{if(list.SelectedItems.Count>0)picker.DialogResult=DialogResult.OK;};populate();
                if(picker.ShowDialog(this)!=DialogResult.OK||list.SelectedItems.Count==0)return;
                var field=(string[])list.SelectedItems[0].Tag;var row=doc.Insert(null,field[1],field[2],1);
                row.Fields[0].Value=field[4];SelectRow(row);
            }
        }
        void SelectRow(Record row){
            binding=true;try{search.Clear();if(doc.Sections.Length>0)sectionList.SelectedItem=row.Section;
                else{if(!sections.Items.Contains(row.Section))sections.Items.Add(row.Section);sections.SelectedItem=row.Section;}}finally{binding=false;}
            if(row.Block!=null&&doc.Sections.Length>0)SelectBlock(row.Block);
            RefreshGrid(row);changed();
        }
        void Insert(bool clone)
        {
            Finish();var selected=Selected;string section=Section,key="";int width=selected==null?grid.ColumnCount:selected.Fields.Count;
            var def=doc.Definition(section);
            if(def!=null){
                if(clone&&selected==null)return;
                var block=CurrentBlock??doc.AddBlock(section);
                var pattern=def.Pattern(width);
                if(pattern==null||!CoreSections.Accepts(file,section,pattern))throw new InvalidDataException(UiText.Get("此行的字段数与服务端读取格式不符。"));
                var head=doc.Rows(block).FirstOrDefault();
                if(def.Mode=="group"){
                    if(head==null&&pattern!=def.Patterns[0])head=doc.InsertInBlock(block,null,def.Patterns[0],false);
                    if(head!=null&&pattern==def.Patterns[0]){
                        if(!clone)AddGroup();return;
                    }
                }
                var record=doc.InsertInBlock(block,selected,pattern,clone);SelectRow(record);return;
            }
            if(!clone){
                string[] values=UI.Input(this,file.Kind=="ini"?UiText.Get("新增配置项"):UiText.Get("新增记录"),
                    file.Kind=="ini"?new[]{UiText.Get("节名"),UiText.Get("配置键")}:new[]{UiText.Get("分段（无分段留空）"),UiText.Get("字段个数")},
                    new[]{section,file.Kind=="ini"?"":Math.Max(1,width).ToString()});
                if(values==null)return;section=values[0].Trim();
                if(file.Kind=="ini"){key=values[1].Trim();width=1;if(profile.Embedded&&profile.FieldCommand(file,section,key)==0)throw new InvalidDataException(UiText.Get("该字段不能在 GS 中即时重载。"));}
                else if(!int.TryParse(values[1],out width)||width<1||width>255)throw new InvalidDataException(UiText.Get("字段数有效范围为 1–255。"));
            }
            var row=doc.Insert(selected!=null&&selected.Section==section?selected:null,section,key,width);
            if(!clone)foreach(var f in row.Fields)f.Value=file.Kind=="ini"||f.Quoted?"":"0";
            SelectRow(row);
        }
        void Remove(){
            Finish();var r=Selected;if(r==null)return;
            var def=doc.Definition(Section);if(def!=null&&def.Mode=="group"&&doc.Rows(r.Block).First()==r){RemoveGroup();return;}
            if(MessageBox.Show(this,UiText.Get("从当前草稿移除选中记录？"),UiText.Get("移除记录"),MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            r.Removed=true;RefreshGrid();changed();
        }
        public bool Dirty {get{return doc.Dirty;}}
        public void Finish(){if(grid.IsCurrentCellInEditMode&&!grid.EndEdit())throw new InvalidOperationException(UiText.Get("当前单元格无法提交。"));}
        public int[] Routes()
        {
            var edits=doc.Lines.Where(r=>r.Changed&&r.Data).ToArray();
            if(file.Kind!="ini"||edits.Length==0)return new[]{file.Command};
            var routes=edits.Select(r=>profile.FieldCommand(file,r.Section,r.Key)).Distinct().ToList();
            return routes.ToArray();
        }
        public void Save(){Finish();ValidateChanges();ScfSections.PrepareSave(doc);batch.Put(file.PathName,doc.Encode());batch.Commit();}
        void ValidateChanges()
        {
            if(doc.Dirty){
                doc.ValidateBlocks();
                CoreSections.Validate(doc);
                BotSections.Validate(doc,profile);
            }
            foreach(var r in doc.Lines.Where(r=>r.Data&&!r.Removed&&r.Changed)){
                var def=file.Kind=="ini"?Profile.Definition(file,r.Section,r.Key):null;
                foreach(var f in r.Fields.Where(x=>x.Original!=x.Value)){
                    if(def!=null && def[3]=="Int"){
                        long integer;
                        if(!long.TryParse(f.Value,NumberStyles.Integer,CultureInfo.InvariantCulture,out integer)||integer<int.MinValue||integer>uint.MaxValue)
                            throw new InvalidDataException(r.Key+UiText.Get(" 需要 32 位整数。"));
                    }
                    if(def!=null&&def[3]=="Float"){
                        double value;if(!double.TryParse(f.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out value)||double.IsInfinity(value)||double.IsNaN(value))
                            throw new InvalidDataException(r.Key+UiText.Get(" 需要有效的小数或整数。"));
                    }
                    double old,v;
                    if(file.Kind!="ini"&&!f.Quoted&&file.Kind!="message"&&file.Id!="Data38"&&f.Original!=null && double.TryParse(f.Original,NumberStyles.Float,CultureInfo.InvariantCulture,out old)&&
                        (!double.TryParse(f.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out v)||double.IsInfinity(v)||double.IsNaN(v)))
                        throw new InvalidDataException(UiText.Get("数值字段需要有效数字：")+(r.Key.Length>0?r.Key:f.Original));
                }
                if(file.Id=="CSList"){
                    if(r.Fields.Count!=5)throw new InvalidDataException(UiText.Get("服务器列表需要 5 列。"));
                    Number(r,0,0,20);Number(r,1,0,19);Number(r,3,1,65535);
                    if(!new[]{"SHOW","HIDE"}.Contains(r.Fields[4].Value,StringComparer.OrdinalIgnoreCase))throw new InvalidDataException(UiText.Get("可见性应为 SHOW 或 HIDE。"));
                }
                if(file.Kind=="table"){
                    var section=doc.Definition(r.Section);
                    if(section!=null){
                        var pattern=section.Pattern(r.Fields.Count);
                        if(pattern==null||!CoreSections.Accepts(file,r.Section,pattern))
                            throw new InvalidDataException(section.Caption+" / "+UiText.Get("此行的字段数与服务端读取格式不符。"));
                        for(int i=0;i<pattern.Length;i++){
                            var field=r.Fields[i];
                            if(!r.Added&&field.Value==field.Original)continue;
                            if(pattern[i]=='s')field.Quoted=true;
                            if(pattern[i]=='n'&&(field.Quoted||!TextDocument.ScriptNumber(field.Value)))
                                throw new InvalidDataException(section.Caption+" / "+UiText.Get("数值字段需要有效数字：")+(i+1));
                        }
                    }
                    var schema=Labels(section,r.Section,r.Fields.Count,Enumerable.Empty<Record>());
                    if(schema.Length>0&&schema.Length!=r.Fields.Count)throw new InvalidDataException(UiText.Get("此分段的记录需要 ")+schema.Length+UiText.Get(" 个字段。"));
                    var coords=MapPicker.LayoutFor(file,r);
                    if(coords!=null){
                        if(coords.Map>=0)Number(r,coords.Map,0,MapPicker.MapCount-1);
                        for(int i=coords.X;i<=coords.Last;i++)Number(r,i,0,255);
                    }
                    if(file.Id=="Data12"){Number(r,0,0,511);Number(r,7,0,511);}
                    if(file.Id=="Data09"&&r.Section=="0"){
                        Number(r,0,0,short.MaxValue);Number(r,1,0,19);Number(r,2,-1,1);Number(r,4,1,65535);
                        string address=r.Fields[3].Value;
                        if(address.Length<2||address.Length>16)throw new InvalidDataException(UiText.Get("地图服读取器略过首字符，随后读取最多 15 个地址字符，例如 S127.0.0.1。"));
                    }
                }
                if(file.Kind=="message"){
                    Number(r,0,0,65535);Number(r,1,0,65535);
                    if(r.Fields.Count!=3)throw new InvalidDataException(UiText.Get("消息由组号、编号、正文三列组成。"));
                }
                if(file.Id=="Data46"){uint v;if(!uint.TryParse(r.Fields[0].Value,out v)||v==uint.MaxValue)throw new InvalidDataException(UiText.Get("无效认证索引。"));}
                if(r.Key.Equals("ClientExeVersion",StringComparison.OrdinalIgnoreCase)&&!Regex.IsMatch(r.Fields[0].Value,@"^\d\.\d{2}\.\d{2}$"))throw new InvalidDataException(UiText.Get("客户端版本格式应为 1.04.04。"));
                if(r.Key.Equals("SCFClientVersion",StringComparison.OrdinalIgnoreCase)&&!Regex.IsMatch(r.Fields[0].Value,@"^\d{1,3}\.\d{1,3}\.\d{1,3}$"))throw new InvalidDataException(UiText.Get("客户端版本需要三段数字。"));
            }
        }
        static void Number(Record r,int i,int low,int high){int value;
            if(i>=r.Fields.Count||!int.TryParse(r.Fields[i].Value,out value)||value<low||value>high)throw new InvalidDataException(UiText.Get("第 ")+(i+1)+UiText.Get(" 列需要 ")+low+"–"+high+UiText.Get(" 之间的整数。"));}
    }
}
