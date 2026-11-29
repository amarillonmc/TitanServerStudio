using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal sealed class ResourceEditor : UserControl,IEditor
    {
        readonly ConfigFile file; readonly FileBatch batch=new FileBatch();
        readonly Label info=new Label{Dock=DockStyle.Top,Height=48,AutoEllipsis=true};
        readonly NumericUpDown direction=new NumericUpDown{Minimum=0,Maximum=35,Width=52},brush=new NumericUpDown{Minimum=0,Maximum=255,Value=1,Width=58};
        readonly PictureBox picture=new PictureBox{SizeMode=PictureBoxSizeMode.Zoom,Dock=DockStyle.Fill,BackColor=Color.FromArgb(37,44,53)};
        byte[] data;bool dirty;readonly Action changed;
        internal ResourceEditor(ConfigFile f,Action callback)
        {
            file=f;changed=callback;Dock=DockStyle.Fill;
            if(f.PathName==null)throw new IOException(UiText.Get("实例没有绑定该文件。"));
            data=batch.Track(f.PathName);
            var pane=new Panel{Dock=DockStyle.Fill,Padding=new Padding(10)};
            Controls.Add(pane);pane.Controls.Add(picture);pane.Controls.Add(info);
            var bar=UI.Bar();bar.Dock=DockStyle.Top;bar.Height=36;pane.Controls.Add(bar);
            if(f.Kind!="terrain")UI.Button(bar,"导入资源…",()=>UI.Try(this,Import));
            UI.Button(bar,"导出副本…",()=>UI.Try(this,Export));
            if(f.Kind=="hit"){
                bar.Controls.Add(UI.Label("方向 ×10°"));bar.Controls.Add(direction);
                bar.Controls.Add(UI.Label("左键写入值"));bar.Controls.Add(brush);
                UI.Button(bar,"新建空图",()=>{
                    if(data!=null&&MessageBox.Show(this,UiText.Get("用空图替换当前草稿？"),UiText.Get("命中区域"),MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                    data=new byte[36*441];Mark();});
                direction.ValueChanged+=(s,e)=>Render();picture.MouseDown+=(s,e)=>PaintCell(e);
                picture.MouseMove+=(s,e)=>{if(e.Button==MouseButtons.Left||e.Button==MouseButtons.Right)PaintCell(e);};
            }
            if(f.Kind=="binary")picture.Visible=false;
            Render();
        }
        void Check(byte[] b){
            int length=file.Kind=="hit"?36*441:file.Id=="Data04"?4096:file.Id=="Data45"?40:file.Id=="Data43"||file.Id=="Data44"?54:0;
            if(length>0&&b.Length!=length)throw new InvalidDataException(UiText.Get("此格式要求 ")+length+UiText.Get(" 字节，所选文件为 ")+b.Length+UiText.Get(" 字节。"));
            if(file.Id=="Data45"&&Enumerable.Range(0,8).Any(i=>b[i*5]>=32))throw new InvalidDataException(UiText.Get("认证表记录首字节超出本版读取器的范围。"));
            if(file.Id=="Data43"||file.Id=="Data44"){
                if(BitConverter.ToUInt16(b,0)!=0x1112||BitConverter.ToInt32(b,2)!=b.Length)
                    throw new InvalidDataException(UiText.Get("SimpleModulus 密钥的文件头或长度不匹配。"));
            }
        }
        void Import(){using(var dlg=new OpenFileDialog{RestoreDirectory=true,FileName=Path.GetFileName(file.PathName)}){
            if(dlg.ShowDialog(this)!=DialogResult.OK)return;var b=System.IO.File.ReadAllBytes(dlg.FileName);Check(b);data=b;Mark();}}
        void Export(){if(data==null)return;using(var dlg=new SaveFileDialog{RestoreDirectory=true,FileName=Path.GetFileName(file.PathName)}){
            if(dlg.ShowDialog(this)!=DialogResult.OK)return;if(string.Equals(Path.GetFullPath(dlg.FileName),file.PathName,StringComparison.OrdinalIgnoreCase))throw new IOException(UiText.Get("请为导出副本选择另一个位置。"));
            System.IO.File.WriteAllBytes(dlg.FileName,data);}}
        void Mark(){dirty=true;Render();changed();}
        void PaintCell(MouseEventArgs e){
            if(data==null||data.Length!=36*441)return;
            int side=Math.Min(picture.ClientSize.Width,picture.ClientSize.Height);
            int px=e.X-(picture.ClientSize.Width-side)/2,py=e.Y-(picture.ClientSize.Height-side)/2;
            if(px<0||py<0||px>=side||py>=side)return;
            int i=(int)direction.Value*441+py*21/side*21+px*21/side;
            byte val=e.Button==MouseButtons.Right?(byte)0:(byte)brush.Value;if(data[i]!=val){data[i]=val;Mark();}
        }
        void Render(){
            var old=picture.Image;picture.Image=null;if(old!=null)old.Dispose();
            if(data==null){info.Text=UiText.Get("文件尚未建立。")+file.Note;return;}
            if(file.Kind=="binary"){using(var sha=SHA256.Create())info.Text=data.Length+UiText.Get(" 字节    SHA-256  ")+BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
                try{Check(data);info.Text+=UiText.Get("\r\n通过结构校验");}catch(Exception ex){info.Text+="\r\n"+ex.Message;}return;}
            if(file.Kind=="hit"){
                if(data.Length!=36*441){info.Text=UiText.Get("文件长度不匹配，请导入完整的命中图。");return;}
                info.Text=UiText.Get("方向 ")+direction.Value*10+UiText.Get("°    21 × 21 格    左键绘制，右键清除。");
                var img=new Bitmap(420,420);using(var g=Graphics.FromImage(img))for(int y=0;y<21;y++)for(int x=0;x<21;x++){
                    int v=data[(int)direction.Value*441+y*21+x];
                    using(var b=new SolidBrush(v==0?Color.FromArgb(48,57,67):Color.FromArgb(58,160,144)))g.FillRectangle(b,x*20,y*20,19,19);
                    if(v!=0)g.DrawString(v.ToString(),SystemFonts.DefaultFont,Brushes.White,x*20,y*20);
                    if(x==10&&y==10)g.DrawRectangle(Pens.Gold,x*20,y*20,19,19);
                }picture.Image=img;
            }else{
                if(data.Length<65539){info.Text=UiText.Get("缺少完整的 256 × 256 地形数据。");return;}
                picture.Image=MapPicker.RenderTerrain(data);info.Text=UiText.Get("256 × 256 格    深灰为阻挡，青色为安全区。地形在实例启动时读取。");
            }
        }
        public void RefreshLanguage(){Render();}
        public bool Dirty{get{return dirty;}} public void Finish(){} public int[] Routes(){return new[]{file.Command};}
        public void Save(){if(data==null)throw new InvalidDataException(UiText.Get("请先导入资源，再保存到实例绑定的位置。"));Check(data);batch.Put(file.PathName,data);batch.Commit();dirty=false;}
        protected override void Dispose(bool disposing){if(disposing&&picture.Image!=null){picture.Image.Dispose();picture.Image=null;}base.Dispose(disposing);}
    }
}
