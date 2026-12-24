// SPDX-License-Identifier: MIT
// A tall capture: the chosen area is scrolled a little at a time and the pieces are joined where they overlap.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class ScrollJoiner : IDisposable {
  readonly List<Bitmap> pieces = new List<Bitmap>(); int[] last; int w, h; internal int Height, Top, Bottom; Bitmap foot; internal const int Tallest = 20000;
  static int[] Pixels(Bitmap b) { var data = new int[b.Width * b.Height]; var bits = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb); try { for (int y = 0; y < b.Height; y++) Marshal.Copy(new IntPtr(bits.Scan0.ToInt64() + (long)y * bits.Stride), data, y * b.Width, b.Width); } finally { b.UnlockBits(bits); } return data; }
  static int Far(int a, int b) { return Math.Abs((a >> 16 & 255) - (b >> 16 & 255)) + Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) + Math.Abs((a & 255) - (b & 255)); }
  // The share of pixels that differ between a row of one picture and a row of the other. The scrollbar edge is left out.
  double Row(int[] a, int ya, int[] b, int yb) { int wrong = 0, n = 0, end = w - Math.Min(24, w / 8); for (int x = 0; x < end; x += 3) { n++; if (Far(a[ya * w + x], b[yb * w + x]) > 36) wrong++; } return (double)wrong / Math.Max(1, n); }
  bool Plain(int[] a, int y) { int end = w - Math.Min(24, w / 8); for (int x = 3; x < end; x += 3) if (Far(a[y * w + x], a[y * w]) > 24) return false; return true; }

  int Paper(int[] a) { var seen = new Dictionary<int, int>(); int best = -1, most = 0; for (int y = h / 8; y < h - h / 8; y++) if (Plain(a, y)) { int c = a[y * w], n; seen.TryGetValue(c, out n); seen[c] = ++n; if (n > most) { most = n; best = c; } } return best; }

  // Returns how many new rows were added; 0 when nothing moved, -1 when the pieces cannot be matched.
  internal int Add(Bitmap frame) {
    var now = Pixels(frame); if (last == null) { w = frame.Width; h = frame.Height; last = now; pieces.Add(frame.Clone(new Rectangle(0, 0, w, h), PixelFormat.Format32bppArgb)); Height = h; return h; }
    int same = 0; for (int y = 0; y < h; y++) if (Row(last, y, now, y) < .02) same++; if (same >= h - 2) return 0;
    // Rows at the top and bottom that never move belong to the window, not to the page.
    int top = 0, bottom = 0; while (top < h / 3 && Row(last, top, now, top) < .01) top++; while (bottom < h / 3 && Row(last, h - 1 - bottom, now, h - 1 - bottom) < .01) bottom++;
    // Empty page beside them looks still too, so rows in the page's own blank colour are given back.
    if (pieces.Count == 1) { int paper = Paper(now); while (top > 0 && Plain(now, top - 1) && Far(now[(top - 1) * w], paper) < 9) top--; while (bottom > 0 && Plain(now, h - bottom) && Far(now[(h - bottom) * w], paper) < 9) bottom--; Top = top; Bottom = bottom; }
    int body = h - Top - Bottom, best = -1; double score = 1;
    for (int shift = 1; shift < body - Math.Max(12, body / 12); shift++) {
      double wrong = 0; int rows = 0, busy = 0, clash = 0, room = body - shift, step = Math.Max(1, room / 40);
      for (int y = 0; y < room; y += step) { double r = Row(last, Top + shift + y, now, Top + y); wrong += r; rows++; if (rows == 6 && wrong / rows > .5) break; if (!Plain(now, Top + y)) { if (r < .1) busy++; else clash++; } }
      double mean = wrong / rows; if (mean < score && busy >= 2 && clash <= busy / 4) { score = mean; best = shift; }
    }
    if (best < 0 || score > .12) return -1;
    // Check every row before trusting the join.
    double all = 0; int total = body - best, good = 0, bad = 0; for (int y = 0; y < total; y++) { double r = Row(last, Top + best + y, now, Top + y); all += r; if (!Plain(now, Top + y)) { if (r < .1) good++; else bad++; } } if (all / total > .12 || good < 6 || bad > good / 4) return -1;
    if (foot == null && Bottom > 0) { var first = pieces[0]; pieces[0] = first.Clone(new Rectangle(0, 0, w, h - Bottom), PixelFormat.Format32bppArgb); first.Dispose(); Height -= Bottom; }
    best = Math.Min(best, Tallest - Height); if (best <= 0) return 0; pieces.Add(frame.Clone(new Rectangle(0, h - Bottom - best, w, best), PixelFormat.Format32bppArgb)); Height += best;
    if (Bottom > 0) { if (foot != null) foot.Dispose(); foot = frame.Clone(new Rectangle(0, h - Bottom, w, Bottom), PixelFormat.Format32bppArgb); } last = now; return best;
  }
  internal Bitmap Result() { var all = new Bitmap(w, Height + (foot == null ? 0 : foot.Height), PixelFormat.Format32bppArgb); using (var g = Graphics.FromImage(all)) { int y = 0; foreach (var p in pieces) { g.DrawImage(p, new Rectangle(0, y, p.Width, p.Height), 0, 0, p.Width, p.Height, GraphicsUnit.Pixel); y += p.Height; } if (foot != null) g.DrawImage(foot, new Rectangle(0, y, w, foot.Height), 0, 0, w, foot.Height, GraphicsUnit.Pixel); } return all; }
  public void Dispose() { foreach (var p in pieces) p.Dispose(); if (foot != null) foot.Dispose(); }
}

static class ScrollCapture {
  [DllImport("user32.dll")] static extern void mouse_event(uint flags, int x, int y, int data, UIntPtr extra); [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
  internal static string Note = "";
  // Scrolls with the wheel over the middle of the area, waits for the page to settle, and stops at the end, on Escape, or at the size limit.
  internal static async Task<Bitmap> Run(Rectangle area, Func<Rectangle, Bitmap> shot, Action<int> wheel = null) {
    Note = ""; var home = Cursor.Position; bool mouse = wheel == null; if (mouse) wheel = n => mouse_event(0x0800, 0, 0, n, UIntPtr.Zero); var middle = new Point(area.X + area.Width / 2, area.Y + area.Height / 2); GetAsyncKeyState(27);
    using (var join = new ScrollJoiner()) using (var sign = new ScrollSign(area)) {
      try {
        if (mouse) Cursor.Position = middle; await Task.Delay(150); using (var first = shot(area)) join.Add(first); sign.Show(); int still = 0;
        while (join.Height < ScrollJoiner.Tallest) {
          if (mouse && (GetAsyncKeyState(27) & 0x8001) != 0) { Note = "Stopped early."; break; } if (mouse && Math.Abs(Cursor.Position.X - middle.X) + Math.Abs(Cursor.Position.Y - middle.Y) > 60) { Note = "Stopped because the pointer moved."; break; }
          wheel(-120); int added = 0; await Task.Delay(120); using (var piece = await Settled(area, shot)) added = join.Add(piece);
          if (added < 0) { Note = "The page changed too much to join any further."; break; } if (added == 0) { if (++still == 2) break; } else still = 0; sign.Say(join.Height);
        }
        if (join.Height >= ScrollJoiner.Tallest) Note = "Stopped at the tallest size.";
      } finally { sign.Hide(); if (mouse) Cursor.Position = home; }
      return join.Result();
    }
  }
  // Smooth scrolling takes a moment, so wait until two looks agree.
  static async Task<Bitmap> Settled(Rectangle area, Func<Rectangle, Bitmap> shot) { var a = shot(area); for (int i = 0; i < 12; i++) { await Task.Delay(70); var b = shot(area); bool same = Same(a, b); a.Dispose(); a = b; if (same) break; } return a; }
  static bool Same(Bitmap a, Bitmap b) { for (int y = 2; y < a.Height; y += Math.Max(1, a.Height / 60)) for (int x = 2; x < a.Width; x += Math.Max(1, a.Width / 40)) if (a.GetPixel(x, y) != b.GetPixel(x, y)) return false; return true; }
}

sealed class ScrollSign : Form {
  readonly Label label = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.White, Text = "Scrolling… Escape stops" };
  internal ScrollSign(Rectangle area) { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; Size = new Size(300, 38); BackColor = Color.FromArgb(18, 32, 38); Font = new Font("Segoe UI", 10); var s = Screen.FromRectangle(area).WorkingArea; int y = area.Bottom + 10; if (y + 38 > s.Bottom) y = area.Top - 48; if (y < s.Top) y = s.Top + 4; Location = new Point(Math.Max(s.Left, Math.Min(s.Right - 300, area.X + area.Width / 2 - 150)), y); Controls.Add(label); }
  protected override bool ShowWithoutActivation { get { return true; } } protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000080 | 0x20; return p; } }
  [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr window, uint flags); protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SetWindowDisplayAffinity(Handle, 0x11); }
  internal void Say(int height) { label.Text = "Scrolling… " + height.ToString("N0") + " px tall. Escape stops"; }
}
