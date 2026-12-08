using System;
using System.Drawing;
using System.Windows.Forms;

namespace Taili
{
    /// <summary>新建/编辑日程对话框。</summary>
    class EventForm : Form
    {
        public static readonly int[] Leads = { -1, 0, 5, 10, 15, 30, 60, 120, 1440 };
        static readonly string[] LeadNames = { "不提醒", "准时提醒", "提前 5 分钟", "提前 10 分钟", "提前 15 分钟", "提前 30 分钟", "提前 1 小时", "提前 2 小时", "提前 1 天" };
        public static readonly string[] RepeatNames = { "不重复", "每天", "每个工作日（周一至周五）", "每周", "每月", "每年（公历）", "每年（农历）" };

        readonly CalEvent ev;
        readonly TextBox tbTitle, tbNote;
        readonly DateTimePicker dpDate, dpTime;
        readonly ComboBox cbLead, cbRepeat;
        readonly Label lblLunar;
        readonly Button[] swatches = new Button[6];
        int color;
        public bool DeleteRequested;

        public EventForm(CalEvent e, bool isNew, Icon icon)
        {
            ev = e;
            color = Math.Max(0, Math.Min(5, e.Color));
            SuspendLayout();
            Text = isNew ? "新建日程" : "编辑日程";
            Font = new Font("Microsoft YaHei UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            BackColor = Color.White;
            if (icon != null) Icon = icon; else ShowIcon = false;

            const int lx = 18, cx = 76, cw = 290;
            int y = 18;
            AddLabel("标题", lx, y + 3);
            tbTitle = new TextBox { Location = new Point(cx, y), Width = cw, Text = e.Title, MaxLength = 200 };
            Controls.Add(tbTitle);
            y += 36;

            AddLabel("时间", lx, y + 3);
            dpDate = new DateTimePicker
            {
                Location = new Point(cx, y), Width = 186, Format = DateTimePickerFormat.Custom,
                CustomFormat = "yyyy-MM-dd  dddd", Value = e.Start.Date
            };
            dpTime = new DateTimePicker
            {
                Location = new Point(cx + 194, y), Width = cw - 194, Format = DateTimePickerFormat.Custom,
                CustomFormat = "HH : mm", ShowUpDown = true, Value = new DateTime(2000, 1, 1, e.Start.Hour, e.Start.Minute, 0)
            };
            Controls.Add(dpDate);
            Controls.Add(dpTime);
            y += 28;
            lblLunar = new Label { Location = new Point(cx + 1, y), AutoSize = true, ForeColor = Color.FromArgb(150, 140, 128) };
            Controls.Add(lblLunar);
            y += 26;

            AddLabel("提醒", lx, y + 3);
            cbLead = new ComboBox { Location = new Point(cx, y), Width = cw, DropDownStyle = ComboBoxStyle.DropDownList };
            cbLead.Items.AddRange(LeadNames);
            int li = Array.IndexOf(Leads, e.Lead);
            cbLead.SelectedIndex = li < 0 ? 3 : li;
            Controls.Add(cbLead);
            y += 36;

            AddLabel("重复", lx, y + 3);
            cbRepeat = new ComboBox { Location = new Point(cx, y), Width = cw, DropDownStyle = ComboBoxStyle.DropDownList };
            cbRepeat.Items.AddRange(RepeatNames);
            cbRepeat.SelectedIndex = Math.Max(0, Math.Min(RepeatNames.Length - 1, (int)e.Repeat));
            Controls.Add(cbRepeat);
            y += 36;

            AddLabel("颜色", lx, y + 4);
            for (int i = 0; i < 6; i++)
            {
                int v = i;
                var b = new Button
                {
                    Location = new Point(cx + i * 34, y), Size = new Size(26, 26), FlatStyle = FlatStyle.Flat,
                    BackColor = Gfx.Palette[i], ForeColor = Color.White, TabStop = false, Cursor = Cursors.Hand,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold)
                };
                b.FlatAppearance.BorderColor = Color.FromArgb(60, 60, 60);
                b.Click += (s, a) => SelectColor(v);
                swatches[i] = b;
                Controls.Add(b);
            }
            SelectColor(color);
            y += 38;

            AddLabel("备注", lx, y + 3);
            tbNote = new TextBox
            {
                Location = new Point(cx, y), Size = new Size(cw, 66), Multiline = true, AcceptsReturn = true,
                ScrollBars = ScrollBars.Vertical, Text = (e.Note ?? "").Replace("\n", "\r\n")
            };
            Controls.Add(tbNote);
            y += 80;

            var btnSave = new Button { Text = "保存", Location = new Point(cx + cw - 84, y), Size = new Size(84, 30) };
            var btnCancel = new Button { Text = "取消", Location = new Point(cx + cw - 176, y), Size = new Size(84, 30), DialogResult = DialogResult.Cancel };
            btnSave.Click += OnSave;
            Controls.Add(btnSave);
            Controls.Add(btnCancel);
            if (!isNew)
            {
                var btnDel = new Button { Text = "删除", Location = new Point(lx, y), Size = new Size(72, 30), ForeColor = Color.FromArgb(200, 60, 50) };
                btnDel.Click += OnDelete;
                Controls.Add(btnDel);
            }
            AcceptButton = btnSave;
            CancelButton = btnCancel;
            ClientSize = new Size(cx + cw + 20, y + 46);

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);

            dpDate.ValueChanged += (s, a) => UpdateLunar();
            cbRepeat.SelectedIndexChanged += (s, a) => UpdateLunar();
            UpdateLunar();
        }

        void AddLabel(string text, int x, int y)
        {
            Controls.Add(new Label { Text = text, Location = new Point(x, y), AutoSize = true, ForeColor = Color.FromArgb(90, 90, 90) });
        }

        void SelectColor(int i)
        {
            color = i;
            for (int k = 0; k < swatches.Length; k++)
            {
                swatches[k].FlatAppearance.BorderSize = k == i ? 2 : 0;
                swatches[k].Text = k == i ? "✓" : "";
            }
        }

        void UpdateLunar()
        {
            DateTime d = dpDate.Value.Date;
            var l = Lunar.Get(d);
            string s = l.Valid ? "农历" + Lunar.YearName(d) + " " + Lunar.MonthName(l) + Lunar.DayName(l.Day) : "";
            bool sp;
            string extra = Lunar.CellText(d, out sp);
            if (sp) s += "  ·  " + extra;
            if (cbRepeat.SelectedIndex == (int)Repeat.LunarYearly && l.Valid)
                s += "  ·  每年农历" + Lunar.MonthName(new Lunar.LDate { Month = l.Month, Valid = true }) + Lunar.DayName(l.Day);
            lblLunar.Text = s;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            tbTitle.Focus();
            tbTitle.SelectAll();
        }

        void OnSave(object s, EventArgs e)
        {
            string t = tbTitle.Text.Trim();
            if (t.Length == 0)
            {
                MessageBox.Show(this, "请填写日程标题。", "台历", MessageBoxButtons.OK, MessageBoxIcon.Information);
                tbTitle.Focus();
                return;
            }
            ev.Title = t.Replace("\r", " ").Replace("\n", " ");
            ev.Start = dpDate.Value.Date.AddHours(dpTime.Value.Hour).AddMinutes(dpTime.Value.Minute);
            ev.Lead = Leads[cbLead.SelectedIndex];
            ev.Repeat = (Repeat)cbRepeat.SelectedIndex;
            ev.Color = color;
            ev.Note = tbNote.Text.Trim().Replace("\r\n", "\n");
            ev.Ack = DateTime.Now;                  // 之前的发生不再提醒
            ev.SnoozeUntil = DateTime.MinValue;
            DialogResult = DialogResult.OK;
        }

        void OnDelete(object s, EventArgs e)
        {
            string msg = ev.Repeat == Repeat.None ? "确定删除这个日程吗？" : "这是一个重复日程，删除后所有重复都会移除。确定删除吗？";
            if (MessageBox.Show(this, msg, "删除日程", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            DeleteRequested = true;
            DialogResult = DialogResult.OK;
        }
    }
}
