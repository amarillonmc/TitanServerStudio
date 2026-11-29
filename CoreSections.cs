using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace TitanServerStudio
{
    internal static class CoreSections
    {
        internal static bool Visible(ConfigFile file, string section)
        {
            if (file.SharedItemEffects != false) return true;
            if (file.Id == "Data34") return section == "0";
            if (file.Id == "Data35") return section != "0";
            return true;
        }

        internal static bool Accepts(ConfigFile file, string section, string pattern)
        {
            if (file.SeasonOptionsPath == null) return true;
            if (file.Id == "Data01" && section != "14" || file.Id == "Data03" && section == "0" && pattern.Length != 4)
            {
                // Both readers consume the Rage Fighter column only with SCFSeason6e1Enabled=1.
                var definition = SectionCatalog.For(file).FirstOrDefault(s => s.Id == section);
                if (definition == null) return true;
                int width = definition.Patterns.Max(s => s.Length);
                bool rageFighter = Settings.GetPrivateProfileInt("Version", "SCFSeason6e1Enabled", 0, file.SeasonOptionsPath) == 1;
                return pattern.Length == (rageFighter ? width : width - 1);
            }
            return true;
        }

        internal static void Validate(TextDocument document)
        {
            switch (document.File.Id)
            {
                case "Data03": ValidateQuests(document); break;
                case "Data16":
                    // Kanturu and the four phase readers each own their state arrays. Zero denotes a scalar or an unbounded section.
                    CheckSectionLimits(document, 6, 4, 3, 19, 4, 3, 0, 6, 0, 6, 0);
                    break;
                case "Data20": ValidateCastle(document); break;
                case "Data21":
                    CheckSectionLimits(document, 20, 0, 20);
                    foreach (var row in document.Lines.Where(r => r.Data && !r.Removed && r.Changed && r.Section == "1"))
                        if (Number(row, 0) < 0 || Number(row, 0) > 6)
                            throw new InvalidDataException(UiText.Get("狼魂要塞的阶段编号范围为 0～6。"));
                    break;
                case "Data23": CheckSectionLimits(document, 200); break;
                case "Data34":
                case "Data35": ValidateItemEffects(document); break;
                case "Data49": ValidateLottery(document); break;
            }
        }

        static int Number(Record row, int field)
        {
            int value;
            if (field >= row.Fields.Count ||
                !int.TryParse(row.Fields[field].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                throw new InvalidDataException(UiText.Get("此字段需要整数。"));
            return value;
        }

        static void ValidateQuests(TextDocument document)
        {
            // Each type 0 header resets its objective count. Type 1 appends to the quest's condition array.
            var conditions = new int[7];
            foreach (var block in document.Blocks.Where(b => !b.Header.Removed && (b.Section == "0" || b.Section == "1")))
            {
                var rows = document.Rows(block).ToList();
                if (rows.Count == 0) continue; // The grouped-record check reports missing headers.
                int id = Number(rows[0], 0);
                if (id < 0 || id >= conditions.Length)
                    throw new InvalidDataException(UiText.Get("本版基础任务的编号范围为 0～6。"));
                if (block.Section == "0")
                {
                    if (rows.Count - 1 > 10)
                        throw new InvalidDataException(UiText.Get("一个基础任务最多有 10 条目标。"));
                    if (rows[0].Fields.Count == 4 && document.ByteCount(rows[0].Fields[3].Value) >= 50)
                        throw new InvalidDataException(UiText.Get("基础任务名称最多为 49 字节。"));
                }
                else
                {
                    conditions[id] += rows.Count - 1;
                    if (conditions[id] > 10)
                        throw new InvalidDataException(UiText.Get("同一基础任务累计最多有 10 条接受条件。"));
                }
            }
        }

        static void ValidateCastle(TextDocument document)
        {
            if (document.Lines.Any(r => r.Data && !r.Removed && r.Section == "0" && Number(r, 0) <= 0))
                throw new InvalidDataException(UiText.Get("攻城周期必须大于零。"));
            CheckSectionLimits(document, 0, 0, 0, 3, 3, 3, 3, 3, 4, 4);
        }

        static void CheckSectionLimits(TextDocument document, params int[] limits)
        {
            var rows = document.Lines.Where(r => r.Data && !r.Removed).ToLookup(r => r.Section);
            for (int section = 0; section < limits.Length; section++)
            {
                int limit = limits[section];
                if (limit > 0 && rows[section.ToString(CultureInfo.InvariantCulture)].Count() > limit)
                    throw new InvalidDataException(string.Format(UiText.Get("第 {0} 段最多有 {1} 条记录。"), section, limit));
            }
        }

        static void ValidateItemEffects(TextDocument document)
        {
            // Load380ItemOptionInfo returns at the first end and consumes only section 0.
            var active = document.Blocks.Where(b => !b.Header.Removed).ToList();
            if ((document.File.Id == "Data34" || document.File.SharedItemEffects == true) &&
                active.Count > 0 && (active[0].Section != "0" || active.Count(b => b.Section == "0") > 1))
                throw new InvalidDataException(UiText.Get("380 装备效果必须写在文件开头的唯一第 0 段。"));
            int effects = 0;
            foreach (var row in document.Lines.Where(r => r.Data && !r.Removed))
            {
                if (row.Section == "1" || row.Section == "2") effects++;
                else if (row.Section != "0") continue;
                if (row.Changed) CheckItemCode(row);
            }
            if (effects > 100)
                throw new InvalidDataException(UiText.Get("附加效果的第 1、2 段合计最多有 100 条记录。"));
        }

        static void ValidateLottery(TextDocument document)
        {
            var groups = document.Lines.Where(r => r.Data && !r.Removed).ToLookup(r => r.Section);
            foreach (var row in groups["0"].Where(r => r.Changed))
                if (Number(row, 0) < 3 || Number(row, 0) > 19)
                    throw new InvalidDataException(UiText.Get("混沌卡片的奖励组编号范围为 3～19。"));
            for (int section = 3; section < 20; section++)
            {
                var items = groups[section.ToString(CultureInfo.InvariantCulture)];
                if (items.Count() > 130)
                    throw new InvalidDataException(UiText.Get("混沌卡片的每个奖励组最多有 130 件物品。"));
                foreach (var row in items.Where(r => r.Changed)) CheckItemCode(row);
            }
        }

        static void CheckItemCode(Record row)
        {
            int group = Number(row, 0), index = Number(row, 1);
            if (group < 0 || group >= 16 || index < 0 || index >= 512)
                throw new InvalidDataException(UiText.Get("物品组范围为 0～15，组内编号范围为 0～511。"));
        }
    }
}
