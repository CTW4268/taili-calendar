using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Taili
{
    /// <summary>右下角提醒卡片：不抢焦点、置顶、可稍后提醒。</summary>
    class ReminderForm : Form
    {
        const int BW = 340, BH = 156;
        public readonly CalEvent Ev;
        public readonly DateTime Occ;
        readonly bool late;
        readonly Theme T;
        readonly float f;
        readonly Font fHead, fTitle, fText;
        readonly StringFormat sfL = Gfx.SF(StringAlignment.Near, StringAlignment.Near);
        readonly StringFormat sfR = Gfx.SF(StringAlignment.Far, StringAlignment.Near);
        readonly StringFormat sfWrap;
        public event Action<ReminderForm, int> Done;

        public ReminderForm(CalEvent ev, DateTime occ, bool late, Theme t)
        {
            Ev = ev; Occ = occ; this.late = late; T = t;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = T.Paper;
            Text = "日程提醒";
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) f = g.DpiX / 96f;
            ClientSize = new Size(Sc(BW), Sc(BH));

            string[] ui = { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei" };
            fHead = Gfx.MkFont(11, FontStyle.Regular, ui);
            fTitle = Gfx.MkFont(16, FontStyle.Bold, ui);
            fText = Gfx.MkFont(12, FontStyle.Regular, ui);
            sfWrap = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisCharacter };

            MkButton("5 分钟后", 20, 84, false, 5);
            MkButton("15 分钟后", 110, 84, false, 15);
            MkButton("知道了", BW - 20 - 90, 90, true, 0);
        }

        int Sc(float v) { return (int)Math.Round(v * f); }

        void MkButton(string text, int x, int w, bool primary, int minutes)
        {
            var b = new Button
            {
                Text = text, Location = new Point(Sc(x), Sc(BH - 44)), Size = new Size(Sc(w), Sc(30)),
                FlatStyle = FlatStyle.Flat, Font = new Font("Microsoft YaHei UI", 9f), Cursor = Cursors.Hand,
                BackColor = primary ? T.Accent : T.Paper2, ForeColor = primary ? T.TodayText : T.Text
            };
            b.FlatAppearance.BorderColor = primary ? T.Accent : T.Edge;
            b.Click += (s, e) => { var h = Done; if (h != null) h(this, minutes); };
            Controls.Add(b);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TOPMOST;
                cp.ClassStyle |= NativeMethods.CS_DROPSHADOW;
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.ScaleTransform(f, f);
            using (var b = new SolidBrush(Gfx.Palette[Math.Max(0, Math.Min(5, Ev.Color))])) g.FillRectangle(b, 0, 0, 5, BH);

            Gfx.DrawAlarm(g, 26, 19, late ? T.Accent : T.Sub);
            Gfx.Text(g, late ? "错过的提醒" : "日程提醒", fHead, late ? T.Accent : T.Sub, new RectangleF(36, 12, 150, 16), sfL);
            string when = Occ.Date == DateTime.Today ? "今天 " + Occ.ToString("HH:mm") : Occ.ToString("M月d日 HH:mm");
            Gfx.Text(g, when, fHead, T.Sub, new RectangleF(BW - 196, 12, 180, 16), sfR);

            Gfx.Text(g, Ev.Title, fTitle, T.Text, new RectangleF(20, 34, BW - 40, 24), sfL);

            int mins = (int)Math.Ceiling((Occ - DateTime.Now).TotalMinutes - 0.01);
            string status = mins > 0 ? Occ.ToString("HH:mm") + " 开始 · 还有 " + CalendarForm.SpanText(Occ - DateTime.Now)
                          : mins == 0 ? "现在开始" : "已于 " + Occ.ToString("HH:mm") + " 开始";
            Gfx.Text(g, status, fText, T.Accent, new RectangleF(20, 62, BW - 40, 18), sfL);

            if (!string.IsNullOrEmpty(Ev.Note))
                using (var b = new SolidBrush(T.Sub)) g.DrawString(Ev.Note, fText, b, new RectangleF(20, 82, BW - 40, 30), sfWrap);

            g.ResetTransform();
            using (var pen = new Pen(T.Edge)) g.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { fHead.Dispose(); fTitle.Dispose(); fText.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
