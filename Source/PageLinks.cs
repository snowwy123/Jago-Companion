// SPDX-License-Identifier: MIT
// [[Page name]] joins one page to another. Reading a page shows the name as a link, and the pages that point back at it.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

static class PageLinks {
  internal static readonly Regex Link = new Regex(@"\[\[([^\[\]\r\n]{1,120})\]\]");
  internal static IEnumerable<string> In(string body) { return Link.Matches(body ?? "").Cast<Match>().Select(m => m.Groups[1].Value.Trim()); }
}
sealed partial class Companion {
  internal Note PageNamed(string title) {
    return store.Notes.FirstOrDefault(n => String.Equals((n.Title ?? "").Trim(), title.Trim(), StringComparison.OrdinalIgnoreCase));
  }
  internal Note[] PagesLinkingTo(Note page) {
    if (page == null) return new Note[0];
    string title = (page.Title ?? "").Trim();
    return store.Notes.Where(n => n != page && PageLinks.In(n.Body).Any(x => String.Equals(x, title, StringComparison.OrdinalIgnoreCase))).OrderBy(n => n.Title).ToArray();
  }
  // A link to a page that is not there yet makes it, ready to write in.
  internal void FollowLink(string title) {
    if (!SaveNow()) return;
    var page = PageNamed(title);
    if (page != null) SelectNote(page);
    else {
      NewNote(title, "# " + title + "\n\n");
      Tell("New page · " + title);
    }
    if (view != "Notes") SetView("Notes");
  }
  internal void SetupPageLinks() {
    formattedPage.LinkedPage = title => BeginInvoke((Action)(() => Guard(() => FollowLink(title))));
    formattedPage.PagesBack = () => PagesLinkingTo(current).Select(n => n.Title).ToArray();
    // While editing, Ctrl and a click follows a link, as in most editors.
    editor.MouseUp += (s, e) => {
      if (e.Button != MouseButtons.Left || (ModifierKeys & Keys.Control) == 0) return;
      int at = editor.GetCharIndexFromPosition(e.Location);
      foreach (Match m in PageLinks.Link.Matches(editor.Text)) {
        if (at < m.Index || at > m.Index + m.Length) continue;
        string title = m.Groups[1].Value;
        BeginInvoke((Action)(() => Guard(() => FollowLink(title))));
        return;
      }
    };
  }
  internal void InsertPageLink(string title) {
    string link = "[[" + Regex.Replace(title, @"[\[\]]", "") + "]]";
    if (editor.Visible) editor.SelectedText = link;
    else editor.AppendText((editor.TextLength == 0 || editor.Text.EndsWith("\n") ? "" : "\n") + link);
    SaveNow();
    UpdatePageView();
  }
  internal void LinkToPage() {
    EnsureNote();
    using (var f = Dialog("Link to a page", 460, 480)) {
      const string make = "New page: ";
      var find = new TextBox { Dock = DockStyle.Top };
      var list = new ThemeList { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 11), AccessibleName = "Pages" };
      var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 10, 0, 0) };
      var use = new JagoButton { Text = "Add link", AutoSize = true, Tag = "go" };
      var gap = new Panel { Dock = DockStyle.Top, Height = 10 };
      Action fill = () => {
        string words = find.Text.Trim();
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var n in store.Notes.Where(n => n != current && (words == "" || n.Title.IndexOf(words, StringComparison.CurrentCultureIgnoreCase) >= 0)).OrderByDescending(n => n.ModifiedUtc).Take(200)) list.Items.Add(n.Title);
        if (words != "" && PageNamed(words) == null) list.Items.Add(make + words);
        if (list.Items.Count > 0) list.SelectedIndex = 0;
        list.EndUpdate();
      };
      Action done = () => {
        if (list.SelectedItem == null) return;
        string title = Convert.ToString(list.SelectedItem);
        if (title == make + find.Text.Trim()) title = find.Text.Trim();
        f.Close();
        InsertPageLink(title);
      };
      find.TextChanged += (s, e) => fill();
      find.KeyDown += (s, e) => {
        if (e.KeyCode == Keys.Down && list.SelectedIndex < list.Items.Count - 1) { list.SelectedIndex++; e.SuppressKeyPress = true; }
        if (e.KeyCode == Keys.Up && list.SelectedIndex > 0) { list.SelectedIndex--; e.SuppressKeyPress = true; }
        if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; done(); }
      };
      list.DoubleClick += (s, e) => done();
      use.Click += (s, e) => done();
      row.Controls.Add(use);
      f.Controls.Add(list);
      f.Controls.Add(gap);
      f.Controls.Add(find);
      f.Controls.Add(row);
      Native.Cue(find, "Find a page, or name a new one");
      ThemeControls(f);
      fill();
      f.Shown += (s, e) => find.Focus();
      f.ShowDialog(this);
    }
  }
}
