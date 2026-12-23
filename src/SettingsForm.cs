using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace RemindAssistant
{
    /// <summary>提醒项与全局设置窗口。打开时编辑一份配置副本，点“保存”后通过 Result 返回。</summary>
    public class SettingsForm : Form
    {
        private readonly AppConfig _work;
        private bool _loading;
        private int _sel = -1;

        private ListBox _list;
        private TextBox _nameBox, _msgBox;
        private ComboBox _kindBox;
        private NumericUpDown _intervalNum, _contractNum, _relaxNum, _setsNum, _snoozeNum;
        private CheckBox _enabledChk, _soundChk, _dndChk, _autoStartChk;
        private ComboBox _soundPresetBox;
        private Button _trySoundBtn, _pickSoundBtn;
        private Label _soundFileLbl;
        private ToolTip _tip;
        private string _pendingSoundFile = "";
        private DateTimePicker _dndStartPicker, _dndEndPicker;
        private GroupBox _kegelGroup;
        private Button _addBtn, _delBtn, _tryBtn, _okBtn, _cancelBtn;

        public AppConfig Result { get { return _work; } }

        /// <summary>点击“立即试一下”时触发，参数为构造好的预览提醒项</summary>
        public event Action<ReminderItem> TestRequested;

        public SettingsForm(AppConfig config)
        {
            _work = config.Clone();

            AutoScaleMode = AutoScaleMode.None;
            Text = "提醒助手 · 设置";
            Icon = PetAssets.CreateHeadIcon();
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(820, 594);
            Font = new Font("Microsoft YaHei UI", 9f);

            BuildUi();
            LoadList();
            LoadGlobal();
            if (_work.Reminders.Count > 0) _list.SelectedIndex = 0;
            else DisableEditor();
            ApplyDpiScale();
        }

        // 系统 DPI > 100% 时需要手动缩放整个窗口（含字体）
        private void ApplyDpiScale()
        {
            try
            {
                float scale = NativeMethods.GetDpiScale();
                if (Math.Abs(scale - 1f) > 0.01f) Scale(new SizeF(scale, scale));
            }
            catch { }
        }

        private void BuildUi()
        {
            // ---------- 提醒项 ----------
            GroupBox gItems = new GroupBox();
            gItems.Text = "提醒项";
            gItems.Location = new Point(12, 10);
            gItems.Size = new Size(796, 404);
            Controls.Add(gItems);

            _list = new ListBox();
            _list.Location = new Point(14, 26);
            _list.Size = new Size(216, 330);
            _list.IntegralHeight = false;
            _list.SelectedIndexChanged += OnSelectChanged;
            gItems.Controls.Add(_list);

            _addBtn = MakeButton(gItems, "新增", new Point(14, 362), new Size(104, 30));
            _addBtn.Click += OnAdd;
            _delBtn = MakeButton(gItems, "删除", new Point(126, 362), new Size(104, 30));
            _delBtn.Click += OnDelete;

            AddLabel(gItems, "名称", 244, 30);
            _nameBox = new TextBox();
            _nameBox.Location = new Point(300, 26);
            _nameBox.Size = new Size(240, 26);
            _nameBox.TextChanged += OnFieldChanged;
            gItems.Controls.Add(_nameBox);

            _enabledChk = new CheckBox();
            _enabledChk.Text = "启用";
            _enabledChk.Location = new Point(560, 25);
            _enabledChk.Size = new Size(90, 24);
            _enabledChk.CheckedChanged += OnFieldChanged;
            gItems.Controls.Add(_enabledChk);

            AddLabel(gItems, "提醒内容", 244, 66);
            _msgBox = new TextBox();
            _msgBox.Location = new Point(300, 62);
            _msgBox.Size = new Size(486, 58);
            _msgBox.Multiline = true;
            _msgBox.ScrollBars = ScrollBars.Vertical;
            _msgBox.TextChanged += OnFieldChanged;
            gItems.Controls.Add(_msgBox);

            AddLabel(gItems, "触发间隔", 244, 132);
            _intervalNum = MakeNum(gItems, new Point(300, 128), new Size(76, 26), 1, 1440);
            _intervalNum.ValueChanged += OnFieldChanged;
            AddLabel(gItems, "分钟", 382, 132);

            AddLabel(gItems, "提醒类型", 244, 174);
            _kindBox = new ComboBox();
            _kindBox.Location = new Point(300, 170);
            _kindBox.Size = new Size(160, 26);
            _kindBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _kindBox.Items.Add("普通提醒");
            _kindBox.Items.Add("提肛训练");
            _kindBox.SelectedIndexChanged += OnKindChanged;
            gItems.Controls.Add(_kindBox);

            _kegelGroup = new GroupBox();
            _kegelGroup.Text = "提肛训练参数";
            _kegelGroup.Location = new Point(244, 208);
            _kegelGroup.Size = new Size(542, 72);
            gItems.Controls.Add(_kegelGroup);

            AddLabel(_kegelGroup, "收缩", 14, 30);
            _contractNum = MakeNum(_kegelGroup, new Point(54, 26), new Size(64, 26), 1, 60);
            _contractNum.ValueChanged += OnFieldChanged;
            AddLabel(_kegelGroup, "秒", 122, 30);

            AddLabel(_kegelGroup, "放松", 162, 30);
            _relaxNum = MakeNum(_kegelGroup, new Point(202, 26), new Size(64, 26), 1, 60);
            _relaxNum.ValueChanged += OnFieldChanged;
            AddLabel(_kegelGroup, "秒", 270, 30);

            AddLabel(_kegelGroup, "组数", 310, 30);
            _setsNum = MakeNum(_kegelGroup, new Point(350, 26), new Size(64, 26), 1, 100);
            _setsNum.ValueChanged += OnFieldChanged;
            AddLabel(_kegelGroup, "组", 418, 30);

            Label hint = new Label();
            hint.Text = "规则：每组先「收缩」N 秒，再「放松」M 秒，循环完成设定组数。\r\n修改后点击右下角「保存」生效；「立即试一下」可不保存直接预览。";
            hint.ForeColor = Color.FromArgb(110, 120, 125);
            hint.Location = new Point(244, 292);
            hint.Size = new Size(542, 56);
            gItems.Controls.Add(hint);

            _tryBtn = MakeButton(gItems, "立即试一下", new Point(664, 362), new Size(122, 30));
            _tryBtn.Click += OnTry;

            // ---------- 全局设置 ----------
            GroupBox gGlobal = new GroupBox();
            gGlobal.Text = "全局设置";
            gGlobal.Location = new Point(12, 422);
            gGlobal.Size = new Size(796, 104);
            Controls.Add(gGlobal);

            _soundChk = new CheckBox();
            _soundChk.Text = "提示音";
            _soundChk.Location = new Point(16, 26);
            _soundChk.Size = new Size(70, 24);
            gGlobal.Controls.Add(_soundChk);

            _soundPresetBox = new ComboBox();
            _soundPresetBox.Location = new Point(92, 23);
            _soundPresetBox.Size = new Size(160, 26);
            _soundPresetBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _soundPresetBox.Items.AddRange(SoundService.PresetNames);
            gGlobal.Controls.Add(_soundPresetBox);

            _trySoundBtn = MakeButton(gGlobal, "试听", new Point(260, 22), new Size(54, 28));
            _trySoundBtn.Click += OnPreviewSound;
            _pickSoundBtn = MakeButton(gGlobal, "选择文件…", new Point(320, 22), new Size(88, 28));
            _pickSoundBtn.Click += OnPickSound;

            _soundFileLbl = new Label();
            _soundFileLbl.Location = new Point(414, 27);
            _soundFileLbl.Size = new Size(202, 22);
            _soundFileLbl.AutoEllipsis = true;
            _soundFileLbl.TextAlign = ContentAlignment.MiddleLeft;
            _soundFileLbl.ForeColor = Color.FromArgb(110, 120, 125);
            gGlobal.Controls.Add(_soundFileLbl);

            _tip = new ToolTip();

            _dndChk = new CheckBox();
            _dndChk.Text = "免打扰";
            _dndChk.Location = new Point(16, 62);
            _dndChk.Size = new Size(90, 24);
            gGlobal.Controls.Add(_dndChk);

            _dndStartPicker = MakeTimePicker(gGlobal, new Point(110, 58));
            AddLabel(gGlobal, "到", 208, 62);
            _dndEndPicker = MakeTimePicker(gGlobal, new Point(236, 58));

            AddLabel(gGlobal, "稍后提醒", 360, 62);
            _snoozeNum = MakeNum(gGlobal, new Point(424, 58), new Size(62, 26), 1, 60);
            AddLabel(gGlobal, "分钟", 492, 62);

            _autoStartChk = new CheckBox();
            _autoStartChk.Text = "开机自动启动";
            _autoStartChk.Location = new Point(628, 26);
            _autoStartChk.Size = new Size(160, 24);
            gGlobal.Controls.Add(_autoStartChk);

            // ---------- 底部按钮 ----------
            _okBtn = new Button();
            _okBtn.Text = "保存";
            _okBtn.Location = new Point(600, 548);
            _okBtn.Size = new Size(100, 32);
            _okBtn.Click += OnSave;
            Controls.Add(_okBtn);

            _cancelBtn = new Button();
            _cancelBtn.Text = "取消";
            _cancelBtn.Location = new Point(710, 548);
            _cancelBtn.Size = new Size(100, 32);
            _cancelBtn.Click += OnCancel;
            Controls.Add(_cancelBtn);

            AcceptButton = _okBtn;
            CancelButton = _cancelBtn;
        }

        private Label AddLabel(Control parent, string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Location = new Point(x, y + 3);
            parent.Controls.Add(l);
            return l;
        }

        private Button MakeButton(Control parent, string text, Point loc, Size size)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = loc;
            b.Size = size;
            b.UseVisualStyleBackColor = true;
            parent.Controls.Add(b);
            return b;
        }

        private NumericUpDown MakeNum(Control parent, Point loc, Size size, int min, int max)
        {
            NumericUpDown n = new NumericUpDown();
            n.Location = loc;
            n.Size = size;
            n.Minimum = min;
            n.Maximum = max;
            parent.Controls.Add(n);
            return n;
        }

        private DateTimePicker MakeTimePicker(Control parent, Point loc)
        {
            DateTimePicker p = new DateTimePicker();
            p.Location = loc;
            p.Size = new Size(92, 24);
            p.Format = DateTimePickerFormat.Custom;
            p.CustomFormat = "HH:mm";
            p.ShowUpDown = true;
            parent.Controls.Add(p);
            return p;
        }

        // ---------- 数据填充 ----------

        private static string FormatItem(ReminderItem r)
        {
            string tag = r.Enabled ? "● " : "○ ";
            string suffix = r.Kind == "kegel" ? "（提肛）" : "";
            return tag + r.Name + " · 每 " + r.IntervalMinutes + " 分钟" + suffix;
        }

        private void LoadList()
        {
            _loading = true;
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (ReminderItem r in _work.Reminders) _list.Items.Add(FormatItem(r));
            _list.EndUpdate();
            _loading = false;
        }

        private void RefreshListItem(int idx)
        {
            if (idx < 0 || idx >= _work.Reminders.Count || idx >= _list.Items.Count) return;
            bool prev = _loading;
            _loading = true;
            _list.Items[idx] = FormatItem(_work.Reminders[idx]);
            _loading = prev;
        }

        private static decimal ClampDecimal(int v, int min, int max)
        {
            if (v < min) v = min;
            if (v > max) v = max;
            return v;
        }

        private void LoadItem(int idx)
        {
            if (idx < 0 || idx >= _work.Reminders.Count) { DisableEditor(); return; }
            _loading = true;
            ReminderItem r = _work.Reminders[idx];
            _nameBox.Text = r.Name;
            _msgBox.Text = r.Message;
            _enabledChk.Checked = r.Enabled;
            _kindBox.SelectedIndex = r.Kind == "kegel" ? 1 : 0;
            _intervalNum.Value = ClampDecimal(r.IntervalMinutes, 1, 1440);
            _contractNum.Value = ClampDecimal(r.KegelContractSec, 1, 60);
            _relaxNum.Value = ClampDecimal(r.KegelRelaxSec, 1, 60);
            _setsNum.Value = ClampDecimal(r.KegelSets, 1, 100);
            _kegelGroup.Visible = r.Kind == "kegel";
            SetEditorEnabled(true);
            _loading = false;
        }

        private void LoadGlobal()
        {
            _loading = true;
            _soundChk.Checked = _work.SoundEnabled;
            int presetIdx = Array.IndexOf(SoundService.PresetKeys, _work.SoundPreset);
            _soundPresetBox.SelectedIndex = presetIdx >= 0 ? presetIdx : 0;
            _pendingSoundFile = _work.SoundFile ?? "";
            UpdateSoundFileLabel();
            _dndChk.Checked = _work.DoNotDisturbEnabled;
            _dndStartPicker.Value = ParseTimeToDate(_work.DndStart);
            _dndEndPicker.Value = ParseTimeToDate(_work.DndEnd);
            _snoozeNum.Value = ClampDecimal(_work.SnoozeMinutes, 1, 60);
            _autoStartChk.Checked = _work.AutoStart;
            _loading = false;
        }

        private void UpdateSoundFileLabel()
        {
            if (string.IsNullOrEmpty(_pendingSoundFile)) _soundFileLbl.Text = "未选择自定义文件";
            else _soundFileLbl.Text = Path.GetFileName(_pendingSoundFile);
            _tip.SetToolTip(_soundFileLbl, _pendingSoundFile ?? "");
        }

        private string SelectedSoundPreset()
        {
            int idx = _soundPresetBox.SelectedIndex;
            if (idx < 0 || idx >= SoundService.PresetKeys.Length) return SoundService.PresetSoft;
            return SoundService.PresetKeys[idx];
        }

        private static DateTime ParseTimeToDate(string text)
        {
            TimeSpan ts;
            if (!ReminderScheduler.TryParseTime(text, out ts)) ts = new TimeSpan(23, 0, 0);
            return DateTime.Today + ts;
        }

        private void SetEditorEnabled(bool on)
        {
            _nameBox.Enabled = on;
            _msgBox.Enabled = on;
            _enabledChk.Enabled = on;
            _kindBox.Enabled = on;
            _intervalNum.Enabled = on;
            _contractNum.Enabled = on;
            _relaxNum.Enabled = on;
            _setsNum.Enabled = on;
            _kegelGroup.Enabled = on;
            _tryBtn.Enabled = on;
            _delBtn.Enabled = on;
        }

        private void DisableEditor()
        {
            _loading = true;
            _nameBox.Text = "";
            _msgBox.Text = "";
            _enabledChk.Checked = false;
            _kindBox.SelectedIndex = -1;
            _kegelGroup.Visible = false;
            _loading = false;
            SetEditorEnabled(false);
        }

        // ---------- 编辑回写 ----------

        private void ApplyFields()
        {
            if (_sel < 0 || _sel >= _work.Reminders.Count) return;
            ReminderItem r = _work.Reminders[_sel];
            string nm = _nameBox.Text.Trim();
            r.Name = nm.Length == 0 ? "未命名" : nm;
            r.Message = _msgBox.Text.Trim();
            r.Enabled = _enabledChk.Checked;
            r.Kind = _kindBox.SelectedIndex == 1 ? "kegel" : "normal";
            r.IntervalMinutes = (int)_intervalNum.Value;
            r.KegelContractSec = (int)_contractNum.Value;
            r.KegelRelaxSec = (int)_relaxNum.Value;
            r.KegelSets = (int)_setsNum.Value;
        }

        private void OnSelectChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            _sel = _list.SelectedIndex;
            if (_sel < 0) { DisableEditor(); return; }
            LoadItem(_sel);
        }

        private void OnFieldChanged(object sender, EventArgs e)
        {
            if (_loading || _sel < 0 || _sel >= _work.Reminders.Count) return;
            ApplyFields();
            RefreshListItem(_sel);
        }

        private void OnKindChanged(object sender, EventArgs e)
        {
            _kegelGroup.Visible = _kindBox.SelectedIndex == 1;
            OnFieldChanged(sender, e);
        }

        private void OnAdd(object sender, EventArgs e)
        {
            ReminderItem r = new ReminderItem();
            r.Name = "新提醒";
            r.Message = "到点啦，休息一下吧～";
            r.IntervalMinutes = 60;
            _work.Reminders.Add(r);
            LoadList();
            _list.SelectedIndex = _work.Reminders.Count - 1;
        }

        private void OnDelete(object sender, EventArgs e)
        {
            if (_sel < 0 || _sel >= _work.Reminders.Count) return;
            ReminderItem r = _work.Reminders[_sel];
            DialogResult dr = MessageBox.Show(this, "确定删除提醒「" + r.Name + "」吗？", "删除确认",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (dr != DialogResult.Yes) return;
            int idx = _sel;
            _work.Reminders.RemoveAt(idx);
            _sel = -1;
            LoadList();
            if (_work.Reminders.Count == 0) DisableEditor();
            else _list.SelectedIndex = Math.Min(idx, _work.Reminders.Count - 1);
        }

        private void OnTry(object sender, EventArgs e)
        {
            if (_sel < 0 || _sel >= _work.Reminders.Count) return;
            ApplyFields();
            ReminderItem preview = _work.Reminders[_sel].Clone();
            preview.NextDueTicks = 0;
            Action<ReminderItem> h = TestRequested;
            if (h != null) h(preview);
        }

        private void OnPickSound(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择提示音文件";
                dlg.Filter = "音频文件 (*.wav;*.mp3;*.wma)|*.wav;*.mp3;*.wma|WAV 文件 (*.wav)|*.wav|所有文件 (*.*)|*.*";
                dlg.CheckFileExists = true;
                if (!string.IsNullOrEmpty(_pendingSoundFile) && File.Exists(_pendingSoundFile))
                    dlg.InitialDirectory = Path.GetDirectoryName(_pendingSoundFile);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _pendingSoundFile = dlg.FileName;
                _soundPresetBox.SelectedIndex = Array.IndexOf(SoundService.PresetKeys, SoundService.PresetCustom);
                UpdateSoundFileLabel();
            }
        }

        private void OnPreviewSound(object sender, EventArgs e)
        {
            string preset = SelectedSoundPreset();
            if (preset == SoundService.PresetCustom && (string.IsNullOrEmpty(_pendingSoundFile) || !File.Exists(_pendingSoundFile)))
            {
                MessageBox.Show(this, "请先选择一个存在的提示音文件。", "提示音", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            bool ok = SoundService.Play(preset, _pendingSoundFile);
            if (!ok)
            {
                MessageBox.Show(this, "无法播放该音频文件，已改为播放默认柔和铃声。", "提示音", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnSave(object sender, EventArgs e)
        {
            if (_sel >= 0 && _sel < _work.Reminders.Count) ApplyFields();
            string preset = SelectedSoundPreset();
            if (preset == SoundService.PresetCustom && (string.IsNullOrEmpty(_pendingSoundFile) || !File.Exists(_pendingSoundFile)))
            {
                MessageBox.Show(this, "自定义提示音文件不存在，请重新选择，或改用其它提示音。", "提示音", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _work.SoundEnabled = _soundChk.Checked;
            _work.SoundPreset = preset;
            _work.SoundFile = _pendingSoundFile;
            _work.DoNotDisturbEnabled = _dndChk.Checked;
            _work.DndStart = _dndStartPicker.Value.ToString("HH:mm");
            _work.DndEnd = _dndEndPicker.Value.ToString("HH:mm");
            _work.SnoozeMinutes = (int)_snoozeNum.Value;
            _work.AutoStart = _autoStartChk.Checked;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void OnCancel(object sender, EventArgs e)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }
}
