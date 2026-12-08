using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Taili
{
    /// <summary>日程列表：某一天 / 全部，可搜索、编辑、删除。</summary>
    class EventListForm : Form
    {
        static readonly string[] RepeatShort = { "—", "每天", "工作日", "每周", "每月", "每年", "农历每年" };
        readonly CalendarForm owner;
        readonly EventStore store;
        readonly DateTime? day;
        readonly ListView lv;
        readonly TextBox tbSearch;
        readonly ImageList il;

        public EventListForm(CalendarForm owner, EventStore store, DateTime? day, Icon icon)
        {
            this.owner = owner;
            this.store = store;
            this.day = day;
            SuspendLayout();
            Text = day.HasValue ? day.Value.ToString("yyyy年M月d日") + " 的日程" : "全部日程";
            Font = new Font("Microsoft YaHei UI", 9f);
            StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = MaximizeBox = false;
            TopMost = true;
            ShowInTaskbar = true;
            if (icon != null) Icon = icon; else ShowIcon = false;
            ClientSize = new Size(600, 400);
            MinimumSize = new Size(480, 300);

            Controls.Add(new Label { Text = "搜索", Location = new Point(14, 17), AutoSize = true });
            tbSearch = new TextBox { Location = new Point(56, 13), Width = 220 };
            tbSearch.TextChanged += (s, e) => Reload();
            Controls.Add(tbSearch);

            il = new ImageList { ImageSize = new Size(12, 12), ColorDepth = ColorDepth.Depth32Bit };
            foreach (Color c in Gfx.Palette)
            {
                var bmp = new Bitmap(12, 12);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, 1, 1, 10, 10);
                }
                il.Images.Add(bmp);
            }

            lv = new ListView
            {
                View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false,
                Location = new Point(14, 46), Size = new Size(572, 300),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                SmallImageList = il
            };
            lv.Columns.Add(day.HasValue ? "时间" : "下次时间", 170);
            lv.Columns.Add("标题", 220);
            lv.Columns.Add("重复", 76);
            lv.Columns.Add("提醒", 80);
            lv.DoubleClick += (s, e) => EditSelected();
            lv.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) DeleteSelected(); else if (e.KeyCode == Keys.Enter) EditSelected(); };
            Controls.Add(lv);

            var anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            var bClose = new Button { Text = "关闭", Location = new Point(506, 356), Size = new Size(80, 30), Anchor = anchor, DialogResult = DialogResult.Cancel };
            var bDel = new Button { Text = "删除", Location = new Point(418, 356), Size = new Size(80, 30), Anchor = anchor };
            var bEdit = new Button { Text = "编辑", Location = new Point(330, 356), Size = new Size(80, 30), Anchor = anchor };
            var bAdd = new Button { Text = "新建", Location = new Point(14, 356), Size = new Size(80, 30), Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
            bClose.Click += (s, e) => Close();
            bDel.Click += (s, e) => DeleteSelected();
            bEdit.Click += (s, e) => EditSelected();
            bAdd.Click += (s, e) => { if (owner.NewEvent(this.day ?? DateTime.Today, this)) Reload(); };
            Controls.AddRange(new Control[] { bClose, bDel, bEdit, bAdd });
            CancelButton = bClose;

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ResumeLayout(false);
            Reload();
        }

        static string LeadText(int lead)
        {
            if (lead < 0) return "—";
            if (lead == 0) return "准时";
            if (lead < 60) return "提前" + lead + "分";
            if (lead < 1440) return "提前" + (lead / 60) + "小时";
            return "提前" + (lead / 1440) + "天";
        }

        void Reload()
        {
            string q = tbSearch.Text.Trim();
            DateTime now = DateTime.Now;
            var rows = new List<KeyValuePair<DateTime, CalEvent>>();
            if (day.HasValue) rows = store.On(day.Value);
            else
            {
                var upcoming = new List<KeyValuePair<DateTime, CalEvent>>();
                var past = new List<KeyValuePair<DateTime, CalEvent>>();
                foreach (var ev in store.Items)
                {
                    DateTime? n = ev.NextOccurrence(now.Date);
                    if (n.HasValue) upcoming.Add(new KeyValuePair<DateTime, CalEvent>(n.Value, ev));
                    else past.Add(new KeyValuePair<DateTime, CalEvent>(ev.Start, ev));
                }
                rows.AddRange(upcoming.OrderBy(k => k.Key));
                rows.AddRange(past.OrderByDescending(k => k.Key));
            }
            lv.BeginUpdate();
            lv.Items.Clear();
            foreach (var kv in rows)
            {
                var ev = kv.Value;
                if (q.Length > 0 && ev.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
                    && (ev.Note ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var it = new ListViewItem(kv.Key.ToString("yyyy-MM-dd ddd HH:mm"), ev.Color);
                it.SubItems.Add(ev.Title);
                it.SubItems.Add(RepeatShort[(int)ev.Repeat]);
                it.SubItems.Add(LeadText(ev.Lead));
                it.Tag = ev;
                if (kv.Key < now) it.ForeColor = Color.Gray;
                lv.Items.Add(it);
            }
            lv.EndUpdate();
        }

        CalEvent Selected { get { return lv.SelectedItems.Count > 0 ? (CalEvent)lv.SelectedItems[0].Tag : null; } }

        void EditSelected()
        {
            var ev = Selected;
            if (ev != null && owner.EditEvent(ev, this)) Reload();
        }

        void DeleteSelected()
        {
            var ev = Selected;
            if (ev == null) return;
            if (MessageBox.Show(this, "确定删除「" + ev.Title + "」吗？", "删除日程", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            store.Items.Remove(ev);
            store.Save();
            owner.AfterChange();
            Reload();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) il.Dispose();
            base.Dispose(disposing);
        }
    }
}
