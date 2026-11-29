using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal static class Program
    {
        [STAThread] static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            try{
                string file=Settings.BesideAssembly("TitanServerStudio.ini");
                if(args.Length==2 && args[0]=="--config")file=args[1];
                var settings=Settings.Load(file);
                UiText.Use(settings.Language);
                FileBatch.Recover();
                Application.Run(new Studio(settings));
                return 0;
            }catch(Exception ex){MessageBox.Show(ex.Message,"Titan Server Studio",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
        }
    }
    public static class HostedEditor
    {
        public static int Run(string args)
        {
            try{
                var lines=args.Replace("\r","").Split('\n');
                uint window;if(lines.Length<3||!uint.TryParse(lines[0],NumberStyles.None,CultureInfo.InvariantCulture,out window)||
                    (lines[1]!="Normal"&&lines[1]!="Castle")||!Path.IsPathRooted(lines[2]))return 2;
                string file=Settings.BesideAssembly("TitanServerStudio.ini");
                var settings=Settings.Load(file);char role=lines[1]=="Castle"?'C':'N';
                HostedContext.Bindings=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                for(int i=3;i<lines.Length;i++){int eq=lines[i].IndexOf('=');if(eq>0)HostedContext.Bindings[lines[i].Substring(0,eq)]=lines[i].Substring(eq+1);}
                if(HostedContext.Bindings.Count==0)HostedContext.Bindings=null;
                FileBatch.Recover();Application.EnableVisualStyles();
                using(var form=new Studio(settings,role,Path.GetFullPath(lines[2]),new IntPtr(unchecked((int)window))))Application.Run(form);
                return 0;
            }catch(Exception ex){MessageBox.Show(ex.Message,UiText.Get("GameServer · 可视化配置"),MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
            finally{HostedContext.Bindings=null;}
        }
    }
}
