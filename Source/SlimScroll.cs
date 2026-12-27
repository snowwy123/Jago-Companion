// SPDX-License-Identifier: MIT
// Sticky notes are see-through windows, where Windows falls back to its oldest scroll bars. This draws a slim one instead.
using System; using System.Drawing; using System.Drawing.Drawing2D; using System.Runtime.InteropServices; using System.Windows.Forms;

sealed class SlimScroll : Control {
  [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr value, ref Point point);
  [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);
  [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window, int index, int value);
  // The text box keeps asking for its own bar. Taking the style away as the frame is measured leaves it no room.
  sealed class NoBar : NativeWindow { protected override void WndProc(ref Message m) { if (m.Msg == 0x83) { int style = GetWindowLong(Handle, -16); if ((style & 0x200000) != 0) SetWindowLong(Handle, -16, style & ~0x200000); } base.WndProc(ref m); } }
  readonly NoBar noBar = new NoBar();
  readonly RichTextBox field; readonly Timer watch = new Timer { Interval = 120 };
  internal Func<Color> Paper; // what is really behind the bar when the note is see-through
  internal bool Awake; // only while the sticky is in use
  int total, at, held = -1, heldAt;
  internal SlimScroll(RichTextBox box) {
    field = box; field.ScrollBars = RichTextBoxScrollBars.None; Width = JagoLook.Px(11); TabStop = false; Visible = false; AccessibleRole = AccessibleRole.ScrollBar;
    SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); SetStyle(ControlStyles.Selectable, false);
    if (field.IsHandleCreated) noBar.AssignHandle(field.Handle); field.HandleCreated += (s, e) => noBar.AssignHandle(field.Handle); field.HandleDestroyed += (s, e) => noBar.ReleaseHandle();
    field.SizeChanged += (s, e) => Follow(); field.LocationChanged += (s, e) => Follow();
    field.Parent.Controls.Add(this); BringToFront();
    field.MouseWheel += (s, e) => { var handled = e as HandledMouseEventArgs; if (handled != null) handled.Handled = true; Go(at - e.Delta * 3 * field.Font.Height / 120); };
    field.VScroll += (s, e) => Look(); field.Resize += (s, e) => Look(); field.VisibleChanged += (s, e) => Look(); watch.Tick += (s, e) => Look(); watch.Start(); Disposed += (s, e) => watch.Dispose();
  }
  internal int Most { get { return Math.Max(0, total - field.ClientSize.Height); } }
  internal int At { get { return at; } }
  void Follow() { if (IsDisposed || field.IsDisposed) return; var place = new Rectangle(field.Right - Width - 2, field.Top + 2, Width, Math.Max(10, field.Height - 4)); if (Bounds != place) Bounds = place; }
  internal void Look() {
    if (IsDisposed || field.IsDisposed || !field.IsHandleCreated) return;
    if (!field.Visible) { if (Visible) Visible = false; return; }
    var point = Point.Empty; SendMessage(field.Handle, 0x4DD, IntPtr.Zero, ref point);
    int height = field.GetPositionFromCharIndex(field.TextLength).Y + point.Y + field.Font.Height + 8;
    bool show = Awake && field.Visible && height > field.ClientSize.Height + 4;
    if (height != total || point.Y != at) { total = height; at = point.Y; Invalidate(); }
    Follow(); if (Visible && Parent.Controls.GetChildIndex(this) > Parent.Controls.GetChildIndex(field)) BringToFront();
    if (BackColor != field.BackColor) BackColor = field.BackColor; if (Visible != show) { Visible = show; if (show) BringToFront(); }
  }
  internal void Go(int to) { Look(); var point = new Point(0, Math.Max(0, Math.Min(Most, to))); SendMessage(field.Handle, 0x4DE, IntPtr.Zero, ref point); field.Invalidate(); Look(); }
  RectangleF Thumb() { float share = Math.Min(1, field.ClientSize.Height / (float)Math.Max(1, total)), tall = Math.Max(JagoLook.Px(28), Height * share); float thick = JagoLook.Px(held >= 0 ? 6 : 4); return new RectangleF((Width - thick) / 2, (Height - tall) * at / Math.Max(1, Most), thick, tall); }
  protected override void OnMouseDown(MouseEventArgs e) { var thumb = Thumb(); if (e.Y < thumb.Top || e.Y > thumb.Bottom) Go((int)((e.Y - thumb.Height / 2) / Math.Max(1, Height - thumb.Height) * Most)); held = e.Y; heldAt = at; Capture = true; Invalidate(); }
  protected override void OnMouseMove(MouseEventArgs e) { if (held >= 0) Go(heldAt + (int)((e.Y - held) / Math.Max(1, Height - Thumb().Height) * Most)); }
  protected override void OnMouseUp(MouseEventArgs e) { held = -1; Capture = false; Invalidate(); }
  protected override void OnMouseWheel(MouseEventArgs e) { Go(at - e.Delta * 3 * field.Font.Height / 120); }
  internal void Slide(Graphics g, Color ink) { var thumb = Thumb(); thumb.Inflate(0, -1); g.SmoothingMode = SmoothingMode.AntiAlias; using (var path = JagoLook.Round(thumb, thumb.Width / 2)) using (var brush = new SolidBrush(Color.FromArgb(held >= 0 ? 170 : 95, ink))) g.FillPath(brush, path); }
  protected override void OnPaint(PaintEventArgs e) { e.Graphics.Clear(BackColor); Slide(e.Graphics, field.ForeColor); }
}
