// SPDX-License-Identifier: MIT
// How the notebook's tools are laid out: the Companion bar, one row of writing tools, and the Read / Edit / Tasks switch.
// The commands themselves live with their features; this runs last and places them.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

sealed partial class Companion {
  readonly Dictionary<string, ToolStripButton> modeButtons = new Dictionary<string, ToolStripButton>();
  ToolStripDropDownButton textMenu;

  internal void ArrangeTools() {
    // The name, in lettering. It still opens and moves the window.
    brandItem.AutoSize = false;
    brandItem.DisplayStyle = ToolStripItemDisplayStyle.None;
    brandItem.AccessibleName = "Jago Companion";
    brandItem.ToolTipText = "Jago Companion";
    brandItem.Margin = new Padding(0, 0, JagoLook.Px(6), 0);
    using (var g = CreateGraphics()) brandItem.Size = new Size((int)JagoLook.Letters(g, "Companion", JagoLook.Px(21), PointF.Empty, Color.White, Color.White, false) + JagoLook.Px(12), JagoLook.Px(36));
    brandItem.Paint += (s, e) => { var skin = BarSkin(); JagoLook.Letters(e.Graphics, "Companion", JagoLook.Px(21), new PointF(JagoLook.Px(4), (brandItem.Height - JagoLook.Px(17)) / 2f), skin.BarText, skin.Craft); };

    // Colour picking and file previews join the other tools, so the bar holds one row of menus.
    var tools = Menu("Tools");
    foreach (string name in new[] { "Colour picker", "Files" }) foreach (var item in top.Items.Cast<ToolStripItem>().Where(x => x.Text == name).ToArray()) top.Items.Remove(item);
    tools.DropDownItems.Insert(0, new ToolStripMenuItem("Pick a colour from the screen…", null, (s, e) => PickScreenColour()));
    tools.DropDownItems.Insert(1, new ToolStripMenuItem("Preview a file…", null, (s, e) => PickPreviewFile()));
    tools.DropDownItems.Insert(2, new ToolStripSeparator());
    foreach (string name in new[] { "?", "Settings", "Appearance" }) {
      var item = top.Items.Cast<ToolStripItem>().First(x => x.Text == name);
      top.Items.Remove(item);
      item.Alignment = ToolStripItemAlignment.Right;
      if (name == "?") { item.AccessibleName = "Help"; item.ToolTipText = "Help"; }
      top.Items.Add(item);
    }

    // One row of writing tools instead of two. Repeated commands are gone; the rest keep their names.
    var spelling = spellButton;
    viewTools.Items.Clear();
    viewTools.Visible = false;
    var kept = new[] { "Heading", "Bold", "Checklist", "Link", "Attach…", "★" }.Select(name => format.Items.Cast<ToolStripItem>().First(x => x.Text == name)).ToArray();
    var more = format.Items.OfType<ToolStripDropDownButton>().First(x => x.Text == "More");
    format.Items.Clear();
    Mode("Read", "Plain text", "Read the page with headings and tasks drawn");
    Mode("Edit", "Markdown", "Write and edit the page");
    Mode("Tasks", "Task view", "Tick, add and reorder the page's tasks");
    format.Items.Add(new ToolStripSeparator());
    format.Items.AddRange(kept);
    kept[5].ToolTipText = "Add to or remove from Favourites";
    kept[5].AccessibleName = "Favourite";
    Add(format, "Open sticky", () => FloatNote(current)).ToolTipText = "Float this page as its own note";
    textMenu = new ToolStripDropDownButton("Text") { ToolTipText = "Font, size and spelling" };
    textMenu.DropDownItems.Add("Choose font…", null, (s, e) => FontSettings());
    var sizes = new ToolStripMenuItem("Size");
    foreach (float n in new float[] { 9, 10, 11, 12, 14, 16, 18, 22, 28, 36, 48 }) { float value = n; sizes.DropDownItems.Add(n + " pt", null, (s, e) => SetNotebookFont(store.Pref.EditorFont, value)); }
    sizes.DropDownOpening += (s, e) => { foreach (ToolStripMenuItem item in sizes.DropDownItems) item.Checked = item.Text == store.Pref.EditorSize + " pt"; };
    textMenu.DropDownItems.Add(sizes);
    textMenu.DropDownItems.Add("Larger", null, (s, e) => SetNotebookFont(store.Pref.EditorFont, store.Pref.EditorSize + 1));
    textMenu.DropDownItems.Add("Smaller", null, (s, e) => SetNotebookFont(store.Pref.EditorFont, store.Pref.EditorSize - 1));
    textMenu.DropDownItems.Add("Make this line a heading", null, (s, e) => FormatHeading(1));
    textMenu.DropDownItems.Add(new ToolStripSeparator());
    // The spelling menu rebuilds itself each time it opens, so it keeps its own button inside this row.
    format.Items.Add(textMenu);
    format.Items.Add(spelling);
    more.DropDownItems.Insert(0, new ToolStripMenuItem("Find in this page…", null, (s, e) => ShowFind()) { ShortcutKeyDisplayString = "Ctrl F" });
    more.DropDownItems.Insert(1, new ToolStripMenuItem("Preview in browser", null, (s, e) => Guard(Preview)));
    more.DropDownItems.Insert(2, new ToolStripMenuItem("Export…", null, (s, e) => Guard(Export)));
    more.DropDownItems.Insert(3, new ToolStripSeparator());
    more.DropDownItems.Insert(0, new ToolStripMenuItem("Link to a page…", null, (s, e) => Guard(LinkToPage)) { ShortcutKeyDisplayString = "Ctrl K" });
    format.Items.Add(more);
    foreach (var strip in new[] { top, quick, format, memoTools }) { strip.Font = new Font("Segoe UI Semibold", 9.5f); foreach (ToolStripItem item in strip.Items) if (item != brandItem) item.Padding = new Padding(JagoLook.Px(5), JagoLook.Px(3), JagoLook.Px(5), JagoLook.Px(3)); }
    top.Padding = new Padding(JagoLook.Px(8), JagoLook.Px(5), JagoLook.Px(8), JagoLook.Px(5));
    quick.Padding = format.Padding = new Padding(JagoLook.Px(10), JagoLook.Px(4), JagoLook.Px(8), JagoLook.Px(4));
    ShowMode();
    UpdateWritingHeader();
  }
  ToolStripDropDownButton Menu(string name) { return top.Items.OfType<ToolStripDropDownButton>().First(x => x.Text == name); }
  void Mode(string label, string mode, string tip) { var b = Add(format, label, () => noteMode.SelectedItem = mode); b.ToolTipText = tip; b.Overflow = ToolStripItemOverflow.Never; modeButtons[mode] = b; }
  internal void ShowMode() { string mode = typingMode == "Checklist" ? "Task view" : typingMode; foreach (var pair in modeButtons) pair.Value.Checked = pair.Key == mode; }

  // Companion's own colour, unless the chosen appearance brings one.
  internal JagoSkin BarSkin() {
    var skin = JagoSkin.For(store.Pref.Theme);
    if (skin.Name == "Sketchbook") { var plate = JagoPlate.For("companion"); skin.Bar = plate.Bar; skin.Craft = plate.Craft; }
    return skin;
  }
  internal void ColourBar() {
    var skin = BarSkin();
    top.Renderer = new JagoRenderer(skin);
    top.BackColor = skin.Bar;
    top.ForeColor = skin.BarText;
    if (windowSymbols != null) foreach (Control c in new Control[] { windowSymbols }.Concat(windowSymbols.Controls.Cast<Control>())) { c.BackColor = store.Pref.Memo && !IsTabbed ? panel : skin.Bar; c.ForeColor = store.Pref.Memo && !IsTabbed ? ink : skin.BarText; }
    JagoLook.TitleBar(this, skin.Bar, skin.BarText);
  }
}
