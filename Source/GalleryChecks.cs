// SPDX-License-Identifier: MIT
// Photographs every window, dialog and menu for looking over by eye. Test runs only: set JAGO_COMPANION_GALLERY=1.
using System; using System.IO; using System.Linq; using System.Drawing; using System.Windows.Forms; using System.Collections.Generic; using System.Threading.Tasks;

sealed partial class Companion {
  [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PrintWindow(IntPtr window, IntPtr target, uint flags);
  internal async void RunGallery() {
    var seen = new List<string>(); string folder = Path.Combine(Program.Test, "Gallery"); Directory.CreateDirectory(folder);
    Action<Control, string> photo = (c, name) => { if (c.Width < 2 || c.Height < 2) return; using (var b = new Bitmap(c.Width, c.Height)) { c.Update(); if (c is ToolStripDropDown) c.DrawToBitmap(b, new Rectangle(Point.Empty, c.Size)); else using (var g = Graphics.FromImage(b)) { var hdc = g.GetHdc(); PrintWindow(c.Handle, hdc, 2); g.ReleaseHdc(hdc); } b.Save(Path.Combine(folder, name + ".png")); } seen.Add(name); };
    try {
      NewNote("Studio week", "# Studio week\n\nPoster proofs go out on **Thursday**.\n\n- [ ] Send the proofs @today\n- [x] Book the printer\n- [ ] Choose a cover paper\n\n- Paper: *uncoated*, `120 gsm`\n  - ~~gloss~~ no\n\n---\n\n> Keep the paper warm.\n\nInk: teal and coral.\nTrim: A2.\nQuantity: 200.\nFold: none.\n");
      foreach (string theme in (Environment.GetEnvironmentVariable("JAGO_COMPANION_GALLERY_THEMES") ?? "Sketchbook,Charcoal").Split(',')) {
        ApplyTheme(theme); await Task.Delay(120);
        foreach (string view in new[] { "Notes", "Tasks" }) { SetView(view); await Task.Delay(150); photo(this, theme + "-main-" + view); }
        foreach (var strip in All(this).OfType<ToolStrip>().Where(x => x.Visible)) foreach (var drop in strip.Items.OfType<ToolStripDropDownButton>().Where(x => x.Visible && x.HasDropDownItems)) { drop.ShowDropDown(); await Task.Delay(60); photo(drop.DropDown, theme + "-menu-" + Clean(drop.Text)); drop.HideDropDown(); }
        photoMenu(tray == null ? null : tray.ContextMenuStrip, theme + "-menu-tray", photo);
        var opens = new Dictionary<string, Action> {
          { "settings-general", () => Settings("General") }, { "settings-notes", () => Settings("Notes") }, { "settings-capture", () => Settings("Capture") }, { "settings-shortcuts", () => Settings("Shortcuts") }, { "settings-files", () => Settings("Files") }, { "message", () => Say(this, "Open captures", "This Library version opens captures as a separate collection. Open the collection?", "Open", true) }, { "help", Help }, { "templates", Templates }, { "appearance", LiveAppearance }, { "font", FontSettings }, { "capture-button", WidgetAppearance },
          { "floating-notes", FloatingNotes }, { "floating-look", FloatingAppearance }, { "delete-page", () => ConfirmDelete("Studio week") }, { "capture-centre", CaptureHome },
          { "capture-shelf", CaptureShelf }, { "colour", () => PickColour(this, Color.FromArgb(205, 83, 47)) }, { "screen-colour", () => ShowPickedColour(Color.FromArgb(47, 139, 127)) }, { "signature", SignatureBuilder },
          { "ask", () => Ask("Save reusable template", "Template name", "Studio week") }, { "link-page", LinkToPage }, { "window-picker", () => PickWindow() }, { "today", ShowToday }, { "preview", Preview }, { "find", ShowFind } };
        using (var designer = new SignatureDesigner(this)) { designer.Show(); await Task.Delay(1500); photo(designer, theme + "-signature-live"); designer.Close(); }
        foreach (var o in opens) await Photograph(theme + "-" + o.Key, o.Value, photo);
        SetView("Notes"); FloatNote(current); await Task.Delay(200); var memo = memos.Last(); photo(memo, theme + "-sticky"); memo.TopMost = true; memo.UpdateScrollChrome(true); memo.readingScroll.Go(70); await Task.Delay(300); if (memo.readingScroll.Most > 0 && memo.readingScroll.At == 0) throw new Exception("The slim scroll bar does not move the sticky"); using (var live = new Bitmap(memo.Width, memo.Height)) { using (var g = Graphics.FromImage(live)) g.CopyFromScreen(memo.Location, Point.Empty, memo.Size); live.Save(Path.Combine(folder, theme + "-sticky-live.png")); } photoMenu(memo.caption.ContextMenuStrip, theme + "-menu-sticky", photo);
        await Photograph(theme + "-sticky-look", () => memo.Appearance(), photo); memo.Close();
        using (var picture = new Bitmap(520, 320)) {
          using (var g = Graphics.FromImage(picture)) { g.Clear(Color.FromArgb(245, 236, 216)); g.FillEllipse(Brushes.Teal, 60, 40, 180, 180); g.FillRectangle(Brushes.Coral, 260, 110, 190, 140); }
          string file = Path.Combine(Program.Test, "sample.png"); picture.Save(file);
          foreach (var pair in new Dictionary<string, Func<Form>> { { "capture-editor", () => new CaptureEditor(picture, this) }, { "capture-receipt", () => new CaptureReceipt(this, file) }, { "capture-countdown", () => new CaptureCountdown() }, { "image-pin", () => new ImagePin(picture, this) }, { "image-text", () => new ImageTextWindow(picture, this) }, { "scroll-sign", () => new ScrollSign(new Rectangle(200, 200, 500, 300)) } })
            using (var f = pair.Value()) { f.Show(); await Task.Delay(300); photo(f, theme + "-" + pair.Key); foreach (var strip in All(f).OfType<ToolStrip>()) foreach (var drop in strip.Items.OfType<ToolStripDropDownButton>().Where(x => x.HasDropDownItems)) { drop.ShowDropDown(); await Task.Delay(40); photo(drop.DropDown, theme + "-" + pair.Key + "-menu-" + Clean(drop.Text)); drop.HideDropDown(); } f.Close(); }
        }
      }
      File.WriteAllText(Path.Combine(Program.Test, "result.json"), "{\"ok\":true,\"photographs\":" + seen.Count + "}");
    } catch (Exception e) { File.WriteAllText(Path.Combine(Program.Test, "result.json"), Store.Json.Serialize(new { ok = false, error = e.ToString(), last = seen.LastOrDefault() })); }
    Environment.Exit(0);
  }
  static string Clean(string s) { return new string((s ?? "").Where(char.IsLetterOrDigit).ToArray()); }
  static IEnumerable<Control> All(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (var y in All(x)) yield return y; } }
  static void photoMenu(ContextMenuStrip menu, string name, Action<Control, string> photo) { if (menu == null) return; menu.Show(new Point(60, 60)); Application.DoEvents(); photo(menu, name); menu.Close(); }
  async Task Photograph(string name, Action open, Action<Control, string> photo) {
    var before = Application.OpenForms.Cast<Form>().ToList(); var done = false;
    using (var timer = new System.Windows.Forms.Timer { Interval = 260 }) {
      timer.Tick += (s, e) => {
        var fresh = Application.OpenForms.Cast<Form>().Where(f => !before.Contains(f) && f.Visible).ToList(); if (fresh.Count == 0) return; timer.Stop();
        foreach (var f in fresh) {
          photo(f, name); var roll = All(f).OfType<ScrollableControl>().FirstOrDefault(x => x.AutoScroll && x.VerticalScroll.Visible);
          if (roll != null) for (int page = 1, y = roll.ClientSize.Height; y < roll.DisplayRectangle.Height && page < 9; page++, y += roll.ClientSize.Height) { roll.AutoScrollPosition = new Point(0, y); f.Update(); photo(f, name + "-" + (page + 1)); }
          f.DialogResult = DialogResult.Cancel; f.Close();
        }
        done = true;
      };
      timer.Start(); open(); for (int i = 0; i < 12 && !done; i++) await Task.Delay(60); timer.Stop();
    }
  }
}
