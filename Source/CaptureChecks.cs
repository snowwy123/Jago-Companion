// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

sealed partial class Companion {
  internal void RunCaptureChecks() {
    var checks = new List<string>(); Action<bool, string> check = (ok, name) => { if (!ok) throw new Exception(name); checks.Add(name); };
    Func<Bitmap> sheet = () => { var b = new Bitmap(900, 560); using (var g = Graphics.FromImage(b)) { g.Clear(Color.White); for (int i = 0; i < 12; i++) TextRenderer.DrawText(g, "Account 4417 0092 · line " + i + " of the page", new Font("Segoe UI", 15), new Point(40, 24 + i * 42), Color.Black); g.FillRectangle(Brushes.SteelBlue, 560, 60, 280, 200); } return b; };
    Func<Bitmap, Rectangle, int> range = (b, r) => { int lo = 255, hi = 0; for (int y = r.Top; y < r.Bottom; y++) for (int x = r.Left; x < r.Right; x++) { int v = b.GetPixel(x, y).G; lo = Math.Min(lo, v); hi = Math.Max(hi, v); } return hi - lo; };
    try {
      using (var page = sheet()) using (var edit = new CaptureEditor(page, this)) {
        edit.Show(); Action<string, Point, Point> use = (tool, a, b) => { edit.tool = tool; edit.Push(); edit.Apply(a, b); };
        var words = new Rectangle(60, 70, 260, 70); int before = range(edit.image, words);
        use("Pixelate", new Point(40, 60), new Point(360, 150)); check(before > 200 && range(edit.image, words) < 130, "Pixelate hides text " + range(edit.image, words)); check(edit.image.GetPixel(700, 160).ToArgb() == Color.SteelBlue.ToArgb(), "Pixelate stays inside its area"); edit.Undo();
        use("Blur", new Point(40, 60), new Point(360, 150)); check(range(edit.image, words) < 110, "Blur hides text " + range(edit.image, words)); edit.Undo(); check(range(edit.image, words) == before, "Blur undoes to the original pixels");
        use("Blur", new Point(860, 520), new Point(2000, 2000)); check(edit.image.Width == 900, "Blur at the edge is safe"); edit.Undo();
        use("Numbered step", new Point(500, 300), new Point(500, 300)); use("Numbered step", new Point(500, 380), new Point(620, 300)); check(edit.step == 3, "Steps count up"); check(edit.image.GetPixel(490, 300).ToArgb() != Color.White.ToArgb(), "A step is drawn"); edit.Undo(); check(edit.step == 2, "Undo gives the number back"); use("Numbered step", new Point(500, 380), new Point(620, 300));
        use("Spotlight", new Point(540, 40), new Point(860, 280)); check(edit.image.GetPixel(700, 160).ToArgb() == Color.SteelBlue.ToArgb() && edit.image.GetPixel(20, 540).R < 140, "Spotlight keeps its area and dims the rest");
        use("Oval", new Point(560, 330), new Point(840, 480)); check(edit.image.GetPixel(700, 330).ToArgb() != edit.image.GetPixel(700, 400).ToArgb(), "Oval is drawn");
        use("Line", new Point(560, 520), new Point(840, 520));
        check(CaptureEditor.Steady("Line", new Point(0, 0), new Point(100, 8)).Y == 0 && CaptureEditor.Steady("Rectangle", new Point(0, 0), new Point(100, -40)) == new Point(40, -40), "Shift straightens lines and squares shapes");
        Application.DoEvents(); using (var shot = new Bitmap(edit.Width, edit.Height)) { edit.DrawToBitmap(shot, new Rectangle(Point.Empty, shot.Size)); shot.Save(Path.Combine(Program.Test, "editor.png")); }
        var bar = edit.Controls.OfType<ToolStrip>().First(); foreach (ToolStripItem item in bar.Items) check(item.Bounds.Right <= bar.Width && item.Bounds.Bottom <= bar.Height, "Toolbar shows " + item.Text);
        foreach (string shape in new[] { "Same shape", "Wide · 16:9", "Square", "Portrait · 4:5" }) using (var made = CapturePixels.Present(edit.image, ColorTranslator.FromHtml("#F2AE2E"), ColorTranslator.FromHtml("#E2723B"), 8, true, true, shape)) {
          double ratio = (double)made.Width / made.Height; check(shape == "Same shape" || Math.Abs(ratio - (shape == "Square" ? 1 : shape == "Portrait · 4:5" ? .8 : 16d / 9)) < .01, "Backdrop shape · " + shape);
          var middle = made.GetPixel((made.Width - 900) / 2 + 700, (made.Height - 560) / 2 + 160); check(middle.ToArgb() == Color.SteelBlue.ToArgb(), "Backdrop keeps the capture's pixels · " + shape); if (shape == "Wide · 16:9") made.Save(Path.Combine(Program.Test, "backdrop.png"));
        }
        edit.UnsavedEdits = false; edit.Close();
      }
      using (var back = new Bitmap(1200, 700)) using (var g = Graphics.FromImage(back)) {
        g.Clear(Color.SeaGreen); g.FillRectangle(Brushes.White, 200, 150, 500, 300); var area = new Rectangle(0, 0, 1200, 700);
        using (var pick = new RegionPicker(back, area) { Outlines = new List<Rectangle> { new Rectangle(200, 150, 500, 300), new Rectangle(100, 100, 900, 500) }, Previous = new Rectangle(10, 10, 50, 50) }) {
          check(pick.WindowAt(new Point(300, 200)) == new Rectangle(200, 150, 500, 300) && pick.WindowAt(new Point(120, 120)).Width == 900 && pick.WindowAt(new Point(5, 5)).IsEmpty, "The front window under the pointer is offered");
        }
      }
      CaptureWindows.Outlines(); check(true, "Open windows can be outlined");
      using (var counter = new CaptureCountdown()) { counter.Show(); counter.Tick(3); check(counter.Visible && counter.Left_ == 3, "Countdown shows the seconds"); counter.Close(); }
      Store.Atomic(Path.Combine(Program.Test, "result.json"), Store.Json.Serialize(new { ok = true, checks }));
    } catch (Exception e) { Store.Atomic(Path.Combine(Program.Test, "result.json"), Store.Json.Serialize(new { ok = false, checks, error = e.ToString() })); }
    exiting = true; Close();
  }
}
