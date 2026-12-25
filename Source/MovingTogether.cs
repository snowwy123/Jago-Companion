// SPDX-License-Identifier: MIT
using System;using System.Collections.Generic;using System.Drawing;using System.Linq;using System.Runtime.InteropServices;using System.Windows.Forms;
// A see-through note is a backing, the note itself and its smooth text: three windows.
// Moving them one after another let them drift apart while dragging, so all of them go in one step.
sealed class MovingTogether : NativeWindow {
  static readonly Dictionary<Form, MovingTogether> all = new Dictionary<Form, MovingTogether>();
  readonly Form form; readonly Func<Form> backing; internal static int Steps; Point last; Size lastSize; bool pulled;
  internal static void Attach(Form form, Func<Form> backing) { if (!all.ContainsKey(form)) all[form] = new MovingTogether(form, backing); }
  MovingTogether(Form note, Func<Form> plate) {
    form = note; backing = plate;
    form.HandleCreated += (s, e) => AssignHandle(form.Handle); form.HandleDestroyed += (s, e) => ReleaseHandle();
    form.FormClosed += (s, e) => { all.Remove(form); if (Handle != IntPtr.Zero) ReleaseHandle(); };
    if (form.IsHandleCreated) AssignHandle(form.Handle);
  }
  protected override void WndProc(ref Message m) {
    // Pulling an edge: hold the text until the note has been laid out at its new size, then draw it once.
    bool pulling = m.Msg == 0x47 && BorderlessWindow.Moving(form) && Resizes(m.LParam); if (pulling) { pulled = true; Fill(); Carry(); SolidText.Hold(form); }
    try { base.WndProc(ref m); } finally { if (pulling) { RedrawWindow(form.Handle, IntPtr.Zero, IntPtr.Zero, 0x185); SolidText.Settle(form, true); } } // painted now, not when the hand next rests
    if (m.Msg == 0x231) { Native.RECT now; if (Native.GetWindowRect(form.Handle, out now)) last = new Point(now.Left, now.Top); lastSize = now.Rect.Size; }
    if (m.Msg == 0x232 && pulled) { pulled = false; SolidText.Settle(form, true); }
    // Windows says where the note is about to go; everything is put there before Windows moves the note alone.
    if (m.Msg == 0x216) { var to = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT)); Shift(to.Left, to.Top); }
    if (m.Msg == 0x214) { var to = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT)); Pull(to.Rect); }
  }
  static bool Resizes(IntPtr place) { return (Marshal.ReadInt32(place, IntPtr.Size * 2 + 16) & 1) == 0; }
  // Windows shows newly gained space as black until something is painted there, so it is coloured before anything else happens.
  void Fill() {
    Native.RECT now; if (!Native.GetWindowRect(form.Handle, out now)) return; var size = now.Rect.Size; var was = lastSize; lastSize = size; if (size.Width <= was.Width && size.Height <= was.Height || form.FormBorderStyle != FormBorderStyle.None) return;
    int wider = Math.Max(0, size.Width - was.Width), taller = Math.Max(0, size.Height - was.Height); bool left = now.Left != last.X, above = now.Top != last.Y;
    Colour(form, was, size, wider, taller, left, above);
  }
  static void Colour(Form window, Size was, Size size, int wider, int taller, bool left, bool above) {
    IntPtr paper = GetDCEx(window.Handle, IntPtr.Zero, 2); if (paper == IntPtr.Zero) return; // the whole surface, controls included
    try { using (var g = Graphics.FromHdc(paper)) using (var brush = new SolidBrush(window.BackColor)) { if (wider > 0) g.FillRectangle(brush, left ? 0 : was.Width, 0, wider, size.Height); if (taller > 0) g.FillRectangle(brush, 0, above ? 0 : was.Height, size.Width, taller); } } finally { ReleaseDC(window.Handle, paper); }
  }
  // Pulling the left or top edge also moves the note, so its text goes along at once and is redrawn a moment later.
  void Carry() {
    Native.RECT now; if (!Native.GetWindowRect(form.Handle, out now)) return; int dx = now.Left - last.X, dy = now.Top - last.Y; last = new Point(now.Left, now.Top); if (dx == 0 && dy == 0) return;
    foreach (var text in form.OwnedForms.Where(f => (f is SmoothTextSurface || f is SmoothTasksSurface) && f.IsHandleCreated && f.Visible)) { Native.RECT at; if (Native.GetWindowRect(text.Handle, out at)) SetWindowPos(text.Handle, IntPtr.Zero, at.Left + dx, at.Top + dy, 0, 0, 0x215); }
  }
  void Pull(Rectangle to) {
    Native.RECT now; var plate = backing(); if (plate == null || plate.IsDisposed || !plate.IsHandleCreated || !plate.Visible || !Native.GetWindowRect(form.Handle, out now) || now.Rect == to) return;
    int dx = to.X - now.Left, dy = to.Y - now.Top; var words = form.OwnedForms.Where(f => (f is SmoothTextSurface || f is SmoothTasksSurface) && f.IsHandleCreated && f.Visible).ToArray(); IntPtr step = BeginDeferWindowPos(words.Length + 1);
    if (step != IntPtr.Zero) step = DeferWindowPos(step, form.Handle, IntPtr.Zero, to.X, to.Y, to.Width, to.Height, 0x214);
    if (dx != 0 || dy != 0) foreach (var text in words) { Native.RECT at; if (step == IntPtr.Zero || !Native.GetWindowRect(text.Handle, out at)) return; step = DeferWindowPos(step, text.Handle, IntPtr.Zero, at.Left + dx, at.Top + dy, 0, 0, 0x215); }
    if (step == IntPtr.Zero) return; ((BackgroundPlate)plate).Draw(to); var was = last; last = to.Location; if (!EndDeferWindowPos(step)) last = was;
  }
  void Shift(int x, int y) {
    Native.RECT now; if (!Native.GetWindowRect(form.Handle, out now)) return; int dx = x - now.Left, dy = y - now.Top; if (dx == 0 && dy == 0) return;
    var windows = new List<IntPtr>(); var plate = backing(); if (plate != null && !plate.IsDisposed && plate.IsHandleCreated && plate.Visible) windows.Add(plate.Handle);
    windows.AddRange(form.OwnedForms.Where(f => (f is SmoothTextSurface || f is SmoothTasksSurface) && f.IsHandleCreated && f.Visible).Select(f => f.Handle));
    if (windows.Count == 0) { SetWindowPos(form.Handle, IntPtr.Zero, x, y, 0, 0, 0x215); return; }
    windows.Add(form.Handle); IntPtr step = BeginDeferWindowPos(windows.Count);
    foreach (var window in windows) { Native.RECT at; if (step == IntPtr.Zero || !Native.GetWindowRect(window, out at)) return; step = DeferWindowPos(step, window, IntPtr.Zero, at.Left + dx, at.Top + dy, 0, 0, 0x215); }
    if (step != IntPtr.Zero && EndDeferWindowPos(step)) Steps++;
  }
  internal static void Go(Form form, Point to) { MovingTogether group; if (form.IsHandleCreated && form.Visible && all.TryGetValue(form, out group)) group.Shift(to.X, to.Y); if (form.Location != to) form.Location = to; }
  [DllImport("user32.dll")] static extern IntPtr GetDCEx(IntPtr window, IntPtr clip, int flags);
  [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr paper);
  [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr window, IntPtr area, IntPtr region, int flags);
  [DllImport("user32.dll")] static extern IntPtr BeginDeferWindowPos(int count);
  [DllImport("user32.dll")] static extern IntPtr DeferWindowPos(IntPtr step, IntPtr window, IntPtr after, int x, int y, int w, int h, int flags);
  [DllImport("user32.dll")] static extern bool EndDeferWindowPos(IntPtr step);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, int flags);
}
