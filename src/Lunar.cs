using System;
using System.Globalization;

namespace Taili
{
    /// <summary>农历、节气、节日计算。</summary>
    static class Lunar
    {
        static readonly ChineseLunisolarCalendar Cal = new ChineseLunisolarCalendar();
        static readonly string[] MonthNames = { "正", "二", "三", "四", "五", "六", "七", "八", "九", "十", "冬", "腊" };
        static readonly string[] DayNames = {
            "初一","初二","初三","初四","初五","初六","初七","初八","初九","初十",
            "十一","十二","十三","十四","十五","十六","十七","十八","十九","二十",
            "廿一","廿二","廿三","廿四","廿五","廿六","廿七","廿八","廿九","三十" };
        const string Stems = "甲乙丙丁戊己庚辛壬癸";
        const string Branches = "子丑寅卯辰巳午未申酉戌亥";
        const string Zodiac = "鼠牛虎兔龙蛇马羊猴鸡狗猪";
        static readonly string[] TermNames = {
            "小寒","大寒","立春","雨水","惊蛰","春分","清明","谷雨","立夏","小满","芒种","夏至",
            "小暑","大暑","立秋","处暑","白露","秋分","寒露","霜降","立冬","小雪","大雪","冬至" };
        // 21 世纪节气 C 值
        static readonly double[] TermC = {
            5.4055, 20.12, 3.87, 18.73, 5.63, 20.646, 4.81, 20.1, 5.52, 21.04, 5.678, 21.37,
            7.108, 22.83, 7.5, 23.13, 7.646, 23.042, 8.318, 23.438, 7.438, 22.36, 7.18, 21.94 };

        public struct LDate
        {
            public bool Valid, Leap;
            public int Year, Index, Month, Day;
        }

        public static LDate Get(DateTime d)
        {
            LDate r = new LDate();
            d = d.Date;
            if (d < Cal.MinSupportedDateTime || d > Cal.MaxSupportedDateTime) return r;
            r.Year = Cal.GetYear(d);
            r.Index = Cal.GetMonth(d);
            r.Day = Cal.GetDayOfMonth(d);
            int leap = Cal.GetLeapMonth(r.Year);
            if (leap > 0 && r.Index >= leap) { r.Month = r.Index - 1; r.Leap = r.Index == leap; }
            else r.Month = r.Index;
            r.Valid = true;
            return r;
        }

        public static string MonthName(LDate l) { return (l.Leap ? "闰" : "") + MonthNames[l.Month - 1] + "月"; }
        public static string DayName(int day) { return DayNames[day - 1]; }

        public static string YearName(DateTime d)
        {
            try
            {
                int s = Cal.GetSexagenaryYear(d.Date);
                int st = Cal.GetCelestialStem(s), br = Cal.GetTerrestrialBranch(s);
                return Stems[st - 1].ToString() + Branches[br - 1] + Zodiac[br - 1] + "年";
            }
            catch { return d.Year + "年"; }
        }

        /// <summary>某农历年某（非闰）月某日对应的公历日期。</summary>
        public static DateTime? ToSolar(int lyear, int month, int day)
        {
            if (lyear < 1901 || lyear > 2100) return null;
            try
            {
                int leap = Cal.GetLeapMonth(lyear);
                int idx = (leap > 0 && month >= leap) ? month + 1 : month;
                int dim = Cal.GetDaysInMonth(lyear, idx);
                if (day > dim) day = dim;
                return Cal.ToDateTime(lyear, idx, day, 0, 0, 0, 0);
            }
            catch { return null; }
        }

        static int TermDay(int year, int i)
        {
            int y = year % 100;
            int l = (i < 4) ? (int)Math.Floor((y - 1) / 4.0) : y / 4;
            int day = (int)Math.Floor(y * 0.2422 + TermC[i]) - l;
            if (year == 2026 && i == 3) day--;
            else if (year == 2084 && i == 5) day++;
            else if (year == 2008 && i == 9) day++;
            else if (year == 2016 && i == 12) day++;
            else if (year == 2002 && i == 14) day++;
            else if (year == 2089 && (i == 19 || i == 20)) day++;
            else if (year == 2019 && i == 0) day--;
            else if (year == 2082 && i == 1) day++;
            return day;
        }

        public static string SolarTerm(DateTime d)
        {
            if (d.Year < 2000 || d.Year > 2099) return null;
            int a = (d.Month - 1) * 2;
            if (TermDay(d.Year, a) == d.Day) return TermNames[a];
            if (TermDay(d.Year, a + 1) == d.Day) return TermNames[a + 1];
            return null;
        }

        public static string Festival(DateTime d, LDate l)
        {
            if (l.Valid && !l.Leap)
            {
                int m = l.Month, dd = l.Day;
                if (m == 1 && dd == 1) return "春节";
                if (m == 1 && dd == 15) return "元宵节";
                if (m == 2 && dd == 2) return "龙抬头";
                if (m == 5 && dd == 5) return "端午节";
                if (m == 7 && dd == 7) return "七夕";
                if (m == 7 && dd == 15) return "中元节";
                if (m == 8 && dd == 15) return "中秋节";
                if (m == 9 && dd == 9) return "重阳节";
                if (m == 12 && dd == 8) return "腊八节";
                if (m == 12 && dd == 23) return "小年";
                if (m == 12 && dd == Cal.GetDaysInMonth(l.Year, l.Index)) return "除夕";
            }
            int k = d.Month * 100 + d.Day;
            switch (k)
            {
                case 101: return "元旦";
                case 214: return "情人节";
                case 308: return "妇女节";
                case 312: return "植树节";
                case 401: return "愚人节";
                case 501: return "劳动节";
                case 504: return "青年节";
                case 601: return "儿童节";
                case 701: return "建党节";
                case 801: return "建军节";
                case 910: return "教师节";
                case 1001: return "国庆节";
                case 1224: return "平安夜";
                case 1225: return "圣诞节";
            }
            if (d.DayOfWeek == DayOfWeek.Sunday)
            {
                int nth = (d.Day - 1) / 7;
                if (d.Month == 5 && nth == 1) return "母亲节";
                if (d.Month == 6 && nth == 2) return "父亲节";
            }
            return null;
        }

        /// <summary>月历格子里的小字：节日 > 节气 > 农历日。</summary>
        public static string CellText(DateTime d, out bool special)
        {
            LDate l = Get(d);
            string f = Festival(d, l);
            if (f != null) { special = true; return f; }
            string t = SolarTerm(d);
            if (t != null) { special = true; return t; }
            special = false;
            if (!l.Valid) return "";
            return l.Day == 1 ? MonthName(l) : DayName(l.Day);
        }
    }
}
