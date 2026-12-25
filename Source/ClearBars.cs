// SPDX-License-Identifier: MIT
// On a see-through note only the lettering and symbols stay solid. A title, status line, toolbar or window button is
// blanked in the note itself, and its marks are lifted off their paper and shown on a surface of their own.
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.Linq; using System.Runtime.InteropServices; using System.Windows.Forms;

interface ISmoothSurface { }
// Keeps a lettering surface on the same level as its note. Setting TopMost would hand it the keyboard and shut any open menu.
static class SurfaceOrder {
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, int flags);
  [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);
  internal static bool High(IntPtr window) { return (GetWindowLong(window, -20) & 8) != 0; }
  // Only ever upwards: taking a surface down takes its note down too, and Windows already lowers the surfaces with their note.
  internal static void Match(Form surface) { if (surface.Owner.TopMost && High(surface.Owner.Handle) && !High(surface.Handle)) SetWindowPos(surface.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13); }
}

static class ClearBars {
  static readonly Dictionary<Control, SmoothFace> faces = new Dictionary<Control, SmoothFace>();
  internal static bool Suits(Control c, Form form, Color paper) {
    if (c is Label || c is SoftField || c is SlimScroll || c is JagoButton) return true;
    var strip = c as ToolStrip; if (strip != null) return !(c is ToolStripDropDown) && Near(strip.BackColor, paper);
    // Window buttons that sit on a coloured title bar belong to that bar.
    return c is WindowGlyph && !Strips(form).Any(s => s.Visible && !Near(s.BackColor, paper) && s.RectangleToScreen(s.ClientRectangle).IntersectsWith(c.RectangleToScreen(c.ClientRectangle)));
  }
  static IEnumerable<ToolStrip> Strips(Control parent) { foreach (Control c in parent.Controls) { if (c is ToolStrip) yield return (ToolStrip)c; foreach (var s in Strips(c)) yield return s; } }
  static bool Near(Color a, Color b) { return Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 90; }
  internal static void Start(Control c, Color key, Color paper) { Stop(c); c.BackColor = c.BackColor; var face = new SmoothFace(c, key, paper); faces[c] = face; c.Invalidate(); face.UpdateText(); }
  internal static void Stop(Control c) { SmoothFace face; if (!faces.TryGetValue(c, out face)) return; faces.Remove(c); face.Close(); face.Dispose(); if (!c.IsDisposed) c.Invalidate(); }
  internal static bool Has(Control c) { return faces.ContainsKey(c); }
  internal static void Settle(Form form, bool redraw) { foreach (var face in faces.Values.Where(x => x.Owner == form).ToArray()) { if (redraw) face.Dirty = true; face.UpdateText(); } }
  // What a click on a blanked bar means. The clear parts of a window never receive the mouse themselves.
  static object pressed; static ToolStripDropDownItem shut; static int shutAt;
  internal static bool Click(Control child, Point screen, int message) {
    if (message != 0x201 && message != 0x202 && message != 0x203) return false; bool down = message != 0x202;
    if (child is Button && Has(child)) { if (down) pressed = child; else { bool same = pressed == child; pressed = null; if (same && child.Enabled) ((Button)child).PerformClick(); } return true; }
    var strip = child as ToolStrip; if (strip == null || !Has(child)) { if (!down) pressed = null; return false; }
    var item = strip.GetItemAt(strip.PointToClient(screen)); if (item == null || item is ToolStripSeparator || item is ToolStripLabel) return false;
    var menu = item as ToolStripDropDownItem;
    if (menu != null) {
      if (!down || !menu.Enabled) return true;
      if (menu.DropDown.Visible) menu.HideDropDown(); else if (shut != menu || Environment.TickCount - shutAt > 250) { ToolStripDropDownClosedEventHandler closed = null; closed = (s, e) => { shut = menu; shutAt = Environment.TickCount; menu.DropDown.Closed -= closed; }; menu.DropDown.Closed += closed; strip.BeginInvoke((Action)(() => { if (!strip.IsDisposed && strip.Visible) menu.ShowDropDown(); })); } // after the note has come to the front, or that would shut it again
      return true;
    }
    if (down) pressed = item; else { bool same = pressed == item; pressed = null; if (same && item.Enabled) item.PerformClick(); }
    return true;
  }
  internal static string Hint(Control child, Point screen) {
    if (!Has(child)) return ""; if (child is WindowGlyph) return ((WindowGlyph)child).Kind;
    var strip = child as ToolStrip; var item = strip == null ? null : strip.GetItemAt(strip.PointToClient(screen)); return item == null || item.ToolTipText == item.Text ? "" : item.ToolTipText ?? "";
  }
}

// The box around a line you type in: one soft rounded line, a little stronger while you type.
sealed class SoftField : Panel {
  readonly Control entry;
  internal SoftField(TextBoxBase inside) {
    entry = inside; inside.BorderStyle = BorderStyle.None; inside.Dock = DockStyle.None; Dock = DockStyle.Fill; Cursor = Cursors.IBeam; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); Controls.Add(inside);
    inside.GotFocus += (s, e) => Invalidate(); inside.LostFocus += (s, e) => Invalidate(); inside.FontChanged += (s, e) => PerformLayout(); MouseDown += (s, e) => entry.Focus(); inside.BackColorChanged += (s, e) => Invalidate();
  }
  protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); int tall = entry.Font.Height + 4; entry.Bounds = new Rectangle(JagoLook.Px(9), Math.Max(1, (Height - tall) / 2), Math.Max(10, Width - JagoLook.Px(18)), tall); }
  internal void Outline(Graphics g, Color ink) { g.SmoothingMode = SmoothingMode.AntiAlias; using (var path = JagoLook.Round(new RectangleF(.75f, .75f, Width - 2.5f, Height - 2.5f), JagoLook.Px(8))) using (var pen = new Pen(Color.FromArgb(entry.Focused ? 190 : 80, ink), entry.Focused ? 1.5f : 1)) g.DrawPath(pen, path); }
  protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(BackColor); if (!ClearBars.Has(this)) Outline(e.Graphics, entry.ForeColor); }
}

sealed class SmoothFace : Form, ISmoothSurface {
  sealed class Blanked : NativeWindow {
    readonly Control control; readonly Color key; internal Blanked(Control c, Color k) { control = c; key = k; if (c.IsHandleCreated) AssignHandle(c.Handle); c.HandleCreated += Made; c.HandleDestroyed += Gone; }
    void Made(object s, EventArgs e) { AssignHandle(control.Handle); } void Gone(object s, EventArgs e) { ReleaseHandle(); }
    internal void End() { control.HandleCreated -= Made; control.HandleDestroyed -= Gone; if (Handle != IntPtr.Zero) ReleaseHandle(); }
    protected override void WndProc(ref Message m) { if (m.Msg == 0xF) SolidText.Blank(control, key); else if (m.Msg == 0x14) m.Result = new IntPtr(1); else base.WndProc(ref m); }
  }
  readonly Control control; readonly Color paper; readonly Blanked blank; readonly SurfaceFollow follow; readonly Timer timer = new Timer { Interval = 70 }; readonly InvalidateEventHandler changed; readonly EventHandler shown;
  internal bool Dirty = true; Rectangle previous, hot;
  internal SmoothFace(Control face, Color key, Color fill) {
    control = face; paper = fill; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; Owner = face.FindForm();
    blank = face is SoftField ? null : new Blanked(face, key); follow = new SurfaceFollow(face, UpdateText); changed = (s, e) => Dirty = true; shown = (s, e) => { if (IsDisposed) return; if (!face.Visible) Hide(); else Dirty = true; };
    face.Invalidated += changed; face.VisibleChanged += shown; timer.Tick += (s, e) => { var now = Hot(); if (now != hot) { hot = now; Dirty = true; } UpdateText(); }; timer.Start();
    ended = () => { timer.Dispose(); follow.Dispose(); if (blank != null) blank.End(); face.Invalidated -= changed; face.VisibleChanged -= shown; };
  }
  // A bar that was never on screen has no window to close, so its paint must be handed back here.
  Action ended; protected override void Dispose(bool all) { var end = ended; ended = null; if (end != null) end(); base.Dispose(all); }
  protected override bool ShowWithoutActivation { get { return true; } }
  protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000; return p; } }
  [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point at);
  // The part under the pointer, so buttons still answer to it.
  Rectangle Hot() {
    if (control is Label || control is SoftField || control is SlimScroll || !control.Visible || Owner == null) return Rectangle.Empty; Point at = Cursor.Position; if (!control.RectangleToScreen(control.ClientRectangle).Contains(at)) return Rectangle.Empty;
    var over = Control.FromHandle(WindowFromPoint(at)); if (!(over is BackgroundPlate) && over != control) return Rectangle.Empty;
    if (control is Button) return control.Enabled ? control.ClientRectangle : Rectangle.Empty; var item = ((ToolStrip)control).GetItemAt(control.PointToClient(at)); return item == null || !item.Enabled || item is ToolStripSeparator || item is ToolStripLabel ? Rectangle.Empty : item.Bounds;
  }
  static int Light(Color c) { return (c.R * 3 + c.G * 6 + c.B) / 10; }
  internal void UpdateText() {
    if (control.IsDisposed || Owner == null || Owner.IsDisposed || SolidText.Waiting(Owner)) return;
    if (!control.Visible || !Owner.Visible || !Native.IsWindowVisible(Owner.Handle) || Owner.WindowState == FormWindowState.Minimized) { Hide(); return; }
    Rectangle bounds = control.RectangleToScreen(control.ClientRectangle); if (bounds.Width < 1 || bounds.Height < 1) return;
    if (bounds != previous) { bool resized = bounds.Size != previous.Size; if (!resized) SmoothTextSurface.MoveSurface(this, bounds); previous = bounds; if (resized) Dirty = true; }
    SurfaceOrder.Match(this); if (!Visible) { Show(); Dirty = true; } if (!Dirty) return; Dirty = false;
    var strip = control as ToolStrip; Color drawn = strip != null && strip.Items.Count > 0 ? strip.Items[0].ForeColor : control.ForeColor, ink = Math.Abs(Light(drawn) - Light(paper)) > 80 ? drawn : Owner.ForeColor;
    using (var sheet = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppPArgb)) {
      var button = control as JagoButton; var field = control as SoftField; var slide = control as SlimScroll;
      if (field != null || slide != null) using (var g = Graphics.FromImage(sheet)) { if (field != null) field.Outline(g, ink); else slide.Slide(g, ink); }
      else if (button != null) using (var g = Graphics.FromImage(sheet)) Press(g, button, ink); else { control.DrawToBitmap(sheet, new Rectangle(Point.Empty, bounds.Size)); Lift(sheet, drawn, ink); }
      Uncover(sheet);
      if (hot != Rectangle.Empty && button == null) using (var g = Graphics.FromImage(sheet)) { g.SmoothingMode = SmoothingMode.AntiAlias; var area = hot; area.Inflate(-1, -2); using (var path = JagoLook.Round(area, 6)) using (var wash = new SolidBrush(Color.FromArgb(38, ink))) g.FillPath(wash, path); }
      SmoothTextSurface.Present(this, sheet, bounds);
    }
  }
  void Press(Graphics g, Control button, Color ink) {
    g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; bool lit = hot != Rectangle.Empty || button.Focused;
    using (var path = JagoLook.Round(new RectangleF(1, 1, button.Width - 3, button.Height - 3), 9 * JagoLook.Scale)) using (var wash = new SolidBrush(Color.FromArgb(lit ? 60 : 30, ink))) using (var pen = new Pen(Color.FromArgb(lit ? 150 : 80, ink))) { g.FillPath(wash, path); g.DrawPath(pen, path); }
    using (var words = new SolidBrush(Color.FromArgb(button.Enabled ? 255 : 120, ink))) using (var middle = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }) g.DrawString(button.Text, button.Font, words, button.ClientRectangle, middle);
  }
  // Marks under another part of the window stay hidden, as they would on paper.
  void Uncover(Bitmap sheet) {
    using (var g = Graphics.FromImage(sheet)) {
      g.CompositingMode = CompositingMode.SourceCopy; if (!(control is SoftField)) foreach (Control inner in control.Controls) if (inner.Visible) g.FillRectangle(Brushes.Transparent, inner.Bounds); for (Control c = control; c.Parent != null; c = c.Parent) { int level = c.Parent.Controls.GetChildIndex(c); foreach (Control above in c.Parent.Controls) if (above.Visible && c.Parent.Controls.GetChildIndex(above) < level) { var area = control.RectangleToClient(above.Parent.RectangleToScreen(above.Bounds)); if (area.IntersectsWith(control.ClientRectangle)) g.FillRectangle(Brushes.Transparent, area); } }
    }
  }
  // Paper becomes clear, marks keep their softness, and everything takes the note's ink.
  static void Lift(Bitmap sheet, Color drawn, Color ink) {
    var data = sheet.LockBits(new Rectangle(Point.Empty, sheet.Size), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
    try {
      var p = new byte[data.Stride * sheet.Height]; Marshal.Copy(data.Scan0, p, 0, p.Length); int at = data.Stride * Math.Min(1, sheet.Height - 1) + 4 * Math.Min(1, sheet.Width - 1); int b = p[at], g = p[at + 1], r = p[at + 2];
      double span = Math.Max(60, Math.Abs(drawn.R - r) + Math.Abs(drawn.G - g) + Math.Abs(drawn.B - b));
      for (int i = 0; i < p.Length; i += 4) { double a = Math.Min(1, (Math.Abs(p[i + 2] - r) + Math.Abs(p[i + 1] - g) + Math.Abs(p[i] - b)) / span); if (a < .03) a = 0; p[i] = (byte)(ink.B * a); p[i + 1] = (byte)(ink.G * a); p[i + 2] = (byte)(ink.R * a); p[i + 3] = (byte)(255 * a); }
      Marshal.Copy(p, 0, data.Scan0, p.Length);
    } finally { sheet.UnlockBits(data); }
  }
}
