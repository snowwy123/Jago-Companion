// SPDX-License-Identifier: MIT
// Trimming a clip and turning it into a GIF. Windows' own media tools read and write the video; the GIF is written here.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Foundation;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.Streams;

static class VideoCut {
  static Task<T> Wait<T>(IAsyncOperation<T> work) { var t = new TaskCompletionSource<T>(); work.Completed = (o, state) => { if (state == AsyncStatus.Completed) t.TrySetResult(o.GetResults()); else if (state == AsyncStatus.Canceled) t.TrySetCanceled(); else t.TrySetException(o.ErrorCode ?? new Exception("Windows could not read this clip.")); }; return t.Task; }
  static Task Wait(IAsyncActionWithProgress<double> work, Action<double> progress) { var t = new TaskCompletionSource<bool>(); work.Progress = (o, p) => { if (progress != null) progress(p / 100); }; work.Completed = (o, state) => { if (state == AsyncStatus.Completed) t.TrySetResult(true); else if (state == AsyncStatus.Canceled) t.TrySetCanceled(); else t.TrySetException(o.ErrorCode ?? new Exception("Windows could not save this clip.")); }; return t.Task; }

  internal static string FreeName(string file, string tail, string ext) {
    string stem = Path.Combine(Path.GetDirectoryName(file), Path.GetFileNameWithoutExtension(file) + tail), name = stem + ext; int n = 2;
    while (File.Exists(name)) name = stem + "-" + n++ + ext; return name;
  }

  static async Task<byte[]> Bytes(DataReader reader, uint size) { await Wait<uint>(reader.LoadAsync(size)); var data = new byte[size]; reader.ReadBytes(data); return data; }

  // The original is never touched. A failed cut leaves nothing behind.
  internal static async Task<string> Trim(string file, TimeSpan from, TimeSpan to, Action<double> progress) {
    string made = FreeName(file, "-trimmed", ".mp4"); bool done = false;
    try {
      var source = await Wait(StorageFile.GetFileFromPathAsync(file)); var folder = await Wait(StorageFolder.GetFolderFromPathAsync(Path.GetDirectoryName(made)));
      var target = await Wait(folder.CreateFileAsync(Path.GetFileName(made), CreationCollisionOption.FailIfExists));
      var profile = await Wait(MediaEncodingProfile.CreateFromFileAsync(source));
      var cutter = new MediaTranscoder { TrimStartTime = from, TrimStopTime = to, AlwaysReencode = false };
      var job = await Wait(cutter.PrepareFileTranscodeAsync(source, target, profile));
      if (!job.CanTranscode) throw new Exception("Windows cannot cut this clip (" + job.FailureReason + ").");
      await Wait(job.TranscodeAsync(), progress);
      done = new FileInfo(made).Length > 500; if (!done) throw new Exception("The cut clip came out empty."); return made;
    } finally { if (!done) try { File.Delete(made); } catch { } }
  }

  internal static async Task<string> Gif(string file, TimeSpan from, TimeSpan to, int width, int fps, Action<double> progress, Func<bool> stop) {
    string made = FreeName(file, "", ".gif"), draft = made + ".part"; bool done = false;
    try {
      var source = await Wait(StorageFile.GetFileFromPathAsync(file)); var clip = await Wait(MediaClip.CreateFromFileAsync(source)); var film = new MediaComposition(); film.Clips.Add(clip);
      var shape = clip.GetVideoEncodingProperties(); int w = Math.Min(width, (int)shape.Width), h = Math.Max(2, (int)Math.Round(w * (double)shape.Height / shape.Width)), count = Math.Max(1, (int)Math.Floor((to - from).TotalSeconds * fps + .001));
      var times = Enumerable.Range(0, count).Select(i => from + TimeSpan.FromSeconds((double)i / fps)).ToArray();
      Func<TimeSpan, Task<Bitmap>> frame = async t => {
        using (var picture = await Wait(film.GetThumbnailAsync(t, w, h, VideoFramePrecision.NearestFrame))) using (var reader = new DataReader(picture.GetInputStreamAt(0))) using (var stream = new MemoryStream(await Bytes(reader, (uint)picture.Size))) using (var raw = new Bitmap(stream)) {
          var fit = new Bitmap(w, h, PixelFormat.Format32bppRgb); using (var g = Graphics.FromImage(fit)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(raw, 0, 0, w, h); } return fit;
        }
      };
      // The colours come from moments spread across the clip, so they stay the same from start to end.
      var tally = new Dictionary<int, long>(); int looks = Math.Min(8, count);
      for (int i = 0; i < looks; i++) using (var b = await frame(times[i * count / looks])) GifWriter.Count(b, tally);
      using (var output = File.Create(draft)) {
        var gif = new GifWriter(output, w, h, GifWriter.Palette(tally, 255));
        for (int i = 0; i < count; i++) { if (stop != null && stop()) throw new OperationCanceledException("GIF cancelled."); using (var b = await frame(times[i])) gif.Add(b, 100 * (i + 1) / fps - 100 * i / fps); if (progress != null) progress((i + 1d) / count); }
        gif.End();
      }
      File.Move(draft, made); done = true; return made;
    } finally { if (!done) try { File.Delete(draft); } catch { } }
  }
}

// One palette for the whole film, soft ordered dots between colours, and only what changed is stored for each frame.
sealed class GifWriter {
  readonly Stream output; readonly int w, h; readonly Color[] palette; readonly byte[] nearest = new byte[32768]; readonly bool[] known = new bool[32768]; int[] shown;
  static readonly int[] Dots = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
  internal GifWriter(Stream stream, int width, int height, Color[] colours) {
    output = stream; w = width; h = height; palette = colours; Text("GIF89a"); Word(w); Word(h); output.WriteByte(0xF7); output.WriteByte(0); output.WriteByte(0);
    for (int i = 0; i < 256; i++) { var c = i < palette.Length ? palette[i] : Color.Black; output.WriteByte(c.R); output.WriteByte(c.G); output.WriteByte(c.B); }
    output.Write(new byte[] { 0x21, 0xFF, 11 }, 0, 3); Text("NETSCAPE2.0"); output.Write(new byte[] { 3, 1, 0, 0, 0 }, 0, 5);
  }
  void Text(string s) { foreach (char c in s) output.WriteByte((byte)c); }
  void Word(int n) { output.WriteByte((byte)n); output.WriteByte((byte)(n >> 8)); }
  static int[] Pixels(Bitmap b) { var data = new int[b.Width * b.Height]; var bits = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb); try { for (int y = 0; y < b.Height; y++) Marshal.Copy(new IntPtr(bits.Scan0.ToInt64() + (long)y * bits.Stride), data, y * b.Width, b.Width); } finally { b.UnlockBits(bits); } return data; }
  internal static void Count(Bitmap b, Dictionary<int, long> tally) { var data = Pixels(b); for (int i = 0; i < data.Length; i += 3) { int c = data[i], k = (c >> 9 & 0x7C00) | (c >> 6 & 0x3E0) | (c >> 3 & 31); long n; tally.TryGetValue(k, out n); tally[k] = n + 1; } }
  static int Part(int k, int channel) { int v = k >> (10 - channel * 5) & 31; return v << 3 | v >> 2; }
  internal static System.Drawing.Color[] Palette(Dictionary<int, long> tally, int size) {
    var boxes = new List<List<KeyValuePair<int, long>>> { tally.ToList() };
    while (boxes.Count < size) {
      int pick = -1, channel = 0; double best = 0;
      for (int i = 0; i < boxes.Count; i++) { if (boxes[i].Count < 2) continue; double weight = Math.Sqrt(boxes[i].Sum(p => (double)p.Value)); for (int c = 0; c < 3; c++) { double spread = (boxes[i].Max(p => Part(p.Key, c)) - boxes[i].Min(p => Part(p.Key, c))) * weight; if (spread > best) { best = spread; pick = i; channel = c; } } }
      if (pick < 0) break; var box = boxes[pick].OrderBy(p => Part(p.Key, channel)).ToList(); long half = box.Sum(p => p.Value) / 2, sum = 0; int cut = 1; for (int i = 0; i < box.Count - 1; i++) { sum += box[i].Value; cut = i + 1; if (sum >= half) break; }
      boxes[pick] = box.Take(cut).ToList(); boxes.Add(box.Skip(cut).ToList());
    }
    return boxes.Where(b => b.Count > 0).Select(b => { double n = b.Sum(p => (double)p.Value); return Color.FromArgb((int)(b.Sum(p => Part(p.Key, 0) * (double)p.Value) / n), (int)(b.Sum(p => Part(p.Key, 1) * (double)p.Value) / n), (int)(b.Sum(p => Part(p.Key, 2) * (double)p.Value) / n)); }).ToArray();
  }
  byte Near(int r, int g, int b) {
    int k = r >> 3 << 10 | g >> 3 << 5 | b >> 3; if (known[k]) return nearest[k]; r = Part(k, 0); g = Part(k, 1); b = Part(k, 2); int best = int.MaxValue, at = 0;
    for (int i = 0; i < palette.Length; i++) { int dr = palette[i].R - r, dg = palette[i].G - g, db = palette[i].B - b, d = dr * dr * 3 + dg * dg * 6 + db * db; if (d < best) { best = d; at = i; } } known[k] = true; return nearest[k] = (byte)at;
  }
  internal void Add(Bitmap image, int hundredths) {
    var data = Pixels(image); var index = new byte[data.Length]; bool first = shown == null; if (first) shown = new int[data.Length]; int left = w, top = h, right = -1, bottom = -1;
    for (int y = 0, i = 0; y < h; y++) for (int x = 0; x < w; x++, i++) {
      int c = data[i], r = c >> 16 & 255, g = c >> 8 & 255, b = c & 255, was = shown[i];
      // Video wavers by a shade or two from frame to frame; that is not movement.
      if (!first && Math.Abs((was >> 16 & 255) - r) + Math.Abs((was >> 8 & 255) - g) + Math.Abs((was & 255) - b) < 14) { index[i] = 255; continue; }
      shown[i] = c; int dot = Dots[(y & 3) * 4 + (x & 3)] - 7; index[i] = Near(Math.Max(0, Math.Min(255, r + dot)), Math.Max(0, Math.Min(255, g + dot)), Math.Max(0, Math.Min(255, b + dot)));
      if (x < left) left = x; if (x > right) right = x; if (y < top) top = y; if (y > bottom) bottom = y;
    }
    if (right < 0) left = top = right = bottom = 0; int fw = right - left + 1, fh = bottom - top + 1; var part = new byte[fw * fh]; for (int y = 0; y < fh; y++) System.Buffer.BlockCopy(index, (top + y) * w + left, part, y * fw, fw);
    output.Write(new byte[] { 0x21, 0xF9, 4, 5 }, 0, 4); Word(Math.Max(2, hundredths)); output.WriteByte(255); output.WriteByte(0); output.WriteByte(0x2C); Word(left); Word(top); Word(fw); Word(fh); output.WriteByte(0); Squeeze(part);
  }
  void Squeeze(byte[] data) {
    output.WriteByte(8); var block = new byte[255]; int held = 0, bits = 0, count = 0, size = 9, next = 258; var table = new Dictionary<int, int>();
    Action<int> put = code => { bits |= code << count; count += size; while (count >= 8) { block[held++] = (byte)bits; bits >>= 8; count -= 8; if (held == 255) { output.WriteByte(255); output.Write(block, 0, 255); held = 0; } } };
    put(256); int run = data[0];
    for (int i = 1; i < data.Length; i++) { int key = run << 8 | data[i], code; if (table.TryGetValue(key, out code)) { run = code; continue; } put(run); if (next < 4096) { table[key] = next++; if (next > 1 << size && size < 12) size++; } else { put(256); table.Clear(); size = 9; next = 258; } run = data[i]; }
    put(run); put(257); if (count > 0) block[held++] = (byte)bits; if (held > 0) { output.WriteByte((byte)held); output.Write(block, 0, held); } output.WriteByte(0);
  }
  internal void End() { output.WriteByte(0x3B); output.Flush(); }
}

// Two handles over the length of the clip. Arrow keys move the handle last touched.
sealed class TrimBar : Control {
  double from, to = 1; int held; internal Color Accent = Color.FromArgb(242, 174, 46); internal event Action<double> Moved; internal Func<double, string> Name_ = f => (f * 100).ToString("0") + "%";
  internal TrimBar() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true); Height = 46; TabStop = true; Cursor = Cursors.SizeWE; AccessibleName = "Part of the clip to keep"; AccessibleRole = AccessibleRole.Slider; }
  internal double From { get { return from; } } internal double To { get { return to; } } internal bool Whole { get { return from <= 0 && to >= 1; } } internal double Least = .01;
  internal void Set(double a, double b) { from = Math.Max(0, Math.Min(1 - Least, a)); to = Math.Min(1, Math.Max(from + Least, b)); Invalidate(); }
  double At(int x) { return Math.Max(0, Math.Min(1, (x - 12) / (double)Math.Max(1, Width - 24))); } int Spot(double f) { return 12 + (int)Math.Round((Width - 24) * f); }
  void Drag(double f) { if (held == 1) from = Math.Max(0, Math.Min(f, to - Least)); else to = Math.Min(1, Math.Max(f, from + Least)); AccessibleDescription = Name_(from) + " to " + Name_(to); Invalidate(); if (Moved != null) Moved(held == 1 ? from : to); }
  protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return; Focus(); double f = At(e.X); held = Math.Abs(f - from) <= Math.Abs(f - to) ? 1 : 2; Capture = true; Drag(f); }
  protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (Capture && e.Button == MouseButtons.Left) Drag(At(e.X)); }
  protected override bool IsInputKey(Keys key) { return key == Keys.Left || key == Keys.Right || base.IsInputKey(key); }
  protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode != Keys.Left && e.KeyCode != Keys.Right) return; if (held == 0) held = 1; Drag((held == 1 ? from : to) + (e.KeyCode == Keys.Left ? -Least : Least)); e.Handled = true; }
  protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); } protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; int a = Spot(from), b = Spot(to), y = 4, tall = 18; using (var back = new SolidBrush(ControlPaint.Light(BackColor, .2f))) g.FillRectangle(back, 12, y, Width - 24, tall); using (var keep = new SolidBrush(Color.FromArgb(120, Accent))) g.FillRectangle(keep, a, y, b - a, tall);
    using (var grip = new SolidBrush(Accent)) foreach (int x in new[] { a, b }) g.FillRectangle(grip, x - 4, y - 3, 8, tall + 6); if (Focused) using (var p = new Pen(ForeColor)) g.DrawRectangle(p, a - 7, 0, b - a + 14, tall + 8);
    TextRenderer.DrawText(g, "Keep " + Name_(from) + " to " + Name_(to), Font, new System.Drawing.Point(8, tall + 9), ForeColor);
  }
}
