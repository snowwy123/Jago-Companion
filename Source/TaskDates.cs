// SPDX-License-Identifier: MIT
// Dates inside tasks. A date is kept in the page as plain text, "- [ ] Call the printer @2026-12-25", so it survives
// in any Markdown editor. "every week" after it makes the task come round again instead of being ticked off.
using System;
using System.Globalization;
using System.Text.RegularExpressions;

static class TaskDates {
  internal static readonly Regex Line = new Regex(@"^(\s*[-*] \[)([ xX])(\] )(.*?)(\r?)$");
  static readonly Regex Mark = new Regex(@"\s*(?:@|📅\s*|due:)(\d{4}-\d{2}-\d{2})(?:\s+every\s+(day|week|month|year)\b)?", RegexOptions.IgnoreCase);
  static readonly string[] Days = { "sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday" };
  static readonly string[] Months = { "january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december" };

  internal static DateTime? Due(string text) {
    var m = Mark.Match(text ?? "");
    DateTime day;
    return m.Success && DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day) ? day : (DateTime?)null;
  }
  internal static string Repeat(string text) {
    var m = Mark.Match(text ?? "");
    return m.Success && Due(text) != null ? m.Groups[2].Value.ToLowerInvariant() : "";
  }
  internal static string Plain(string text) { return Due(text) == null ? text : Mark.Replace(text, "", 1).Trim(); }
  internal static string With(string text, DateTime? day, string repeat) {
    string plain = Plain(text).Trim();
    return day == null ? plain : plain + " @" + day.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + (String.IsNullOrEmpty(repeat) ? "" : " every " + repeat);
  }
  internal static string Say(DateTime day, DateTime today) {
    int away = (day.Date - today.Date).Days;
    if (away == 0) return "Today";
    if (away == 1) return "Tomorrow";
    if (away == -1) return "Yesterday";
    if (away > 1 && away < 7) return day.ToString("dddd", CultureInfo.InvariantCulture);
    return day.ToString(day.Year == today.Year ? "ddd d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);
  }
  // The way a task reads in a list: its words, then its day.
  internal static string Friendly(string text, DateTime today) {
    var due = Due(text);
    if (due == null) return text;
    string again = Repeat(text);
    return Plain(text) + "  ·  " + Say(due.Value, today) + (again == "" ? "" : ", every " + again);
  }
  internal static DateTime Next(DateTime day, string repeat, DateTime today) {
    var next = day;
    int n = 0;
    do {
      n++;
      next = repeat == "day" ? day.AddDays(n) : repeat == "week" ? day.AddDays(7 * n) : repeat == "month" ? day.AddMonths(n) : day.AddYears(n);
    } while (next.Date <= today.Date && n < 40000);
    return next;
  }

  // Turns a day typed at the end of a new task into a date: "call Sam friday", "invoice by 3 jan", "water plants every monday".
  internal static string Absorb(string typed, DateTime today) {
    string text = (typed ?? "").Trim();
    if (Due(text) != null) return text;
    const string lead = @"^(.*?\S)\s+(?:(?:by|on|due|for)\s+)?";
    string weekday = String.Join("|", Days) + "|sun|mon|tue|tues|wed|thu|thur|thurs|fri|sat";
    string month = String.Join("|", Months) + "|jan|feb|mar|apr|jun|jul|aug|sep|sept|oct|nov|dec";
    var o = RegexOptions.IgnoreCase;
    Match m;
    if ((m = Regex.Match(text, @"^(.*?\S)\s+every\s+(day|week|month|year|" + weekday + ")$", o)).Success) {
      string unit = m.Groups[2].Value.ToLowerInvariant();
      bool named = unit != "day" && unit != "week" && unit != "month" && unit != "year";
      return With(m.Groups[1].Value, named ? Coming(unit, today, true) : today, named ? "week" : unit);
    }
    if ((m = Regex.Match(text, lead + "(today|tonight|tomorrow)$", o)).Success)
      return With(m.Groups[1].Value, m.Groups[2].Value.ToLowerInvariant() == "tomorrow" ? today.AddDays(1) : today, "");
    if ((m = Regex.Match(text, @"^(.*?\S)\s+(?:(?:by|on|due|for)\s+)?next week$", o)).Success) return With(m.Groups[1].Value, Coming("monday", today, false), "");
    if ((m = Regex.Match(text, lead + "(?:next )?(" + weekday + ")$", o)).Success) return With(m.Groups[1].Value, Coming(m.Groups[2].Value, today, false), "");
    if ((m = Regex.Match(text, @"^(.*?\S)\s+in (\d{1,3}) (day|week|month)s?$", o)).Success) {
      int n = Int32.Parse(m.Groups[2].Value);
      string unit = m.Groups[3].Value.ToLowerInvariant();
      return With(m.Groups[1].Value, unit == "day" ? today.AddDays(n) : unit == "week" ? today.AddDays(7 * n) : today.AddMonths(n), "");
    }
    if ((m = Regex.Match(text, lead + @"(\d{1,2})(?:st|nd|rd|th)? (" + month + @")(?: (\d{4}))?$", o)).Success)
      return Dated(text, m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, today);
    if ((m = Regex.Match(text, lead + "(" + month + @") (\d{1,2})(?:st|nd|rd|th)?(?:,? (\d{4}))?$", o)).Success)
      return Dated(text, m.Groups[1].Value, m.Groups[3].Value, m.Groups[2].Value, m.Groups[4].Value, today);
    return text;
  }
  static DateTime Coming(string name, DateTime today, bool sameDay) {
    int want = Array.FindIndex(Days, d => d.StartsWith(name.Substring(0, 3), StringComparison.OrdinalIgnoreCase));
    int away = (want - (int)today.DayOfWeek + 7) % 7;
    return today.Date.AddDays(away == 0 && !sameDay ? 7 : away);
  }
  static string Dated(string whole, string words, string day, string month, string year, DateTime today) {
    int m = Array.FindIndex(Months, x => x.StartsWith(month.Substring(0, 3), StringComparison.OrdinalIgnoreCase)) + 1;
    int d = Int32.Parse(day), y = year == "" ? today.Year : Int32.Parse(year);
    if (y < 1900 || y > 2200 || d < 1 || d > DateTime.DaysInMonth(y, m)) return whole;
    var date = new DateTime(y, m, d);
    if (year == "" && date < today.Date) {
      if (d > DateTime.DaysInMonth(y + 1, m)) return whole;
      date = new DateTime(y + 1, m, d);
    }
    return With(words, date, "");
  }
}
