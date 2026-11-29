using System;
using System.IO;
using System.Linq;

namespace TitanServerStudio
{
    internal static class ScfSections
    {
        const string Jewels = "SCFData/CrystalEdition/SCF_CustomJewels.txt";
        const string Sockets = "SCFData/Items/SCF_SocketOptions.txt";

        internal static void Normalize(TextDocument doc)
        {
            if (doc.File.Id != Jewels) return;
            // The supplied 13-column file predates MaxNumberSokets at index 12.
            // A virtual zero (no limit) keeps the original chance in the last column.
            foreach (var row in doc.Lines.Where(r => r.Data && r.Section == "1" && r.Fields.Count == 13))
                row.Fields.Insert(12, new FieldValue { Start = row.Fields[12].Start, Original = "0", Value = "0" });
        }

        internal static void PrepareSave(TextDocument doc)
        {
            if (!doc.Dirty) return;
            if (doc.File.Id == "GameServer/SCF_GMSystem.txt"){
                var rows=doc.Lines.Where(r=>r.Data&&!r.Removed&&r.Section=="1").ToList();
                if(rows.Count>100)throw new InvalidDataException(UiText.Get("GM 权限表最多容纳 100 个角色。"));
                foreach(var row in rows.Where(r=>r.Changed)){
                    string name=row.Fields[0].Value;
                    if(string.IsNullOrEmpty(name)||doc.ByteCount(name)>10||name=="end")
                        throw new InvalidDataException(UiText.Get("GM 角色名须为 1～10 字节，且不能使用分段结束词 end。"));
                }
            }
            string id = Path.GetFileName(doc.File.Id ?? "");
            if (doc.File.Id != null && (doc.File.Id.StartsWith("SCFData/", StringComparison.OrdinalIgnoreCase) ||
                doc.File.Id == "GameServer/SCF_GMSystem.txt"))
            {
                foreach (var row in doc.Lines.Where(r => r.Data && !r.Removed && r.Changed))
                    ValidateRow(doc, id, row);
            }
            if (doc.File.Id == Sockets)
            {
                // ReadConfig.cpp dispatches by the numeric ID, but runs exactly seven iterations.
                var present = doc.Blocks.Where(b => !b.Header.Removed).Select(b => b.Section).ToArray();
                if (present.Distinct().Count() != present.Length || present.Any(s => doc.Definition(s) == null))
                    throw new InvalidDataException(UiText.Get("镶嵌属性需要 1 到 7 的七个不同段号。"));
                int[] limits = {6, 5, 5, 6, 4, 1, 1};
                for (int i = 0; i < limits.Length; i++)
                {
                    string section = (i + 1).ToString();
                    if (doc.Lines.Count(r => r.Data && !r.Removed && r.Section == section) > limits[i])
                        throw new InvalidDataException(string.Format(UiText.Get("镶嵌属性第 {0} 段最多容纳 {1} 行。"), section, limits[i]));
                }
                foreach (var section in doc.Sections.Where(d => !present.Contains(d.Id)))
                    doc.AddBlock(section.Id);
            }
            if (doc.File.Id != Jewels) return;
            foreach (var row in doc.Lines.Where(r => r.Data && !r.Removed && !r.Added && r.Section == "1" && r.Fields.Count == 14))
            {
                var maxSockets = row.Fields[12];
                if (maxSockets.Length != 0) continue;
                row.Raw = row.Raw.Insert(maxSockets.Start, "0\t");
                maxSockets.Length = 1;
                row.Fields[13].Start += 2;
            }
        }

        static void Range(Record row, int column, int low, int high)
        {
            int value;
            if (!int.TryParse(row.Fields[column].Value, out value) || value < low || value > high)
                throw new InvalidDataException(string.Format(UiText.Get("第 {0} 段第 {1} 列须为 {2} 到 {3} 之间的整数。"),
                    row.Section, column + 1, low, high));
        }

        static void MaxText(TextDocument doc, Record row, int column, int capacity)
        {
            if (doc.ByteCount(row.Fields[column].Value ?? "") > capacity)
                throw new InvalidDataException(string.Format(UiText.Get("第 {0} 段第 {1} 列最多容纳 {2} 字节。"),
                    row.Section, column + 1, capacity));
        }

        static void ValidateRow(TextDocument doc, string id, Record row)
        {
            switch (id)
            {
                case "SCF_CustomWings.txt":
                    Range(row, 0, 0, 54);
                    if (row.Section == "1" || row.Section == "2") Range(row, 3, 1, 255);
                    break;
                case "SCF_SwampEvent.dat":
                    if (row.Section == "0") { Range(row, 0, 1, 4); MaxText(doc, row, 3, 19); }
                    if (row.Section == "1") Range(row, 0, 1, 255);
                    break;
                case "SCF_ImperialGuardian.dat": Range(row, 0, 0, 3); break;
                case "SCF_SkyEvent.dat": Range(row, 0, 1, 5); break;
                case "SCF_GMSystem.txt": MaxText(doc, row, 0, 10); break;
                case "SCF_QaA.txt":
                    if (row.Section == "2") { MaxText(doc, row, 1, 99); MaxText(doc, row, 2, 1); }
                    if (row.Section == "3") MaxText(doc, row, 1, 99);
                    break;
                case "SCF_TitanRank.txt":
                    if (row.Section == "0") MaxText(doc, row, 2, 99);
                    if (row.Section == "1") MaxText(doc, row, 5, 99);
                    if (row.Section != "0") Range(row, 0, 0, 49);
                    break;
                case "SCF_VIPBag.txt": MaxText(doc, row, 14, 511); MaxText(doc, row, 15, 511); break;
            }
        }
    }
}
