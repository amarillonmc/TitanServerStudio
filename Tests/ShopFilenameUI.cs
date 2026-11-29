using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal static class ShopFilenameUI
    {
        static IEnumerable<Control> Children(Control c){foreach(Control child in c.Controls){yield return child;foreach(var inner in Children(child))yield return inner;}}
        internal static void Run(Form owner,string instance){
            foreach(bool bag in new[]{false,true}){
                int id=bag?84:29;
                string name=bag?"周末 奖励 (84);.txt":"铁匠 货架 (29);.txt";
                var workspace=new StockWorkspace(instance,bag,id,false,936,true);
                using(var form=new StockEditorForm(workspace,false,null,null))
                using(var act=new Timer{Interval=40}){
                    act.Tick+=(s,e)=>{
                        act.Stop();
                        var filename=Children(form).OfType<TextBox>().Single(c=>c.Text==workspace.FileName);
                        var save=Children(form).OfType<Button>().Single(b=>b.Text=="保存");
                        filename.Text=@"..\escape.txt";
                        if(save.Enabled||!Children(form).OfType<Label>().Any(l=>l.Text.Contains("单个 Windows")))throw new Exception("UI accepted traversal");
                        filename.Text=name;if(!save.Enabled)throw new Exception("UI rejected valid filename");
                        save.PerformClick();
                    };
                    act.Start();
                    if(form.ShowDialog(owner)!=DialogResult.OK)throw new Exception("Unicode registration was not saved");
                }
                var saved=new StockWorkspace(instance,bag,id,false,936);
                if(saved.FileName!=name||!File.Exists(saved.PathName))throw new Exception("Filename UI failed for "+workspace.Key);
            }
        }
    }
}
