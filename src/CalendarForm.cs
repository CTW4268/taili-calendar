using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Taili
{
    class Hit
    {
        public RectangleF R; public string Kind; public object Data;
        public Hit(RectangleF r, string k, object d) { R = r; Kind = k; Data = d; }
    }

    /// <summary>
    /// 悬浮台历主窗口：分层窗口 (UpdateLayeredWindow) + 全自绘。
    /// 只在每分钟整点或交互时重绘一次，空闲 CPU 为 0。
    /// </summary>
    class CalendarForm : Form
    {
        const float CW = 300f, M = 14f, HeaderH = 58f, HeroH = 84f, WeekH = 22f, RowH = 36f, AgendaH = 100f, FooterH = 28f;
        const int HotkeyId = 0x5A1;
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "TailiDeskCalendar";
        static readonly float[] Scales = { 0.85f, 1f, 1.2f, 1.4f };
        static readonly string[] CnMonths = { "一月", "二月", "三月", "四月", "五月", "六月", "七月", "八月", "九月", "十月", "十一月", "十二月" };
        static readonly string[] EnMonths = { "JANUARY", "FEBRUARY", "MARCH", "APRIL", "MAY", "JUNE", "JULY", "AUGUST", "SEPTEMBER", "OCTOBER", "NOVEMBER", "DECEMBER" };

        public readonly Settings S;
        readonly EventStore store;
        readonly bool snapshotMode, firstRun;
        Theme T;
        float dpiScale = 1f, scale = 1f;
        DateTime today, selected, viewMonth;
        Bitmap canvas;
        readonly List<Hit> hits = new List<Hit>();
        Hit hover;
        NotifyIcon tray;
        Icon trayIcon, appIcon;
        ContextMenuStrip menu;
        ToolStripMenuItem miMini, miMonday, miSound, miLock, miAuto, miShow;
        readonly List<ToolStripMenuItem> miZ = new List<ToolStripMenuItem>(), miTheme = new List<ToolStripMenuItem>(),
            miSize = new List<ToolStripMenuItem>(), miOpacity = new List<ToolStripMenuItem>();
        readonly Timer timer = new Timer(), trimTimer = new Timer();
        readonly List<ReminderForm> popups = new List<ReminderForm>();
        Form activeDialog;
        bool reallyExit;
        string nextReminderText = "";

        Font fMonth, fYear, fEn, fNav, fBig, fWeekday, fLunarBig, fSmall, fClock, fPill, fWeek, fDay, fDayBold, fLunar, fAgendaHead, fAgenda, fTime, fFooter;
        readonly StringFormat sfLeft = Gfx.SF(StringAlignment.Near, StringAlignment.Center),
            sfLeftTop = Gfx.SF(StringAlignment.Near, StringAlignment.Near),
            sfCenter = Gfx.SF(StringAlignment.Center, StringAlignment.Center),
            sfRightTop = Gfx.SF(StringAlignment.Far, StringAlignment.Near),
            sfTypo = Gfx.SF(StringAlignment.Near, StringAlignment.Near);

        public CalendarForm() : this(false) { }

        public CalendarForm(bool snapshot)
        {
            snapshotMode = snapshot;
            S = new Settings(Path.Combine(Program.DataDir, "settings.ini"));
            firstRun = !S.Existed;
            store = new EventStore(Program.DataDir);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            MaximizeBox = MinimizeBox = false;
            Text = "台历";
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpiScale = g.DpiX / 96f;
            today = DateTime.Today;
            selected = today;
            viewMonth = new DateTime(today.Year, today.Month, 1);
            T = Theme.All[S.Theme];
            scale = dpiScale * Scales[S.SizeLevel];
            CreateFonts();
            UpdateNextReminder();
            if (snapshot) return;

            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            if (appIcon != null) Icon = appIcon;
            BuildMenu();
            BuildTray();
            timer.Tick += OnTick;
            trimTimer.Interval = 2500;
            trimTimer.Tick += delegate { trimTimer.Stop(); NativeMethods.TrimMemory(); };
            SystemEvents.PowerModeChanged += OnPowerChanged;
            SystemEvents.TimeChanged += OnSystemChanged;
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            if (firstRun)
            {
                try { AutoStart = true; } catch { }
                S.Save();
            }
        }

        void CreateFonts()
        {
            string[] ui = { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei" };
            string[] seg = { "Segoe UI", "Microsoft YaHei UI", "Arial" };
            string[] light = { "Segoe UI Light", "Segoe UI", "Microsoft YaHei UI Light", "Arial" };
            string[] semi = { "Segoe UI Semibold", "Segoe UI", "Arial" };
            fMonth = Gfx.MkFont(22, FontStyle.Bold, ui);
            fYear = Gfx.MkFont(12.5f, FontStyle.Regular, semi);
            fEn = Gfx.MkFont(8.5f, FontStyle.Regular, seg);
            fNav = Gfx.MkFont(12, FontStyle.Bold, ui);
            fBig = Gfx.MkFont(60, FontStyle.Regular, light);
            fWeekday = Gfx.MkFont(15, FontStyle.Bold, ui);
            fLunarBig = Gfx.MkFont(12.5f, FontStyle.Regular, ui);
            fSmall = Gfx.MkFont(10.5f, FontStyle.Regular, ui);
            fClock = Gfx.MkFont(25, FontStyle.Regular, light);
            fPill = Gfx.MkFont(10.5f, FontStyle.Regular, ui);
            fWeek = Gfx.MkFont(11, FontStyle.Regular, ui);
            fDay = Gfx.MkFont(14.5f, FontStyle.Regular, seg);
            fDayBold = Gfx.MkFont(14.5f, FontStyle.Regular, semi);
            fLunar = Gfx.MkFont(9, FontStyle.Regular, ui);
            fAgendaHead = Gfx.MkFont(12.5f, FontStyle.Bold, ui);
            fAgenda = Gfx.MkFont(12, FontStyle.Regular, ui);
            fTime = Gfx.MkFont(12, FontStyle.Regular, semi);
            fFooter = Gfx.MkFont(10.5f, FontStyle.Regular, ui);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_LAYERED | NativeMethods.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        // ================= 生命周期 =================
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Render(false);
            Size = canvas.Size;
            PlaceWindow();
            ApplyZ();
            CheckReminders();
            Render();
            ScheduleTick();
            TrimSoon();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (firstRun && tray != null)
                tray.ShowBalloonTip(6000, "台历已就绪",
                    "已设为开机自启。双击日期添加日程，滚轮翻月，右键可换主题/置顶/嵌入桌面。", ToolTipIcon.Info);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.RegisterHotKey(Handle, HotkeyId, 0x1 | 0x2 | 0x4000 /*Alt+Ctrl, NoRepeat*/, (uint)Keys.D);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            NativeMethods.UnregisterHotKey(Handle, HotkeyId);
            base.OnHandleDestroyed(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!reallyExit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                TrimSoon();
                return;
            }
            Cleanup();
            base.OnFormClosing(e);
        }

        void Cleanup()
        {
            timer.Stop();
            SystemEvents.PowerModeChanged -= OnPowerChanged;
            SystemEvents.TimeChanged -= OnSystemChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
        }

        void ExitApp()
        {
            reallyExit = true;
            foreach (var p in popups.ToArray()) p.Close();
            Close();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_WINDOWPOSCHANGING && S.ZMode == 2)
            {
                var wp = (NativeMethods.WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(NativeMethods.WINDOWPOS));
                wp.hwndInsertAfter = NativeMethods.HWND_BOTTOM;
                wp.flags &= ~NativeMethods.SWP_NOZORDER;
                Marshal.StructureToPtr(wp, m.LParam, false);
            }
            else if (m.Msg == NativeMethods.WM_NCLBUTTONDBLCLK) return;
            else if (m.Msg == NativeMethods.WM_EXITSIZEMOVE)
            {
                S.X = Left; S.Y = Top; S.Save();
            }
            else if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            {
                ToggleVisible();
                return;
            }
            else if (m.Msg == NativeMethods.WM_SHOWME && NativeMethods.WM_SHOWME != 0)
            {
                ShowCalendar();
                return;
            }
            base.WndProc(ref m);
        }

        // ================= 定时 =================
        void ScheduleTick()
        {
            DateTime now = DateTime.Now;
            DateTime next = now.Date.AddHours(now.Hour).AddMinutes(now.Minute + 1);
            foreach (var ev in store.Items)
                if (ev.SnoozeUntil != DateTime.MinValue && ev.SnoozeUntil > now && ev.SnoozeUntil < next) next = ev.SnoozeUntil;
            int ms = (int)Math.Ceiling((next - now).TotalMilliseconds) + 30;
            timer.Stop();
            timer.Interval = Math.Max(50, ms);
            timer.Start();
        }

        void OnTick(object sender, EventArgs e)
        {
            timer.Stop();
            DateTime t = DateTime.Today;
            if (t != today)
            {
                bool followSel = selected == today;
                bool followView = viewMonth.Year == today.Year && viewMonth.Month == today.Month;
                today = t;
                if (followSel) selected = t;
                if (followView) viewMonth = new DateTime(t.Year, t.Month, 1);
                UpdateTrayIcon();
            }
            CheckReminders();
            foreach (var p in popups) p.Invalidate();
            if (Visible) Render();
            ScheduleTick();
        }

        void OnPowerChanged(object s, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume) OnSystemChanged(s, e);
        }

        void OnSystemChanged(object s, EventArgs e)
        {
            if (IsHandleCreated) BeginInvoke(new Action(() => OnTick(null, EventArgs.Empty)));
        }

        void OnDisplayChanged(object s, EventArgs e)
        {
            if (IsHandleCreated) BeginInvoke(new Action(() => { PlaceWindow(); Render(); LayoutPopups(); }));
        }

        void TrimSoon() { if (!snapshotMode) { trimTimer.Stop(); trimTimer.Start(); } }

        // ================= 提醒 =================
        void CheckReminders()
        {
            DateTime now = DateTime.Now;
            bool changed = false;
            foreach (var ev in store.Items.ToArray())
            {
                if (ev.SnoozeUntil != DateTime.MinValue && ev.SnoozeUntil <= now.AddMilliseconds(500))
                {
                    ev.SnoozeUntil = DateTime.MinValue;
                    changed = true;
                    ShowReminder(ev, ev.SnoozeOcc, false);
                    continue;
                }
                DateTime occ, at;
                if (ev.Pending(now, out occ, out at) && at <= now.AddMilliseconds(500))
                {
                    ev.Ack = occ;
                    changed = true;
                    ShowReminder(ev, occ, (now - at).TotalMinutes > 2);
                }
            }
            if (changed) store.Save();
            UpdateNextReminder();
        }

        void UpdateNextReminder()
        {
            DateTime now = DateTime.Now, best = DateTime.MaxValue, bestOcc = DateTime.MinValue;
            CalEvent be = null;
            foreach (var ev in store.Items)
            {
                if (ev.SnoozeUntil != DateTime.MinValue && ev.SnoozeUntil > now && ev.SnoozeUntil < best)
                { best = ev.SnoozeUntil; be = ev; bestOcc = ev.SnoozeOcc; }
                DateTime occ, at;
                if (ev.Pending(now, out occ, out at) && at > now && at < best) { best = at; be = ev; bestOcc = occ; }
            }
            if (be == null) { nextReminderText = "暂无待提醒的日程"; return; }
            string when = bestOcc.Date == today ? bestOcc.ToString("HH:mm")
                : bestOcc.Date == today.AddDays(1) ? "明天 " + bestOcc.ToString("HH:mm")
                : bestOcc.ToString("M月d日 HH:mm");
            nextReminderText = when + " " + be.Title + " · " + SpanText(best - now) + "后提醒";
        }

        public static string SpanText(TimeSpan t)
        {
            int m = (int)Math.Ceiling(t.TotalMinutes - 0.01);
            if (m < 1) m = 1;
            if (m < 60) return m + "分钟";
            if (m < 1440) return (m / 60) + "小时" + (m % 60 > 0 ? (m % 60) + "分" : "");
            return (m / 1440) + "天";
        }

        void ShowReminder(CalEvent ev, DateTime occ, bool late)
        {
            if (snapshotMode) return;
            var f = new ReminderForm(ev, occ, late, T);
            f.Done += OnReminderDone;
            popups.Add(f);
            LayoutPopups();
            f.Show();
            if (S.Sound) Sound.Play();
        }

        void OnReminderDone(ReminderForm f, int minutes)
        {
            if (minutes > 0 && store.Items.Contains(f.Ev))
            {
                f.Ev.SnoozeUntil = DateTime.Now.AddMinutes(minutes);
                f.Ev.SnoozeOcc = f.Occ;
                store.Save();
            }
            popups.Remove(f);
            f.Close();
            f.Dispose();
            LayoutPopups();
            UpdateNextReminder();
            if (Visible) Render();
            ScheduleTick();
            TrimSoon();
        }

        void LayoutPopups()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int y = wa.Bottom - 12;
            foreach (var p in popups)
            {
                y -= p.Height;
                p.Location = new Point(wa.Right - p.Width - 12, y);
                y -= 10;
            }
        }

        // ================= 渲染 =================
        float ContentH()
        {
            return S.Mini ? HeaderH + 6 + WeekH + 6 * RowH + 4 + FooterH
                          : HeaderH + HeroH + 6 + WeekH + 6 * RowH + 6 + AgendaH + FooterH;
        }

        void Render(bool present = true)
        {
            float H = ContentH();
            int bw = (int)Math.Ceiling((CW + 2 * M) * scale);
            int bh = (int)Math.Ceiling((H + 2 * M + 6 + 8) * scale);
            if (canvas == null || canvas.Width != bw || canvas.Height != bh)
            {
                if (canvas != null) canvas.Dispose();
                canvas = new Bitmap(bw, bh, PixelFormat.Format32bppArgb);
            }
            hits.Clear();
            using (var g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.ScaleTransform(scale, scale);
                Draw(g, H);
            }
            if (present && IsHandleCreated && Visible)
            {
                if (Size != canvas.Size) Size = canvas.Size;
                Present();
            }
        }

        void Present()
        {
            IntPtr screen = NativeMethods.GetDC(IntPtr.Zero);
            IntPtr mem = NativeMethods.CreateCompatibleDC(screen);
            IntPtr hbmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hbmp = canvas.GetHbitmap(Color.FromArgb(0));
                old = NativeMethods.SelectObject(mem, hbmp);
                var size = new NativeMethods.SIZE(canvas.Width, canvas.Height);
                var src = new NativeMethods.POINT(0, 0);
                var dst = new NativeMethods.POINT(Left, Top);
                var bf = new NativeMethods.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = (byte)(S.Opacity * 255 / 100), AlphaFormat = 1 };
                NativeMethods.UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref bf, 2);
            }
            finally
            {
                if (old != IntPtr.Zero) NativeMethods.SelectObject(mem, old);
                if (hbmp != IntPtr.Zero) NativeMethods.DeleteObject(hbmp);
                NativeMethods.DeleteDC(mem);
                NativeMethods.ReleaseDC(IntPtr.Zero, screen);
            }
        }

        public void SaveSnapshot(string path)
        {
            Render(false);
            canvas.Save(path, ImageFormat.Png);
        }

        public void ApplySnapshotOptions(int theme, int size, bool mini)
        {
            if (theme >= 0 && theme < Theme.All.Length) { S.Theme = theme; T = Theme.All[theme]; }
            if (size >= 0 && size < Scales.Length) { S.SizeLevel = size; scale = dpiScale * Scales[size]; }
            S.Mini = mini;
        }

        public void SetSnapshotDate(DateTime d)
        {
            selected = d.Date;
            viewMonth = new DateTime(d.Year, d.Month, 1);
        }

        bool IsHover(string kind, object data = null)
        {
            return hover != null && hover.Kind == kind && Equals(hover.Data, data);
        }

        void AddHit(RectangleF r, string kind, object data = null) { hits.Add(new Hit(r, kind, data)); }

        void Draw(Graphics g, float H)
        {
            var card = new RectangleF(M, M + 6, CW, H);

            // 柔和投影
            using (var sb = new SolidBrush(Color.FromArgb(T == Theme.All[4] ? 9 : 6, 0, 0, 0)))
                for (int i = (int)M - 1; i >= 1; i--)
                    using (var p = Gfx.RoundRect(new RectangleF(card.X - i + 1, card.Y - i + 4, card.Width + 2 * i - 2, card.Height + 2 * i + 2), 11 + i))
                        g.FillPath(sb, p);

            // 下方堆叠的纸页
            for (int k = 2; k >= 1; k--)
            {
                var pr = new RectangleF(card.X + 4 * k, card.Y + 10, card.Width - 8 * k, card.Height - 10 + 3.5f * k);
                using (var p = Gfx.RoundRect(pr, 10))
                {
                    using (var b = new SolidBrush(k == 2 ? Gfx.Mix(T.Paper2, T.Edge, 0.5f) : T.Paper2)) g.FillPath(b, p);
                    using (var pen = new Pen(T.Edge)) g.DrawPath(pen, p);
                }
            }

            using (var cardPath = Gfx.RoundRect(card, 10))
            {
                var gr = RectangleF.Inflate(card, 0, 1);
                using (var b = new LinearGradientBrush(gr, T.Paper, Gfx.Mix(T.Paper, T.Paper2, 0.45f), 90f)) g.FillPath(b, cardPath);
                g.SetClip(cardPath);
                DrawHeader(g, card);
                g.ResetClip();
                using (var pen = new Pen(T.Edge)) g.DrawPath(pen, cardPath);
            }
            DrawRings(g, card);

            float y = card.Y + HeaderH;
            // 撕页虚线孔
            using (var pb = new SolidBrush(Gfx.A(T.Sub, 70)))
                for (float px = card.X + 10; px < card.Right - 8; px += 7) g.FillEllipse(pb, px, y + 3, 2.2f, 2.2f);

            if (!S.Mini) { DrawHero(g, card, y + 4); y += HeroH; }
            y += 6;
            DrawGrid(g, card, y);
            y += WeekH + 6 * RowH;
            if (!S.Mini)
            {
                DrawDashed(g, card, y + 3);
                y += 6;
                DrawAgenda(g, card, y);
                y += AgendaH;
            }
            else y += 4;
            DrawFooter(g, card, y);
        }

        void DrawDashed(Graphics g, RectangleF card, float y)
        {
            using (var pen = new Pen(T.Line, 1f))
            {
                pen.DashPattern = new float[] { 3, 3 };
                g.DrawLine(pen, card.X + 14, y, card.Right - 14, y);
            }
        }

        void DrawHeader(Graphics g, RectangleF card)
        {
            var hr = new RectangleF(card.X, card.Y, card.Width, HeaderH);
            using (var br = new LinearGradientBrush(RectangleF.Inflate(hr, 0, 1), T.H1, T.H2, 90f)) g.FillRectangle(br, hr);
            using (var wb = new SolidBrush(Color.FromArgb(16, 255, 255, 255)))
            {
                g.FillEllipse(wb, card.Right - 120, card.Y - 50, 140, 140);
                g.FillEllipse(wb, card.Right - 60, card.Y + 14, 90, 90);
                g.FillEllipse(wb, card.X - 30, card.Y + 30, 70, 70);
            }

            string mt = CnMonths[viewMonth.Month - 1];
            SizeF ms = g.MeasureString(mt, fMonth, PointF.Empty, sfTypo);
            Gfx.Text(g, mt, fMonth, T.OnHeader, new RectangleF(card.X + 16, card.Y + 19, 140, 30), sfLeftTop);
            float ex = card.X + 16 + ms.Width + 8;
            Gfx.Text(g, viewMonth.Year.ToString(), fYear, Gfx.A(T.OnHeader, 235), new RectangleF(ex, card.Y + 21, 90, 16), sfLeftTop);
            Gfx.Text(g, EnMonths[viewMonth.Month - 1], fEn, Gfx.A(T.OnHeader, 165), new RectangleF(ex, card.Y + 37, 100, 12), sfLeftTop);

            float by = card.Y + 34, nx = card.Right - 16 - 13;
            NavButton(g, "next", nx, by);
            NavButton(g, "today", nx - 30, by);
            NavButton(g, "prev", nx - 60, by);
        }

        void NavButton(Graphics g, string kind, float cx, float cy)
        {
            var r = new RectangleF(cx - 13, cy - 13, 26, 26);
            AddHit(r, kind);
            using (var b = new SolidBrush(Color.FromArgb(IsHover(kind) ? 64 : 26, 255, 255, 255))) g.FillEllipse(b, r);
            if (kind == "today")
            {
                Gfx.Text(g, "今", fNav, T.OnHeader, new RectangleF(r.X, r.Y + 0.5f, r.Width, r.Height), sfCenter);
                return;
            }
            using (var pen = new Pen(T.OnHeader, 1.8f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                float d = kind == "prev" ? 1 : -1;
                g.DrawLines(pen, new[] { new PointF(cx + 2 * d, cy - 5), new PointF(cx - 3 * d, cy), new PointF(cx + 2 * d, cy + 5) });
            }
        }

        void DrawRings(Graphics g, RectangleF card)
        {
            float[] xs = { card.X + card.Width * 0.24f, card.X + card.Width * 0.76f };
            foreach (float cx in xs)
            {
                for (int k = -1; k <= 1; k += 2)
                {
                    float rx = cx + k * 7;
                    // 纸孔
                    using (var hole = new SolidBrush(Color.FromArgb(130, 0, 0, 0))) g.FillEllipse(hole, rx - 3.5f, card.Y + 7f, 7, 5f);
                    // 金属环：从卡片上沿穿入纸孔
                    var ring = new RectangleF(rx - 2.5f, card.Y - 8, 5, 18);
                    using (var p = Gfx.RoundRect(ring, 2.5f))
                    using (var rb = new LinearGradientBrush(new RectangleF(ring.X - 0.5f, ring.Y, ring.Width + 1, ring.Height),
                        Color.FromArgb(255, 112, 116, 124), Color.FromArgb(255, 240, 242, 245), 0f))
                    {
                        rb.SetBlendTriangularShape(0.4f);
                        g.FillPath(rb, p);
                    }
                }
            }
        }

        void DrawHero(Graphics g, RectangleF card, float y)
        {
            DateTime d = selected;
            Lunar.LDate ld = Lunar.Get(d);
            string fest = Lunar.Festival(d, ld), term = Lunar.SolarTerm(d);
            bool we = d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday;

            string num = d.Day.ToString();
            SizeF ns = g.MeasureString(num, fBig, PointF.Empty, sfTypo);
            using (var b = new SolidBrush(we || fest != null ? T.Accent : T.Text)) g.DrawString(num, fBig, b, card.X + 14, y - 6, sfTypo);

            float tx = card.X + 14 + ns.Width + 12;
            string wd = "星期" + "日一二三四五六"[(int)d.DayOfWeek];
            Gfx.Text(g, wd, fWeekday, T.Text, new RectangleF(tx, y + 12, 120, 22), sfLeftTop);
            if (d != today)
            {
                int diff = (d - today).Days;
                string rel = diff == 1 ? "明天" : diff == -1 ? "昨天" : diff == 2 ? "后天" : diff == -2 ? "前天"
                    : diff > 0 ? diff + " 天后" : (-diff) + " 天前";
                float ww = g.MeasureString(wd, fWeekday, PointF.Empty, sfTypo).Width;
                RectangleF rr = new RectangleF(tx + ww + 6, y + 15, g.MeasureString(rel, fSmall, PointF.Empty, sfTypo).Width + 10, 16);
                using (var p = Gfx.RoundRect(rr, 8)) using (var b = new SolidBrush(Gfx.A(T.Sub, 36))) g.FillPath(b, p);
                Gfx.Text(g, rel, fSmall, T.Sub, rr, sfCenter);
            }
            if (ld.Valid)
                Gfx.Text(g, "农历" + Lunar.MonthName(ld) + Lunar.DayName(ld.Day), fLunarBig, T.Accent, new RectangleF(tx, y + 38, 150, 18), sfLeftTop);
            Gfx.Text(g, Lunar.YearName(d) + " · 第" + d.DayOfYear + "天", fSmall, T.Sub, new RectangleF(tx, y + 58, 150, 16), sfLeftTop);

            Gfx.Text(g, DateTime.Now.ToString("HH:mm"), fClock, Gfx.A(T.Text, 200), new RectangleF(card.Right - 120, y + 6, 106, 32), sfRightTop);

            string tag = fest != null && term != null ? fest + " · " + term : (fest ?? term);
            if (tag != null)
            {
                SizeF ts = g.MeasureString(tag, fPill, PointF.Empty, sfTypo);
                var pr = new RectangleF(card.Right - 14 - ts.Width - 16, y + 46, ts.Width + 16, 19);
                using (var p = Gfx.RoundRect(pr, 9.5f)) using (var b = new SolidBrush(Gfx.A(T.Festival, 34))) g.FillPath(b, p);
                Gfx.Text(g, tag, fPill, T.Festival, pr, sfCenter);
            }
        }

        void DrawGrid(Graphics g, RectangleF card, float y)
        {
            float gx = card.X + 8, cw = (card.Width - 16) / 7f;
            string[] wk = S.MondayFirst ? new[] { "一", "二", "三", "四", "五", "六", "日" } : new[] { "日", "一", "二", "三", "四", "五", "六" };
            for (int i = 0; i < 7; i++)
            {
                bool we = S.MondayFirst ? i >= 5 : (i == 0 || i == 6);
                Gfx.Text(g, wk[i], fWeek, we ? T.Accent : T.Sub, new RectangleF(gx + i * cw, y, cw, WeekH), sfCenter);
            }
            y += WeekH;

            int off = S.MondayFirst ? ((int)viewMonth.DayOfWeek + 6) % 7 : (int)viewMonth.DayOfWeek;
            DateTime gs = viewMonth.AddDays(-off);
            var dots = new int[42];
            for (int i = 0; i < 42; i++) dots[i] = -1;
            foreach (var ev in store.Items)
            {
                DateTime? n = ev.NextOccurrence(gs);
                DateTime end = gs.AddDays(42);
                int guard = 0;
                while (n.HasValue && n.Value < end && guard++ < 42)
                {
                    int idx = (n.Value.Date - gs).Days;
                    if (dots[idx] < 0) dots[idx] = ev.Color;
                    n = ev.NextOccurrence(n.Value.Date.AddDays(1));
                }
            }

            for (int i = 0; i < 42; i++)
            {
                DateTime d = gs.AddDays(i);
                var cell = new RectangleF(gx + (i % 7) * cw, y + (i / 7) * RowH, cw, RowH);
                AddHit(cell, "day", d);
                bool other = d.Month != viewMonth.Month, isToday = d == today, isSel = d == selected;
                bool we = d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday;
                var box = RectangleF.Inflate(cell, -2.5f, -2f);
                if (isToday)
                {
                    using (var p = Gfx.RoundRect(box, 8)) using (var b = new SolidBrush(T.Accent)) g.FillPath(b, p);
                }
                else if (isSel)
                {
                    using (var p = Gfx.RoundRect(box, 8))
                    {
                        using (var b = new SolidBrush(Gfx.A(T.Accent, 20))) g.FillPath(b, p);
                        using (var pen = new Pen(T.Accent, 1.3f)) g.DrawPath(pen, p);
                    }
                }
                else if (IsHover("day", d))
                {
                    using (var p = Gfx.RoundRect(box, 8)) using (var b = new SolidBrush(T.Hover)) g.FillPath(b, p);
                }

                bool special;
                string lt = Lunar.CellText(d, out special);
                int a = other ? 95 : 255;
                Color nc = isToday ? T.TodayText : Gfx.A(we ? T.Accent : T.Text, a);
                Color lc = isToday ? Gfx.A(T.TodayText, 225) : Gfx.A(special ? T.Festival : T.Sub, a);
                Gfx.Text(g, d.Day.ToString(), isToday ? fDayBold : fDay, nc, new RectangleF(cell.X, cell.Y + 3, cell.Width, 18), sfCenter);
                Gfx.Text(g, lt, fLunar, lc, new RectangleF(cell.X - 2, cell.Y + 20.5f, cell.Width + 4, 12), sfCenter);
                if (dots[i] >= 0)
                {
                    Color dc = isToday ? T.TodayText : Gfx.A(Gfx.Palette[dots[i]], a);
                    using (var b = new SolidBrush(dc)) g.FillEllipse(b, cell.Right - 10, cell.Y + 5, 5, 5);
                }
            }
        }

        void DrawAgenda(Graphics g, RectangleF card, float y)
        {
            var list = store.On(selected);
            string head = (selected == today ? "今天" : selected.ToString("M月d日")) + "的日程";
            Gfx.Text(g, head, fAgendaHead, T.Text, new RectangleF(card.X + 16, y, 200, 26), sfLeft);
            if (list.Count > 0)
            {
                float hw = g.MeasureString(head, fAgendaHead, PointF.Empty, sfTypo).Width;
                Gfx.Text(g, list.Count + " 项", fSmall, T.Sub, new RectangleF(card.X + 16 + hw + 6, y + 1, 60, 26), sfLeft);
            }
            float bx = card.Right - 16 - 11, by = y + 13;
            var br = new RectangleF(bx - 11, by - 11, 22, 22);
            AddHit(RectangleF.Inflate(br, 4, 3), "add");
            using (var b = new SolidBrush(IsHover("add") ? Gfx.Mix(T.Accent, Color.Black, 0.15f) : T.Accent)) g.FillEllipse(b, br);
            using (var pen = new Pen(T.TodayText, 1.8f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawLine(pen, bx - 5, by, bx + 5, by);
                g.DrawLine(pen, bx, by - 5, bx, by + 5);
            }
            y += 28;
            if (list.Count == 0)
            {
                Gfx.Text(g, "暂无安排 · 双击日期或点 + 添加", fSmall, T.Sub, new RectangleF(card.X + 16, y, card.Width - 32, 24), sfLeft);
                return;
            }
            int show = list.Count <= 3 ? list.Count : 2;
            DateTime now = DateTime.Now;
            for (int i = 0; i < show; i++)
            {
                DateTime occ = list[i].Key;
                CalEvent ev = list[i].Value;
                var row = new RectangleF(card.X + 10, y + i * 24, card.Width - 20, 23);
                AddHit(row, "event", ev);
                if (IsHover("event", ev)) using (var p = Gfx.RoundRect(row, 6)) using (var b = new SolidBrush(T.Hover)) g.FillPath(b, p);
                int a = occ < now ? 120 : 255;
                using (var p = Gfx.RoundRect(new RectangleF(row.X + 6, row.Y + 5, 3.5f, 13), 1.75f))
                using (var b = new SolidBrush(Gfx.A(Gfx.Palette[ev.Color], a))) g.FillPath(b, p);
                Gfx.Text(g, occ.ToString("HH:mm"), fTime, Gfx.A(T.Sub, a), new RectangleF(row.X + 16, row.Y, 44, row.Height), sfLeft);
                float iconsW = (ev.Lead >= 0 ? 16 : 0) + (ev.Repeat != Repeat.None ? 16 : 0);
                Gfx.Text(g, ev.Title, fAgenda, Gfx.A(T.Text, a), new RectangleF(row.X + 60, row.Y, row.Width - 64 - iconsW, row.Height), sfLeft);
                float ix = row.Right - 12;
                if (ev.Lead >= 0) { Gfx.DrawAlarm(g, ix, row.Y + row.Height / 2 + 0.5f, Gfx.A(T.Sub, a)); ix -= 16; }
                if (ev.Repeat != Repeat.None) Gfx.DrawRepeat(g, ix, row.Y + row.Height / 2, Gfx.A(T.Sub, a));
            }
            if (list.Count > 3)
            {
                var row = new RectangleF(card.X + 10, y + 2 * 24, card.Width - 20, 23);
                AddHit(row, "more");
                if (IsHover("more")) using (var p = Gfx.RoundRect(row, 6)) using (var b = new SolidBrush(T.Hover)) g.FillPath(b, p);
                Gfx.Text(g, "查看全部 " + list.Count + " 项  ›", fSmall, T.Accent, new RectangleF(row.X + 16, row.Y, row.Width - 20, row.Height), sfLeft);
            }
        }

        void DrawFooter(Graphics g, RectangleF card, float y)
        {
            using (var pen = new Pen(T.Line)) g.DrawLine(pen, card.X + 12, y, card.Right - 12, y);
            float cy = y + FooterH / 2;
            string s = nextReminderText;
            if (S.Mini)
            {
                var ld = Lunar.Get(today);
                s = DateTime.Now.ToString("HH:mm") + "  " + (ld.Valid ? Lunar.MonthName(ld) + Lunar.DayName(ld.Day) : "") + "  ·  " + s;
            }
            Gfx.DrawAlarm(g, card.X + 21, cy + 0.5f, T.Sub);
            Gfx.Text(g, s, fFooter, T.Sub, new RectangleF(card.X + 32, y, card.Width - 32 - 38, FooterH), sfLeft);
            var mr = new RectangleF(card.Right - 36, y + 3, 26, FooterH - 6);
            AddHit(mr, "menu");
            if (IsHover("menu")) using (var p = Gfx.RoundRect(mr, 6)) using (var b = new SolidBrush(T.Hover)) g.FillPath(b, p);
            using (var b = new SolidBrush(T.Sub))
                for (int i = -1; i <= 1; i++) g.FillEllipse(b, mr.X + mr.Width / 2 + i * 5 - 1.5f, cy - 1.5f, 3, 3);
        }

        // ================= 鼠标 =================
        Hit HitAt(Point p)
        {
            float x = p.X / scale, y = p.Y / scale;
            for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].R.Contains(x, y)) return hits[i];
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Hit h = HitAt(e.Location);
            bool same = (h == null && hover == null) || (h != null && hover != null && h.Kind == hover.Kind && Equals(h.Data, hover.Data));
            if (!same)
            {
                hover = h;
                Cursor = h != null ? Cursors.Hand : Cursors.Default;
                Render();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != null) { hover = null; Cursor = Cursors.Default; Render(); }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ShiftMonth(e.Delta > 0 ? -1 : 1);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right) { menu.Show(Cursor.Position); return; }
            if (e.Button != MouseButtons.Left) return;
            Hit h = HitAt(e.Location);
            if (h == null)
            {
                if (!S.Locked)
                {
                    NativeMethods.ReleaseCapture();
                    NativeMethods.SendMessage(Handle, NativeMethods.WM_NCLBUTTONDOWN, new IntPtr(NativeMethods.HTCAPTION), IntPtr.Zero);
                }
                return;
            }
            switch (h.Kind)
            {
                case "prev": ShiftMonth(-1); break;
                case "next": ShiftMonth(1); break;
                case "today": GoToday(); break;
                case "day":
                    if (e.Clicks >= 2) { NewEvent(selected, null); break; }
                    DateTime d = (DateTime)h.Data;
                    selected = d;
                    if (d.Month != viewMonth.Month || d.Year != viewMonth.Year) viewMonth = new DateTime(d.Year, d.Month, 1);
                    Render();
                    break;
                case "add": NewEvent(selected, null); break;
                case "event": EditEvent((CalEvent)h.Data, null); break;
                case "more": ShowList(selected); break;
                case "menu": menu.Show(Cursor.Position); break;
            }
        }

        void ShiftMonth(int delta)
        {
            DateTime nv = viewMonth.AddMonths(delta);
            if (nv.Year < 1901 || nv.Year > 2099) return;
            viewMonth = nv;
            if (selected.Year != nv.Year || selected.Month != nv.Month)
                selected = (nv.Year == today.Year && nv.Month == today.Month) ? today : nv;
            Render();
        }

        void GoToday()
        {
            selected = today;
            viewMonth = new DateTime(today.Year, today.Month, 1);
            Render();
        }

        // ================= 日程操作 =================
        DialogResult RunDialog(Form f, IWin32Window owner)
        {
            if (owner == null && activeDialog != null)
            {
                activeDialog.Activate();
                return DialogResult.Cancel;
            }
            Form prev = activeDialog;
            activeDialog = f;
            try { return owner != null ? f.ShowDialog(owner) : f.ShowDialog(); }
            finally { activeDialog = prev; TrimSoon(); }
        }

        public bool NewEvent(DateTime day, IWin32Window owner)
        {
            DateTime now = DateTime.Now, start;
            if (day.Date == now.Date)
            {
                start = now.Date.AddHours(now.Hour).AddMinutes(now.Minute < 30 ? 30 : 60);
            }
            else start = day.Date.AddHours(9);
            var ev = new CalEvent { Start = start, Lead = 10, Color = 3 };
            using (var f = new EventForm(ev, true, appIcon))
            {
                if (RunDialog(f, owner) != DialogResult.OK) return false;
            }
            store.Items.Add(ev);
            store.Save();
            selected = ev.Start.Date;
            viewMonth = new DateTime(selected.Year, selected.Month, 1);
            AfterChange();
            return true;
        }

        public bool EditEvent(CalEvent ev, IWin32Window owner)
        {
            var copy = ev.Clone();
            using (var f = new EventForm(copy, false, appIcon))
            {
                if (RunDialog(f, owner) != DialogResult.OK) return false;
                if (f.DeleteRequested) store.Items.Remove(ev);
                else ev.CopyFrom(copy);
            }
            store.Save();
            AfterChange();
            return true;
        }

        public void AfterChange()
        {
            CheckReminders();
            ScheduleTick();
            Render();
        }

        void ShowList(DateTime? day)
        {
            using (var f = new EventListForm(this, store, day, appIcon)) RunDialog(f, null);
            Render();
        }

        // ================= 窗口状态 =================
        void PlaceWindow()
        {
            Size sz = canvas.Size;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Point def = new Point(wa.Right - sz.Width - 20, wa.Top + 20);
            Point p = S.X == int.MinValue ? def : new Point(S.X, S.Y);
            var r = new Rectangle(p, sz);
            bool ok = false;
            foreach (var sc in Screen.AllScreens)
            {
                var i = Rectangle.Intersect(sc.WorkingArea, r);
                if (i.Width > 80 && i.Height > 80) ok = true;
            }
            Location = ok ? p : def;
        }

        void ApplyZ()
        {
            if (!IsHandleCreated) return;
            TopMost = S.ZMode == 1;
            if (S.ZMode == 2)
                NativeMethods.SetWindowPos(Handle, NativeMethods.HWND_BOTTOM, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }

        void ShowCalendar()
        {
            if (!Visible) Show();
            Render();
            ApplyZ();
            if (S.ZMode != 2) { Activate(); }
        }

        void ToggleVisible()
        {
            if (Visible) { Hide(); TrimSoon(); }
            else ShowCalendar();
        }

        bool AutoStart
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    {
                        string v = k == null ? null : k.GetValue(RunName) as string;
                        return v != null && v.IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
                catch { return false; }
            }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\" /autostart");
                    else k.DeleteValue(RunName, false);
                }
            }
        }

        // ================= 托盘与菜单 =================
        void BuildTray()
        {
            tray = new NotifyIcon();
            tray.ContextMenuStrip = menu;
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ToggleVisible(); };
            UpdateTrayIcon();
            tray.Visible = true;
        }

        void UpdateTrayIcon()
        {
            if (tray == null) return;
            int sz = Math.Max(16, (int)Math.Round(16 * dpiScale));
            Icon old = trayIcon;
            trayIcon = Gfx.MakeIcon(sz, today.Day.ToString(), T.H1);
            tray.Icon = trayIcon;
            if (old != null) old.Dispose();
            var ld = Lunar.Get(today);
            string tip = today.ToString("yyyy年M月d日 ") + "星期" + "日一二三四五六"[(int)today.DayOfWeek]
                + (ld.Valid ? "\n农历" + Lunar.MonthName(ld) + Lunar.DayName(ld.Day) : "");
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        ToolStripMenuItem Item(ToolStripItemCollection parent, string text, Action click)
        {
            var mi = new ToolStripMenuItem(text);
            if (click != null) mi.Click += (s, e) => click();
            parent.Add(mi);
            return mi;
        }

        void BuildMenu()
        {
            menu = new ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei UI", 9f);
            var root = menu.Items;
            Item(root, "新建日程…", () => NewEvent(selected, null)).Font = new Font(menu.Font, FontStyle.Bold);
            Item(root, "全部日程…", () => ShowList(null));
            Item(root, "回到今天", () => { ShowCalendar(); GoToday(); });
            root.Add(new ToolStripSeparator());

            var z = Item(root, "窗口层级", null);
            string[] zn = { "普通窗口", "始终置顶", "嵌在桌面（置底）" };
            for (int i = 0; i < zn.Length; i++)
            {
                int v = i;
                miZ.Add(Item(z.DropDownItems, zn[i], () => { S.ZMode = v; S.Save(); TopMost = false; ApplyZ(); }));
            }
            var th = Item(root, "主题", null);
            for (int i = 0; i < Theme.All.Length; i++)
            {
                int v = i;
                miTheme.Add(Item(th.DropDownItems, Theme.All[i].Name, () => { S.Theme = v; S.Save(); T = Theme.All[v]; UpdateTrayIcon(); Render(); }));
            }
            var sz = Item(root, "大小", null);
            string[] sn = { "小", "标准", "大", "特大" };
            for (int i = 0; i < sn.Length; i++)
            {
                int v = i;
                miSize.Add(Item(sz.DropDownItems, sn[i], () => { S.SizeLevel = v; S.Save(); scale = dpiScale * Scales[v]; Render(); }));
            }
            var op = Item(root, "不透明度", null);
            int[] ops = { 100, 90, 80, 70, 60, 50 };
            foreach (int o in ops)
            {
                int v = o;
                var mi = Item(op.DropDownItems, o + "%", () => { S.Opacity = v; S.Save(); Render(); });
                mi.Tag = v;
                miOpacity.Add(mi);
            }
            miMini = Item(root, "迷你模式（仅月历）", () => { S.Mini = !S.Mini; S.Save(); Render(); });
            miMonday = Item(root, "每周从周一开始", () => { S.MondayFirst = !S.MondayFirst; S.Save(); Render(); });
            miSound = Item(root, "提醒时播放声音", () => { S.Sound = !S.Sound; S.Save(); });
            miLock = Item(root, "锁定位置", () => { S.Locked = !S.Locked; S.Save(); });
            miAuto = Item(root, "开机自动启动", () =>
            {
                try { AutoStart = !AutoStart; }
                catch (Exception ex) { MessageBox.Show("设置开机自启失败：" + ex.Message, "台历"); }
            });
            root.Add(new ToolStripSeparator());
            miShow = Item(root, "隐藏台历", ToggleVisible);
            miShow.ShortcutKeyDisplayString = "Ctrl+Alt+D";
            Item(root, "打开数据文件夹", () => { try { Process.Start("explorer.exe", "\"" + Program.DataDir + "\""); } catch { } });
            Item(root, "关于", ShowAbout);
            root.Add(new ToolStripSeparator());
            Item(root, "退出", ExitApp);

            menu.Opening += (s, e) =>
            {
                for (int i = 0; i < miZ.Count; i++) miZ[i].Checked = S.ZMode == i;
                for (int i = 0; i < miTheme.Count; i++) miTheme[i].Checked = S.Theme == i;
                for (int i = 0; i < miSize.Count; i++) miSize[i].Checked = S.SizeLevel == i;
                foreach (var mi in miOpacity) mi.Checked = (int)mi.Tag == S.Opacity;
                miMini.Checked = S.Mini;
                miMonday.Checked = S.MondayFirst;
                miSound.Checked = S.Sound;
                miLock.Checked = S.Locked;
                miAuto.Checked = AutoStart;
                miShow.Text = Visible ? "隐藏台历" : "显示台历";
            };
            menu.Closed += (s, e) => TrimSoon();
        }

        void ShowAbout()
        {
            MessageBox.Show(
                "台历 · 桌面悬浮日历\n\n" +
                "· 双击日期 / 点 + 新建日程，精确到分钟\n" +
                "· 支持提前提醒、稍后提醒、错过补提醒\n" +
                "· 重复：每天 / 工作日 / 每周 / 每月 / 每年 / 农历每年\n" +
                "· 鼠标滚轮翻月，拖动任意空白处移动\n" +
                "· Ctrl+Alt+D 显示/隐藏\n\n" +
                "数据目录：" + Program.DataDir,
                "关于台历", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
