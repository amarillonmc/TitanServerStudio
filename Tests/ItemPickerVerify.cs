using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal static class ItemPickerVerify
    {
        internal static void Run(Form owner,Profile profile){
            var cases=new[]{
                new {Id="Data47",Section="1",Column=0},
                new {Id="SCFData/PointsShops/SCF_PCPoint.txt",Section="1",Column=0},
                new {Id="SCFData/PointsShops/SCF_VIPBag.txt",Section="1",Column=1},
                new {Id="SCFData/CrystalEdition/BotVipShop/SCF_VipShop.txt",Section="1",Column=0},
                new {Id="SCFData/CrystalEdition/BotVipShop/SCF_BotVipShop.txt",Section="2",Column=2},
                new {Id="SCFData/SCFBots/SCF_BotRacer.txt",Section="2",Column=2},
                new {Id="SCFData/SCFBots/SCF_BotRacer.txt",Section="4",Column=2},
                new {Id="SCFData/SCFBots/SCF_BotHideAndSeek.txt",Section="2",Column=1},
                new {Id="SCFData/SCFBots/SCF_BotHideAndSeek.txt",Section="4",Column=0}
            };
            foreach(var c in cases){
                var f=profile.Files.Single(v=>v.Id==c.Id);
                var doc=new TextDocument(f,File.ReadAllBytes(f.PathName),profile.Settings.CodePage);
                foreach(var other in doc.Lines.Where(r=>r.Data&&!cases.Any(otherCase=>otherCase.Id==c.Id&&otherCase.Section==r.Section)))
                    if(ItemPicker.Supports(f,other))throw new Exception("Offered item for unrelated row in "+c.Id);
                var row=doc.Lines.First(r=>r.Data&&r.Section==c.Section);
                var expected=row.Fields.Select(v=>v.Value).ToArray();
                if(!ItemPicker.Supports(f,row))throw new Exception("No item picker for "+c.Id);
                using(var timer=new Timer{Interval=20}){
                    timer.Tick+=(s,e)=>{
                        var dialog=Application.OpenForms.Cast<Form>().SingleOrDefault(w=>w.Text=="选择物品");
                        if(dialog==null)return;timer.Stop();
                        var controls=dialog.Controls.Cast<Control>().Single().Controls.Cast<Control>().ToArray();
                        controls.OfType<TextBox>().Single().Text="14/0";
                        var list=controls.OfType<ListBox>().Single();
                        list.SelectedItem=list.Items.Cast<GameItem>().Single(v=>v.Group==14&&v.Number==0);
                        ((Button)dialog.AcceptButton).PerformClick();
                    };
                    timer.Start();if(!ItemPicker.Edit(owner,profile,f,row))throw new Exception("Picker did not accept "+c.Id);
                }
                expected[c.Column]="14";expected[c.Column+1]="0";
                if(!expected.SequenceEqual(row.Fields.Select(v=>v.Value)))throw new Exception("Incorrect field mapping in "+c.Id);
            }
        }
    }
}
