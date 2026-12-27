// SPDX-License-Identifier: MIT
// The Today window, and the drawn list inside it.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

sealed class TodayWindow : Form {
  readonly Companion owner;
  internal readonly TodayList list;
  internal readonly TextBox entry = new TextBox { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 11), AccessibleName = "New task" };
  readonly Label summary = new Label { Dock = DockStyle.Top, Height = JagoLook.Px(44), Font = new Font("Segoe UI Semibold", 15), TextAlign = ContentAlignment.MiddleLeft };
  readonly Panel row = new Panel { Dock = DockStyle.Bottom, Height = JagoLook.Px(46), Padding = new Padding(0, JagoLook.Px(10), 0, 0) };

  internal TodayWindow(Companion parent) {
    owner = parent;
    Text = "Today · Jago Companion";
    Icon = parent.Icon;
    Font = new Font("Segoe UI", 10);
    Size = new Size(JagoLook.Px(460), JagoLook.Px(600));
    MinimumSize = new Size(JagoLook.Px(320), JagoLook.Px(340));
    Padding = new Padding(JagoLook.Px(18), JagoLook.Px(10), JagoLook.Px(18), JagoLook.Px(16));
    KeyPreview = true;
    StartPosition = FormStartPosition.Manual;
    var area = Screen.FromControl(parent).WorkingArea;
    Location = new Point(Math.Max(area.Left, Math.Min(area.Right - Width, parent.Right - Width - JagoLook.Px(24))), Math.Max(area.Top, Math.Min(area.Bottom - Height, parent.Top + JagoLook.Px(60))));
    list = new TodayList(this) { Dock = DockStyle.Fill, AccessibleName = "Open tasks" };
    var add = new JagoButton { Text = "Add", Dock = DockStyle.Right, Width = JagoLook.Px(70), Tag = "go" };
    Action put = () => {
      if (entry.Text.Trim() == "") return;
      owner.Guard(() => { if (owner.AddOpenTask(entry.Text)) entry.Clear(); });
      entry.Focus();
    };
    add.Click += (s, e) => put();
    entry.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; put(); } };
    row.Controls.Add(entry);
    row.Controls.Add(new Panel { Dock = DockStyle.Right, Width = JagoLook.Px(8) });
    row.Controls.Add(add);
    Controls.Add(list);
    Controls.Add(summary);
    Controls.Add(row);
    Native.Cue(entry, "Add a task, like: call Sam friday");
    KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
    Shown += (s, e) => entry.Focus();
    Colour();
  }
  internal void Colour() {
    CompanionPalette.Apply(this, owner.store.Pref.Theme);
    list.Skin = JagoSkin.For(owner.store.Pref.Theme);
    list.BackColor = list.Skin.Panel;
    list.Invalidate();
  }
  internal void Fill() {
    var tasks = owner.OpenTasks();
    var today = DateTime.Today;
    int due = tasks.Count(t => t.Due != null && t.Due.Value <= today);
    summary.Text = tasks.Count == 0 ? "All clear" : due == 0 ? "Nothing due today" : due == 1 ? "One thing to do" : due + " things to do";
    list.Fill(tasks, today);
  }
  internal void Finish(OpenTask t) { owner.Guard(() => { if (!owner.FinishTask(t)) Fill(); }); }
  internal void OpenPage(OpenTask t) {
    owner.Guard(() => {
      owner.ShowWindow();
      var page = owner.store.Notes.FirstOrDefault(n => n.Path == t.Page.Path);
      if (page == null) return;
      owner.SelectNote(page);
      owner.SetView("Notes");
    });
  }
  internal ContextMenuStrip MenuFor(OpenTask t) {
    var menu = new ContextMenuStrip();
    var today = DateTime.Today;
    int toMonday = (8 - (int)today.DayOfWeek) % 7;
    Action<string, Action> item = (label, action) => menu.Items.Add(label, null, (s, e) => owner.Guard(action));
    item("Open “" + (t.Page.Title.Length > 40 ? t.Page.Title.Substring(0, 39) + "…" : t.Page.Title) + "”", () => OpenPage(t));
    menu.Items.Add(new ToolStripSeparator());
    item("Today", () => owner.DateTask(t, today, t.Repeat));
    item("Tomorrow", () => owner.DateTask(t, today.AddDays(1), t.Repeat));
    item("Next Monday", () => owner.DateTask(t, today.AddDays(toMonday == 0 ? 7 : toMonday), t.Repeat));
    item("Choose a day…", () => { var day = Pick(t.Due ?? today); if (day != null) owner.DateTask(t, day, t.Repeat); });
    if (t.Due != null) item("No date", () => owner.DateTask(t, null, ""));
    var again = new ToolStripMenuItem("Repeat");
    foreach (string unit in new[] { "", "day", "week", "month", "year" }) {
      string each = unit;
      again.DropDownItems.Add(new ToolStripMenuItem(each == "" ? "Never" : "Every " + each, null, (s, e) => owner.Guard(() => owner.DateTask(t, t.Due ?? (each == "" ? (DateTime?)null : today), each))) { Checked = each == t.Repeat });
    }
    menu.Items.Add(again);
    menu.Items.Add(new ToolStripSeparator());
    item("Delete task", () => owner.ChangeTask(t, line => null));
    CompanionPalette.Apply(menu, owner.store.Pref.Theme);
    return menu;
  }
  DateTime? Pick(DateTime from) {
    using (var f = owner.Dialog("Choose a day", 320, 330)) {
      var month = new MonthCalendar { MaxSelectionCount = 1, Dock = DockStyle.Top };
      month.SetDate(from);
      var ok = new JagoButton { Text = "Use this day", Dock = DockStyle.Bottom, Height = JagoLook.Px(36), Tag = "go", DialogResult = DialogResult.OK };
      f.Controls.Add(month);
      f.Controls.Add(ok);
      f.AcceptButton = ok;
      owner.ThemeControls(f);
      return f.ShowDialog(this) == DialogResult.OK ? month.SelectionStart.Date : (DateTime?)null;
    }
  }
}

// Drawn rows: a round tick, the task, and underneath it its day and page.
sealed class TodayList : ListBox {
  readonly TodayWindow window;
  internal JagoSkin Skin = JagoSkin.For("Sketchbook");
  const string Nothing = "Tasks from every page gather here. Add one below, or make a checklist in any page.";
  // The rows are drawn through a buffer, so text has to follow its offset.
  const TextFormatFlags Words = TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsTranslateTransform;
  DateTime today;
  int hover = -1;
  bool overTick;

  internal TodayList(TodayWindow owner) {
    window = owner;
    DrawMode = DrawMode.OwnerDrawVariable;
    BorderStyle = BorderStyle.None;
    IntegralHeight = false;
  }
  // What the rows were made from. Saving a page often changes no task, and then only a redraw is needed.
  List<OpenTask> shown;
  int shownWide;
  readonly Dictionary<string, int> heights = new Dictionary<string, int>();
  static bool Same(OpenTask a, OpenTask b) { return ReferenceEquals(a, b) || a.Page == b.Page && a.Line == b.Line && a.Text == b.Text; }
  internal void Fill(List<OpenTask> tasks, DateTime day) {
    if (shown != null && today == day && shownWide == ClientSize.Width && shown.Count == tasks.Count && shown.Zip(tasks, Same).All(x => x)) { Invalidate(); return; }
    if (shownWide != ClientSize.Width || heights.Count > 20000) heights.Clear();
    shown = tasks;
    shownWide = ClientSize.Width;
    today = day;
    int top = TopIndex, chosen = SelectedIndex;
    string last = null;
    BeginUpdate();
    Items.Clear();
    foreach (var t in tasks) {
      string group = t.Due == null ? "No date" : t.Due.Value < day ? "Overdue" : t.Due.Value == day ? "Today" : t.Due.Value <= day.AddDays(7) ? "This week" : "Later";
      if (group != last) { Items.Add(group); last = group; }
      Items.Add(t);
    }
    if (tasks.Count == 0) Items.Add(Nothing);
    EndUpdate();
    TopIndex = Math.Max(0, Math.Min(top, Items.Count - 1));
    if (chosen >= 0) SelectedIndex = Math.Min(chosen, Items.Count - 1);
  }
  static Font Body() { return new Font("Segoe UI", 10.5f); }
  static Rectangle Tick(Rectangle r) { int d = JagoLook.Px(19); return new Rectangle(r.X + JagoLook.Px(6), r.Y + JagoLook.Px(6), d, d); }
  static int TickEdge { get { return JagoLook.Px(34); } }
  Color Late { get { return Skin.Panel.GetBrightness() > .5f ? Color.FromArgb(176, 48, 28) : Color.FromArgb(255, 150, 124); } }

  protected override void OnMeasureItem(MeasureItemEventArgs e) {
    base.OnMeasureItem(e);
    if (e.Index < 0 || e.Index >= Items.Count) return;
    var t = Items[e.Index] as OpenTask;
    if (t == null) { e.ItemHeight = JagoLook.Px((string)Items[e.Index] == Nothing ? 70 : 34); return; }
    int known;
    if (shownWide == ClientSize.Width && heights.TryGetValue(t.Text, out known)) { e.ItemHeight = known; return; }
    using (var font = Body()) {
      var words = TextRenderer.MeasureText(e.Graphics, TaskDates.Plain(t.Text), font, new Size(Math.Max(60, ClientSize.Width - JagoLook.Px(44)), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
      e.ItemHeight = Math.Min(250, words.Height + JagoLook.Px(30));
      if (shownWide == ClientSize.Width) heights[t.Text] = e.ItemHeight;
    }
  }
  protected override void OnResize(EventArgs e) {
    base.OnResize(e);
    var keep = Items.OfType<OpenTask>().ToList();
    if (keep.Count > 0) Fill(keep, today);
  }
  protected override void OnDrawItem(DrawItemEventArgs e) {
    if (e.Index < 0 || e.Index >= Items.Count) return;
    var r = e.Bounds;
    var t = Items[e.Index] as OpenTask;
    bool selected = t != null && (e.State & DrawItemState.Selected) != 0;
    using (var buffer = BufferedGraphicsManager.Current.Allocate(e.Graphics, r)) {
      var g = buffer.Graphics;
      using (var b = new SolidBrush(selected || hover == e.Index && t != null ? JagoLook.Mix(Skin.Panel, Skin.Text, .06f) : Skin.Panel)) g.FillRectangle(b, r);
      if (t == null) DrawWords(g, r, (string)Items[e.Index]);
      else DrawTask(g, r, t, hover == e.Index && overTick);
      if (selected && Focused) using (var p = new Pen(Skin.Pick, JagoLook.Px(2))) g.DrawRectangle(p, r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3);
      buffer.Render();
    }
  }
  void DrawWords(Graphics g, Rectangle r, string words) {
    if (words == Nothing) using (var f = Body()) TextRenderer.DrawText(g, words, f, r, Skin.Quiet, TextFormatFlags.WordBreak | Words);
    else using (var f = new Font("Segoe UI Semibold", 10)) TextRenderer.DrawText(g, words, f, new Rectangle(r.X, r.Y, r.Width, r.Height - JagoLook.Px(4)), words == "Overdue" ? Late : Skin.Quiet, TextFormatFlags.Bottom | Words);
  }
  void DrawTask(Graphics g, Rectangle r, OpenTask t, bool ticking) {
    g.SmoothingMode = SmoothingMode.AntiAlias;
    var box = Tick(r);
    using (var p = new Pen(Skin.Text, JagoLook.Px(15) / 10f)) g.DrawEllipse(p, box);
    if (ticking) using (var p = new Pen(Skin.Text, JagoLook.Px(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
      g.DrawLines(p, new[] { new PointF(box.X + box.Width * .27f, box.Y + box.Height * .52f), new PointF(box.X + box.Width * .44f, box.Y + box.Height * .69f), new PointF(box.X + box.Width * .74f, box.Y + box.Height * .34f) });
    int x = r.X + JagoLook.Px(36), w = r.Width - JagoLook.Px(40);
    using (var f = Body()) TextRenderer.DrawText(g, TaskDates.Plain(t.Text), f, new Rectangle(x, r.Y + JagoLook.Px(5), w, r.Height - JagoLook.Px(26)), Skin.Text, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | Words);
    using (var f = new Font("Segoe UI", 9)) {
      var line = new Rectangle(x, r.Bottom - JagoLook.Px(23), w, JagoLook.Px(18));
      int used = 0;
      if (t.Due != null) {
        string when = TaskDates.Say(t.Due.Value, today) + (t.Repeat == "" ? "" : ", every " + t.Repeat);
        TextRenderer.DrawText(g, when, f, line, t.Due.Value < today ? Late : Skin.Text, Words);
        used = TextRenderer.MeasureText(g, when, f).Width + JagoLook.Px(4);
      }
      TextRenderer.DrawText(g, t.Page.Title, f, new Rectangle(x + used, line.Y, Math.Max(10, w - used), line.Height), Skin.Quiet, TextFormatFlags.EndEllipsis | Words);
    }
  }

  int At(Point p) { int i = IndexFromPoint(p); return i >= 0 && i < Items.Count && GetItemRectangle(i).Contains(p) ? i : -1; }
  OpenTask TaskAt(Point p) { int i = At(p); return i < 0 ? null : Items[i] as OpenTask; }
  protected override void OnMouseMove(MouseEventArgs e) {
    base.OnMouseMove(e);
    int i = At(e.Location);
    bool tick = i >= 0 && Items[i] is OpenTask && e.X < TickEdge;
    if (i == hover && tick == overTick) return;
    int old = hover;
    hover = i;
    overTick = tick;
    Cursor = tick ? Cursors.Hand : Cursors.Default;
    if (old >= 0 && old < Items.Count) Invalidate(GetItemRectangle(old));
    if (i >= 0) Invalidate(GetItemRectangle(i));
  }
  protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; overTick = false; Invalidate(); }
  protected override void OnMouseUp(MouseEventArgs e) {
    base.OnMouseUp(e);
    var t = TaskAt(e.Location);
    if (t == null) return;
    if (e.Button == MouseButtons.Right) { SelectedIndex = At(e.Location); window.MenuFor(t).Show(this, e.Location); }
    else if (e.Button == MouseButtons.Left && e.X < TickEdge) window.Finish(t);
  }
  protected override void OnMouseDoubleClick(MouseEventArgs e) {
    base.OnMouseDoubleClick(e);
    var t = TaskAt(e.Location);
    if (t != null && e.X >= TickEdge) window.OpenPage(t);
  }
  protected override void OnKeyDown(KeyEventArgs e) {
    var t = SelectedItem as OpenTask;
    if (t != null && e.KeyCode == Keys.Space) { e.Handled = e.SuppressKeyPress = true; window.Finish(t); return; }
    if (t != null && e.KeyCode == Keys.Enter) { e.Handled = e.SuppressKeyPress = true; window.OpenPage(t); return; }
    if (t != null && (e.KeyCode == Keys.Apps || e.Shift && e.KeyCode == Keys.F10)) {
      e.Handled = true;
      var r = GetItemRectangle(SelectedIndex);
      window.MenuFor(t).Show(this, new Point(r.X + JagoLook.Px(40), r.Bottom));
      return;
    }
    base.OnKeyDown(e);
  }
}
