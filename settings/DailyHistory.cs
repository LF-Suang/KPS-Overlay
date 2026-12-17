using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace KPSOverlaySettings
{
    sealed class DailyHistory
    {
        public readonly SortedDictionary<DateTime, long> Days = new SortedDictionary<DateTime, long>();
        public ulong Lifetime;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static string DateKey(DateTime date) { return date.ToString("yyyy-MM-dd", Inv); }

        static string Digits(object value)
        {
            if (!(value is string || value is int || value is long || value is decimal)) return null;
            return Convert.ToString(value, Inv);
        }
        public static DailyHistory Parse(string json)
        {
            var result = new DailyHistory();
            if (String.IsNullOrWhiteSpace(json)) return result;
            var root = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            object raw;
            if (root == null) return result;
            if (root.TryGetValue("total", out raw)) ulong.TryParse(Digits(raw), NumberStyles.None, Inv, out result.Lifetime);
            if (!root.TryGetValue("daily", out raw)) return result;
            var days = raw as Dictionary<string, object>;
            if (days != null) foreach (var day in days) {
                DateTime date; long count;
                if (DateTime.TryParseExact(day.Key, "yyyy-MM-dd", Inv, DateTimeStyles.None, out date) &&
                    long.TryParse(Digits(day.Value), NumberStyles.None, Inv, out count)) result.Days[date] = count;
            }
            return result;
        }
        public long Count(DateTime date) { long n; Days.TryGetValue(date, out n); return n; }
        public KeyValuePair<DateTime,long>[] Range(DateTime today, string preset, DateTime customStart, DateTime customEnd) {
            DateTime end=today.Date, start=end;
            int weekday=((int)end.DayOfWeek+6)%7;
            switch(preset) {
                case "today": break;
                case "yesterday": start=end=end.AddDays(-1); break;
                case "week": start=end.AddDays(-weekday); break;
                case "last": start=end.AddDays(-weekday-7); end=start.AddDays(6); break;
                case "month": start=new DateTime(end.Year,end.Month,1); break;
                case "all": start=Days.Count==0 ? end.AddDays(1) : Days.First().Key; break;
                case "range": start=customStart.Date; end=customEnd.Date<start ? start : customEnd.Date; break;
                default: throw new ArgumentException("Unknown history preset", "preset");
            }
            return Enumerable.Range(0,Math.Max(0,(end-start).Days+1)).Select(i=>start.AddDays(i))
                .Select(d=>new KeyValuePair<DateTime,long>(d,Count(d))).ToArray();
        }
        public static IEnumerable<KeyValuePair<DateTime,long>> Details(IEnumerable<KeyValuePair<DateTime,long>> rows) {
            return rows.Where(p=>p.Value>0).OrderByDescending(p=>p.Key);
        }
        public static void Export(string filename, IEnumerable<KeyValuePair<DateTime,long>> rows) {
            using (var w = new StreamWriter(filename, false, new UTF8Encoding(true))) {
                w.WriteLine(UiText.CsvHeader);
                foreach (var row in Details(rows)) w.WriteLine(DateKey(row.Key) + "," + row.Value.ToString(Inv));
            }
        }
    }
}
