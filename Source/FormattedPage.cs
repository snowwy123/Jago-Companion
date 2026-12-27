// SPDX-License-Identifier: MIT
// The page as you read it: headings, ticks, links and pictures instead of Markdown marks.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

sealed class FormattedPage : RichTextBox {
  sealed class Jump { internal int From, To; internal string Page, Address; }

  internal int Insets = 14;
  internal bool SolidGlyphs;
  // For each stretch of shown text, the line of Markdown it came from.
  internal readonly List<Tuple<int, int>> sourceLines = new List<Tuple<int, int>>();
  readonly List<Tuple<int, Font>> runs = new List<Tuple<int, Font>>();
  readonly List<Jump> jumps = new List<Jump>();
  static readonly Regex Marks = new Regex(@"`(?<code>[^`]+)`|\*\*(?<bold>.+?)\*\*|~~(?<gone>.+?)~~|(?<![\w*])\*(?<italic>[^\s*](?:[^*]*[^\s*])?)\*(?![\w*])|(?<![\w_])_(?<italic>[^\s_](?:[^_]*[^\s_])?)_(?![\w_])|\[\[(?<page>[^\[\]\r\n]{1,120})\]\]|(?<picture>!)?\[(?<label>[^\]]*)\]\((?<address>[^)]+)\)");
  static readonly Regex Picture = new Regex(@"^\s*!\[[^\]]*\]\((?<address>[^)]+)\)\s*$");

  internal Action<string> LinkedPage = title => { }, LinkedAddress = address => { };
  internal Func<string, string> PictureFile = address => null;
  internal Func<string[]> PagesBack = () => new string[0];
  internal Color LinkColour = Color.Empty;

  [System.Runtime.InteropServices.DllImport("user32.dll")]
  static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, ref Native.RECT r);

  internal FormattedPage() {
    Dock = DockStyle.Fill;
    ReadOnly = true;
    BorderStyle = BorderStyle.None;
    DetectUrls = false;
    TabStop = true;
  }
  void SetInsets() {
    if (!IsHandleCreated) return;
    var rect = new Native.RECT { Left = Insets, Top = Insets, Right = Math.Max(Insets + 1, ClientSize.Width - Insets), Bottom = Math.Max(Insets + 1, ClientSize.Height - Insets) };
    SendMessage(Handle, 0xB3, IntPtr.Zero, ref rect);
  }
  protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); SetInsets(); }
  protected override void OnResize(EventArgs e) { base.OnResize(e); SetInsets(); }
  internal int SourceLineAt(int at) {
    int line = 0;
    foreach (var entry in sourceLines) { if (entry.Item1 > at) break; line = entry.Item2; }
    return line;
  }
  Font FontAt(int i) {
    Font font = Font;
    int first = 0, last = runs.Count - 1;
    while (first <= last) {
      int mid = (first + last) / 2;
      if (runs[mid].Item1 <= i) { font = runs[mid].Item2; first = mid + 1; } else last = mid - 1;
    }
    return font;
  }
  protected override void WndProc(ref Message m) {
    if (m.Msg == 0xF && SolidGlyphs) SolidText.Blank(this); else base.WndProc(ref m);
    if (m.Msg == 0xF && SolidGlyphs) SolidText.Paint(this, FontAt);
  }
  void ClearRuns() {
    foreach (var run in runs) run.Item2.Dispose();
    runs.Clear();
    jumps.Clear();
    sourceLines.Clear();
  }
  protected override void Dispose(bool disposing) { if (disposing) ClearRuns(); base.Dispose(disposing); }

  internal void AddRun(string text, Font font) { AddRun(text, font, ForeColor); }
  void AddRun(string text, Font font, Color colour) {
    if (text == "") return;
    // Words that look the same go in together, which is much quicker on a long page.
    if (waiting.Length > 0 && (waitingColour != colour || !waitingFont.Equals(font))) Settle();
    if (waiting.Length == 0) { waitingFont = new Font(font, font.Style); waitingColour = colour; settled = TextLength; }
    waiting.Append(text);
  }
  readonly StringBuilder waiting = new StringBuilder();
  Font waitingFont;
  Color waitingColour;
  int settled;
  int End { get { return waiting.Length > 0 ? settled + waiting.Length : TextLength; } }
  void Settle() {
    if (waiting.Length == 0) return;
    SelectionStart = settled;
    SelectionFont = waitingFont;
    SelectionColor = waitingColour;
    runs.Add(Tuple.Create(settled, waitingFont));
    AppendText(waiting.ToString());
    waiting.Clear();
  }
  void AddJump(string label, Font font, string page, string address) {
    int from = End;
    using (var under = new Font(font, font.Style | FontStyle.Underline)) AddRun(label, under, LinkColour.IsEmpty ? ForeColor : LinkColour);
    jumps.Add(new Jump { From = from, To = End, Page = page, Address = address });
  }
  void AddWords(string line, Font font) {
    int at = 0;
    foreach (Match m in Marks.Matches(line)) {
      AddRun(line.Substring(at, m.Index - at), font);
      if (m.Groups["bold"].Success) using (var strong = new Font(font, font.Style | FontStyle.Bold)) AddRun(m.Groups["bold"].Value, strong);
      else if (m.Groups["italic"].Success) using (var lean = new Font(font, font.Style | FontStyle.Italic)) AddRun(m.Groups["italic"].Value, lean);
      else if (m.Groups["gone"].Success) using (var gone = new Font(font, font.Style | FontStyle.Strikeout)) AddRun(m.Groups["gone"].Value, gone);
      else if (m.Groups["code"].Success) using (var typed = new Font("Consolas", font.Size, font.Style)) AddRun(m.Groups["code"].Value, typed);
      else if (m.Groups["page"].Success) AddJump(m.Groups["page"].Value.Trim(), font, m.Groups["page"].Value.Trim(), null);
      else AddJump(m.Groups["label"].Value == "" ? m.Groups["address"].Value : m.Groups["label"].Value, font, null, m.Groups["address"].Value);
      at = m.Index + m.Length;
    }
    AddRun(line.Substring(at), font);
  }

  [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessage")]
  static extern IntPtr SendPlain(IntPtr h, int m, IntPtr w, IntPtr l);
  internal void Render(string source, Font font, Color colour) {
    // Nothing is drawn until the page is complete. Windows shows a hidden box when drawing is turned back on, so hidden ones are left alone.
    bool still = Visible && IsHandleCreated;
    if (still) SendPlain(Handle, 0xB, IntPtr.Zero, IntPtr.Zero);
    try { Write(source, font, colour); } finally { if (still) SendPlain(Handle, 0xB, new IntPtr(1), IntPtr.Zero); }
    Invalidate();
  }
  void Write(string source, Font font, Color colour) {
    waiting.Clear();
    ClearRuns();
    Font = font;
    ForeColor = colour;
    Clear();
    int sourceLine = -1;
    bool code = false;
    foreach (string raw in source.Replace("\r", "").Split('\n')) {
      sourceLine++;
      if (raw.StartsWith("```")) { code = !code; continue; }
      sourceLines.Add(Tuple.Create(End, sourceLine));
      string line = raw;
      int level = 0; bool quote = false;
      if (!code) {
        var picture = Picture.Match(line);
        if (picture.Success && AddPicture(picture.Groups["address"].Value)) { AddRun("\n", font); continue; }
        var heading = Regex.Match(line, @"^(#{1,6})\s+(.*)$");
        if (heading.Success) { level = heading.Groups[1].Length; line = heading.Groups[2].Value; }
        var task = Regex.Match(line, @"^\s*- \[([ xX])\] (.*)$");
        if (task.Success) line = (task.Groups[1].Value == " " ? "☐ " : "☑  ") + TaskDates.Friendly(task.Groups[2].Value, DateTime.Today);
        else if (Regex.IsMatch(line, @"^\s*([-*_])(\s*\1){2,}\s*$")) line = new string('─', 24);
        else if (Regex.IsMatch(line, @"^\s*>")) { quote = true; line = Regex.Replace(line, @"^\s*(>\s?)+", ""); }
        else line = Regex.Replace(line, @"^(\s*)[-*+] ", m => m.Groups[1].Length > 1 ? new string(' ', m.Groups[1].Length * 2) + "◦ " : "• ");
      }
      using (var baseFont = new Font(code ? "Consolas" : font.FontFamily.Name, level > 0 ? font.Size + Math.Max(2, 10 - level * 2) : font.Size, level > 0 ? FontStyle.Bold : quote ? font.Style | FontStyle.Italic : font.Style)) {
        if (quote) AddRun("│   ", font);
        if (code) AddRun(line, baseFont);
        else AddWords(line, baseFont);
        AddRun("\n", baseFont);
      }
    }
    var back = PagesBack();
    if (back.Length > 0) {
      AddRun("\nLinked from  ", font);
      for (int i = 0; i < back.Length; i++) {
        if (i > 0) AddRun(",  ", font);
        AddJump(back[i], font, back[i], null);
      }
      AddRun("\n", font);
    }
    Settle();
    Select(0, 0);
  }

  // The Windows text box takes pictures as a small drawing (WMF) that holds the pixels.
  [System.Runtime.InteropServices.DllImport("gdiplus.dll")]
  static extern uint GdipEmfToWmfBits(IntPtr emf, uint size, byte[] buffer, int mode, int flags);
  [System.Runtime.InteropServices.DllImport("gdi32.dll")]
  static extern bool DeleteEnhMetaFile(IntPtr emf);
  static byte[] WindowsPicture(Bitmap picture) {
    using (var bytes = new MemoryStream())
    using (var screen = Graphics.FromHwnd(IntPtr.Zero)) {
      IntPtr dc = screen.GetHdc();
      try {
        using (var drawing = new Metafile(bytes, dc, new Rectangle(0, 0, picture.Width, picture.Height), MetafileFrameUnit.Pixel, EmfType.EmfOnly)) {
          using (var g = Graphics.FromImage(drawing)) g.DrawImage(picture, new Rectangle(0, 0, picture.Width, picture.Height));
          IntPtr emf = drawing.GetHenhmetafile();
          try {
            uint size = GdipEmfToWmfBits(emf, 0, null, 8, 0);
            var made = new byte[size];
            GdipEmfToWmfBits(emf, size, made, 8, 0);
            return made;
          } finally { DeleteEnhMetaFile(emf); }
        }
      } finally { screen.ReleaseHdc(dc); }
    }
  }

  // A picture on a line of its own is shown there, no wider than the page.
  bool AddPicture(string address) {
    string file = PictureFile(address);
    if (file == null || SolidGlyphs) return false;
    Settle();
    try {
      using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
      using (var image = Image.FromStream(stream, false, false)) {
        double room = Math.Max(120, Math.Min(ClientSize.Width - Insets * 2 - 24, 900)), s = Math.Min(1, Math.Min(room / image.Width, 420.0 / image.Height));
        int w = Math.Max(1, (int)(image.Width * s)), h = Math.Max(1, (int)(image.Height * s));
        using (var small = new Bitmap(w, h, PixelFormat.Format24bppRgb)) {
          using (var g = Graphics.FromImage(small)) {
            g.Clear(BackColor);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(image, 0, 0, w, h);
          }
          var rtf = new StringBuilder(@"{\rtf1{\pict\wmetafile8\picw" + w * 2540 / 96 + @"\pich" + h * 2540 / 96 + @"\picwgoal" + w * 1440 / 96 + @"\pichgoal" + h * 1440 / 96 + " ");
          foreach (byte b in WindowsPicture(small)) rtf.Append(b.ToString("x2"));
          int from = TextLength;
          Select(from, 0);
          ReadOnly = false;
          SelectedRtf = rtf.Append("}}").ToString();
          ReadOnly = true;
          if (TextLength == from) return false;
          jumps.Add(new Jump { From = from, To = TextLength, Address = address });
          return true;
        }
      }
    } catch (Exception e) {
      ReadOnly = true;
      if (e is IOException || e is ArgumentException || e is UnauthorizedAccessException || e is OutOfMemoryException || e is System.Runtime.InteropServices.ExternalException) return false;
      throw;
    }
  }

  Jump JumpAt(Point p) {
    if (jumps.Count == 0 || TextLength == 0) return null;
    int i = GetCharIndexFromPosition(p);
    var found = jumps.FirstOrDefault(j => i >= j.From && i < j.To);
    if (found == null) return null;
    // The nearest letter is returned even from empty space, so check the pointer is really on it.
    var start = GetPositionFromCharIndex(i);
    if (p.Y < start.Y || found.Address != null && found.To - found.From == 1) return p.Y < start.Y ? null : found;
    using (var g = CreateGraphics()) {
      var size = TextRenderer.MeasureText(g, "W", FontAt(i));
      return p.Y <= start.Y + size.Height && p.X <= start.X + size.Width ? found : null;
    }
  }
  internal bool Follow(int at) {
    var jump = jumps.FirstOrDefault(j => at >= j.From && at < j.To);
    if (jump == null) return false;
    if (jump.Page != null) LinkedPage(jump.Page);
    else LinkedAddress(jump.Address);
    return true;
  }
  protected override void OnMouseMove(MouseEventArgs e) {
    base.OnMouseMove(e);
    var wanted = JumpAt(e.Location) != null ? Cursors.Hand : Cursors.IBeam;
    if (Cursor != wanted) Cursor = wanted;
  }
  protected override void OnMouseUp(MouseEventArgs e) {
    base.OnMouseUp(e);
    if (e.Button != MouseButtons.Left || SelectionLength > 1) return;
    var jump = JumpAt(e.Location);
    if (jump != null) Follow(jump.From);
  }
}

sealed partial class Companion {
  internal readonly FormattedPage formattedPage = new FormattedPage();
  // Opening a page sets its mode and then shows it. The mode would draw the page a first time for nothing.
  bool holdPage;
  internal void UpdatePageView() {
    if (holdPage) return;
    if (formattedPage.Parent == null) page.Controls.Add(formattedPage);
    bool marked = Regex.IsMatch(editor.Text, @"(?m)^(#{1,6}\s|\s*- \[|\s*- |```|>)|\*\*.+?\*\*|\[\[.+?\]\]|\[[^\]]*\]\([^)]+\)");
    bool show = view != "Tasks" && typingMode == "Plain text" && marked;
    formattedPage.Visible = show;
    editor.Visible = view != "Tasks" && !show;
    if (!show) return;
    formattedPage.SolidGlyphs = !TransparencyKey.IsEmpty;
    formattedPage.BackColor = TransparencyKey.IsEmpty ? panel : TransparencyKey;
    formattedPage.LinkColour = accent;
    formattedPage.Render(editor.Text, editor.Font, ink);
    formattedPage.BringToFront();
  }
  // Where a link inside a page points on this computer. Only files inside the Companion home count.
  internal string LinkedFile(string address, string page) {
    if (Regex.IsMatch(address, "^[a-z][a-z0-9+.-]+:", RegexOptions.IgnoreCase)) return null;
    try {
      string file = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(page), Uri.UnescapeDataString(address).Replace('/', Path.DirectorySeparatorChar)));
      return file.StartsWith(Path.GetFullPath(store.Home).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) && File.Exists(file) ? file : null;
    } catch (Exception e) {
      if (e is ArgumentException || e is NotSupportedException || e is PathTooLongException || e is UriFormatException) return null;
      throw;
    }
  }
  internal void FollowAddress(string address, string page) {
    if (Regex.IsMatch(address, "^(https?://|mailto:)", RegexOptions.IgnoreCase) && Uri.IsWellFormedUriString(address, UriKind.Absolute)) { Open(address); return; }
    string file = LinkedFile(address, page);
    if (file == null) Tell("That file is not in your Companion home any more.");
    else if (new[] { ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".mp4", ".pdf", ".txt", ".md", ".mp3", ".wav" }.Contains(Path.GetExtension(file).ToLowerInvariant())) Open(file);
    else Reveal(file);
  }
}
