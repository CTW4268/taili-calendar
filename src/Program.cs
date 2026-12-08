using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Taili
{
    static class Program
    {
        public static string DataDir;

        [STAThread]
        static void Main(string[] args)
        {
            string snapshot = null, snapReminder = null, makeIcon = null;
            bool snapMini = false;
            int snapTheme = -1, snapSize = -1;
            DateTime? snapDate = null;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                if (a == "/data" && i + 1 < args.Length) DataDir = args[++i];
                else if (a == "/snapshot" && i + 1 < args.Length) snapshot = args[++i];
                else if (a == "/snapreminder" && i + 1 < args.Length) snapReminder = args[++i];
                else if (a == "/makeicon" && i + 1 < args.Length) makeIcon = args[++i];
                else if (a == "/mini") snapMini = true;
                else if (a == "/theme" && i + 1 < args.Length) int.TryParse(args[++i], out snapTheme);
                else if (a == "/size" && i + 1 < args.Length) int.TryParse(args[++i], out snapSize);
                else if (a == "/date" && i + 1 < args.Length)
                {
                    DateTime d;
                    if (DateTime.TryParseExact(args[++i], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) snapDate = d;
                }
            }

            if (makeIcon != null) { Gfx.SaveIco(makeIcon); return; }

            if (DataDir == null)
            {
                string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
                DataDir = File.Exists(Path.Combine(exeDir, "portable.txt"))
                    ? Path.Combine(exeDir, "data")
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TailiCalendar");
            }
            Directory.CreateDirectory(DataDir);

            try { NativeMethods.SetProcessDPIAware(); } catch { }
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => LogError(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => LogError(e.ExceptionObject as Exception);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (snapshot != null)
            {
                var f = new CalendarForm(true);
                f.ApplySnapshotOptions(snapTheme, snapSize, snapMini);
                if (snapDate.HasValue) f.SetSnapshotDate(snapDate.Value);
                f.SaveSnapshot(snapshot);
                return;
            }
            if (snapReminder != null)
            {
                var ev = new CalEvent { Title = "产品评审会议", Start = DateTime.Now.AddMinutes(10), Note = "3 楼大会议室，带上 Q4 需求文档", Color = 0 };
                using (var rf = new ReminderForm(ev, ev.Start, false, Theme.All[Math.Max(0, snapTheme)]))
                {
                    rf.CreateControl();
                    using (var bmp = new Bitmap(rf.Width, rf.Height))
                    {
                        rf.DrawToBitmap(bmp, new Rectangle(0, 0, rf.Width, rf.Height));
                        bmp.Save(snapReminder, ImageFormat.Png);
                    }
                }
                return;
            }

            bool created;
            using (var mutex = new Mutex(true, "Local\\TailiDeskCalendar_9F2C", out created))
            {
                if (!created)
                {
                    NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST, NativeMethods.WM_SHOWME, IntPtr.Zero, IntPtr.Zero);
                    return;
                }
                Application.Run(new CalendarForm());
                GC.KeepAlive(mutex);
            }
        }

        static void LogError(Exception ex)
        {
            try
            {
                File.AppendAllText(Path.Combine(DataDir, "error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + ex + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }

    }
}
