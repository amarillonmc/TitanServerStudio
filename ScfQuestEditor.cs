using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace TitanServerStudio
{
    internal sealed class ScfQuestEditor : UserControl, IEditor, ISectionNavigation
    {
        readonly ScfQuestDocument doc;
        readonly ConfigFile file;
        readonly FileBatch batch = new FileBatch();
        readonly Action changed;
        readonly ComboBox groups = Selector(300), parts = Selector(206), commands = Selector(150);
        readonly DataGridView grid = new DataGridView();
        readonly Button add, clone, remove, cloneGroup, removeGroup, addStage, removeStage;
        bool binding;
        static ComboBox Selector(int width)
        {
            return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width };
        }
        QuestGroup Group { get { return groups.SelectedIndex < 0 ? null : doc.Groups[groups.SelectedIndex]; } }
        QuestPart Part { get { return Group == null || parts.SelectedIndex < 0 ? null : Group.Parts[parts.SelectedIndex]; } }
        Record Selected { get { return grid.CurrentRow == null ? null : grid.CurrentRow.Tag as Record; } }

        internal ScfQuestEditor(Profile profile, ConfigFile file, Action changed)
        {
            this.file = file; this.changed = changed;
            var common = Settings.ReadIni(Path.Combine(profile.Root, "SCFData", "SCF_Common.ini"), profile.Settings.CodePage);
            bool rage = Settings.Value(common, "Version", "SCFSeason6e1Enabled", "0") == "1";
            doc = new ScfQuestDocument(file, batch.Track(file.PathName), profile.Settings.CodePage, rage);
            Dock = DockStyle.Fill;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
            Controls.Add(layout);
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var top = UI.Bar(); layout.Controls.Add(top, 0, 0);
            top.Controls.Add(UI.Label("任务")); top.Controls.Add(groups);
            UI.Button(top, "新增任务", () => Change(() => Bind(doc.AddGroup(), 0)));
            cloneGroup = UI.Button(top, "复制任务", () => Change(() => Bind(doc.CloneGroup(Group), 0)));
            removeGroup = UI.Button(top, "删除任务", () => Change(() => {
                if (Group == null || !Confirm("删除当前任务及其全部配置？")) return;
                int index = groups.SelectedIndex; doc.DeleteGroup(Group); Bind(index, 0);
            }));
            addStage = UI.Button(top, "新增阶段", () => Change(() => {
                int index = groups.SelectedIndex; doc.AddStage(Group); Bind(index, doc.Groups[index].Parts.Count - 3);
            }));
            removeStage = UI.Button(top, "删除阶段", () => Change(() => {
                if (Part == null || Part.Stage == 0 || !Confirm("删除当前阶段及其全部分支？")) return;
                int index = groups.SelectedIndex; int prior = parts.SelectedIndex; doc.DeleteStage(Group, Part.Stage); Bind(index, prior);
            }));
            var bar = UI.Bar(); layout.Controls.Add(bar, 0, 1);
            bar.Controls.Add(UI.Label("分段")); bar.Controls.Add(parts); bar.Controls.Add(commands);
            add = UI.Button(bar, "新增", () => EditRow(false));
            clone = UI.Button(bar, "复制行", () => EditRow(true));
            remove = UI.Button(bar, "删除行", () => Change(() => {
                if (Selected == null) return;
                int index = groups.SelectedIndex, part = parts.SelectedIndex;
                doc.DeleteRow(Part, Selected); Bind(index, part);
            }));
            grid.Dock = DockStyle.Fill; grid.AllowUserToAddRows = false; grid.AllowUserToDeleteRows = false;
            grid.AllowUserToOrderColumns = false; grid.MultiSelect = false; grid.BackgroundColor = Color.White;
            grid.RowHeadersWidth = 45; grid.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
            layout.Controls.Add(grid, 0, 2);
            grid.CellValueChanged += (s,e) => {
                if (binding || e.RowIndex < 0 || e.ColumnIndex < 0) return;
                var r = grid.Rows[e.RowIndex].Tag as Record;
                if (r == null || e.ColumnIndex >= r.Fields.Count) return;
                r.Fields[e.ColumnIndex].Value = Convert.ToString(grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value);
                if (Part != null && Part.Name == ScfQuestDocument.Definition)
                {
                    binding = true;
                    try { groups.Items[groups.SelectedIndex] = Caption(Group, groups.SelectedIndex); }
                    finally { binding = false; }
                }
                changed();
            };
            groups.SelectedIndexChanged += (s,e) => { if (!binding) Bind(groups.SelectedIndex, 0); };
            parts.SelectedIndexChanged += (s,e) => { if (!binding) Bind(groups.SelectedIndex, parts.SelectedIndex); };
            Bind(0, 0);
        }
        void Change(Action action)
        {
            UI.Try(this, () => { Finish(); action(); changed(); });
        }
        bool Confirm(string text)
        {
            return MessageBox.Show(this, UiText.Get(text), UiText.Get("删除"), MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }
        void EditRow(bool copy)
        {
            Change(() => {
                if (Part == null || (copy && Selected == null)) return;
                int group = groups.SelectedIndex, part = parts.SelectedIndex;
                Record row = doc.AddRow(Group, Part, commands.SelectedItem as string, copy ? Selected : null);
                Bind(group, part, row);
            });
        }
        string Caption(QuestGroup group, int index)
        {
            return doc.Script ? UiText.Get("自定义任务") + " " + (index + 1) :
                group.First.Fields[1].Value + " / " + group.First.Fields[0].Value + "   " + group.First.Fields[3].Value;
        }
        void Bind(int index, int partIndex, Record select = null)
        {
            Finish();
            binding = true;
            try
            {
                groups.Items.Clear(); parts.Items.Clear(); commands.Items.Clear();
                for (int i = 0; i < doc.Groups.Count; i++) groups.Items.Add(Caption(doc.Groups[i], i));
                if (doc.Groups.Count > 0)
                {
                    groups.SelectedIndex = Math.Max(0, Math.Min(index, doc.Groups.Count - 1));
                    foreach (var p in Group.Parts) parts.Items.Add((p.Stage == 0 ? "" : p.Stage + " · ") + UiText.Get(p.Name));
                    parts.SelectedIndex = Math.Max(0, Math.Min(partIndex, Group.Parts.Count - 1));
                }
                commands.Visible = doc.Script && Part != null;
                addStage.Visible = removeStage.Visible = doc.Script;
                cloneGroup.Visible = !doc.Script;
                cloneGroup.Enabled = Group != null;
                addStage.Enabled = removeGroup.Enabled = Group != null;
                removeStage.Enabled = Part != null && Part.Stage > 0;
                bool edit = Part != null && Part.Name != ScfQuestDocument.Definition;
                add.Visible = clone.Visible = remove.Visible = edit;
                grid.Rows.Clear(); grid.Columns.Clear();
                if (Part == null) return;
                string[] labels;
                if (doc.Script)
                {
                    commands.Items.AddRange(ScfQuestDocument.Choices(Part.Name)); commands.SelectedIndex = 0;
                    labels = new[] {UiText.Get("指令"), UiText.Get("参数或文本"), UiText.Get("击杀数量")};
                }
                else
                {
                    int width = Part.Name == ScfQuestDocument.Definition ? 6 : Part.Name == ScfQuestDocument.Rewards ? 13 :
                        Part.Rows.Select(r => r.Fields.Count).DefaultIfEmpty(doc.RequirementWidth).Max();
                    labels = TableColumns.For(file, "", width == 19 ? 20 : width, Part.Rows).Take(width).ToArray();
                }
                foreach (string label in labels)
                {
                    int i = grid.Columns.Add("f" + grid.Columns.Count, label);
                    grid.Columns[i].SortMode = DataGridViewColumnSortMode.NotSortable;
                    grid.Columns[i].Width = doc.Script ? (i == 0 ? 155 : i == 1 ? 410 : 110) :
                        Part.Name == ScfQuestDocument.Definition && i == 3 ? 310 : Math.Max(85, Math.Min(190, label.Length * 12 + 15));
                }
                foreach (var row in Part.Rows)
                {
                    int i = grid.Rows.Add(row.Fields.Take(labels.Length).Select(f => f.Value).Cast<object>().ToArray());
                    var view = grid.Rows[i]; view.Tag = row; view.HeaderCell.Value = (i + 1).ToString();
                    if (doc.Script) view.Cells[0].ReadOnly = true;
                    for (int j = row.Fields.Count; j < labels.Length; j++)
                    { view.Cells[j].ReadOnly = true; view.Cells[j].Style.BackColor = SystemColors.Control; }
                    if (row == select) grid.CurrentCell = view.Cells[doc.Script ? 1 : 0];
                }
            }
            finally { binding = false; }
        }
        public bool Dirty { get { return doc.Text.Dirty; } }
        public EditorPosition CapturePosition(){
            return new EditorPosition{Group=groups.SelectedIndex,Format=parts.SelectedIndex,Row=grid.CurrentCellAddress.Y,Column=grid.CurrentCellAddress.X};
        }
        public void RestoreSelection(EditorPosition p){Bind(p.Group,p.Format);p.Locate(grid);}
        public void Finish() { if (grid.IsCurrentCellInEditMode && !grid.EndEdit()) throw new InvalidOperationException(UiText.Get("当前单元格无法提交。")); }
        public void RefreshLanguage() { Bind(groups.SelectedIndex, parts.SelectedIndex, Selected); }
        public int[] Routes() { return new[] {file.Command}; }
        public void Save() { Finish(); batch.Put(file.PathName, doc.Encode()); batch.Commit(); }
    }
}
