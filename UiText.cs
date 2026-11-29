using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace TitanServerStudio
{
    internal static class UiText
    {
        // Hosted editors each have their own STA. A standalone preference must not change another editor's UI.
        [ThreadStatic] static bool english;
        static readonly Lazy<Dictionary<string,string>> strings = new Lazy<Dictionary<string,string>>(ReadEnglish);
        internal static bool English {get{return english;}}
        internal static void Use(string language)
        {
            english=string.Equals(language,"en",StringComparison.OrdinalIgnoreCase) ||
                string.Equals(language,"en-US",StringComparison.OrdinalIgnoreCase);
            Thread.CurrentThread.CurrentUICulture=CultureInfo.GetCultureInfo(english?"en-US":"zh-CN");
        }
        internal static string Get(string source)
        {
            string translation;
            return english && source!=null && strings.Value.TryGetValue(source,out translation)?translation:source;
        }
        static Dictionary<string,string> ReadEnglish()
        {
            var result=new Dictionary<string,string>(StringComparer.Ordinal);
            var assembly=typeof(UiText).Assembly;
            foreach(var name in assembly.GetManifestResourceNames().Where(n=>n.StartsWith("Catalog.")&&n.EndsWith("English.tsv")))
            using(var stream=assembly.GetManifestResourceStream(name))
            using(var reader=new StreamReader(stream,Encoding.UTF8)){
                string line;
                while((line=reader.ReadLine())!=null){
                    int separator=line.IndexOf('\t');
                    if(separator<=0)throw new InvalidDataException("Invalid English interface resource.");
                    result.Add(Decode(line.Substring(0,separator)),Decode(line.Substring(separator+1)));
                }
            }
            return result;
        }
        static string Decode(string text){return text.Replace(@"\s"," ").Replace(@"\r","\r").Replace(@"\n","\n");}
    }
}
