// SPDX-License-Identifier: MIT
// Today: every open task from every page in one list, by when it is due. Ticking one writes back to its own page.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

sealed class OpenTask {
  internal Note Page;
  internal int Line;
  internal string Text;
  internal DateTime? Due;
  internal string Repeat;
  public override string ToString() { return TaskDates.Friendly(Text, DateTime.Today) + ", from " + Page.Title; }
}

sealed partial class Companion {
  internal const string TaskPage = "To do";
  internal TodayWindow todayWindow;
  internal ToolStripButton todayTab;
  Timer dueTimer;
  bool dueBalloon;

  internal List<OpenTask> OpenTasks() {
    var found = new List<OpenTask>();
    foreach (var n in store.Notes) {
      // A page is only read again once its words have changed.
      string body = n == current ? editor.Text : n.Body ?? "";
      if (n.Tasks == null || !String.Equals(n.TasksIn, body)) { n.Tasks = TasksOn(n, body); n.TasksIn = body; }
      found.AddRange(n.Tasks);
    }
    return found.OrderBy(t => t.Due ?? DateTime.MaxValue).ThenByDescending(t => t.Page.ModifiedUtc).ThenBy(t => t.Line).ToList();
  }
  static OpenTask[] TasksOn(Note n, string body) {
    var found = new List<OpenTask>();
    var lines = body.Split('\n');
    bool code = false;
    for (int i = 0; i < lines.Length; i++) {
      if (lines[i].StartsWith("```")) code = !code;
      if (code) continue;
      var m = TaskDates.Line.Match(lines[i]);
      if (!m.Success || m.Groups[2].Value != " " || m.Groups[4].Value.Trim() == "") continue;
      string text = m.Groups[4].Value.Trim();
      found.Add(new OpenTask { Page = n, Line = i, Text = text, Due = TaskDates.Due(text), Repeat = TaskDates.Repeat(text) });
    }
    return found.ToArray();
  }

  // Stickies keep their own copy while being typed in, so they write it down before a page is changed here.
  bool SettlePage(string path) {
    foreach (var memo in memos.Where(x => x.NotePath == path).ToArray()) if (!memo.Flush()) return false;
    return true;
  }
  // On the open page an edit goes through the editor, so its own Undo takes it back.
  bool WritePage(Note page, string body) {
    if (page == current) {
      ReplaceBody(body);
      if (!SaveNow()) return false;
      UpdatePageView();
      if (view == "Tasks") RefreshTasks();
    } else {
      store.Save(page, body);
      RefreshNotes();
    }
    UpdateToday();
    return true;
  }
  // Changes one task line in the page it came from. The line is found again first, in case the page moved on.
  internal bool ChangeTask(OpenTask task, Func<string, string> change) {
    if (!SaveNow() || !SettlePage(task.Page.Path)) return false;
    var page = store.Notes.FirstOrDefault(n => n.Path == task.Page.Path);
    if (page == null) return false;
    var lines = (page == current ? editor.Text : page.Body ?? "").Split('\n').ToList();
    Func<int, bool> same = i => {
      if (i < 0 || i >= lines.Count) return false;
      var m = TaskDates.Line.Match(lines[i]);
      return m.Success && m.Groups[2].Value == " " && m.Groups[4].Value.Trim() == task.Text;
    };
    int at = same(task.Line) ? task.Line : Enumerable.Range(0, lines.Count).Where(same).DefaultIfEmpty(-1).First();
    if (at < 0) {
      Tell("That task has changed. The list is up to date again.");
      return false;
    }
    string next = change(lines[at]);
    if (next == null) lines.RemoveAt(at);
    else lines[at] = next;
    return WritePage(page, String.Join("\n", lines));
  }
  internal bool FinishTask(OpenTask task) {
    var today = DateTime.Today;
    if (task.Due != null && task.Repeat != "") {
      var next = TaskDates.Next(task.Due.Value, task.Repeat, today);
      if (!DateTask(task, next, task.Repeat)) return false;
      Tell("Done. Back " + TaskDates.Say(next, today) + ".");
      return true;
    }
    return ChangeTask(task, line => {
      var m = TaskDates.Line.Match(line);
      return m.Groups[1].Value + "x" + m.Groups[3].Value + m.Groups[4].Value + m.Groups[5].Value;
    });
  }
  internal bool DateTask(OpenTask task, DateTime? day, string repeat) {
    return ChangeTask(task, line => {
      var m = TaskDates.Line.Match(line);
      return m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + TaskDates.With(m.Groups[4].Value, day, repeat) + m.Groups[5].Value;
    });
  }
  internal bool AddOpenTask(string typed) {
    string text = TaskDates.Absorb(typed.Replace("\r", "").Replace("\n", " "), DateTime.Today);
    if (text == "" || !SaveNow()) return false;
    var page = PageNamed(TaskPage) ?? store.Create(TaskPage, "# " + TaskPage + "\n");
    if (!SettlePage(page.Path)) return false;
    return WritePage(page, (page == current ? editor.Text : page.Body ?? "").TrimEnd() + "\n- [ ] " + text + "\n");
  }

  internal void ShowToday() {
    if (!SaveNow()) return;
    if (todayWindow == null || todayWindow.IsDisposed) todayWindow = new TodayWindow(this);
    todayWindow.Fill();
    if (!todayWindow.Visible) todayWindow.Show();
    if (todayWindow.WindowState == FormWindowState.Minimized) todayWindow.WindowState = FormWindowState.Normal;
    todayWindow.Activate();
  }
  internal void UpdateToday() {
    if (todayTab == null) return;
    int due = OpenTasks().Count(t => t.Due != null && t.Due.Value <= DateTime.Today);
    todayTab.Text = due == 0 ? "Today" : "Today · " + due;
    todayTab.AccessibleName = due == 0 ? "Today" : "Today, " + due + " due";
    if (todayWindow != null && !todayWindow.IsDisposed && todayWindow.Visible) todayWindow.Fill();
  }
  internal void SetupToday() {
    todayTab = new ToolStripButton("Today") { AutoToolTip = false, ToolTipText = "Open tasks from all your pages" };
    todayTab.Click += (s, e) => Guard(ShowToday);
    InstallFocusTabs();
    dueTimer = new Timer { Interval = 60000 };
    dueTimer.Tick += (s, e) => { UpdateToday(); RemindOfDue(DateTime.Now); };
    if (Program.Test == null) {
      dueTimer.Start();
      tray.BalloonTipClicked += (s, e) => { if (dueBalloon) { dueBalloon = false; Guard(ShowToday); } };
      tray.BalloonTipClosed += (s, e) => dueBalloon = false;
    }
    Disposed += (s, e) => dueTimer.Dispose();
    UpdateToday();
  }
  // Once a day, from nine, and only when something with a date is due.
  internal string RemindOfDue(DateTime now) {
    string day = now.ToString("yyyy-MM-dd");
    if (!store.Pref.DueNotice || now.Hour < 9 || store.Pref.LastDueNotice == day) return null;
    var due = OpenTasks().Where(t => t.Due != null && t.Due.Value <= now.Date).ToArray();
    if (due.Length == 0) return null;
    store.Pref.LastDueNotice = day;
    store.SavePrefs();
    string title = due.Length == 1 ? "One task is due" : due.Length + " tasks are due";
    string text = String.Join("\n", due.Take(3).Select(t => TaskDates.Plain(t.Text))) + (due.Length > 3 ? "\nand " + (due.Length - 3) + " more" : "");
    if (Program.Test == null) {
      dueBalloon = true;
      tray.ShowBalloonTip(8000, title, text, ToolTipIcon.None);
    }
    return title;
  }
}
