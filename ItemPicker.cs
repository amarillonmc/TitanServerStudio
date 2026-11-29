using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal static class ItemPicker
    {
        // Keys include the reader's section. PCPoint section 2 is the monster reward table.
        static readonly Dictionary<string,int> GroupColumns=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase){
            {"Data47#1",0},
            {"SCFData/PointsShops/SCF_PCPoint.txt#1",0},
            {"SCFData/PointsShops/SCF_VIPBag.txt#1",1},
            {"SCFData/CrystalEdition/BotVipShop/SCF_VipShop.txt#1",0},
            {"SCFData/CrystalEdition/BotVipShop/SCF_BotVipShop.txt#2",2},
            {"SCFData/SCFBots/SCF_BotAlchemist.txt#2",2},
            {"SCFData/SCFBots/SCF_BotBuffer.txt#2",2},
            {"SCFData/SCFBots/SCF_BotHideAndSeek.txt#2",1},
            {"SCFData/SCFBots/SCF_BotHideAndSeek.txt#4",0},
            {"SCFData/SCFBots/SCF_BotPet.txt#2",2},
            {"SCFData/SCFBots/SCF_BotRacer.txt#2",2},
            {"SCFData/SCFBots/SCF_BotRacer.txt#4",2},
            {"SCFData/SCFBots/SCF_BotReward.txt#2",1},
            {"SCFData/SCFBots/SCF_BotStore.txt#2",2},
            {"SCFData/SCFBots/SCF_BotStore.txt#3",2},
            {"SCFData/SCFBots/SCF_BotTrader.txt#2",2},
            {"SCFData/SCFBots/SCF_BotTrader.txt#4",1},
            {"SCFData/SCFBots/SCF_BotTrader.txt#5",1},
            {"SCFData/SCFBots/SCF_BotWarper.txt#2",2}
        };
        internal static bool Supports(ConfigFile file,Record row){
            int col;
            return file!=null&&row!=null&&row.Data&&!row.Removed&&GroupColumns.TryGetValue(file.Id+"#"+row.Section,out col)&&row.Fields.Count>col+1;
        }
        internal static bool Edit(IWin32Window owner,Profile profile,ConfigFile file,Record row){
            if(!Supports(file,row))return false;
            string path;
            if(!profile.Mapped.TryGetValue("Data01",out path)||string.IsNullOrWhiteSpace(path))
                throw new InvalidDataException(UiText.Get("当前服务实例没有绑定 Data01 物品表。"));
            var catalog=GameItem.Read(File.ReadAllBytes(Path.GetFullPath(Path.Combine(profile.Instance,path))),Encoding.GetEncoding(profile.Settings.CodePage));
            if(catalog.Count==0)throw new InvalidDataException(UiText.Get("当前服务实例的物品表没有可选物品。"));
            int col=GroupColumns[file.Id+"#"+row.Section];
            GameItem choice=Select(owner,catalog.Values,row.Fields[col].Value+"/"+row.Fields[col+1].Value);
            if(choice==null)return false;
            row.Fields[col].Value=choice.Group.ToString();
            row.Fields[col+1].Value=choice.Number.ToString();
            return true;
        }
        internal static GameItem Select(IWin32Window owner,IEnumerable<GameItem> items,string initial){
            var catalog=items.OrderBy(i=>i.Group).ThenBy(i=>i.Number).ToArray();
            using(var form=new Form{Text=UiText.Get("选择物品"),Font=SystemFonts.MessageBoxFont,StartPosition=FormStartPosition.CenterParent,
                ClientSize=new Size(510,485),MinimumSize=new Size(320,285)}){
                var panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(8)};
                panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
                panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                form.Controls.Add(panel);
                panel.Controls.Add(new Label{AutoSize=true,Text=UiText.Get("查找物品名称或组/编号")},0,0);
                var search=new TextBox{Dock=DockStyle.Top};
                var list=new ListBox{Dock=DockStyle.Fill,IntegralHeight=false};
                panel.Controls.Add(search,0,1);panel.Controls.Add(list,0,2);
                var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,FlowDirection=FlowDirection.RightToLeft};
                var ok=ShopBagEditor.Button(UiText.Get("选择"));var cancel=ShopBagEditor.Button(UiText.Get("取消"));
                buttons.Controls.Add(cancel);buttons.Controls.Add(ok);panel.Controls.Add(buttons,0,3);
                Action filter=()=>{
                    list.BeginUpdate();
                    try{
                        string q=search.Text.Trim();list.Items.Clear();
                        foreach(var item in catalog)
                            if(item.ToString().IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)list.Items.Add(item);
                        var selected=list.Items.Cast<GameItem>().FirstOrDefault(i=>i.Group+"/"+i.Number==initial);
                        if(selected!=null)list.SelectedItem=selected;else if(list.Items.Count>0)list.SelectedIndex=0;
                    }finally{list.EndUpdate();}
                    ok.Enabled=list.SelectedItem!=null;
                };
                search.TextChanged+=(s,e)=>filter();
                ok.Click+=(s,e)=>{if(list.SelectedItem!=null)form.DialogResult=DialogResult.OK;};
                cancel.DialogResult=DialogResult.Cancel;form.AcceptButton=ok;form.CancelButton=cancel;
                list.DoubleClick+=(s,e)=>ok.PerformClick();
                filter();return form.ShowDialog(owner)==DialogResult.OK?list.SelectedItem as GameItem:null;
            }
        }
    }
}
