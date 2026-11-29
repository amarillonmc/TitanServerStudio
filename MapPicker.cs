using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal static class MapPicker
    {
        internal const int MapCount = 82;
        internal sealed class Layout
        {
            internal readonly int Map, X, Y, FixedMap;
            internal readonly bool Area;
            internal Layout(int map, int x, bool area = false, int fixedMap = -1)
            { Map = map; X = x; Y = x + 1; Area = area; FixedMap = fixedMap; }
            internal int Last { get { return Area ? Y + 2 : Y; } }
        }
        static readonly int[] ImperialMaps = {72,69,70,71,69,70,71};
        internal const string RaceFile = "SCFData/SCFBots/SCF_BotRacer.txt";
        internal static readonly Layout RaceCheckpoint = new Layout(5,6);
        internal static Layout LayoutFor(ConfigFile file, Record row)
        {
            if (file == null || row == null || !row.Data || row.Removed) return null;
            int section;
            if (!int.TryParse(row.Section, out section)) section = -1;
            Layout layout = null;
            switch (file.Id)
            {
                case "Data10":
                    if (section >= 0 && section <= 4) layout = new Layout(1,3,section == 1 || section == 3);
                    break;
                case "Data12": layout = new Layout(2,3,true); break;
                case "Data22": layout = new Layout(1,2,true); break;
                case "Data23": if (section == 0) layout = new Layout(2,4); break;
                case "SCFData/SCFBots/SCF_BotAlchemist.txt":
                case "SCFData/CrystalEdition/BotVipShop/SCF_BotVipShop.txt":
                    if (section == 1) layout = new Layout(4,5);
                    break;
                case "SCFData/SCFBots/SCF_BotBuffer.txt":
                    if (section == 1) layout = new Layout(5,6);
                    break;
                case "SCFData/SCFBots/SCF_BotStore.txt":
                    if (section == 1) layout = new Layout(6,7);
                    break;
                case "SCFData/SCFBots/SCF_BotTrader.txt":
                    if (section == 1) layout = new Layout(3,4);
                    break;
                case "SCFData/SCFBots/SCF_BotReward.txt":
                    if (section == 1) layout = new Layout(2,3);
                    break;
                case "SCFData/SCFBots/SCF_BotWarper.txt":
                    if (section == 1) layout = new Layout(8,9);
                    if (section == 3) layout = new Layout(1,2);
                    break;
                case "SCFData/SCFBots/SCF_BotHideAndSeek.txt":
                    if (section == 3) layout = new Layout(0,1,true);
                    break;
                case RaceFile:
                    if (section == 3 && row.Fields.Count > RaceCheckpoint.Last) layout = new Layout(0,1);
                    break;
                case "SCFData/EventsConfig/SCF_RainItemEventPosition.txt":
                    if (section == 0) layout = new Layout(0,1);
                    break;
                case "SCFData/SCF_SpawnMonsters.txt": layout = new Layout(1,2); break;
                case "SCFData/EventMobs/SCF_BlueEvent.dat":
                case "SCFData/EventMobs/SCF_SummerEvent.dat":
                    if (section == 1) layout = new Layout(0,1);
                    break;
                case "SCFData/EventMobs/SCF_BossAttack.dat":
                    if (section == 1 || section == 2) layout = new Layout(1,2);
                    break;
                case "SCFData/EventMobs/SCF_XMasEvent.dat":
                    if (section == 1) layout = new Layout(1,2);
                    break;
                case "SCFData/EventMobs/SCF_SkyEvent.dat":
                    if (section >= 1 && section <= 3) layout = new Layout(-1,2,false,10);
                    break;
                case "SCFData/EventMobs/SCF_RaklionEvent.dat":
                    if (section >= 0 && section <= 2) layout = new Layout(-1,0,false,58);
                    break;
                case "SCFData/EventMobs/SCF_ImperialGuardian.dat":
                    if (section >= 0 && section < ImperialMaps.Length) layout = new Layout(-1,3,false,ImperialMaps[section]);
                    break;
                case "SCFData/EventMobs/SCF_SwampEvent.dat":
                    if (section == 2) layout = new Layout(-1,1,true,56);
                    break;
            }
            return layout != null && row.Fields.Count > layout.Last ? layout : null;
        }

        internal static bool Supports(ConfigFile f, Record row) { return LayoutFor(f,row) != null; }
        internal static bool Edit(IWin32Window owner, Profile p, ConfigFile f, Record row)
        {
            var layout = LayoutFor(f,row);
            if (layout == null) return false;
            try
            {
                using (var form = new MapPositionWindow(p, f.Title, row, layout, f.Id == RaceFile ? RaceCheckpoint : null))
                {
                    if (form.ShowDialog(owner) != DialogResult.OK) return false;
                    form.Apply(row);
                    return true;
                }
            }
            catch (InvalidDataException ex)
            {
                MessageBox.Show(owner,ex.Message,UiText.Get("地图坐标"),MessageBoxButtons.OK,MessageBoxIcon.Information);
                return false;
            }
        }
        internal static string TerrainPath(Profile p, int map)
        {
            var ini = Settings.ReadIni(Path.Combine(p.Root,@"SCFData\SCF_Common.ini"),p.Settings.CodePage);
            return ResolveTerrain(p,ini,map,null);
        }
        internal static string ResolveTerrain(Profile p, IDictionary<string,string> ini, int map, string variant)
        {
            if (map < 0 || map >= MapCount) throw new ArgumentOutOfRangeException("map");
            // GameMain prepends FINAL_PATH for MapNN. Special Crywolf / Kanturu maps are passed directly.
            bool normal = string.IsNullOrEmpty(variant);
            string key = normal ? "Map"+map.ToString("00") : variant;
            string fallback = normal ? @"..\Data\Terrains\(null).att" : @"..\SCFData\Terrains\"+
                (variant.StartsWith("Map35_") ? "CryWolf_"+variant.Substring(6) : "Kanturu_"+variant.Substring(6))+".att";
            string value = Settings.Value(ini,"Terrains",key,fallback);
            return Path.GetFullPath(Path.Combine(normal ? Path.Combine(p.Instance,@"..\data") : p.Instance,value));
        }

        internal static Bitmap ReadTerrain(string path)
        {
            return RenderTerrain(File.ReadAllBytes(path));
        }
        internal static Bitmap RenderTerrain(byte[] bytes)
        {
            if (bytes.Length < 3 + 256*256) throw new InvalidDataException(UiText.Get("地形属性文件不足 65,539 字节。"));
            var pixels = new int[256*256];
            int normal = Color.FromArgb(91,116,106).ToArgb(), safe = Color.FromArgb(94,161,158).ToArgb();
            int wall = Color.FromArgb(44,52,59).ToArgb(), locked = Color.FromArgb(62,72,78).ToArgb();
            for (int y = 0; y < 256; y++)
                for (int x = 0; x < 256; x++)
                {
                    int i = y*256+x;
                    // MapClass::GetAttr returns 4 outside the extents recorded in the ATT header.
                    int attr = x >= bytes[1] || y >= bytes[2] ? 4 : bytes[3+i];
                    pixels[i] = (attr & 4) != 0 ? wall : (attr & 8) != 0 ? locked : (attr & 1) != 0 ? safe : normal;
                }
            var bitmap = new Bitmap(256,256,PixelFormat.Format32bppArgb);
            var data = bitmap.LockBits(new Rectangle(0,0,256,256),ImageLockMode.WriteOnly,bitmap.PixelFormat);
            try { Marshal.Copy(pixels,0,data.Scan0,pixels.Length); }
            finally { bitmap.UnlockBits(data); }
            return bitmap;
        }
    }

    internal sealed class MapSurface : Control
    {
        internal Bitmap Terrain;
        internal Point First, Second;
        internal bool Area, SelectSecond;
        internal event Action<Point,Point> Changed;
        Point? down;
        bool dragging;
        internal MapSurface()
        {
            DoubleBuffered = true; Dock = DockStyle.Fill; BackColor = Color.FromArgb(31,38,44);
            Cursor = Cursors.Cross; SetStyle(ControlStyles.ResizeRedraw,true); Name = "mapSurface";
        }
        internal Rectangle Viewport
        {
            get
            {
                int side = Math.Max(1,Math.Min(ClientSize.Width-16,ClientSize.Height-16));
                return new Rectangle((ClientSize.Width-side)/2,(ClientSize.Height-side)/2,side,side);
            }
        }
        internal Point MapPoint(Point pixel)
        {
            var v = Viewport;
            return new Point(Math.Max(0,Math.Min(255,(pixel.X-v.Left)*256/v.Width)),
                Math.Max(0,Math.Min(255,(pixel.Y-v.Top)*256/v.Height)));
        }
        Point Cell(Point p, Rectangle v)
        {
            return new Point(v.Left+(2*p.X+1)*v.Width/512,v.Top+(2*p.Y+1)*v.Height/512);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Viewport.Contains(e.Location)) return;
            Capture = true; down = MapPoint(e.Location); dragging = false;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!down.HasValue) return;
            var point = MapPoint(e.Location);
            if (point == down.Value && !dragging) return;
            dragging = true; UpdatePoints(point);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !down.HasValue) return;
            var point = MapPoint(e.Location);
            dragging |= point != down.Value;
            UpdatePoints(point); down = null; Capture = false;
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        { base.OnMouseCaptureChanged(e); if (!Capture) down = null; }
        void UpdatePoints(Point p)
        {
            if (Area && dragging)
            {
                var a=down.Value;
                First=new Point(Math.Min(a.X,p.X),Math.Min(a.Y,p.Y));
                Second=new Point(Math.Max(a.X,p.X),Math.Max(a.Y,p.Y));
            }
            else if (Area && SelectSecond) Second = p;
            else First = p;
            var notify = Changed; if (notify != null) notify(First,Second);
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); var g = e.Graphics; var v = Viewport;
            if (Terrain != null)
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(Terrain,v,new Rectangle(0,0,256,256),GraphicsUnit.Pixel);
            }
            using (var grid = new Pen(Color.FromArgb(55,245,249,255)))
                for (int i=0; i<256; i+=32)
                {
                    int x = v.Left+i*v.Width/256, y = v.Top+i*v.Height/256;
                    g.DrawLine(grid,x,v.Top,x,v.Bottom-1); g.DrawLine(grid,v.Left,y,v.Right-1,y);
                }
            var a = Cell(First,v); var b = Cell(Second,v);
            if (Area)
            {
                var box = Rectangle.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X)+1,Math.Max(a.Y,b.Y)+1);
                using(var tint = new SolidBrush(Color.FromArgb(55,255,202,77))) g.FillRectangle(tint,box);
                using(var boundary = new Pen(Color.Gold,2)) g.DrawRectangle(boundary,box);
            }
            Marker(g,a,Color.White); if (Area) Marker(g,b,Color.Gold);
        }
        static void Marker(Graphics g, Point p, Color color)
        {
            using (var edge = new Pen(Color.Black,4))
            using (var ink = new Pen(color,2))
                foreach (var pen in new[]{edge,ink})
                {
                    g.DrawLine(pen,p.X-6,p.Y,p.X+6,p.Y); g.DrawLine(pen,p.X,p.Y-6,p.X,p.Y+6);
                }
        }
        protected override void Dispose(bool disposing)
        { if (disposing && Terrain != null) Terrain.Dispose(); base.Dispose(disposing); }
    }

    internal sealed class MapPositionWindow : Form
    {
        readonly MapPicker.Layout layout;
        readonly MapPicker.Layout checkpoint;
        readonly int[][] racePoints;
        int activePoint;
        readonly MapSurface surface = new MapSurface();
        readonly ComboBox map = new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList, Width=170, Name="mapNumber" };
        readonly ComboBox variant = new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList, Width=130 };
        readonly NumericUpDown[] coords = new NumericUpDown[4];
        readonly Label status = new Label { Dock=DockStyle.Fill, AutoEllipsis=true, TextAlign=ContentAlignment.MiddleLeft };
        readonly Profile profile;
        readonly Dictionary<string,string> ini;
        bool filling;

        internal MapPositionWindow(Profile profile, string title, Record row, MapPicker.Layout layout, MapPicker.Layout checkpoint = null)
        {
            this.profile = profile; this.layout = layout; this.checkpoint = checkpoint;
            ini = Settings.ReadIni(Path.Combine(profile.Root,@"SCFData\SCF_Common.ini"),profile.Settings.CodePage);
            Font = new Font("Microsoft YaHei UI",9); Text = UiText.Get("地图坐标 · ")+title;
            ClientSize = new Size(745,660); MinimumSize = new Size(620,450);
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            var frame = new TableLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(8),ColumnCount=1,RowCount=5};
            frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            foreach (int height in new[]{36,36,0,34,36})
                frame.RowStyles.Add(height==0 ? new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.Absolute,height));
            Controls.Add(frame);
            var top = Bar(); frame.Controls.Add(top,0,0);
            if (checkpoint != null)
            {
                racePoints = new[]{ReadPoint(row,layout),ReadPoint(row,checkpoint)};
                var point = new ComboBox {Name="racePoint",DropDownStyle=ComboBoxStyle.DropDownList,Width=100};
                point.Items.AddRange(new[]{UiText.Get("赛跑起点"),UiText.Get("赛跑检查点")});
                point.SelectedIndex=0; top.Controls.Add(point);
                point.SelectedIndexChanged+=(s,e)=>{
                    RememberPoint(); activePoint=point.SelectedIndex;
                    int[] values=racePoints[activePoint];
                    map.SelectedIndex=values[0]; coords[0].Value=values[1]; coords[1].Value=values[2];
                };
            }
            top.Controls.Add(Label(UiText.Get("地图"))); top.Controls.Add(map); top.Controls.Add(Label(UiText.Get("地形状态"))); top.Controls.Add(variant);
            for (int i=0; i<MapPicker.MapCount; i++)
                map.Items.Add(i+"   "+Path.GetFileNameWithoutExtension(MapPicker.ResolveTerrain(profile,ini,i,null)));
            int mapNumber = layout.Map < 0 ? layout.FixedMap : Number(row,layout.Map,MapPicker.MapCount-1);
            map.Enabled = layout.Map >= 0; map.SelectedIndex = mapNumber;
            var axis = Bar(); frame.Controls.Add(axis,0,1);
            for (int i=0; i<(layout.Area?4:2); i++)
            {
                string name = (i%2==0 ? "X" : "Y")+(layout.Area ? (i<2?"1":"2") : "");
                axis.Controls.Add(Label(name));
                var field = new NumericUpDown {Minimum=0,Maximum=255,Value=Number(row,layout.X+i,255),Width=60,Name="map"+name};
                coords[i] = field; axis.Controls.Add(field); field.ValueChanged+=(s,e)=>Sync();
            }
            if (layout.Area)
            {
                var corner = new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=UiText.English?158:115};
                corner.Items.AddRange(new object[]{UiText.Get("点击设置起点"),UiText.Get("点击设置终点")}); corner.SelectedIndex=0;
                corner.SelectedIndexChanged+=(s,e)=>surface.SelectSecond = corner.SelectedIndex == 1;
                axis.Controls.Add(corner); axis.Controls.Add(Label(UiText.Get("拖动可框选两角")));
            } else axis.Controls.Add(Label(UiText.Get("点击地形设置坐标")));
            frame.Controls.Add(surface,0,2); frame.Controls.Add(status,0,3);
            var buttons = Bar(); buttons.FlowDirection = FlowDirection.RightToLeft;
            var cancel = new Button {Text=UiText.Get("取消"),AutoSize=true,DialogResult=DialogResult.Cancel};
            var apply = new Button {Text=UiText.Get("应用到草稿"),AutoSize=true,DialogResult=DialogResult.OK};
            CancelButton = cancel; AcceptButton = apply;
            buttons.Controls.Add(cancel); buttons.Controls.Add(apply);
            buttons.Controls.Add(Label(UiText.Get("蓝绿 · 安全区    深灰 · 地形阻挡    网格 · 32 格")));
            frame.Controls.Add(buttons,0,4);
            map.SelectedIndexChanged+=(s,e)=>Variants(); variant.SelectedIndexChanged+=(s,e)=>{if (!filling) LoadTerrain();};
            surface.Area = layout.Area;
            surface.Changed+=(a,b)=>
            {
                filling = true;
                try
                {
                    coords[0].Value=a.X; coords[1].Value=a.Y;
                    if (layout.Area) { coords[2].Value=b.X; coords[3].Value=b.Y; }
                }
                finally { filling = false; }
            };
            Sync(); Variants();
        }
        static int Number(Record row,int i,int max)
        {
            int value;
            if (!int.TryParse(row.Fields[i].Value,NumberStyles.Integer,CultureInfo.InvariantCulture,out value) || value < 0 || value > max)
                throw new InvalidDataException(UiText.Get("请先在表中将第 ")+(i+1)+UiText.Get(" 列设为 0 到 ")+max+UiText.Get(" 之间的整数。"));
            return value;
        }
        static FlowLayoutPanel Bar() { return new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false,AutoScroll=true}; }
        static Label Label(string text) { return new Label {AutoSize=true,Text=text,Margin=new Padding(4,5,5,0)}; }
        void Sync()
        {
            if (filling) return;
            surface.First = new Point((int)coords[0].Value,(int)coords[1].Value);
            if (layout.Area) surface.Second = new Point((int)coords[2].Value,(int)coords[3].Value);
            surface.Invalidate();
        }
        void Variants()
        {
            filling = true;
            try
            {
                variant.Items.Clear(); variant.Items.Add(UiText.Get("基础地形"));
                // These key names are one above their actual map numbers in this GS.
                if (map.SelectedIndex == 34 && profile.Role == 'C') variant.Items.AddRange(new object[]{"Map35_Peace","Map35_Occupied","Map35_War"});
                if (map.SelectedIndex == 39 && profile.Role == 'N') variant.Items.AddRange(new object[]{"Map40_Close","Map40_Open"});
                variant.SelectedIndex = 0; variant.Enabled = variant.Items.Count > 1;
            }
            finally { filling = false; }
            LoadTerrain();
        }
        void LoadTerrain()
        {
            var previous = surface.Terrain; surface.Terrain=null; if (previous != null) previous.Dispose();
            string path = MapPicker.ResolveTerrain(profile,ini,map.SelectedIndex,variant.SelectedIndex <= 0 ? null : (string)variant.SelectedItem);
            try { surface.Terrain=MapPicker.ReadTerrain(path); status.Text=path; }
            catch (IOException ex) { status.Text=UiText.Get("仅显示坐标网格 · ")+ex.Message+"  "+path; }
            catch (InvalidDataException ex) { status.Text=UiText.Get("仅显示坐标网格 · ")+ex.Message+"  "+path; }
            catch (UnauthorizedAccessException ex) { status.Text=UiText.Get("仅显示坐标网格 · ")+ex.Message+"  "+path; }
            surface.Invalidate();
        }
        internal void Apply(Record row)
        {
            if (checkpoint != null)
            {
                RememberPoint();
                WritePoint(row,layout,racePoints[0]);
                WritePoint(row,checkpoint,racePoints[1]);
                return;
            }
            if (layout.Map >= 0) Set(row,layout.Map,map.SelectedIndex);
            for (int i=0;i<(layout.Area?4:2);i++) Set(row,layout.X+i,(int)coords[i].Value);
        }
        static int[] ReadPoint(Record row, MapPicker.Layout point)
        {
            return new[]{Number(row,point.Map,MapPicker.MapCount-1),Number(row,point.X,255),Number(row,point.Y,255)};
        }
        void RememberPoint()
        {
            racePoints[activePoint]=new[]{map.SelectedIndex,(int)coords[0].Value,(int)coords[1].Value};
        }
        static void WritePoint(Record row, MapPicker.Layout point, int[] values)
        {
            Set(row,point.Map,values[0]); Set(row,point.X,values[1]); Set(row,point.Y,values[2]);
        }
        static void Set(Record row,int index,int value)
        {
            int old;
            if (!int.TryParse(row.Fields[index].Value,out old) || old != value)
                row.Fields[index].Value = value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
