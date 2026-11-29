using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace TitanServerStudio
{
    internal sealed class QuestPart
    {
        internal string Name;
        internal int Stage;
        internal Record Before;
        internal readonly List<Record> Rows = new List<Record>();
    }

    internal sealed class QuestGroup
    {
        internal Record First, Last;
        internal readonly List<QuestPart> Parts = new List<QuestPart>();
        internal QuestPart Part(string name, int stage = 0)
        {
            var part = new QuestPart { Name = name, Stage = stage };
            Parts.Add(part);
            return part;
        }
    }

    // QuestS5Info.cpp:1170 reads an unnumbered header, terminated requirements and
    // terminated rewards. CustomQuest.cpp:310 reads explicitly nested state commands.
    internal sealed class ScfQuestDocument
    {
        internal const string Definition = "任务定义", Requirements = "任务条件", Rewards = "任务奖励";
        internal const string Commands = "任务命令", State = "阶段条件", Success = "完成分支", Failure = "未完成分支";
        internal const string SeriesId = "SCFData/SCF_Quest.txt";
        internal readonly TextDocument Text;
        internal readonly List<QuestGroup> Groups = new List<QuestGroup>();
        internal readonly bool Script;
        internal readonly int RequirementWidth;
        internal static readonly string[] StateCommands = ("TITLE TEXT LEVEL MASTERLEVEL ZEN RESET QUEST CLASS I_TYPE I_INDEX I_LEVEL " +
            "I_OPT I_LUCK I_SKILL I_DUR I_EXC I_COUNT LEVELUP LEVELUPPOINT MASTERPOINT MONSTER_KILL").Split(' ');
        internal ScfQuestDocument(ConfigFile file, byte[] data, int codepage, bool rageFighter)
        {
            Text = new TextDocument(file, data, codepage);
            Script = file.Id != SeriesId;
            RequirementWidth = rageFighter ? 20 : 19;
            Index();
        }

        static InvalidDataException Error(string message) { return new InvalidDataException(UiText.Get(message)); }
        static bool IsText(string command) { return command == "TITLE" || command == "TEXT" || command == "CMD_ACCEPT" || command == "CMD_DONE"; }
        internal static string[] Choices(string name)
        {
            if (name == Commands) return new[] { "CMD_ACCEPT", "CMD_DONE" };
            if (name == Failure) return new[] { "TITLE", "TEXT", "QUEST" };
            return StateCommands;
        }
        void Index()
        {
            Groups.Clear();
            var tokens = Text.Lines.Where(r => !r.Removed && (r.Data || r.End)).ToArray();
            if (Script) ReadScript(tokens);
            else ReadSeries(tokens);
        }
        void ReadSeries(Record[] lines)
        {
            int i = 0;
            while (i < lines.Length)
            {
                var g = new QuestGroup { First = lines[i++] };
                if (g.First.Fields.Count != 6) throw Error("任务定义需要 6 个字段。");
                var head = g.Part(Definition);
                head.Rows.Add(g.First);
                var req = g.Part(Requirements);
                while (i < lines.Length && !lines[i].End)
                {
                    if (lines[i].Fields.Count != 20 && lines[i].Fields.Count != 19) throw Error("任务条件需要 19 或 20 个字段。");
                    req.Rows.Add(lines[i++]);
                }
                if (i == lines.Length) throw Error("任务条件缺少 end。");
                req.Before = lines[i++];
                var rewards = g.Part(Rewards);
                while (i < lines.Length && !lines[i].End)
                {
                    if (lines[i].Fields.Count != 13) throw Error("任务奖励需要 13 个字段。");
                    rewards.Rows.Add(lines[i++]);
                }
                if (i == lines.Length) throw Error("任务奖励缺少 end。");
                g.Last = rewards.Before = lines[i++];
                Groups.Add(g);
            }
        }
        void ReadScript(Record[] lines)
        {
            QuestGroup g = null;
            QuestPart part = null, state = null, success = null, failure = null;
            int stage = 0;
            foreach (var row in lines)
            {
                string token = row.Fields.Count == 1 ? row.Fields[0].Value : "";
                switch (token)
                {
                    case "BEGIN_QUEST":
                        if (g != null) throw Error("任务脚本的开始与结束标记不匹配。");
                        g = new QuestGroup { First = row }; Groups.Add(g);
                        part = g.Part(Commands); stage = 0; break;
                    case "BEGIN_STATE":
                        if (g == null || part != g.Parts[0]) throw Error("任务脚本的开始与结束标记不匹配。");
                        if (part.Before == null) part.Before = row;
                        state = g.Part(State, ++stage); success = g.Part(Success, stage); failure = g.Part(Failure, stage);
                        part = state; break;
                    case "IF_FINISH":
                        if (state == null || part != state || state.Before != null) throw Error("任务脚本的开始与结束标记不匹配。");
                        state.Before = row; part = success; break;
                    case "ELSE_FINISH":
                        if (success == null || part != success) throw Error("任务脚本的开始与结束标记不匹配。");
                        success.Before = row; part = failure; break;
                    case "END_FINISH":
                        if (success == null || (part != success && part != failure)) throw Error("任务脚本的开始与结束标记不匹配。");
                        if (success.Before == null) success.Before = row;
                        failure.Before = row; part = state; break;
                    case "END_STATE":
                        if (state == null || part != state) throw Error("任务脚本的开始与结束标记不匹配。");
                        if (state.Before == null) state.Before = row;
                        if (success.Before == null) success.Before = row;
                        if (failure.Before == null) failure.Before = row;
                        state = success = failure = null; part = g.Parts[0]; break;
                    case "END_QUEST":
                        if (g == null || state != null) throw Error("任务脚本的开始与结束标记不匹配。");
                        g.Last = row; if (part.Before == null) part.Before = row;
                        g = null; part = null; break;
                    default:
                        if (part != null) part.Rows.Add(row);
                        break;
                }
            }
            if (g != null) throw Error("任务脚本的开始与结束标记不匹配。");
        }

        Record NewRow(params string[] values)
        {
            var row = new Record { Added = true, Ending = Text.Newline };
            foreach (string value in values) row.Fields.Add(new FieldValue { Value = value });
            return row;
        }
        Record End()
        {
            return new Record { End = true, Raw = "end", Added = true, Ending = Text.Newline };
        }
        Record Numeric(int width) { return NewRow(Enumerable.Repeat("0", width).ToArray()); }
        static void Set(Record row, int at, string value, bool quoted = false)
        {
            row.Fields[at].Value = value; row.Fields[at].Quoted = quoted;
        }
        internal int AddGroup()
        {
            if (Script)
            {
                if (Groups.Count != 0) throw Error("每个自定义任务文件使用一个任务，请在其中新增阶段。");
                Text.Lines.Add(NewRow("BEGIN_QUEST")); Text.Lines.Add(NewRow("END_QUEST"));
            }
            else
            {
                if (Groups.Count >= 100) throw Error("系列任务最多容纳 100 组。");
                var head = Numeric(6); var rew = Numeric(13);
                string group = Groups.Count == 0 ? "0" : Groups.Last().First.Fields[1].Value;
                var ids = new HashSet<string>(Groups.SelectMany(q => q.Parts.SelectMany(p => p.Rows))
                    .Where(r => r.Fields[1].Value == group).Select(r => r.Fields[0].Value));
                int id = 0; while (ids.Contains(id.ToString()) || ids.Contains((id + 1).ToString())) id++;
                Set(head, 0, id.ToString()); Set(head, 1, group); Set(head, 3, "Quest", true);
                Set(rew, 0, (id + 1).ToString()); Set(rew, 1, group); Set(rew, 2, "1");
                Text.Lines.AddRange(new[] { head, End(), rew, End() });
            }
            Index();
            return Groups.Count - 1;
        }
        internal void DeleteGroup(QuestGroup group)
        {
            int start = Text.Lines.IndexOf(group.First), stop = Text.Lines.IndexOf(group.Last);
            foreach (var row in Text.Lines.GetRange(start, stop - start + 1)) row.Removed = true;
            Index();
        }
        internal int CloneGroup(QuestGroup group)
        {
            if (Script || Groups.Count >= 100) throw Error("系列任务最多容纳 100 组。");
            string family = group.First.Fields[1].Value;
            int[] used = Groups.SelectMany(g => g.Parts).SelectMany(p => p.Rows)
                .Where(r => r.Fields[1].Value == family).Select(r => int.Parse(r.Fields[0].Value)).ToArray();
            int[] source = group.Parts.SelectMany(p => p.Rows).Select(r => int.Parse(r.Fields[0].Value)).ToArray();
            // Preserve equal IDs across requirements/rewards and their offsets from the quest ID.
            int offset = Math.Max(0, used.Max() + 1 - source.Min());
            if ((long)source.Max() + offset > ushort.MaxValue) throw Error("任务编号已超出 65535。");
            var rows = new List<Record>();
            foreach (var part in group.Parts)
            {
                foreach (var original in part.Rows)
                {
                    var copy = NewRow(original.Fields.Select(f => f.Value).ToArray());
                    for (int i = 0; i < copy.Fields.Count; i++) copy.Fields[i].Quoted = original.Fields[i].Quoted;
                    Set(copy, 0, (int.Parse(original.Fields[0].Value) + offset).ToString());
                    rows.Add(copy);
                }
                if (part.Name != Definition) rows.Add(End());
            }
            Text.Lines.AddRange(rows); Index(); return Groups.Count - 1;
        }
        internal void AddStage(QuestGroup group)
        {
            if (!Script || group.Parts.Count(p => p.Name == State) >= 10) throw Error("每个自定义任务最多容纳 10 个阶段。");
            Text.Lines.InsertRange(Text.Lines.IndexOf(group.Last),
                new[] {NewRow("BEGIN_STATE"), NewRow("IF_FINISH"), NewRow("ELSE_FINISH"), NewRow("END_FINISH"), NewRow("END_STATE")});
            Index();
        }
        internal void DeleteStage(QuestGroup group, int stage)
        {
            var markers = Text.Lines.Skip(Text.Lines.IndexOf(group.First) + 1).TakeWhile(r => r != group.Last)
                .Where(r => !r.Removed && r.Data && r.Fields.Count == 1).ToList();
            var first = markers.Where(r => r.Fields[0].Value == "BEGIN_STATE").ElementAt(stage - 1);
            var last = markers.Skip(markers.IndexOf(first)).First(r => r.Fields[0].Value == "END_STATE");
            int start = Text.Lines.IndexOf(first);
            foreach (var row in Text.Lines.GetRange(start, Text.Lines.IndexOf(last) - start + 1)) row.Removed = true;
            Index();
        }
        internal Record AddRow(QuestGroup group, QuestPart part, string command, Record clone = null)
        {
            if (part.Name == Definition) throw Error("每组任务只能有一行定义。");
            if (!Script && part.Rows.Count >= 75) throw Error("每组任务的条件和奖励各自最多容纳 75 行。");
            int at = Text.Lines.IndexOf(part.Before);
            Record row;
            if (clone != null)
            {
                if (!part.Rows.Contains(clone)) throw Error("请选择本段中的记录。");
                row = NewRow(clone.Fields.Select(f => f.Value).ToArray());
                for (int i = 0; i < clone.Fields.Count; i++) row.Fields[i].Quoted = clone.Fields[i].Quoted;
                at = Text.Lines.IndexOf(clone) + 1;
            }
            else if (Script)
            {
                if (!Choices(part.Name).Contains(command)) throw Error("请选择本段支持的指令。");
                row = command == "MONSTER_KILL" ? NewRow(command, "0", "1") : NewRow(command, IsText(command) ? "" : "0");
                row.Fields[1].Quoted = IsText(command);
                string next = part.Before.Fields[0].Value;
                if ((part.Name == Success || part.Name == Failure) && next == "END_STATE")
                {
                    Text.Lines.InsertRange(at, new[] {NewRow("IF_FINISH"), NewRow("END_FINISH")});
                    at++;
                    if (part.Name == Failure) Text.Lines.Insert(at++, NewRow("ELSE_FINISH"));
                }
                else if (part.Name == Failure && next == "END_FINISH" &&
                    group.Parts.First(p => p.Stage == part.Stage && p.Name == Success).Before == part.Before)
                    Text.Lines.Insert(at++, NewRow("ELSE_FINISH"));
            }
            else
            {
                row = Numeric(part.Name == Requirements ? RequirementWidth : 13);
                int headId = int.Parse(group.First.Fields[0].Value, CultureInfo.InvariantCulture);
                Set(row, 0, (headId + 1).ToString()); Set(row, 1, group.First.Fields[1].Value); Set(row, 2, "1");
            }
            Text.Lines.Insert(at, row); Index(); return row;
        }
        internal void DeleteRow(QuestPart part, Record row)
        {
            if (!part.Rows.Contains(row)) throw Error("请选择本段中的记录。");
            if (part.Name == Definition) throw Error("每组任务只能有一行定义。");
            if (part.Name == Rewards && part.Rows.Count == 1) throw Error("GS 需要至少一行奖励来结束该任务。");
            row.Removed = true; Index();
        }

        internal byte[] Encode()
        {
            if (!Text.Dirty) return Text.Encode();
            foreach (QuestGroup group in Groups)
            {
                if (!Script && group.Parts[2].Rows.Count == 0) throw Error("GS 需要至少一行奖励来结束该任务。");
                foreach (QuestPart part in group.Parts)
                    foreach (Record row in part.Rows)
                    {
                        if (part.Name == Requirements && row.Fields.Count != RequirementWidth)
                            throw Error("条件列数与 SCFSeason6e1Enabled 开关不一致。");
                        if (!row.Changed) continue;
                        string cmd = Script ? row.Fields[0].Value : "";
                        for (int i = Script ? 1 : 0; i < row.Fields.Count; i++)
                        {
                            string value = row.Fields[i].Value ?? "";
                            int limit = part.Name == Definition && i == 3 ? 49 :
                                Script && i == 1 && IsText(cmd) ? (cmd == "TITLE" ? 49 : cmd == "TEXT" ? 999 : 19) : 0;
                            if (limit > 0)
                            {
                                if (Text.ByteCount(value) > limit) throw Error("文本超出服务端字段的字节上限。");
                            }
                            else if (row.Fields[i].Quoted || !TextDocument.ScriptNumber(value) ||
                                !int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))
                                throw Error("数值字段需要整数。");
                        }
                    }
            }
            return Text.Encode();
        }
    }
}
