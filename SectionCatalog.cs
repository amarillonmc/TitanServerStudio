using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TitanServerStudio
{
    internal sealed class SectionDefinition
    {
        internal readonly string Id, Chinese, English, Mode, Source;
        internal readonly string[] Patterns;
        internal readonly string[][] Labels;
        internal SectionDefinition(string[] parts)
        {
            Id=parts[1]; Chinese=parts[2]; English=parts[3]; Mode=parts[4];
            Patterns=parts[5].Split('|'); Source=parts[6];
            Labels=parts.Length<8||parts[7].Length==0?new string[0][]:parts[7].Split('~').Select(s=>s.Split('|')).ToArray();
        }
        internal string Caption {get{return Id+"   "+(UiText.English?English:Chinese);}}
        internal string Pattern(int width){return Patterns.FirstOrDefault(s=>s.Length==width);}
        internal string[] Names(int width){
            int index=Array.FindIndex(Patterns,s=>s.Length==width);
            return index<0||index>=Labels.Length?null:Labels[index].Select(UiText.Get).ToArray();
        }
    }

    internal static class SectionCatalog
    {
        static readonly ILookup<string,SectionDefinition> definitions=Read().ToLookup(a=>a[0],a=>new SectionDefinition(a),StringComparer.OrdinalIgnoreCase);
        static IEnumerable<string[]> Read()
        {
            var assembly=typeof(SectionCatalog).Assembly;
            foreach(string name in assembly.GetManifestResourceNames().Where(n=>n.StartsWith("Catalog.")&&n.EndsWith("Sections.tsv"))){
                using(var reader=new StreamReader(assembly.GetManifestResourceStream(name))){
                    string line;
                    while((line=reader.ReadLine())!=null){
                        if(line.Length==0||line.StartsWith("#"))continue;
                        var parts=line.Split('\t');
                        if(parts.Length<7)throw new InvalidDataException(name+" / "+line);
                        yield return parts;
                    }
                }
            }
        }
        internal static SectionDefinition[] For(ConfigFile file){return definitions[file.Id??""].Where(d=>CoreSections.Visible(file,d.Id)).ToArray();}
    }
    internal sealed class SectionBlock
    {
        internal string Section;
        internal Record Header, End;
    }
}
