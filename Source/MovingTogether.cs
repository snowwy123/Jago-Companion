// SPDX-License-Identifier: MIT
using System;using System.Collections.Generic;using System.Drawing;using System.Linq;using System.Runtime.InteropServices;using System.Windows.Forms;
// A see-through note is a backing, the note itself and its smooth text: three windows.
// Moving them one after another let them drift apart while dragging, so all of them go in one step.
sealed class MovingTogether : NativeWindow {
  static readonly Dictionary<Form, MovingTogether> all = new Dictionary<Form, MovingTogether>();
  readonly Form form; readonly Func<Form> backing; internal static int Steps;
  internal static void Attach(Form form, Func<Form> backing) { if (!all.ContainsKey(form)) all[form] = new MovingTogether(form, backing); }
  MovingTogether(Form note, Func<Form> plate) {
    form = note; backing = plate;
    form.HandleCreated += (s, e) => AssignHandle(form.Handle); form.HandleDestroyed += (s, e) => ReleaseHandle();
    form.FormClosed += (s, e) => { all.Remove(form); if (Handle != IntPtr.Zero) ReleaseHandle(); };
    if (form.IsHandleCreated) AssignHandle(form.Handle);
  }
  protected override void WndProc(ref Message m) {
    base.WndProc(ref m);
    // Windows says where the note is about to go; everything is put there before Windows moves the note alone.
    if (m.Msg == 0x216) { var to = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT)); Shift(to.Left, to.Top); }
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
  [DllImport("user32.dll")] static extern IntPtr BeginDeferWindowPos(int count);
  [DllImport("user32.dll")] static extern IntPtr DeferWindowPos(IntPtr step, IntPtr window, IntPtr after, int x, int y, int w, int h, int flags);
  [DllImport("user32.dll")] static extern bool EndDeferWindowPos(IntPtr step);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, int flags);
}
