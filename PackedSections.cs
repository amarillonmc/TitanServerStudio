using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TitanServerStudio
{
    internal sealed partial class TextDocument
    {
        // Records in a packed file can share a line or span lines. Raw covers their tokens;
        // Ending holds the exact separator, including comments, up to the next logical record.
        bool packed, unresolvedPacked;
        static readonly Regex packedTokens = new Regex(
            @"(?m)(?<comment>^[ \t]*[;#][^\r\n]*|//[^\r\n]*)|""[^""]*""|(?:(?!//)[^"" \t\r\n\f\v])+|""",
            RegexOptions.Compiled);
        const string legacyJewels = "SCFData/CrystalEdition/SCF_CustomJewels.txt";

        bool LegacyJewelRow(string section, int width)
        {
            return File.Id == legacyJewels && section == "1" && width == 13;
        }

        void ReadPackedIfNeeded(string raw)
        {
            bool mixedEnd = Lines.Any(r => r.Data && r.Fields.Any(f => !f.Quoted && IsEnd(f.Value)));
            bool needsTokenReader = mixedEnd || Lines.Any(r => r.Data && (r.Block == null ||
                Definition(r.Section) != null && Definition(r.Section).Pattern(r.Fields.Count) == null &&
                !LegacyJewelRow(r.Section,r.Fields.Count)));
            if (!needsTokenReader && Sections.Any(d=>d.Mode=="group"))
                needsTokenReader=Blocks.Any(b=>{
                    var d=Definition(b.Section);
                    if(d==null||d.Mode!="group")return false;
                    var members=Rows(b).ToList();
                    return members.Count>0 && (members[0].Fields.Count!=d.Patterns[0].Length ||
                        members.Skip(1).Any(r=>!d.Patterns.Skip(1).Any(p=>p.Length==r.Fields.Count)));
                });
            if (!needsTokenReader) return;

            var tokens = packedTokens.Matches(raw).Cast<Match>()
                .Where(t => !t.Groups["comment"].Success).ToArray();
            var records = new List<Record>();
            var blocks = new List<SectionBlock>();
            int cursor = 0, next = 0;
            while (next < tokens.Length)
            {
                if (IsEnd(tokens[next].Value))
                {
                    AddPackedRecord(raw,tokens,next++,1,new Record{End=true},records,ref cursor);
                    continue;
                }
                var def = Definition(tokens[next].Value);
                if (def == null) break;
                var block = new SectionBlock{Section=def.Id};
                block.Header = new Record{Header=true,Section=def.Id,Block=block};
                AddPackedRecord(raw,tokens,next++,1,block.Header,records,ref cursor);
                int end = next;
                while (end < tokens.Length && !IsEnd(tokens[end].Value)) end++;
                if (end == tokens.Length) break;
                if (def.Mode == "group")
                {
                    string header = def.Patterns[0];
                    if (next + header.Length > end || !PackedMatches(tokens,next,header)) break;
                    AddPackedFields(raw,tokens,ref next,header.Length,block,records,ref cursor);
                }
                if (next < end)
                {
                    // An applicable reader has a single fixed detail width. For an unbound
                    // season or a legacy jewel file, require exactly one matching layout.
                    var candidates = def.Patterns.Skip(def.Mode=="group" ? 1 : 0)
                        .Where(p=>CoreSections.Accepts(File,def.Id,p)).ToList();
                    if (LegacyJewelRow(def.Id,13)) candidates.Add(new string('n',13));
                    var viable = candidates.Where(p=>FitsPackedRows(tokens,next,end,p)).ToArray();
                    if (viable.Length != 1)
                    {
                        if (viable.Length > 1) unresolvedPacked = true;
                        break;
                    }
                    while (next < end)
                        AddPackedFields(raw,tokens,ref next,viable[0].Length,block,records,ref cursor);
                }
                block.End = new Record{End=true,Section=def.Id,Block=block};
                AddPackedRecord(raw,tokens,next++,1,block.End,records,ref cursor);
                blocks.Add(block);
            }
            if (next != tokens.Length || blocks.Count == 0 || (records.Count>0 && records[records.Count-1].Block!=null && !records[records.Count-1].End))
            {
                // Mixed headers/end tokens cannot be edited independently in the physical-row fallback.
                unresolvedPacked |= mixedEnd || Lines.Any(r=>r.Data && r.Block==null);
                return;
            }
            records[records.Count-1].Ending = raw.Substring(cursor);
            Lines.Clear(); Lines.AddRange(records);
            Blocks.Clear(); Blocks.AddRange(blocks);
            packed = true;
        }

        static bool IsEnd(string value){return string.Equals(value,"end",StringComparison.OrdinalIgnoreCase);}
        static bool FitsPackedRows(Match[] tokens,int start,int end,string pattern)
        {
            if ((end-start)%pattern.Length != 0) return false;
            for (int i=start;i<end;i+=pattern.Length)
                if (!PackedMatches(tokens,i,pattern)) return false;
            return true;
        }

        static bool PackedMatches(Match[] tokens,int start,string pattern)
        {
            for (int i=0;i<pattern.Length;i++)
            {
                string token=tokens[start+i].Value;
                if (pattern[i]=='n'){
                    if (!ScriptNumber(token)) return false;
                } else if (token[0]=='"'){
                    if (token.Length<2 || token[token.Length-1]!='"') return false;
                } else if (!char.IsLetter(token[0])) return false;
            }
            return true;
        }

        void AddPackedFields(string raw,Match[] tokens,ref int next,int count,SectionBlock block,List<Record> records,ref int cursor)
        {
            var row=new Record{Section=block.Section,Block=block};
            AddPackedRecord(raw,tokens,next,count,row,records,ref cursor);
            int first=tokens[next].Index;
            for (int i=0;i<count;i++){
                var token=tokens[next+i];
                AddField(row,token.Index-first,token.Length,token.Value[0]=='"');
            }
            next+=count;
        }

        static void AddPackedRecord(string raw,Match[] tokens,int start,int count,Record row,List<Record> records,ref int cursor)
        {
            int first=tokens[start].Index;
            var last=tokens[start+count-1];
            string gap=raw.Substring(cursor,first-cursor);
            if (records.Count>0) records[records.Count-1].Ending=gap;
            else if (gap.Length>0) records.Add(new Record{Raw=gap});
            cursor=last.Index+last.Length;
            row.Raw=raw.Substring(first,cursor-first);
            records.Add(row);
        }

        static void AppendRemovedTrivia(StringBuilder output,Record row)
        {
            if (row.Data){
                var remainder=new StringBuilder(row.Raw);
                foreach (var field in row.Fields.AsEnumerable().Reverse())
                    remainder.Remove(field.Start,field.Length);
                output.Append(remainder);
            }
            output.Append(row.Ending);
        }
    }
}
