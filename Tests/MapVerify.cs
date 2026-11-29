using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal static class MapVerify
    {
        static void Check(bool test,string why){if(!test)throw new Exception(why);}
        static void Mouse(MapSurface s,string method,Point where)
        {
            typeof(MapSurface).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(s,
                new object[]{new MouseEventArgs(MouseButtons.Left,1,where.X,where.Y,0)});
        }
        static void Modal(Profile p, ConfigFile f, Record r, bool okay)
        {
            Exception failure=null;
            using(var timer=new Timer{Interval=40}){
                timer.Tick+=(s,e)=>{
                    timer.Stop();var form=Application.OpenForms.OfType<MapPositionWindow>().Single();
                    try {
                        var surface=(MapSurface)form.Controls.Find("mapSurface",true).Single();
                        var v=surface.Viewport;
                        Mouse(surface,"OnMouseDown",new Point(v.Right-1,v.Top));
                        Mouse(surface,"OnMouseMove",new Point(v.Left,v.Bottom-1));
                        Mouse(surface,"OnMouseUp",new Point(v.Left,v.Bottom-1));
                        Check(surface.First==new Point(0,0) && surface.Second==new Point(255,255),"drag mapping");
                        ((Button)(okay?form.AcceptButton:form.CancelButton)).PerformClick();
                    } catch(Exception ex){failure=ex;form.DialogResult=DialogResult.Cancel;}
                };
                timer.Start();
                bool result=MapPicker.Edit(null,p,f,r);
                if(failure!=null)throw failure;
                Check(result==okay,"wrong modal result");
            }
        }
        [STAThread]
        static int Main(string[] args)
        { return TestDesktop.Run(args,()=>Test(args)); }
        static int Test(string[] args)
        {
            try{
                var p=new Profile(new Settings{ServerRoot=args[0],Normal="GameServer",Castle="GameServerCS",CodePage=936},'N');
                var gate=p.Files.Single(f=>f.Id=="Data12");
                var doc=new TextDocument(gate,File.ReadAllBytes(gate.PathName),936);var row=doc.Lines.First(l=>l.Data);
                string path=MapPicker.TerrainPath(p,0);
                Check(Path.GetFileName(path).Equals("Lorencia.att",StringComparison.OrdinalIgnoreCase),"active terrain mapping");
                using(var bmp=MapPicker.ReadTerrain(path))Check(bmp.Width==256&&bmp.Height==256,"actual terrain size");
                var synthetic=new byte[65539];synthetic[1]=255;synthetic[2]=255;
                synthetic[3+9*256+4]=1;synthetic[3+4*256+9]=4;
                string syntheticPath=Path.Combine(args[1],"map.att");File.WriteAllBytes(syntheticPath,synthetic);
                using(var bmp=MapPicker.ReadTerrain(syntheticPath)){
                    Check(bmp.GetPixel(4,9).ToArgb()==Color.FromArgb(94,161,158).ToArgb(),"row major safe zone");
                    Check(bmp.GetPixel(9,4).ToArgb()==bmp.GetPixel(255,0).ToArgb(),"server GetAttr border");
                }
                var previous=row.Fields.Select(v=>v.Value).ToArray(); Modal(p,gate,row,false);
                Check(previous.SequenceEqual(row.Fields.Select(v=>v.Value)),"cancel changed document");Modal(p,gate,row,true);
                var expected=(string[])previous.Clone();Array.Copy(new[]{"0","0","255","255"},0,expected,3,4);
                Check(expected.SequenceEqual(row.Fields.Select(v=>v.Value)),"wrong fields changed");
                var racer=p.Files.Single(f=>f.Id==MapPicker.RaceFile);
                var route=new TextDocument(racer,File.ReadAllBytes(racer.PathName),936).Lines.First(r=>r.Data&&r.Section=="3");
                var raceExpected=route.Fields.Select(f=>f.Value).ToArray();
                using(var form=new MapPositionWindow(p,racer.Title,route,MapPicker.LayoutFor(racer,route),MapPicker.RaceCheckpoint)){
                    var target=(ComboBox)form.Controls.Find("racePoint",true).Single();
                    var map=(ComboBox)form.Controls.Find("mapNumber",true).Single();
                    var x=(NumericUpDown)form.Controls.Find("mapX",true).Single();
                    map.SelectedIndex=1;x.Value=91;
                    target.SelectedIndex=1;map.SelectedIndex=7;x.Value=92;
                    target.SelectedIndex=0;
                    Check(map.SelectedIndex==1&&x.Value==91,"lost start position when switching endpoints");
                    Check(raceExpected.SequenceEqual(route.Fields.Select(f=>f.Value)),"race picker wrote a cancelled draft");
                    form.Apply(route);
                }
                raceExpected[0]="1";raceExpected[1]="91";raceExpected[5]="7";raceExpected[6]="92";
                Check(raceExpected.SequenceEqual(route.Fields.Select(f=>f.Value)),"race picker crossed endpoints or changed announcements");
                var ids=new[]{"Data10","Data12","Data22","Data23","SCFData/EventsConfig/SCF_RainItemEventPosition.txt",
                    "SCFData/EventMobs/SCF_BlueEvent.dat","SCFData/EventMobs/SCF_SummerEvent.dat","SCFData/EventMobs/SCF_XMasEvent.dat",
                    "SCFData/EventMobs/SCF_BossAttack.dat","SCFData/EventMobs/SCF_RaklionEvent.dat","SCFData/EventMobs/SCF_ImperialGuardian.dat","SCFData/EventMobs/SCF_SkyEvent.dat","SCFData/EventMobs/SCF_SwampEvent.dat"};
                var castle=new Profile(p.Settings,'C');int count=0;
                var move=p.Files.Single(f=>f.Id=="Data22");
                var inverted=new TextDocument(move,File.ReadAllBytes(move.PathName),936).Lines.First(r=>r.Data && int.Parse(r.Fields[3].Value)>int.Parse(r.Fields[5].Value));
                using(var unchanged=new MapPositionWindow(p,move.Title,inverted,MapPicker.LayoutFor(move,inverted)))unchanged.Apply(inverted);
                Check(!inverted.Changed,"existing inverted coordinates normalized without a drag");
                foreach(var id in ids){
                    var file=p.Files.Concat(castle.Files).First(x=>x.Id==id);
                    var rows=new TextDocument(file,File.ReadAllBytes(file.PathName),936).Lines;
                    Check(!rows.Any(x=>(x.Header||x.End)&&MapPicker.Supports(file,x)),"header recognized as coordinate");
                    int n=rows.Count(x=>MapPicker.Supports(file,x));Check(n>0,"no supported records in "+id);count+=n;
                }
                Console.WriteLine("Verified "+count+" map records across "+ids.Length+" runtime files, ATT orientation, drag selection, modal apply and cancel.");return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
    }
}
