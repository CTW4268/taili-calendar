using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Taili
{
    enum Repeat { None = 0, Daily = 1, Workdays = 2, Weekly = 3, Monthly = 4, Yearly = 5, LunarYearly = 6 }

    class CalEvent
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Title = "";
        public DateTime Start;
        /// <summary>提前提醒分钟数，-1 表示不提醒。</summary>
        public int Lead = 10;
        public Repeat Repeat;
        public string Note = "";
        public int Color = 3;
        /// <summary>最后一次已提醒的发生时间。</summary>
        public DateTime Ack = DateTime.MinValue;
        public DateTime SnoozeUntil = DateTime.MinValue;
        public DateTime SnoozeOcc = DateTime.MinValue;

        public CalEvent Clone() { return (CalEvent)MemberwiseClone(); }

        public void CopyFrom(CalEvent o)
        {
            Title = o.Title; Start = o.Start; Lead = o.Lead; Repeat = o.Repeat; Note = o.Note; Color = o.Color;
            Ack = o.Ack; SnoozeUntil = o.SnoozeUntil; SnoozeOcc = o.SnoozeOcc;
        }

        /// <summary>返回 >= from 的第一次发生时间。</summary>
        public DateTime? NextOccurrence(DateTime from)
        {
            DateTime s = Start;
            TimeSpan tod = s.TimeOfDay;
            DateTime b = from < s ? s : from;
            DateTime c;
            switch (Repeat)
            {
                case Repeat.None:
                    return s >= from ? s : (DateTime?)null;
                case Repeat.Daily:
                    c = b.Date + tod;
                    if (c < b) c = c.AddDays(1);
                    return c;
                case Repeat.Workdays:
                case Repeat.Weekly:
                    c = b.Date + tod;
                    for (int i = 0; i < 9; i++, c = c.AddDays(1))
                    {
                        if (c < b) continue;
                        if (Repeat == Repeat.Weekly ? c.DayOfWeek == s.DayOfWeek
                            : (c.DayOfWeek != DayOfWeek.Saturday && c.DayOfWeek != DayOfWeek.Sunday))
                            return c;
                    }
                    return null;
                case Repeat.Monthly:
                    {
                        int y = b.Year, m = b.Month;
                        for (int i = 0; i < 60 && y < 9999; i++)
                        {
                            if (s.Day <= DateTime.DaysInMonth(y, m))
                            {
                                c = new DateTime(y, m, s.Day) + tod;
                                if (c >= b) return c;
                            }
                            if (++m > 12) { m = 1; y++; }
                        }
                        return null;
                    }
                case Repeat.Yearly:
                    for (int y = b.Year; y < b.Year + 9 && y < 9999; y++)
                    {
                        if (s.Month == 2 && s.Day == 29 && !DateTime.IsLeapYear(y)) continue;
                        c = new DateTime(y, s.Month, s.Day) + tod;
                        if (c >= b) return c;
                    }
                    return null;
                case Repeat.LunarYearly:
                    {
                        Lunar.LDate l = Lunar.Get(s);
                        if (!l.Valid) return s >= from ? s : (DateTime?)null;
                        Lunar.LDate lb = Lunar.Get(b);
                        if (!lb.Valid) return null;
                        for (int y = lb.Year - 1; y <= lb.Year + 2; y++)
                        {
                            DateTime? d = Lunar.ToSolar(y, l.Month, l.Day);
                            if (!d.HasValue) continue;
                            c = d.Value + tod;
                            if (c >= b) return c;
                        }
                        return null;
                    }
            }
            return null;
        }

        public bool OccursOn(DateTime day)
        {
            DateTime? n = NextOccurrence(day.Date);
            return n.HasValue && n.Value.Date == day.Date;
        }

        /// <summary>待提醒的下一次发生及其提醒时刻。</summary>
        public bool Pending(DateTime now, out DateTime occ, out DateTime at)
        {
            occ = at = DateTime.MinValue;
            if (Lead < 0) return false;
            DateTime from = Ack == DateTime.MinValue ? DateTime.MinValue : Ack.AddSeconds(1);
            DateTime floor = now.AddHours(-12);           // 关机/睡眠错过 12 小时内的提醒会补发
            if (from < floor) from = floor;
            DateTime? n = NextOccurrence(from);
            if (!n.HasValue) return false;
            occ = n.Value;
            at = occ.AddMinutes(-Lead);
            return true;
        }
    }

    class EventStore
    {
        public readonly List<CalEvent> Items = new List<CalEvent>();
        readonly string path;
        const string Fmt = "yyyy-MM-dd HH:mm";

        public EventStore(string dir)
        {
            path = Path.Combine(dir, "events.txt");
            Load();
        }

        static string Esc(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "").Replace("\n", "\\n");
        }

        static string Unesc(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    sb.Append(n == 't' ? '\t' : n == 'n' ? '\n' : n);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        void Load()
        {
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                try
                {
                    string[] p = line.Split('\t');
                    var e = new CalEvent();
                    e.Id = p[0];
                    e.Title = Unesc(p[1]);
                    e.Start = DateTime.ParseExact(p[2], Fmt, CultureInfo.InvariantCulture);
                    e.Lead = int.Parse(p[3]);
                    e.Repeat = (Repeat)int.Parse(p[4]);
                    e.Color = Math.Max(0, Math.Min(5, int.Parse(p[5])));
                    e.Note = Unesc(p[6]);
                    if (p.Length > 9)
                    {
                        e.Ack = new DateTime(long.Parse(p[7]));
                        e.SnoozeUntil = new DateTime(long.Parse(p[8]));
                        e.SnoozeOcc = new DateTime(long.Parse(p[9]));
                    }
                    Items.Add(e);
                }
                catch { }
            }
        }

        public void Save()
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("# Taili desk calendar events v1\n");
                foreach (var e in Items)
                {
                    sb.Append(e.Id).Append('\t').Append(Esc(e.Title)).Append('\t')
                      .Append(e.Start.ToString(Fmt, CultureInfo.InvariantCulture)).Append('\t')
                      .Append(e.Lead).Append('\t').Append((int)e.Repeat).Append('\t').Append(e.Color).Append('\t')
                      .Append(Esc(e.Note)).Append('\t').Append(e.Ack.Ticks).Append('\t')
                      .Append(e.SnoozeUntil.Ticks).Append('\t').Append(e.SnoozeOcc.Ticks).Append('\n');
                }
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    try { File.Replace(tmp, path, null); }
                    catch { File.Copy(tmp, path, true); File.Delete(tmp); }
                }
                else File.Move(tmp, path);
            }
            catch { }
        }

        /// <summary>某天的所有日程（按时间排序）。</summary>
        public List<KeyValuePair<DateTime, CalEvent>> On(DateTime day)
        {
            var list = new List<KeyValuePair<DateTime, CalEvent>>();
            foreach (var e in Items)
            {
                DateTime? n = e.NextOccurrence(day.Date);
                if (n.HasValue && n.Value.Date == day.Date) list.Add(new KeyValuePair<DateTime, CalEvent>(n.Value, e));
            }
            list.Sort((a, b) => a.Key.CompareTo(b.Key));
            return list;
        }
    }

    class Settings
    {
        public int X = int.MinValue, Y = int.MinValue, Theme = 0, SizeLevel = 1, Opacity = 100, ZMode = 0;
        public bool Locked, Mini, MondayFirst = true, Sound = true;
        public readonly bool Existed;
        readonly string path;

        public Settings(string p)
        {
            path = p;
            try
            {
                if (!File.Exists(p)) return;
                Existed = true;
                foreach (string line in File.ReadAllLines(p, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                    int n; int.TryParse(v, out n);
                    switch (k)
                    {
                        case "X": X = n; break;
                        case "Y": Y = n; break;
                        case "Theme": Theme = n; break;
                        case "Size": SizeLevel = n; break;
                        case "Opacity": Opacity = n; break;
                        case "ZMode": ZMode = n; break;
                        case "Locked": Locked = n == 1; break;
                        case "Mini": Mini = n == 1; break;
                        case "MondayFirst": MondayFirst = n == 1; break;
                        case "Sound": Sound = n == 1; break;
                    }
                }
            }
            catch { }
            if (Theme < 0 || Theme >= Taili.Theme.All.Length) Theme = 0;
            SizeLevel = Math.Max(0, Math.Min(3, SizeLevel));
            Opacity = Math.Max(30, Math.Min(100, Opacity));
            ZMode = Math.Max(0, Math.Min(2, ZMode));
        }

        public void Save()
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("X=").Append(X).Append("\r\nY=").Append(Y)
                  .Append("\r\nTheme=").Append(Theme).Append("\r\nSize=").Append(SizeLevel)
                  .Append("\r\nOpacity=").Append(Opacity).Append("\r\nZMode=").Append(ZMode)
                  .Append("\r\nLocked=").Append(Locked ? 1 : 0).Append("\r\nMini=").Append(Mini ? 1 : 0)
                  .Append("\r\nMondayFirst=").Append(MondayFirst ? 1 : 0).Append("\r\nSound=").Append(Sound ? 1 : 0).Append("\r\n");
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
