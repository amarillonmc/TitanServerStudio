using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal static class UI
    {
        sealed class Caption {internal string Source;}
        static T Captioned<T>(T control,string source) where T:Control {
            control.Tag=new Caption{Source=source};control.Text=UiText.Get(source);return control;
        }
        internal static void RefreshCaptions(Control parent){
            foreach(Control control in parent.Controls){
                var caption=control.Tag as Caption;if(caption!=null)control.Text=UiText.Get(caption.Source);
                RefreshCaptions(control);
            }
        }
        internal static FlowLayoutPanel Bar(){return new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,AutoScroll=true,Padding=new Padding(2,3,2,1),Margin=Padding.Empty};}
        internal static Label Label(string name){return Captioned(new Label{AutoSize=true,Margin=new Padding(5,5,3,0)},name);}
        internal static Button Button(Control target,string name,Action action){
            var b=new Button{Text=name,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,MinimumSize=new Size(64,26),Margin=new Padding(3,0,2,0)};
            b.Click+=(s,e)=>action();target.Controls.Add(b);return Captioned(b,name);
        }
        internal static void Try(IWin32Window owner,Action work){try{work();}catch(Exception ex){MessageBox.Show(owner,ex.Message,UiText.Get("服务端配置"),MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
        internal static string[] Input(IWin32Window owner,string title,string[] labels,string[] initial,int folders=0)
        {
            int fieldLeft=Math.Max(155,labels.Select(label=>TextRenderer.MeasureText(label,SystemFonts.MessageBoxFont).Width+24).DefaultIfEmpty(155).Max());
            int extra=fieldLeft-155;
            using(var f=new Form{Text=title,Font=SystemFonts.MessageBoxFont,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,
                MaximizeBox=false,MinimizeBox=false,ClientSize=new Size(490+extra,54+35*labels.Length)}){
                var fields=new List<TextBox>();
                for(int i=0;i<labels.Length;i++){
                    var l=new Label{Text=labels[i],AutoSize=true,Top=15+35*i,Left=12};f.Controls.Add(l);
                    var t=new TextBox{Text=initial[i],Left=fieldLeft,Top=11+35*i,Width=i<folders?280:318};fields.Add(t);f.Controls.Add(t);
                    if(i<folders){
                        var browse=new Button{Text="…",Left=439+extra,Top=t.Top-1,Width=34,Height=t.Height+2};
                        browse.Click+=(s,e)=>{using(var d=new FolderBrowserDialog{ShowNewFolderButton=false}){
                            string p=t.Text;if(!Path.IsPathRooted(p))p=Path.Combine(fields[0].Text,p);
                            if(Directory.Exists(p))d.SelectedPath=Path.GetFullPath(p);
                            if(d.ShowDialog(f)==DialogResult.OK)t.Text=d.SelectedPath;
                        }};f.Controls.Add(browse);
                    }
                }
                var ok=new Button{Text=UiText.Get("确定"),DialogResult=DialogResult.OK,Left=308+extra,Top=12+35*labels.Length};
                var cancel=new Button{Text=UiText.Get("取消"),DialogResult=DialogResult.Cancel,Left=398+extra,Top=ok.Top};f.Controls.Add(ok);f.Controls.Add(cancel);f.AcceptButton=ok;f.CancelButton=cancel;
                return f.ShowDialog(owner)==DialogResult.OK?fields.Select(t=>t.Text).ToArray():null;
            }
        }
    }
    internal sealed class Studio:Form
    {
        readonly Settings settings; readonly IntPtr host;readonly string fixedInstance;
        readonly TreeView nav=new TreeView{Dock=DockStyle.Fill,HideSelection=false,ShowNodeToolTips=true,BorderStyle=BorderStyle.None};
        readonly TextBox search=new TextBox{Dock=DockStyle.Fill};
        readonly ComboBox roles=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=164};
        readonly Label title=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Microsoft YaHei UI",13,FontStyle.Bold),AutoEllipsis=true};
        readonly Label detail=new Label{Dock=DockStyle.Fill,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
        readonly Label status=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,BackColor=Color.FromArgb(232,239,242),Padding=new Padding(8,0,3,0)};
        readonly Panel surface=new Panel{Dock=DockStyle.Fill};
        readonly Button save, reload, saveReload,open;
        Profile profile;ConfigFile active;IEditor editor;bool suppress;
        int[] savedCommands;const string Product="Titan Server Studio";
        readonly Dictionary<string,int[]> savedRoutes=new Dictionary<string,int[]>(StringComparer.OrdinalIgnoreCase);
        string RouteKey(ConfigFile f){return profile.Role+"|"+profile.Instance+"|"+f.Id+"|"+f.PathName;}
        sealed class StockChange {
            internal string Instance,Slot;
            internal char Role;
            internal bool Rebound;
            internal ConfigFile File;
        }
        readonly List<StockChange> stockChanges=new List<StockChange>();
        bool Embedded{get{return host!=IntPtr.Zero;}}
        internal Studio(Settings cfg,char start='N',string instance=null,IntPtr hwnd=default(IntPtr))
        {
            settings=cfg;fixedInstance=instance;host=hwnd;
            if(!Embedded)UiText.Use(settings.Language);
            Text=Product;Font=new Font("Microsoft YaHei UI",9f);AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(1180,735);MinimumSize=new Size(900,550);StartPosition=FormStartPosition.CenterScreen;
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=4,ColumnCount=1,Margin=Padding.Empty,Padding=Padding.Empty};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));foreach(int h in new[]{50,42,0,28})layout.RowStyles.Add(h==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));
            Controls.Add(layout);
            var banner=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty,BackColor=Color.FromArgb(32,54,64)};
            banner.Controls.Add(new Label{Text=Embedded?UiText.Get("GameServer   /   即时配置"):"Titan Server Studio",ForeColor=Color.White,Font=new Font("Microsoft YaHei UI",16,FontStyle.Bold),AutoSize=true,Left=14,Top=8});layout.Controls.Add(banner,0,0);
            if(!Embedded){
                var language=new ComboBox{Name="interfaceLanguage",DropDownStyle=ComboBoxStyle.DropDownList,Width=108,Margin=new Padding(6,0,8,0)};
                language.Items.AddRange(new object[]{"简体中文","English"});language.SelectedIndex=UiText.English?1:0;
                var languageBar=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Right,WrapContents=false,Padding=new Padding(2,10,4,0)};
                var caption=UI.Label("界面语言");caption.ForeColor=Color.White;
                languageBar.Controls.Add(caption);languageBar.Controls.Add(language);banner.Controls.Add(languageBar);
                language.SelectedIndexChanged+=(s,e)=>{
                    if(suppress)return;
                    UI.Try(this,()=>{try{ChangeLanguage(language.SelectedIndex==1?"en":"zh-CN");}
                        finally{suppress=true;try{language.SelectedIndex=UiText.English?1:0;}finally{suppress=false;}}});
                };
            }
            var bar=UI.Bar();layout.Controls.Add(bar,0,1);bar.Controls.Add(UI.Label("服务实例"));bar.Controls.Add(roles);
            roles.Items.AddRange(new object[]{UiText.Get("普通 GameServer"),UiText.Get("城战 GameServer"),"TitanCS","TitanLinkServer"});
            if(!Embedded)UI.Button(bar,"配置目录…",()=>UI.Try(this,Configure));
            roles.Enabled=!Embedded;UI.Button(bar,"刷新目录",()=>UI.Try(this,()=>{if(ResolvePending())LoadProfile();}));
            var split=new SplitContainer{Dock=DockStyle.Fill,Size=new Size(1160,590),SplitterDistance=276,FixedPanel=FixedPanel.Panel1,SplitterWidth=5};
            layout.Controls.Add(split,0,2);
            var side=new TableLayoutPanel{RowCount=3,ColumnCount=1,Dock=DockStyle.Fill,Padding=new Padding(5,0,3,3)};
            side.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));side.RowStyles.Add(new RowStyle(SizeType.Absolute,24));side.RowStyles.Add(new RowStyle(SizeType.Absolute,31));side.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            split.Panel1.Controls.Add(side);side.Controls.Add(UI.Label("查找配置名称、编号或文件"),0,0);side.Controls.Add(search,0,1);side.Controls.Add(nav,0,2);
            var right=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(4,0,4,3)};
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            foreach(int h in new[]{35,30,36,0})right.RowStyles.Add(h==0?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.Absolute,h));
            split.Panel2.Controls.Add(right);right.Controls.Add(title,0,0);right.Controls.Add(detail,0,1);
            var operations=UI.Bar();right.Controls.Add(operations,0,2);right.Controls.Add(surface,0,3);
            open=UI.Button(operations,"打开可视化编辑器…",()=>UI.Try(this,Special));
            save=UI.Button(operations,"保存",()=>UI.Try(this,()=>Save(false)));
            reload=UI.Button(operations,"Reload 已保存配置",()=>UI.Try(this,Reload));
            saveReload=UI.Button(operations,"保存并立即 Reload",()=>UI.Try(this,()=>Save(true)));
            layout.Controls.Add(status,0,3);
            suppress=true;roles.SelectedIndex="NCTL".IndexOf(start);suppress=false;
            roles.SelectedIndexChanged+=(s,e)=>{if(suppress)return;UI.Try(this,()=>{
                if(ResolvePending()){LoadProfile();return;}suppress=true;roles.SelectedIndex="NCTL".IndexOf(profile.Role);suppress=false;});};
            search.TextChanged+=(s,e)=>{if(!suppress&&ResolvePending())BuildTree(active==null?null:active.Id);};
            nav.BeforeSelect+=(s,e)=>{if(!suppress&&!ResolvePending())e.Cancel=true;};
            nav.AfterSelect+=(s,e)=>{if(!suppress)ShowConfig(e.Node.Tag as ConfigFile);};
            nav.NodeMouseDoubleClick+=(s,e)=>{if(SpecialKind(active))UI.Try(this,Special);};
            FormClosing+=(s,e)=>{if(!ResolvePending())e.Cancel=true;};
            KeyPreview=true;KeyDown+=(s,e)=>{if(e.Control&&e.KeyCode==Keys.S){e.SuppressKeyPress=true;UI.Try(this,()=>Save(false));}};
            LoadProfile();
        }
        void Configure()
        {
            if(!ResolvePending())return;
            var values=UI.Input(this,UiText.Get("数据目录（实例目录可填相对服务端根目录的路径）"),
                new[]{UiText.Get("服务端根目录"),UiText.Get("客户端根目录"),UiText.Get("普通 GS 目录"),UiText.Get("城战 GS 目录"),UiText.Get("TitanCS 目录"),UiText.Get("Link 目录"),UiText.Get("旧文本代码页")},
                new[]{settings.ServerRoot,settings.ClientRoot,settings.Normal,settings.Castle,settings.Connect,settings.Link,settings.CodePage.ToString()},6);
            if(values==null)return;
            if(!Directory.Exists(values[0]))throw new DirectoryNotFoundException(UiText.Get("服务端根目录不存在。"));
            int cp=int.Parse(values[6]);System.Text.Encoding.GetEncoding(cp);
            settings.ServerRoot=Path.GetFullPath(values[0]);settings.ClientRoot=values[1].Length==0?"":Path.GetFullPath(values[1]);
            settings.Normal=values[2];settings.Castle=values[3];settings.Connect=values[4];settings.Link=values[5];settings.CodePage=cp;
            settings.Write();LoadProfile();
        }
        void LoadProfile(){
            profile=new Profile(settings,"NCTL"[roles.SelectedIndex],fixedInstance,Embedded,host);
            BuildTree(active==null?null:active.Id);
        }
        void ChangeLanguage(string language)
        {
            if(editor!=null)editor.Finish();
            settings.SetLanguage(language);UiText.Use(language);
            UI.RefreshCaptions(this);
            suppress=true;
            try{
                int selected=roles.SelectedIndex;
                roles.Items[0]=UiText.Get("普通 GameServer");roles.Items[1]=UiText.Get("城战 GameServer");roles.SelectedIndex=selected;
            }finally{suppress=false;}
            BuildTree(active==null?null:active.Id,true);
        }
        void BuildTree(string prefer,bool keepDraft=false)
        {
            suppress=true;nav.BeginUpdate();TreeNode target=null,first=null;
            try{
                nav.Nodes.Clear();
                foreach(var group in profile.Files.Where(f=>keepDraft&&f==active||(f.Title+" "+f.Id+" "+f.PathName).IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)>=0).GroupBy(f=>f.Group)){
                    var folder=nav.Nodes.Add(group.Key);
                    foreach(var f in group){var n=folder.Nodes.Add(f.Title);n.Tag=f;n.ToolTipText=f.PathName??f.Note;
                        if(!f.Enabled)n.ForeColor=Color.DimGray;if(first==null)first=n;if(f.Id==prefer)target=n;}
                    if(search.Text.Length>0 || group.Key==UiText.Get("基础与角色")||group.Key==UiText.Get("连接服务"))folder.Expand();
                }
                target=target??first;nav.SelectedNode=target;if(target!=null)target.EnsureVisible();
            }finally{nav.EndUpdate();suppress=false;}
            var next=target==null?null:target.Tag as ConfigFile;
            ShowConfig(next,keepDraft&&next!=null&&next==active&&editor!=null);
        }
        void ClearSurface(){editor=null;while(surface.Controls.Count>0)surface.Controls[0].Dispose();}
        static bool SpecialKind(ConfigFile f){return f!=null&&new[]{"cash","shop","bag","special"}.Contains(f.Kind);}
        void ShowConfig(ConfigFile f,bool keepEditor=false){
            if(!keepEditor)ClearSurface();
            active=f;savedCommands=null;if(f!=null)savedRoutes.TryGetValue(RouteKey(f),out savedCommands);
            title.Text=f==null?UiText.Get("选择配置"):f.Title;detail.Text="";
            if(f==null){State();return;}
            try{
                string path=f.PathName??(f.Kind=="special"?profile.Instance:UiText.Get("尚未绑定")); detail.Text=(f.Enabled?"":UiText.Get("当前开关关闭 · "))+profile.FileTiming(f)+"    "+path;
                if(keepEditor){editor.RefreshLanguage();}
                else if(SpecialKind(f)){
                    string help=f.Kind=="cash"?UiText.Get("按当前版本编辑商城分类、礼包、商品和客户端展示，保存时生成配套客户端脚本。"):
                      f.Kind=="bag"||f.Id=="EventBags"?UiText.Get("按物品选择掉落内容，编辑掉落条件、奖励或新增绑定。"):UiText.Get("按物品挑选商店商品，管理商店文件和 NPC 位置。");
                    string condition=f.Gate==null?f.Note:UiText.Get("读取条件 ")+f.Gate+(f.Enabled?UiText.Get("（开启）"):UiText.Get("（关闭）"));
                    surface.Controls.Add(new Label{Text=help+"\r\n\r\n"+condition,Dock=DockStyle.Top,Height=100,Padding=new Padding(12),AutoEllipsis=true});
                }else if(!Directory.Exists(profile.Instance)){
                    throw new DirectoryNotFoundException(UiText.Get("该实例尚未部署或目录不存在，请在「配置目录」指定实例。"));
                }else{
                    Control view;
                    if(f.Kind=="hit"||f.Kind=="binary"||f.Kind=="terrain")view=new ResourceEditor(f,State);
                    else if(f.Id=="SCFData/SCF_Quest.txt"||Regex.IsMatch(f.Id,@"^Quest\d+$"))view=new ScfQuestEditor(profile,f,State);
                    else view=new TableEditor(profile,f,State);
                    editor=(IEditor)view;surface.Controls.Add(view);
                }
            }catch(Exception ex){surface.Controls.Add(new Label{Dock=DockStyle.Fill,Text=ex.Message,Padding=new Padding(8)});}
            State();
        }
        void State(){
            bool special=SpecialKind(active),has=active!=null,dirty=editor!=null&&editor.Dirty;
            open.Visible=special;save.Visible=!special;saveReload.Visible=!special&&Embedded;
            save.Enabled=editor!=null&&active.Kind!="terrain";
            int[] commands=!dirty&&savedCommands!=null?savedCommands:editor==null?new[]{has?active.Command:0}:editor.Routes();
            bool resourceReady=has&&(active.PathName==null?active.Kind=="special":File.Exists(active.PathName));
            reload.Enabled=resourceReady&&active.Command!=0&&!dirty&&active.Enabled&&(savedCommands==null||!savedCommands.Contains(0));
            if(has&&(active.Id=="Shops"||active.Id=="EventBags"))reload.Enabled=PendingStock(active.Id).Any();
            saveReload.Enabled=save.Enabled&&(resourceReady||dirty)&&active.Enabled&&!commands.Contains(0);
            Text=(dirty?"* ":"")+Product+(Embedded?UiText.Get(" · GS 内置"):"");
            status.Text=profile==null?"":profile.Files.Count==0?UiText.Get("请在「配置目录」中选择服务端根目录和客户端根目录。"):(dirty?UiText.Get("有待保存的修改    "):"")+profile.Instance+(active==null?"":"    "+(active.Gate==null?TimingNote(active):UiText.Get("读取条件 ")+active.Gate+(active.Enabled?UiText.Get("（开启）"):UiText.Get("（关闭，仍可编辑和保存）"))));
        }
        static string TimingNote(ConfigFile f){
            if(f.Command==Commands.Monster)return UiText.Get("怪物重载会重新生成怪物和 NPC，并重新初始化相关活动。");
            if(f.Command==32819)return UiText.Get("攻城重载会重置攻城状态，读取并清除一次性日期和阶段设置。");
            if(f.Command==32820)return UiText.Get("重载会重建跨服路由，当前 ServerCode 必须在映射表中。");
            if(f.Command==Commands.Shop)return UiText.Get("商店重载会重新读取本实例的货架与积分商店。");
            if(f.Command==111)return UiText.Get("重建连接服列表，在线状态随后由各子服重新上报。");
            if(f.Command==32794)return UiText.Get("重读活动调度，并重置相关活动状态和当日计数。");
            if(f.Command==Commands.Option&&string.IsNullOrEmpty(f.Note))return UiText.Get("综合重载会一并读取此 GS 的其他 Option 配置。");
            return f.Note;
        }
        bool ResolvePending(){
            if(editor==null)return true;
            try{
                editor.Finish();if(!editor.Dirty)return true;
                var result=MessageBox.Show(this,UiText.Get("保存当前配置的修改？"),UiText.Get("切换配置"),MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
                if(result==DialogResult.Yes){Save(false,false);return true;}return result==DialogResult.No;
            }catch(Exception ex){MessageBox.Show(this,ex.Message);return false;}
        }
        void Save(bool act,bool refresh=true){
            if(editor==null)return;
            editor.Finish();bool dirty=editor.Dirty;int[] edits=editor.Routes();
            int[] routes=dirty?edits.Concat(savedCommands??new int[0]).Where(c=>c!=0).Distinct().ToArray():savedCommands??edits;
            if(routes.Length==0)routes=new[]{0};
            if(act&&(routes.Contains(0)||dirty&&edits.Contains(0)||!profile.ActiveNow(active)))throw new InvalidOperationException(UiText.Get("当前修改包含启动项或尚未启用的子表，可以先保存。"));
            var position=(editor as ISectionNavigation)?.CapturePosition();
            editor.Save();var f=active;if(dirty)savedRoutes[RouteKey(f)]=routes;
            if(refresh)LoadProfile();else ShowConfig(f);
            RestorePosition(f,position);
            State();status.Text=UiText.Get("已保存    ")+f.PathName+(dirty&&edits.Contains(0)?UiText.Get("    非热读字段按所示生效时机读取。"):"");
            if(act){DoReload(routes);LoadProfile();RestorePosition(f,position);status.Text=UiText.Get("已保存，服务窗口已处理    ")+string.Join(UiText.Get("、"),routes.Select(Commands.Name));}
        }
        void RestorePosition(ConfigFile file,EditorPosition position){
            if(position!=null&&active!=null&&active.Id==file.Id)(editor as ISectionNavigation)?.RestoreSelection(position);
        }
        void Reload(){
            if(active==null)return;
            if(editor!=null){editor.Finish();if(editor.Dirty)throw new InvalidOperationException(UiText.Get("当前有待保存内容，请先保存。"));}
            if(!profile.ActiveNow(active))throw new InvalidOperationException(UiText.Get("此子表的功能开关尚未启用。"));
            var pending=PendingStock(active.Id).ToList();
            if(pending.Count>0){ReloadStock(pending);return;}
            DoReload(savedCommands??new[]{active.Command});
        }
        void DoReload(IEnumerable<int> ids){
            Commands.Reload(profile,host,ids,active);
            savedRoutes.Remove(RouteKey(active));savedCommands=null;State();
            status.Text=UiText.Get("服务窗口已处理    ")+string.Join(UiText.Get("、"),ids.Select(Commands.Name))+"    "+profile.Instance;
        }
        IEnumerable<StockChange> PendingStock(string selection){
            return stockChanges.Where(c=>c.Role==profile.Role&&string.Equals(c.Instance,profile.Instance,StringComparison.OrdinalIgnoreCase)&&
                (c.Slot==selection||selection=="Shops"&&c.Slot.StartsWith("Shop")||selection=="EventBags"&&c.Slot.StartsWith("EventBag")));
        }
        static ConfigFile StockFile(StockWorkspace w){
            return new ConfigFile{Id=w.Key,PathName=w.SavedPath??w.PathName,Command=w.Bag?Commands.Option:Commands.Shop};
        }
        void StockSaved(StockWorkspace work,string[] routes,bool load){
            var files=new List<ConfigFile>();
            if(routes.Contains(work.Bag?"Option":"Shop")||work.ForkName!=null)files.Add(StockFile(work));
            if(routes.Contains("Monster"))files.Add(new ConfigFile{Id="Data10",PathName=work.SpawnPath,Command=Commands.Monster});
            foreach(var f in files){
                stockChanges.RemoveAll(c=>c.Role==profile.Role&&c.Instance==profile.Instance&&c.Slot==work.Key&&c.File.Id==f.Id);
                stockChanges.Add(new StockChange{Role=profile.Role,Instance=profile.Instance,Slot=work.Key,File=f,Rebound=f.Id==work.Key&&work.ForkName!=null});
            }
            if(load)ReloadSelectedStock(work);
            else if(work.ForkName!=null)status.Text=work.Key+UiText.Get(" 已另存，新绑定在 GS 重启后生效。");
        }
        void ReloadSelectedStock(StockWorkspace work){
            var changes=PendingStock(work.Key).ToList();
            if(changes.Count==0)changes.Add(new StockChange{Slot=work.Key,File=StockFile(work)});
            ReloadStock(changes);
        }
        void ReloadStock(List<StockChange> changes){
            var files=changes.Select(c=>c.File).ToList();
            // NPC placement alone may still belong to an extended shop.
            foreach(var c in changes.Where(c=>c.Slot!=c.File.Id && !files.Any(f=>f.Id==c.Slot))){
                if(Regex.IsMatch(c.Slot,@"^Shop\d+$") && int.Parse(c.Slot.Substring(4))>=29)files.Add(new ConfigFile{Id=c.Slot});
            }
            int[] routes=changes.Select(c=>c.File.Command).Distinct().OrderBy(cmd=>cmd==Commands.Monster?1:0).ToArray();
            Commands.Reload(profile,host,routes,related:files);
            foreach(var c in changes)stockChanges.Remove(c);
            State();status.Text=UiText.Get("服务窗口已处理    ")+string.Join(UiText.Get("、"),routes.Select(Commands.Name));
        }
        void Special(){
            if(!SpecialKind(active))return;
            var f=active;
            if(!Directory.Exists(profile.Instance))throw new DirectoryNotFoundException(UiText.Get("该实例尚未部署或目录不存在。"));
            Action re=()=>DoReload(new[]{f.Command});
            if(f.Kind=="cash"){
                string itemPath;profile.Mapped.TryGetValue("Data01",out itemPath);
                CashShopEditor.Open(this,profile.Root,settings.ClientRoot,Embedded?re:null,profile.Instance,itemPath,f.Id);
            }
            else ShopBagEditor.Open(this,profile.Root,profile.Instance,f.Id,embedded:Embedded,codePage:settings.CodePage,
                castle:profile.Role=='C',saved:StockSaved,reloadSelected:ReloadSelectedStock);
            LoadProfile();
            var pending=PendingStock(f.Id).ToList();
            if(pending.Count>0)status.Text=UiText.Get("已保存，等待 Reload    ")+string.Join(UiText.Get("、"),pending.Select(c=>c.Slot).Distinct())+
                (pending.Any(c=>c.Rebound)?UiText.Get("    原有槽的新绑定在 GS 重启后生效。"):"");
        }
    }
}
