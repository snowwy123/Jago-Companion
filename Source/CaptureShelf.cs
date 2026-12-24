// SPDX-License-Identifier: MIT
// Your captures, as pictures. Thumbnails are made in the background, newest first.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed partial class Companion {
  static readonly string[] CaptureKinds = { ".png", ".jpg", ".jpeg", ".mp4" };
  static bool IsVideo(string file) { return Path.GetExtension(file).Equals(".mp4", StringComparison.OrdinalIgnoreCase); }

  internal static Bitmap CaptureThumb(string file, Size size, Color back, Color ink) {
    var made = new Bitmap(size.Width, size.Height);
    using (var g = Graphics.FromImage(made)) {
      g.Clear(back);
      g.SmoothingMode = SmoothingMode.AntiAlias;
      g.InterpolationMode = InterpolationMode.HighQualityBicubic;
      g.PixelOffsetMode = PixelOffsetMode.HighQuality;
      bool drawn = false;
      if (!IsVideo(file)) {
        try {
          using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
          using (var image = Image.FromStream(stream, false, false)) {
            float s = Math.Min(1f, Math.Min((float)size.Width / image.Width, (float)size.Height / image.Height));
            float w = Math.Max(1, image.Width * s), h = Math.Max(1, image.Height * s);
            g.DrawImage(image, (size.Width - w) / 2, (size.Height - h) / 2, w, h);
            drawn = true;
          }
        } catch { }
      }
      if (!drawn) {
        using (var b = new SolidBrush(ink)) {
          float r = size.Height * .17f, x = size.Width / 2f, y = size.Height / 2f;
          if (IsVideo(file)) g.FillPolygon(b, new[] { new PointF(x - r * .8f, y - r), new PointF(x + r, y), new PointF(x - r * .8f, y + r) });
          else g.FillRectangle(b, x - r, y - 1, r * 2, 2);
        }
      }
    }
    return made;
  }

  internal void CaptureShelf() { using (var f = CaptureShelfWindow()) f.ShowDialog(this); }

  internal Form CaptureShelfWindow() {
    var f = Dialog("Your captures", 900, 640);
    var skin = JagoSkin.For(store.Pref.Theme);
    var size = new Size(JagoLook.Px(176), JagoLook.Px(112));
    var pictures = new ImageList { ImageSize = size, ColorDepth = ColorDepth.Depth32Bit };
    using (var blank = new Bitmap(size.Width, size.Height)) {
      using (var g = Graphics.FromImage(blank)) g.Clear(skin.Well);
      pictures.Images.Add(blank);
      // Until the list has its own copy it still needs this one, so make that copy before letting go.
      if (pictures.Handle == IntPtr.Zero) throw new InvalidOperationException("Could not make the picture list.");
    }
    var list = new ListView { Dock = DockStyle.Fill, View = View.LargeIcon, LargeImageList = pictures, MultiSelect = true, HideSelection = false, BorderStyle = BorderStyle.None, ShowItemToolTips = true, AccessibleName = "Captures" };
    var count = new Label { Dock = DockStyle.Top, AutoSize = false, Height = JagoLook.Px(30), TextAlign = ContentAlignment.MiddleLeft };
    var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 10, 0, 0) };
    Func<string[]> picked = () => list.SelectedItems.Cast<ListViewItem>().Select(x => (string)x.Tag).ToArray();
    bool closed = false;
    Action fill = () => {
      list.BeginUpdate();
      list.Items.Clear();
      var found = SafeFiles(CaptureRoot, "*", 0).Where(x => CaptureKinds.Contains(Path.GetExtension(x).ToLowerInvariant())).OrderByDescending(File.GetLastWriteTimeUtc).Take(500).ToArray();
      foreach (string file in found) {
        var when = File.GetLastWriteTime(file);
        list.Items.Add(new ListViewItem(TaskDates.Say(when, DateTime.Today) + ", " + when.ToString("HH:mm"), 0) { Tag = file, ToolTipText = Path.GetFileName(file) });
      }
      list.EndUpdate();
      count.Text = found.Length == 0 ? "Nothing captured yet. Capture a region, window or screen and it appears here." : found.Length + (found.Length == 1 ? " capture" : " captures") + " · double-click to edit, or drag into another app";
      var items = list.Items.Cast<ListViewItem>().Select(x => Tuple.Create(x, (string)x.Tag)).ToArray();
      Task.Factory.StartNew(() => {
        foreach (var item in items) {
          if (closed) return;
          var thumb = CaptureThumb(item.Item2, size, skin.Well, skin.Quiet);
          var target = item.Item1;
          try {
            list.BeginInvoke((Action)(() => {
              if (!closed && target.ListView != null) { pictures.Images.Add(thumb); target.ImageIndex = pictures.Images.Count - 1; }
              thumb.Dispose();
            }));
          } catch (InvalidOperationException) { thumb.Dispose(); return; }
        }
      });
    };
    Action open = () => {
      string file = picked().FirstOrDefault();
      if (file == null) return;
      if (IsVideo(file)) Open(file);
      else using (var image = new Bitmap(file)) using (var edit = new CaptureEditor(image, this)) edit.ShowDialog(f);
    };
    var needing = new List<Button>();
    Action<string, bool, Action> add = (label, needsPick, action) => {
      var b = new JagoButton { Text = label, AutoSize = true, Enabled = !needsPick };
      if (needsPick) needing.Add(b);
      b.Click += (s, e) => Guard(action);
      row.Controls.Add(b);
    };
    add("Add to this page", true, () => {
      var files = picked();
      if (files.Length == 0) return;
      EnsureNote();
      foreach (string file in files) editor.AppendText("\n" + store.AttachmentLink(current, CaptureAttachment(file)) + "\n");
      SaveNow();
      f.Close();
      SetView("Notes");
    });
    add("Edit / play", true, open);
    add("Copy", true, () => {
      var files = picked();
      if (files.Length == 0) return;
      var data = new DataObject(DataFormats.FileDrop, files);
      if (files.Length == 1 && !IsVideo(files[0])) data.SetImage(new Bitmap(files[0]));
      Clipboard.SetDataObject(data, true);
      Tell(files.Length == 1 ? "Capture copied" : files.Length + " captures copied");
    });
    add("Show in folder", true, () => { string file = picked().FirstOrDefault(); if (file != null) Reveal(file); });
    add("Open captures folder", false, () => Open(CaptureRoot));
    add("Open in Library", false, () => OpenCapturesLibrary());
    add("Copy folder for Library", false, () => Clipboard.SetText(CaptureRoot));
    list.SelectedIndexChanged += (s, e) => { foreach (var b in needing) b.Enabled = list.SelectedItems.Count > 0; };
    list.DoubleClick += (s, e) => Guard(open);
    list.KeyDown += (s, e) => {
      if (e.KeyCode == Keys.Enter) { Guard(open); e.Handled = true; }
      if (e.Control && e.KeyCode == Keys.A) foreach (ListViewItem item in list.Items) item.Selected = true;
    };
    list.ItemDrag += (s, e) => { if (picked().Length > 0) list.DoDragDrop(new DataObject(DataFormats.FileDrop, picked()), DragDropEffects.Copy); };
    f.FormClosed += (s, e) => closed = true;
    f.Disposed += (s, e) => pictures.Dispose();
    f.Controls.Add(list);
    f.Controls.Add(count);
    f.Controls.Add(row);
    ThemeControls(f);
    list.BackColor = skin.Panel;
    list.ForeColor = skin.Text;
    f.Shown += (s, e) => fill();
    return f;
  }
}
