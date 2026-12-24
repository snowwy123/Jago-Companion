// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed partial class Companion {
  internal async Task RunTodayChecks() {
    var checks = new List<string>();
    Action<bool, string> check = (ok, name) => { if (!ok) throw new Exception(name); checks.Add(name); File.AppendAllText(Path.Combine(Program.Test, "progress.txt"), name + "\n"); };
    Action<Form, string> shot = (form, name) => { using (var b = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(b, new Rectangle(Point.Empty, form.Size)); b.Save(Path.Combine(Program.Test, name)); } };
    try {
      await Task.Delay(150);
      var thursday = new DateTime(2026, 12, 24);
      Func<string, string> absorb = x => TaskDates.Absorb(x, thursday);
      check(absorb("Call Sam friday") == "Call Sam @2026-12-25" && absorb("Send invoice by 3 jan") == "Send invoice @2027-01-03" && absorb("Pack tomorrow") == "Pack @2026-12-25" && absorb("Print in 2 weeks") == "Print @2027-01-07", "Days typed in words become dates");
      check(absorb("Back up every monday") == "Back up @2026-12-28 every week" && absorb("Stretch every day") == "Stretch @2026-12-24 every day", "Repeating tasks are understood");
      check(absorb("Read about Friday nights") == "Read about Friday nights" && absorb("friday") == "friday" && absorb("Order 31 feb") == "Order 31 feb", "Ordinary words are left alone");
      check(TaskDates.Next(new DateTime(2026, 12, 7), "week", thursday) == new DateTime(2026, 12, 28) && TaskDates.Next(new DateTime(2026, 1, 31), "month", new DateTime(2026, 2, 1)) == new DateTime(2026, 2, 28), "A late repeat returns on its next day");

      var today = DateTime.Today;
      Func<int, string> on = days => "@" + today.AddDays(days).ToString("yyyy-MM-dd");
      NewNote("Poster job", "# Poster job\n\nFor the spring fair, see [[Printers]].\n\n- [ ] Send the proof " + on(-2) + "\n- [ ] Choose the paper stock with Ash, then order enough for the second run " + on(0) + "\n- [x] Sketch\n- [ ] Invoice " + on(4) + "\n```\n- [ ] not a task\n```\n");
      var poster = current;
      NewNote("Studio", "# Studio\n\n- [ ] Back up the drive " + on(0) + " every week\n- [ ] Fix the lamp\n");
      var studio = current;
      var tasks = OpenTasks();
      check(tasks.Count == 5 && tasks[0].Text.StartsWith("Send the proof") && tasks.Last().Due == null, "Open tasks from every page, soonest first");
      check(todayTab != null && todayTab.Text == "Today", "Today button is in the notebook");
      UpdateToday();
      check(todayTab.Text == "Today · 3", "Today button counts what is due");
      ShowToday();
      await Task.Delay(200);
      shot(todayWindow, "today.png");
      check(FinishTask(tasks[0]) && File.ReadAllText(poster.Path).Contains("- [x] Send the proof"), "Ticking writes to the page it came from");
      var weekly = OpenTasks().First(t => t.Repeat == "week");
      check(FinishTask(weekly) && File.ReadAllText(studio.Path).Contains("- [ ] Back up the drive " + on(7) + " every week"), "A repeating task moves on instead of finishing");
      UndoNote(false);
      SaveNow();
      check(File.ReadAllText(studio.Path).Contains("Back up the drive " + on(0)), "Undo takes a tick back on the open page");
      check(!FinishTask(tasks[0]), "A task that is already done is left alone");
      check(AddOpenTask("Ring the framer tomorrow") && File.ReadAllText(PageNamed(TaskPage).Path).Contains("- [ ] Ring the framer " + on(1)), "New tasks land in To do with their day");
      var lamp = OpenTasks().First(t => t.Text == "Fix the lamp");
      check(DateTask(lamp, today, "") && File.ReadAllText(studio.Path).Contains("Fix the lamp " + on(0)), "A day can be set afterwards");
      using (var menu = todayWindow.MenuFor(OpenTasks()[0])) check(menu.Items.Count >= 9, "Each task has its day and repeat menu");
      store.Pref.LastDueNotice = "";
      check(RemindOfDue(today.AddHours(8)) == null && RemindOfDue(today.AddHours(10)) != null && RemindOfDue(today.AddHours(12)) == null, "One reminder a day, not before nine");
      todayWindow.Close();

      NewNote("Printers", "# Printers\n\nTwo we trust.\n");
      var printers = current;
      typingMode = "Plain text";
      check(PagesLinkingTo(printers).Length == 1, "A page knows what links to it");
      string picture = Path.Combine(CaptureRoot, "2026-01", "Capture-test.png");
      Directory.CreateDirectory(Path.GetDirectoryName(picture));
      using (var b = new Bitmap(640, 360)) { using (var g = Graphics.FromImage(b)) { g.Clear(Color.FromArgb(31, 106, 110)); g.FillEllipse(Brushes.Orange, 210, 70, 220, 220); } b.Save(picture); }
      File.WriteAllBytes(Path.ChangeExtension(picture, ".mp4"), new byte[8]);
      editor.AppendText("\n" + store.AttachmentLink(current, store.Attach(picture)) + "\n\nSite: [Open hours](https://example.com)\n");
      SaveNow();
      noteMode.SelectedItem = "Plain text";
      SetView("Notes");
      UpdatePageView();
      await Task.Delay(200);
      using (var b = ScreenShot(Bounds)) b.Save(Path.Combine(Program.Test, "links.png"));
      check(formattedPage.Visible && formattedPage.Text.Contains("Linked from") && formattedPage.Rtf.Contains("\\pict"), "Reading shows pictures and the pages that link here");
      check(formattedPage.Follow(formattedPage.Text.IndexOf("Poster job")), "Linked from can be followed");
      await Task.Delay(100);
      check(current == poster, "Following a link opens its page");
      InsertPageLink("Brand new page");
      FollowLink("Brand new page");
      check(current.Title == "Brand new page" && current != poster, "A link to a missing page makes it");

      using (var shelf = CaptureShelfWindow()) {
        shelf.Show();
        await Task.Delay(700);
        var list = shelf.Controls.OfType<ListView>().First();
        check(list.Items.Count >= 2 && list.Items.Cast<ListViewItem>().All(x => x.ImageIndex > 0), "Captures are shown as pictures");
        shot(shelf, "shelf.png");
        shelf.Close();
      }
      Store.Atomic(Path.Combine(Program.Test, "result.json"), Store.Json.Serialize(new { ok = true, checks }));
    } catch (Exception e) {
      Store.Atomic(Path.Combine(Program.Test, "result.json"), Store.Json.Serialize(new { ok = false, checks, error = e.ToString() }));
    }
    exiting = true;
    Close();
  }
}
