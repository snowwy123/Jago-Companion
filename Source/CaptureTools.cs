// SPDX-License-Identifier: MIT
// The rest of the capture tools: numbered steps, blur, pixelate, spotlight, ovals, lines, a presentation backdrop,
// the magnifier and window outlines on the region picker, and the countdown.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class CapturePixels {
  // Averages square blocks. The block is never small enough to read ordinary text back.
  internal static void Pixelate(Bitmap image, Rectangle area, int block) {
    Change(image, area, (data, stride, w, h) => {
      for (int by = 0; by < h; by += block) for (int bx = 0; bx < w; bx += block) {
        int bw = Math.Min(block, w - bx), bh = Math.Min(block, h - by), n = bw * bh; long[] sum = new long[4];
        for (int y = by; y < by + bh; y++) for (int x = bx; x < bx + bw; x++) for (int c = 0; c < 4; c++) sum[c] += data[y * stride + x * 4 + c];
        for (int y = by; y < by + bh; y++) for (int x = bx; x < bx + bw; x++) for (int c = 0; c < 4; c++) data[y * stride + x * 4 + c] = (byte)(sum[c] / n);
      }
    });
  }

  // Three box blurs look like one soft lens blur and stay quick on a large screen.
  internal static void Blur(Bitmap image, Rectangle area, int radius) {
    Change(image, area, (data, stride, w, h) => {
      byte[] line = new byte[Math.Max(w, h) * 4];
      for (int pass = 0; pass < 3; pass++) {
        for (int y = 0; y < h; y++) Run(data, y * stride, 4, w, radius, line);
        for (int x = 0; x < w; x++) Run(data, x * 4, stride, h, radius, line);
      }
    });
  }

  static void Run(byte[] data, int from, int step, int length, int radius, byte[] line) {
    for (int i = 0; i < length; i++) for (int c = 0; c < 4; c++) line[i * 4 + c] = data[from + i * step + c];
    for (int c = 0; c < 4; c++) {
      int sum = 0, wide = radius * 2 + 1;
      for (int k = -radius; k <= radius; k++) sum += line[Math.Max(0, Math.Min(length - 1, k)) * 4 + c];
      for (int i = 0; i < length; i++) {
        data[from + i * step + c] = (byte)(sum / wide);
        sum += line[Math.Min(length - 1, i + radius + 1) * 4 + c] - line[Math.Max(0, i - radius) * 4 + c];
      }
    }
  }

  static void Change(Bitmap image, Rectangle area, Action<byte[], int, int, int> work) {
    area = Rectangle.Intersect(area, new Rectangle(0, 0, image.Width, image.Height));
    if (area.Width < 1 || area.Height < 1) return;
    var bits = image.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
    try {
      int stride = area.Width * 4; var data = new byte[stride * area.Height];
      for (int y = 0; y < area.Height; y++) Marshal.Copy(new IntPtr(bits.Scan0.ToInt64() + (long)y * bits.Stride), data, y * stride, stride);
      work(data, stride, area.Width, area.Height);
      for (int y = 0; y < area.Height; y++) Marshal.Copy(data, y * stride, new IntPtr(bits.Scan0.ToInt64() + (long)y * bits.Stride), stride);
    } finally { image.UnlockBits(bits); }
  }

  internal static GraphicsPath Rounded(RectangleF r, float radius) {
    var path = new GraphicsPath(); float d = Math.Max(0.1f, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
    path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90); path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90); path.CloseFigure();
    return path;
  }

  // Puts the capture on a colour with room around it, rounded corners and a soft shadow.
  internal static Bitmap Present(Bitmap image, Color first, Color second, int marginPercent, bool rounded, bool shadow, string shape) {
    int side = Math.Max(image.Width, image.Height), margin = Math.Max(8, side * marginPercent / 100), w = image.Width + margin * 2, h = image.Height + margin * 2;
    double want = shape == "Square" ? 1 : shape == "Wide · 16:9" ? 16d / 9 : shape == "Portrait · 4:5" ? 4d / 5 : 0;
    if (want > 0) { if ((double)w / h < want) w = (int)Math.Round(h * want); else h = (int)Math.Round(w / want); }
    if ((long)w * h > 60000000) throw new Exception("That capture is too large for a backdrop. Crop it first.");
    var made = new Bitmap(w, h, PixelFormat.Format32bppArgb); var at = new Rectangle((w - image.Width) / 2, (h - image.Height) / 2, image.Width, image.Height); float radius = rounded ? Math.Max(6, side * 0.014f) : 0.1f;
    using (var g = Graphics.FromImage(made)) {
      g.SmoothingMode = SmoothingMode.AntiAlias;
      using (var back = new LinearGradientBrush(new Rectangle(0, 0, w, h), first, second, 35f)) g.FillRectangle(back, 0, 0, w, h);
      if (shadow) {
        int soft = Math.Max(4, margin / 3), scale = Math.Max(1, soft / 6);
        using (var small = new Bitmap(w / scale + 1, h / scale + 1, PixelFormat.Format32bppArgb)) {
          using (var s = Graphics.FromImage(small)) using (var path = Rounded(new RectangleF(at.X / (float)scale, (at.Y + soft * 0.5f) / scale, at.Width / (float)scale, at.Height / (float)scale), radius / scale)) using (var ink = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) { s.SmoothingMode = SmoothingMode.AntiAlias; s.FillPath(ink, path); }
          Blur(small, new Rectangle(0, 0, small.Width, small.Height), Math.Max(1, soft / scale / 2));
          g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(small, 0, 0, small.Width * scale, small.Height * scale);
        }
      }
      using (var path = Rounded(at, radius)) using (var fill = new TextureBrush(image)) { fill.TranslateTransform(at.X, at.Y); g.FillPath(fill, path); }
    }
    return made;
  }
}

sealed partial class CaptureEditor {
  internal static readonly string[] ToolNames = { "Arrow", "Line", "Pen", "Rectangle", "Oval", "Highlight", "Spotlight", "Numbered step", "Text", "Blur", "Pixelate", "Solid redact", "Crop" };
  internal int step = 1; internal string weight = "Medium";
  readonly Stack<int> stepHistory = new Stack<int>();

  float Thick(float share) { return Math.Max(2, image.Width / share) * (weight == "Fine" ? 0.55f : weight == "Bold" ? 1.9f : 1f); }
  static string ToolHint(string name) {
    switch (name) {
      case "Solid redact": return "Covers the area completely. Use this for passwords and private details.";
      case "Blur": case "Pixelate": return name + " an area. For passwords and private details, use Solid redact instead.";
      case "Numbered step": return "Click to place the next number. Drag to point it at something.";
      case "Spotlight": return "Drag over the part to keep bright. Everything else dims.";
      case "Text": return "Click where the text should go.";
      default: return "Drag on the image · " + name + ". Hold Shift for straight lines and equal sides.";
    }
  }

  // Shift keeps lines to 45 degrees and shapes square.
  internal static Point Steady(string tool, Point a, Point b) {
    int dx = b.X - a.X, dy = b.Y - a.Y;
    if (tool == "Arrow" || tool == "Line") { double turn = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * (Math.PI / 4), reach = Math.Sqrt((double)dx * dx + (double)dy * dy); return new Point(a.X + (int)Math.Round(Math.Cos(turn) * reach), a.Y + (int)Math.Round(Math.Sin(turn) * reach)); }
    if (tool == "Rectangle" || tool == "Oval" || tool == "Crop" || tool == "Spotlight") { int side = Math.Min(Math.Abs(dx), Math.Abs(dy)); return new Point(a.X + (dx < 0 ? -side : side), a.Y + (dy < 0 ? -side : side)); }
    return b;
  }

  bool ApplyMore(Graphics g, Point a, Point b, Rectangle r) {
    if (tool == "Oval") { using (var p = new Pen(color, Thick(350f))) g.DrawEllipse(p, r); return true; }
    if (tool == "Line") { using (var p = new Pen(color, Thick(300f)) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(p, a, b); return true; }
    if (tool == "Blur") { CapturePixels.Blur(image, r, Math.Max(6, Math.Max(image.Width, image.Height) / 160)); return true; }
    if (tool == "Pixelate") { CapturePixels.Pixelate(image, r, Math.Max(16, Math.Max(image.Width, image.Height) / 70)); return true; }
    if (tool == "Spotlight") { if (r.Width < 2 || r.Height < 2) return true; using (var dim = new Region(new Rectangle(0, 0, image.Width, image.Height))) using (var hole = CapturePixels.Rounded(r, Math.Max(4, image.Width / 160f))) using (var shade = new SolidBrush(Color.FromArgb(150, 10, 14, 20))) { dim.Exclude(hole); g.FillRegion(shade, dim); } return true; }
    if (tool == "Numbered step") { DrawStep(g, a, b); return true; }
    return false;
  }

  void DrawStep(Graphics g, Point at, Point to) {
    float r = Math.Max(13, image.Width / 62f) * (weight == "Fine" ? 0.75f : weight == "Bold" ? 1.4f : 1f), far = (float)Math.Sqrt((double)(to.X - at.X) * (to.X - at.X) + (double)(to.Y - at.Y) * (to.Y - at.Y));
    if (far > r * 1.4f) using (var p = new Pen(color, Thick(300f)) { CustomEndCap = new AdjustableArrowCap(4, 5) }) g.DrawLine(p, at, to);
    bool pale = color.R * 0.299 + color.G * 0.587 + color.B * 0.114 > 165;
    using (var fill = new SolidBrush(color)) using (var rim = new Pen(pale ? Color.FromArgb(30, 34, 40) : Color.White, Math.Max(2, r / 8))) using (var font = new Font("Segoe UI", r * (step > 9 ? 0.92f : 1.12f), FontStyle.Bold, GraphicsUnit.Pixel)) using (var ink = new SolidBrush(pale ? Color.FromArgb(30, 34, 40) : Color.White)) using (var middle = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) {
      g.FillEllipse(fill, at.X - r, at.Y - r, r * 2, r * 2); g.DrawEllipse(rim, at.X - r, at.Y - r, r * 2, r * 2);
      g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; g.DrawString(step.ToString(), font, ink, new RectangleF(at.X - r * 2, at.Y - r, r * 4, r * 2 + r * 0.06f), middle);
    }
    step++;
  }

  void Backdrop() {
    using (var f = owner.Dialog("Backdrop", 560, 620)) {
      var pairs = new Dictionary<string, Color[]> { { "Amber", new[] { "#F2AE2E", "#E2723B" } .Select(ColorTranslator.FromHtml).ToArray() }, { "Teal", new[] { "#4FB0A5", "#1F4E5F" } .Select(ColorTranslator.FromHtml).ToArray() }, { "Ink", new[] { "#3B454E", "#14181D" } .Select(ColorTranslator.FromHtml).ToArray() }, { "Paper", new[] { "#FAF6EC", "#E4DCC8" } .Select(ColorTranslator.FromHtml).ToArray() }, { "Berry", new[] { "#D96C8A", "#5B3A78" } .Select(ColorTranslator.FromHtml).ToArray() }, { "My colour", new[] { color, CompanionPalette.Mix(color, Color.Black, 0.35f) } } };
      var look = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom }; var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 190 };
      var colour = new ThemeComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 }; colour.Items.AddRange(pairs.Keys.ToArray()); colour.SelectedIndex = 0;
      var shape = new ThemeComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 }; shape.Items.AddRange(new object[] { "Same shape", "Wide · 16:9", "Square", "Portrait · 4:5" }); shape.SelectedIndex = 0;
      var room = new ThemeNumber { Minimum = 2, Maximum = 30, Value = 8, Width = 90 }; var round = new JagoCheck { Text = "Rounded corners", Checked = true, AutoSize = true }; var shadow = new JagoCheck { Text = "Soft shadow", Checked = true, AutoSize = true };
      var use = new JagoButton { Text = "Use backdrop", AutoSize = true, DialogResult = DialogResult.OK }; var not = new JagoButton { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
      Action<string, Control> put = (label, control) => { var cell = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false }; cell.Controls.Add(new Label { Text = label, AutoSize = true }); cell.Controls.Add(control); row.Controls.Add(cell); };
      put("Colour", colour); put("Shape", shape); put("Room, %", room); row.Controls.Add(round); row.Controls.Add(shadow); row.SetFlowBreak(shadow, true); row.Controls.Add(use); row.Controls.Add(not);
      double small = Math.Min(1, 520d / Math.Max(image.Width, image.Height)); var sample = new Bitmap(image, Math.Max(1, (int)(image.Width * small)), Math.Max(1, (int)(image.Height * small)));
      Action draw = () => { var p = pairs[Convert.ToString(colour.SelectedItem)]; var old = look.Image; look.Image = CapturePixels.Present(sample, p[0], p[1], (int)room.Value, round.Checked, shadow.Checked, Convert.ToString(shape.SelectedItem)); if (old != null) old.Dispose(); };
      colour.SelectedIndexChanged += (s, e) => draw(); shape.SelectedIndexChanged += (s, e) => draw(); room.ValueChanged += (s, e) => draw(); round.CheckedChanged += (s, e) => draw(); shadow.CheckedChanged += (s, e) => draw();
      f.Controls.Add(look); f.Controls.Add(row); f.AcceptButton = use; f.CancelButton = not; owner.ThemeControls(f); draw();
      if (f.ShowDialog(this) == DialogResult.OK) { var p = pairs[Convert.ToString(colour.SelectedItem)]; var made = CapturePixels.Present(image, p[0], p[1], (int)room.Value, round.Checked, shadow.Checked, Convert.ToString(shape.SelectedItem)); Push(); image.Dispose(); image = made; canvas.Image = image; hint.Text = "Backdrop added. Undo takes it away."; }
      if (look.Image != null) look.Image.Dispose(); sample.Dispose();
    }
  }
}

static class CaptureWindows {
  [StructLayout(LayoutKind.Sequential)] struct Edges { internal int L, T, R, B; }
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int key, out Edges value, int size);
  // Visible application windows, front first, without the invisible resize border Windows adds.
  internal static List<Rectangle> Outlines() {
    var found = new List<Rectangle>();
    foreach (var app in LiveWindows.List()) {
      try {
        if (Native.IsIconic(app.Handle)) continue;
        Edges e; Native.RECT r; Rectangle at;
        if (DwmGetWindowAttribute(app.Handle, 9, out e, 16) == 0 && e.R > e.L) at = Rectangle.FromLTRB(e.L, e.T, e.R, e.B); else { Native.GetWindowRect(app.Handle, out r); at = r.Rect; }
        at = Rectangle.Intersect(at, SystemInformation.VirtualScreen); if (at.Width > 40 && at.Height > 40) found.Add(at);
      } catch { }
    }
    return found;
  }
}

// A small counter in the corner. It closes before the picture is taken.
sealed class CaptureCountdown : Form {
  internal CaptureCountdown() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; Size = new Size(120, 120); var area = Screen.FromPoint(Cursor.Position).WorkingArea; Location = new Point(area.Right - 144, area.Bottom - 144); BackColor = Color.FromArgb(20, 37, 43); ForeColor = Color.FromArgb(242, 177, 44); DoubleBuffered = true; using (var path = JagoLook.Round(new RectangleF(0, 0, Width, Height), 22)) Region = new Region(path); }
  protected override bool ShowWithoutActivation { get { return true; } }
  protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000; return p; } }
  internal int Left_; internal void Tick(int seconds) { Left_ = seconds; Invalidate(); Update(); }
  protected override void OnPaint(PaintEventArgs e) { e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; using (var font = new Font("Segoe UI", 40, FontStyle.Bold)) TextRenderer.DrawText(e.Graphics, Left_.ToString(), font, ClientRectangle, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); }
}
