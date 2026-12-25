// SPDX-License-Identifier: MIT
// Photographs notes at several see-through levels over a plain red and a plain blue screen, and measures how much of each
// part lets the background show. Writing, ticks and the colour strip may be solid; paper and bars may not.
using System; using System.IO; using System.Linq; using System.Drawing; using System.Windows.Forms; using System.Collections.Generic; using System.Threading.Tasks;

sealed partial class Companion {
  internal async void RunSeeThroughChecks() {
    var checks = new List<string>(); var faults = new List<string>(); string folder = Path.Combine(Program.Test, "See-through"); Directory.CreateDirectory(folder);
    try {
      NewNote("Studio week", "# Studio week\n\nPoster proofs go out on **Thursday**.\n\n- [ ] Send the proofs\n- [x] Book the printer\n- [ ] Choose a cover paper\n\n> Keep the paper warm.\n\n" + String.Join("\n", Enumerable.Range(1, 30).Select(i => "Line " + i + " of the plan.")));
      using (var back = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(120, 120, 760, 620), TopMost = true }) {
        back.Show(); store.Pref.Top = true;
        foreach (string kind in new[] { "sticky-text", "sticky-edit", "sticky-tasks", "memo-text", "memo-tasks", "window" }) foreach (int level in new[] { 30, 65 }) {
          Form shown; MemoWindow memo = null;
          if (kind.StartsWith("sticky")) {
            SetView(kind == "sticky-tasks" ? "Tasks" : "Notes"); Hide(); FloatNote(current); memo = memos[memos.Count - 1]; memo.Pref.Quiet = false; memo.Bounds = new Rectangle(200, 180, 400, 460); if (kind == "sticky-edit") memo.EditSource(); memo.SetOpacity(level); shown = memo;
          } else {
            store.Pref.Opacity = level; if (kind == "window") { SetMemo(false); store.Pref.Borderless = true; } else SetMemo(true); SetView(kind == "memo-tasks" ? "Tasks" : "Notes"); ApplyFloating(); Bounds = kind == "window" ? new Rectangle(150, 150, 700, 560) : new Rectangle(200, 180, 430, 480); Show(); shown = this;
          }
          shown.Activate(); await Task.Delay(500);
          var shots = new Bitmap[2]; for (int n = 0; n < 2; n++) { back.BackColor = n == 0 ? Color.FromArgb(230, 40, 40) : Color.FromArgb(40, 80, 230); back.Update(); await Task.Delay(180); shots[n] = new Bitmap(shown.Width, shown.Height); using (var g = Graphics.FromImage(shots[n])) g.CopyFromScreen(shown.Location, Point.Empty, shown.Size); shots[n].Save(Path.Combine(folder, kind + "-" + level + "-" + n + ".png")); }
          // Where red and blue screens look the same, nothing shows through.
          double wanted = 1 - level / 100.0; var solid = new Bitmap(shown.Width, shown.Height); int still = 0, all = 0;
          for (int y = 0; y < shown.Height; y++) for (int x = 0; x < shown.Width; x++) { Color a = shots[0].GetPixel(x, y), b = shots[1].GetPixel(x, y); double through = (Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B)) / 420.0; bool hidden = through < wanted * .5; all++; if (hidden) still++; solid.SetPixel(x, y, hidden ? a : Color.White); }
          solid.Save(Path.Combine(folder, kind + "-" + level + "-solid.png")); double share = still * 100.0 / all; checks.Add(kind + " at " + level + "%: " + share.ToString("0.0") + "% of the note is solid"); if (share > (kind == "window" ? 13 : 6)) faults.Add(checks[checks.Count - 1]);
          solid.Dispose(); foreach (var s in shots) s.Dispose(); if (memo != null) memo.Close(); else Hide();
        }
      }
      // The clear parts pass their clicks on, so every bar must still do its job.
      SetView("Notes"); FloatNote(current); var last = memos[memos.Count - 1]; last.Pref.Quiet = false; last.SetOpacity(50); last.Bounds = new Rectangle(200, 180, 400, 460); await Task.Delay(300);
      var view = last.bar.Items.OfType<ToolStripDropDownItem>().First(); Action<Control, Rectangle> click = (c, r) => { var at = c.PointToScreen(new Point(r.X + r.Width / 2, r.Y + r.Height / 2)); last.noteBackground.Forward(at, 0x201); last.noteBackground.Forward(at, 0x202); };
      click(last.bar, view.Bounds); await Task.Delay(150); if (!view.DropDown.Visible) throw new Exception("The View menu of a see-through sticky did not open"); view.HideDropDown(); await Task.Delay(300);
      var symbols = last.Controls.OfType<WindowSymbols>().First(); click(symbols.Maximise, symbols.Maximise.ClientRectangle); await Task.Delay(200); if (last.WindowState != FormWindowState.Maximized) throw new Exception("Maximise did not work on a see-through sticky");
      click(symbols.Maximise, symbols.Maximise.ClientRectangle); await Task.Delay(200); click(symbols.CloseButton, symbols.CloseButton.ClientRectangle); await Task.Delay(200); if (memos.Contains(last)) throw new Exception("Close did not work on a see-through sticky"); checks.Add("Menus and window buttons answer on a see-through sticky");
      if (faults.Count > 0) throw new Exception(String.Join("; ", faults));
      File.WriteAllText(Path.Combine(Program.Test, "result.json"), Store.Json.Serialize(new { ok = true, checks }));
    } catch (Exception error) { File.WriteAllText(Path.Combine(Program.Test, "result.json"), Store.Json.Serialize(new { ok = false, error = error.ToString(), checks })); }
    exiting = true; Close();
  }
}
