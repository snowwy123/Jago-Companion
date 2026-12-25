// SPDX-License-Identifier: MIT
// Resizes real windows over a bright sheet while another thread photographs the screen, so flicker is measured rather than guessed at.
using System;using System.Collections.Generic;using System.Drawing;using System.Drawing.Imaging;using System.IO;using System.Linq;using System.Runtime.InteropServices;using System.Threading;using System.Windows.Forms;
sealed class ResizeFrames {
  internal string Name; internal int Frames, Holes, Blinks, Drifts, Edges; internal double StepMs, TextMs; internal int Paints; internal bool Steady { get { return Holes == 0 && Blinks == 0 && Drifts == 0 && Edges == 0; } }
  internal object Report { get { return new { name = Name, frames = Frames, holes = Holes, blinks = Blinks, drifts = Drifts, edges = Edges, stepMs = Math.Round(StepMs, 1), textMs = Math.Round(TextMs, 1), paints = Paints }; } }
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, int flags);
  static readonly Color Sheet = Color.FromArgb(255, 0, 255);
  static bool IsSheet(int p) { int r = p >> 16 & 255, g = p >> 8 & 255, b = p & 255; return r > 225 && b > 225 && g < 30; }
  // words: a short line, in the window's own space, whose wrapping never changes while the window grows.
  internal static ResizeFrames Run(string name, Form form, Control field, Rectangle words, bool fromLeft, bool drag, string folder) {
    var result = new ResizeFrames { Name = name }; var start = form.Bounds; int grow = 170; var area = new Rectangle(start.X - grow - 12, start.Y - 12, start.Width + grow * 2 + 24, start.Height + grow + 24);
    using (var sheet = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Bounds = area, BackColor = Sheet, TopMost = true }) {
      sheet.Show(); form.TopMost = true; form.Activate(); form.BringToFront(); Settle(500);
      // Windows will not lift a window over the sheet while somebody is working in another program.
      if (!SurfaceOrder.High(form.Handle)) throw new Exception("SKIPPED: another program is in front, so " + name + " cannot be photographed");
      var shots = new List<int[]>(); bool stop = false; Exception failed = null;
      var camera = new Thread(() => { try { using (var bitmap = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb)) using (var g = Graphics.FromImage(bitmap)) while (!Volatile.Read(ref stop) && shots.Count < 220) { g.CopyFromScreen(area.Location, Point.Empty, area.Size); var data = bitmap.LockBits(new Rectangle(0, 0, area.Width, area.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb); var copy = new int[area.Width * area.Height]; Marshal.Copy(data.Scan0, copy, 0, copy.Length); bitmap.UnlockBits(data); shots.Add(copy); Thread.Sleep(5); } } catch (Exception e) { failed = e; } });
      camera.Start(); Settle(120);
      var room = Marshal.AllocHGlobal(16); BorderlessWindow.SendMessage(form.Handle, 0x231, IntPtr.Zero, IntPtr.Zero); var clock = System.Diagnostics.Stopwatch.StartNew(); double busy = 0; int steps = 60; int before = SolidText.PaintsFor(field); SolidText.Clock.Reset();
      for (int i = 1; i <= steps; i++) {
        double wave = Math.Sin(Math.PI * i / steps); int wide = (int)(grow * wave), tall = (int)(grow * wave); var next = drag ? new Rectangle(start.X + wide, start.Y + tall / 2, start.Width, start.Height) : fromLeft ? Rectangle.FromLTRB(start.Left - wide, start.Top, start.Right, start.Bottom + tall) : Rectangle.FromLTRB(start.Left, start.Top, start.Right + wide, start.Bottom + tall);
        double from = clock.Elapsed.TotalMilliseconds; Marshal.Copy(new[] { next.Left, next.Top, next.Right, next.Bottom }, 0, room, 4); BorderlessWindow.SendMessage(form.Handle, drag ? 0x216 : 0x214, new IntPtr(drag ? 0 : fromLeft ? 7 : 8), room);
        SetWindowPos(form.Handle, IntPtr.Zero, next.X, next.Y, next.Width, next.Height, drag ? 0x15 : 0x14); Application.DoEvents(); busy += clock.Elapsed.TotalMilliseconds - from; while (clock.Elapsed.TotalMilliseconds - from < 16) { Application.DoEvents(); Thread.Sleep(1); }
      }
      result.TextMs = SolidText.Clock.Elapsed.TotalMilliseconds / steps; result.Paints = SolidText.PaintsFor(field) - before; BorderlessWindow.SendMessage(form.Handle, 0x232, IntPtr.Zero, IntPtr.Zero); Marshal.FreeHGlobal(room); Settle(200); Volatile.Write(ref stop, true); camera.Join(); if (failed != null) throw failed;
      result.StepMs = busy / steps; result.Frames = shots.Count; Read(result, shots, area, start, words, drag, folder);
    }
    return result;
  }
  static void Settle(int ms) { var clock = System.Diagnostics.Stopwatch.StartNew(); while (clock.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(2); } }
  static void Keep(int[] shot, Rectangle area, string file) { using (var picture = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb)) { var data = picture.LockBits(new Rectangle(0, 0, area.Width, area.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb); Marshal.Copy(shot, 0, data.Scan0, shot.Length); picture.UnlockBits(data); picture.Save(file); } }
  static void Read(ResizeFrames result, List<int[]> shots, Rectangle area, Rectangle start, Rectangle words, bool drag, string folder) {
    int blackAtRest = 0, fullInk = 0, gap = 0, saved = 0;
    for (int f = 0; f < shots.Count; f++) {
      var shot = shots[f]; int row = start.Top - area.Top + (drag ? 200 : 60), left = 0, rise = 0; while (left < area.Width && IsSheet(shot[row * area.Width + left])) left++; if (left > area.Width - 60) { result.Holes++; continue; }
      if (drag) { while (rise < area.Height - 1 && IsSheet(shot[rise * area.Width + left + 40])) rise++; rise -= start.Top - area.Top; }
      int top = words.Top + start.Top - area.Top + rise, back = shot[(top + 1) * area.Width + Math.Min(area.Width - 1, left + words.Left - 3)], ink = 0, hole = 0, first = -1;
      for (int x = left + words.Left; x < Math.Min(area.Width, left + words.Right); x++) for (int y = top; y < top + words.Height; y++) { int p = shot[y * area.Width + x]; int apart = Math.Abs((p >> 16 & 255) - (back >> 16 & 255)) + Math.Abs((p >> 8 & 255) - (back >> 8 & 255)) + Math.Abs((p & 255) - (back & 255)); if (apart > 150) { ink++; if (first < 0) first = x - left; } }
      for (int y = start.Top - area.Top + rise + 30; y < start.Bottom - area.Top + rise - 30; y += 2) for (int x = (drag ? left : Math.Max(left, start.Left - area.Left)) + 30; x < (drag ? left + start.Width : start.Right - area.Left) - 30; x += 2) if (IsSheet(shot[y * area.Width + x])) hole++;
      int black = 0; for (int i = 0; i < shot.Length; i += 3) { int p = shot[i]; int r = p >> 16 & 255, g = p >> 8 & 255, b = p & 255; if (r + g + b < 24 || g < 6 && r < 100 && Math.Abs(r - b) < 6) black++; /* also black seen through the backing */ }
      if (f == 0) { blackAtRest = black; fullInk = ink; gap = first; if (ink < 40) { if (folder != null) Keep(shot, area, Path.Combine(folder, "resize-missing.png")); throw new Exception(result.Name + ": the test line was not on screen at " + words); } }
      bool bad = false; if (black > blackAtRest + 150) { result.Edges++; bad = true; } if (hole > 20) { result.Holes++; bad = true; } else if (ink < fullInk * .8 || ink > fullInk * 1.25) { result.Blinks++; bad = true; } else if (Math.Abs(first - gap) > 1) { result.Drifts++; bad = true; }
      if (folder != null && (f == 0 || f == shots.Count / 3 || bad && saved++ < 4)) Keep(shot, area, Path.Combine(folder, "resize-" + result.Name.Replace(' ', '-') + "-" + f + ".png"));
    }
  }
}
sealed partial class Companion {
  internal List<ResizeFrames> RunResizeFrames(string folder) {
    var results = new List<ResizeFrames>(); var area = Screen.PrimaryScreen.WorkingArea; NewNote("Resize test", "# Steady\n\nA line that wraps as the note grows and shrinks, with enough words in it to matter.\n\n- [ ] First thing\n- [x] Second thing\n\n" + String.Join("\n\n", Enumerable.Range(1, 6).Select(i => "Paragraph " + i + " has some more words to draw while the edge is being pulled about."))); SaveNow();
    Hide(); var memo = new MemoWindow(this, current, false); memos.Add(memo); memo.Show();
    foreach (int opacity in new[] { 100, 75 }) foreach (bool editing in new[] { false, true }) foreach (bool left in new[] { false, true }) {
      memo.Pref.Opacity = opacity; memo.Pref.Quiet = true; memo.RefreshAppearance(); if (editing) memo.EditSource(); else { var set = typeof(MemoWindow).GetField("readPage", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); set.SetValue(memo, true); memo.SetView(false); }
      memo.Bounds = new Rectangle(area.Left + 260, area.Top + 80, 380, 440); Application.DoEvents(); RichTextBox field = memo.Controls.OfType<RichTextBox>().First(x => x.Visible); var line = Words(memo, field);
      results.Add(ResizeFrames.Run((opacity == 100 ? "solid" : "see-through") + (editing ? " editing" : " reading") + (left ? " left edge" : " right edge"), memo, field, line, left, false, folder));
    }
    memo.Bounds = new Rectangle(area.Left + 260, area.Top + 80, 380, 440); memo.SetView(false); Application.DoEvents(); results.Add(ResizeFrames.Run("see-through dragged", memo, memo.text, Words(memo, memo.text), false, true, folder));
    memo.SetView(true); Application.DoEvents(); var item = memo.tasks.GetItemRectangle(0); foreach (bool left in new[] { false, true }) results.Add(ResizeFrames.Run("see-through tasks" + (left ? " left edge" : " right edge"), memo, memo.tasks, new Rectangle(memo.tasks.Left + 32, memo.tasks.Top + item.Top + 4, 80, item.Height - 8), left, false, folder));
    memo.Close();
    store.Pref.Opacity = 75; store.Pref.Borderless = true; SetView("Notes"); Show(); FocusPage(true); Bounds = new Rectangle(area.Left + 260, area.Top + 80, 700, 560); ApplyFloating(); UpdatePageView(); Application.DoEvents(); formattedPage.Refresh();
    foreach (int way in new[] { 0, 1, 2 }) results.Add(ResizeFrames.Run("notebook" + new[] { " right edge", " left edge", " dragged" }[way], this, formattedPage, Words(this, formattedPage), way == 1, way == 2, folder));
    return results;
  }
  static Rectangle Words(Form form, RichTextBox field) {
    int at = Math.Max(0, field.Text.IndexOf("Steady")); var p = field.GetPositionFromCharIndex(at); var q = field.GetPositionFromCharIndex(at + 6); var origin = field.PointToScreen(Point.Empty);
    return new Rectangle(origin.X - form.Left + p.X - 2, origin.Y - form.Top + p.Y, q.X - p.X + 6, 24);
  }
}
