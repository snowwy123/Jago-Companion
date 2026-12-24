// SPDX-License-Identifier: MIT

using System;using System.IO;using System.Linq;using System.Drawing;using System.Windows.Forms;using System.Collections.Generic;using Microsoft.Win32;using System.IO.Compression;

sealed partial class Companion {

 internal readonly string[] Actions={"New note","Today","Note view","Task view","New task list","Region capture","Capture window","Full screen","Repeat capture","Captures","Templates","Preview note","Attach file"};

 internal void DoAction(string a){switch(a){case "New note":NewNote("Quick note","");break;case "Today":ShowToday();break;case "Note view":SetView("Notes");break;case "Checklist":case "Task view":SetView("Tasks");break;case "New task list":NewNote("Task list","");SetView("Tasks");break;case "Region capture":BeginCapture("region");break;case "Capture window":BeginCapture("window");break;case "Full screen":BeginCapture("screen");break;case "Repeat capture":BeginCapture("repeat");break;case "Captures":CaptureShelf();break;case "Templates":Templates();break;case "Preview note":Preview();break;case "Attach file":Attach();break;}}

 internal void BuildQuick(){quick.Items.Clear();foreach(string action in store.Pref.Quick??new string[0]){string chosen=action;if(Actions.Contains(chosen))Add(quick,chosen,()=>DoAction(chosen));}quick.LayoutStyle=ToolStripLayoutStyle.HorizontalStackWithOverflow;InstallFocusTabs();}

 internal void Settings() { Settings(null); }
 // One section on screen at a time. Appearance and note options apply at once; the rest waits for Save.
 internal void Settings(string first) {
  using (var f = Dialog("Companion settings", 800, 640)) {
   var nav = new FlowLayoutPanel { Dock = DockStyle.Left, Width = 168, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(0, 0, 14, 0) };
   var stage = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 0, 0, 0) };
   var tabs = new List<JagoButton>(); var pages = new List<Panel>(); TableLayoutPanel column = null;
   Action<int> open = at => { for (int i = 0; i < pages.Count; i++) { pages[i].Visible = i == at; tabs[i].Tag = i == at ? "chosen" : null; } CompanionPalette.Apply(nav, store.Pref.Theme); };
   Action<string> section = title => {
    var roll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Visible = false };
    column = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new Padding(0, 0, 12, 16) }; column.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
    roll.Controls.Add(column); stage.Controls.Add(roll); int at = pages.Count; pages.Add(roll);
    var tab = new JagoButton { Text = title, Width = 152, Height = 38, Margin = new Padding(0, 0, 0, 5), AccessibleRole = AccessibleRole.PageTab }; tab.Click += (s, e) => open(at); tabs.Add(tab); nav.Controls.Add(tab);
    column.Controls.Add(new Label { Text = title, AutoSize = true, Font = new Font("Segoe UI Semibold", 15), Margin = new Padding(0, 0, 0, 6) });
   };
   Action<string> label = text => column.Controls.Add(new Label { Text = text, AutoSize = true, MaximumSize = new Size(520, 0), Font = new Font("Segoe UI Semibold", 10), Margin = new Padding(0, 12, 0, 5) });
   Action<string> hint = text => column.Controls.Add(new Label { Text = text, AutoSize = true, Tag = "quiet", MaximumSize = new Size(520, 0), Font = new Font("Segoe UI", 9.5f), Margin = new Padding(0, 2, 0, 6) });
   Func<string, bool, JagoCheck> tick = (text, on) => { var box = new JagoCheck { Text = text, AutoSize = true, MaximumSize = new Size(520, 0), Checked = on, Margin = new Padding(0, 3, 0, 3) }; column.Controls.Add(box); return box; };
   Func<object[], object, ThemeComboBox> choose = (items, at) => { var box = new ThemeComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 }; box.Items.AddRange(items); box.SelectedItem = at; column.Controls.Add(box); return box; };
   Func<decimal, decimal, decimal, ThemeNumber> number = (low, high, value) => { var box = new ThemeNumber { Minimum = low, Maximum = high, Value = Math.Max(low, Math.Min(high, value)), Width = 130 }; column.Controls.Add(box); return box; };
   Action<string, Action>[] row = { null };
   Action buttons = () => { var line = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 4, 0, 4), MaximumSize = new Size(530, 0) }; column.Controls.Add(line); row[0] = (text, run) => { var one = new JagoButton { Text = text, AutoSize = true, Margin = new Padding(0, 0, 8, 6) }; one.Click += (s, e) => run(); line.Controls.Add(one); }; };

   section("General");
   label("Appearance"); var theme = choose(new object[] { "Sketchbook", "Charcoal", "Paper", "Plum", "Candy", "Forest", "Blueprint" }, store.Pref.Theme);
   theme.SelectedIndexChanged += (s, e) => { ApplyTheme(theme.Text); ThemeControls(f); foreach (var t in tabs) t.Invalidate(); };
   label("When opening Companion"); var view = choose(new object[] { "Last note", "Tasks" }, store.Pref.StartupView);
   label("Starting and closing");
   var startup = tick("Open Companion when I sign in to Windows", StartupEnabled()); var quiet = tick("Start quietly in the tray", StartupQuiet());
   var trayClose = tick("Keep shortcuts working in the tray after closing the window", store.Pref.TrayClose);
   label("Quick actions"); hint("Buttons shown below the top bar.");
   var choices = new ThemeChecks { Height = 176, Width = 520 }; foreach (string a in Actions) choices.Items.Add(a, (store.Pref.Quick ?? new string[0]).Contains(a)); column.Controls.Add(choices);

   section("Notes");
   label("Dated tasks"); var dueNotice = tick("Tell me once a day when dated tasks are due", store.Pref.DueNotice); dueNotice.CheckedChanged += (s, e) => { store.Pref.DueNotice = dueNotice.Checked; store.SavePrefs(); };
   label("Floating"); var minimal = tick("Use the minimal memo view while floating", store.Pref.Memo); minimal.CheckedChanged += (s, e) => SetMemo(minimal.Checked);
   var borderless = tick("Hide the Windows border on a floating memo", store.Pref.Borderless); borderless.CheckedChanged += (s, e) => { store.Pref.Borderless = borderless.Checked; ApplyFloating(); store.SavePrefs(); };
   label("Floating window opacity (%)"); var opacity = number(30, 100, store.Pref.Opacity); opacity.ValueChanged += (s, e) => { store.Pref.Opacity = (int)opacity.Value; ApplyFloating(); store.SavePrefs(); }; hint("Pages open as a tab in Workscape stay solid.");
   label("Save after a typing pause (seconds)"); var pause = number(1, 30, store.Pref.SavePause / 1000m); pause.DecimalPlaces = 1; pause.Increment = .5m;
   label("Writing font"); buttons(); row[0]("Choose font and size…", FontSettings);

   section("Capture");
   label("After a capture"); var after = choose(new object[] { "Quick actions", "Save and copy", "Copy only", "Preview and annotate", "Show in folder", "Open in Library" }, store.Pref.AfterCapture);
   var notice = tick("Show a small notification when a capture is copied", store.Pref.CaptureNotice);
   label("Screenshot file format"); var captureFormat = choose(new object[] { "PNG", "JPEG" }, store.Pref.CaptureFormat); captureFormat.SelectedIndexChanged += (s, e) => { store.Pref.CaptureFormat = captureFormat.Text; store.SavePrefs(); };
   label("Delay before capturing (seconds)"); var delay = number(0, 10, store.Pref.Delay); hint("Gives you time to open a menu or tooltip.");
   label("Window captures"); var frame = tick("Include the window's own frame", store.Pref.Frame);
   label("Floating button"); var captureButtonSetting = tick("Show a floating one-click capture button", store.Pref.CaptureButton);
   label("Where captures are saved"); var destination = new TextBox { Text = CaptureRoot, Width = 520 }; column.Controls.Add(destination);
   buttons(); row[0]("Choose folder…", () => { var chosen = ModernFolder.Pick(f.Handle, "Where should captures be saved?"); if (chosen != null) destination.Text = chosen; }); row[0]("Copy folder path", () => Clipboard.SetText(CaptureRoot)); row[0]("Open captures in Library", OpenCapturesLibrary);
   hint("Add this folder in Library and new captures appear there. Library does not need to be running.");

   section("Shortcuts");
   hint("Click a box, then press the keys you want. Backspace clears it and turns that shortcut off. These work anywhere in Windows while Companion runs.");
   label("Quick note"); TextBox note = HotkeyBox(store.Pref.NoteKey); column.Controls.Add(note);
   label("Capture a region"); TextBox region = HotkeyBox(store.Pref.RegionKey); column.Controls.Add(region);
   label("Capture the active window"); TextBox window = HotkeyBox(store.Pref.WindowKey); column.Controls.Add(window);

   section("Files");
   label("Companion home"); hint("Holds your notes, captures, attachments and templates.");
   var home = new TextBox { Text = store.Home, Width = 520 }; column.Controls.Add(home);
   buttons(); row[0]("Choose home…", () => { string chosen = ModernFolder.Pick(f.Handle, "Choose your Companion home"); if (chosen != null) home.Text = chosen; }); row[0]("Open home", () => Open(store.Home)); row[0]("Back up as ZIP…", Backup);
   hint("Changing the home connects another folder. Your current files stay where they are. Back up before moving to another computer.");
   label("Quick look in Explorer"); var explorerPreview = tick("Select a file in Explorer and press Space to preview it", store.Pref.FilePreviewEnabled); explorerPreview.CheckedChanged += (s, e) => { SetFilePreview(explorerPreview.Checked); if (explorerPreview.Checked != store.Pref.FilePreviewEnabled) explorerPreview.Checked = store.Pref.FilePreviewEnabled; };
   hint("Works while Companion runs, including in the tray. Leave it off if you use QuickLook or Peek. Pictures, sound, video, PDFs, Markdown and text are supported. Tools > Preview a file works without this.");

   var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
   var save = new JagoButton { Text = "Save settings", AutoSize = true, Tag = "go" }; var cancel = new JagoButton { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel }; bottom.Controls.Add(save); bottom.Controls.Add(cancel);
   save.Click += (s, e) => {
    try {
     string[] keys = { Convert.ToString(note.Tag), Convert.ToString(region.Tag), Convert.ToString(window.Tag) };
     if (keys.Where(k => k.Length > 0).Distinct().Count() != keys.Count(k => k.Length > 0)) throw new Exception("Choose different shortcuts for each action.");
     foreach (string k in keys) ParseShortcut(k);
     if (!SaveNow()) return;
     if (!Path.GetFullPath(home.Text).Equals(store.Home, StringComparison.OrdinalIgnoreCase)) { store.Connect(home.Text); current = null; RefreshNotes(); if (store.Notes.Count == 0) NewNote("Quick note", ""); else SelectNote(store.Notes[0]); }
     store.Pref.Memo = minimal.Checked; store.Pref.Borderless = borderless.Checked; store.Pref.Opacity = (int)opacity.Value; ApplyFloating();
     store.Pref.NoteKey = keys[0]; store.Pref.RegionKey = keys[1]; store.Pref.WindowKey = keys[2]; store.Pref.TrayClose = trayClose.Checked; store.Pref.Frame = frame.Checked; store.Pref.AfterCapture = Convert.ToString(after.SelectedItem); store.Pref.CaptureNotice = notice.Checked;
     store.Pref.CaptureButton = captureButtonSetting.Checked; if (store.Pref.CaptureButton) ShowCaptureButton(); else if (captureButton != null) captureButton.Hide();
     Directory.CreateDirectory(destination.Text); store.Pref.CaptureFolder = Path.GetFullPath(destination.Text); Store.Atomic(Path.Combine(Shared, "capture-settings.json"), Store.Json.Serialize(new { path = store.Pref.CaptureFolder }));
     store.Pref.SavePause = (int)(pause.Value * 1000); saveTimer.Interval = store.Pref.SavePause; store.Pref.Delay = (int)delay.Value; store.Pref.StartupView = Convert.ToString(view.SelectedItem); store.Pref.Quick = choices.CheckedItems.Cast<string>().ToArray();
     SetStartup(startup.Checked, quiet.Checked); ApplyTheme(Convert.ToString(theme.SelectedItem)); BuildQuick(); RegisterShortcuts(); f.Close();
    } catch (Exception ex) { Say(f, "Settings need a check", ex.Message); }
   };
   f.Controls.Add(stage); f.Controls.Add(nav); f.Controls.Add(bottom); ThemeControls(f);
   int shown = Math.Max(0, tabs.FindIndex(t => t.Text == first)); open(shown); f.ActiveControl = tabs[shown]; f.ShowDialog(this);
  }
 }

 // A short message in the app's own look, in place of a Windows message box.
 internal bool Say(IWin32Window over, string title, string message, string go = "OK", bool ask = false) {
  using (var f = Dialog(title, 460, 200)) {
   var body = new Label { Text = message, Dock = DockStyle.Fill };
   int tall = TextRenderer.MeasureText(message, Font, new Size(410, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height; if (tall > 90) f.Height += Math.Min(320, tall - 90);
   var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 50, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 0, 0) };
   var yes = new JagoButton { Text = go, AutoSize = true, DialogResult = DialogResult.OK, Tag = "go" }; row.Controls.Add(yes); if (ask) row.Controls.Add(new JagoButton { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel });
   f.Controls.Add(body); f.Controls.Add(row); f.AcceptButton = yes; ThemeControls(f); return f.ShowDialog(over) == DialogResult.OK;
  }
 }

 // "Control, Alt, N" as it is stored, "Ctrl + Alt + N" as people write it.
 internal static string ShortcutName(string stored) { if (String.IsNullOrWhiteSpace(stored)) return "Off"; var parts = stored.Split(',').Select(x => x.Trim()).ToList(); Func<string, int> order = x => x == "Control" ? 0 : x == "Alt" ? 1 : x == "Shift" ? 2 : 3; return String.Join(" + ", parts.OrderBy(order).Select(x => x == "Control" ? "Ctrl" : x.Length == 2 && x[0] == 'D' && Char.IsDigit(x[1]) ? x.Substring(1) : x)); }

 internal TextBox HotkeyBox(string value) {
  var box = new TextBox { ReadOnly = true, Text = ShortcutName(value), Tag = value ?? "", Width = 300, Font = new Font("Segoe UI", 11), Cursor = Cursors.Hand };
  Action<string> set = keys => { box.Tag = keys; box.Text = ShortcutName(keys); };
  box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Tab || e.KeyCode == Keys.Escape) return; e.SuppressKeyPress = true; if (e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete) { set(""); return; } if (new[] { Keys.ControlKey, Keys.Menu, Keys.ShiftKey, Keys.LWin, Keys.RWin }.Contains(e.KeyCode)) return; set(e.KeyData.ToString()); };
  return box;
 }

 internal bool StartupEnabled(){if(Program.Test!=null)return false;try{using(var k=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))return k!=null&&k.GetValue("JagoCompanionPreview")!=null;}catch{return false;}}

 internal bool StartupQuiet(){if(Program.Test!=null)return false;try{using(var k=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))return k!=null&&Convert.ToString(k.GetValue("JagoCompanionPreview")).Contains("--tray");}catch{return false;}}

 internal void SetStartup(bool enabled,bool quiet){if(Program.Test!=null)return;using(var k=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){if(enabled)k.SetValue("JagoCompanionPreview","\""+Application.ExecutablePath+"\""+(quiet?" --tray":""));else k.DeleteValue("JagoCompanionPreview",false);}}

 internal void Backup(){if(!SaveNow())return;using(var pick=new System.Windows.Forms.SaveFileDialog{Filter="ZIP backup (*.zip)|*.zip",FileName="Jago-Companion-"+DateTime.Now.ToString("yyyy-MM-dd")+".zip"})if(pick.ShowDialog(this)==DialogResult.OK){string output=Path.GetFullPath(pick.FileName);if(output.StartsWith(store.Home.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)){Tell("Choose a backup destination outside the Companion home.");return;}if(File.Exists(output)){Tell("Choose a new backup filename.");return;}using(var archive=ZipFile.Open(output,ZipArchiveMode.Create)){foreach(string file in SafeFiles(store.Home,"*",0))archive.CreateEntryFromFile(file,store.Relative(file),CompressionLevel.Optimal);}Tell("Home backed up · settings remain separate on this computer");}}

 internal void Help(){using(var f=Dialog("Jago Companion · help & rights",660,650)){var text=new RichTextBox{Dock=DockStyle.Fill,ReadOnly=true,BorderStyle=BorderStyle.None,Font=new Font("Segoe UI",11),Text="Catch an idea. Keep it moving.\n\nNotes autosave as Markdown in your Companion home. Make notebooks with More > Move to notebook. Search includes note text; Favourites keeps starred notes close. Task view reads your - [ ] task lines. Switching Note view and Task view keeps the same page. New creates another page. Spelling is optional beside the font controls. Shift-click selects a range of pages, and Ctrl/Alt-click toggles individual pages. Delete selected moves them to Trash; Ctrl+Z there restores the last deletion.\n\nCtrl+N: quick note\nCtrl+S: save now\nCtrl+F: find in this note\nCtrl+Shift+F: search all notes\nCtrl+Shift+P: styled Markdown preview\nCtrl+Z / Ctrl+Y: normal text undo and redo\n\nCapture a region, choose an application window, or repeat your last capture. Captures save locally and open a preview by default. Click the saved-file line or Show in folder to locate the saved file. Choose PNG/JPEG in Settings. Save edited copy preserves the original; Float image reference keeps a copy above your work. Text annotations join the drawing tools. Capture centre explains the taskbar shortcut and lets you choose its one-click action. Normal Capture clicks start region capture; the chooser is optional. Annotate, crop or use solid redaction, then Copy or Save. Nothing uploads. Window capture brings a visible window forward; minimised and protected content are not supported in this preview.\n\nWindow > Compact gives you a small note surface. Always on top pins it above your other apps; Lock position prevents accidental moves/resizes. Both can be changed in Window. Each sticky has its own font, background opacity and appearance. Text stays opaque. Rounded corners and a coloured top strip are optional. Its controls reveal on hover; right-click its title to show them permanently.\n\nSettings lets you change global shortcuts, quick actions, startup and the home folder. Conflicting shortcuts are reported. Closing can keep the tray active; Quit from the tray exits fully.\n\nTemplates includes notes, project briefs, README starters and an email signature builder. HTML preview is sandboxed in your browser. Test signatures in your email app before using them.\n\nIn Workscape, Companion can be a tab or a narrow adjustable side panel. Floating capture previews remain available. Saved notes stay local even when the tab closes.\n\nOpen source. Free forever. Personal, professional and commercial use are welcome. Your files and imported assets retain their own licences.\n\nJago Companion 0.7.0 preview\nMade by Cameron Jago Lis Illustrates."};f.Controls.Add(text);ThemeControls(f);f.ShowDialog(this);}}

 internal void Templates(){using(var f=Dialog("Reusable templates",630,480)){var list=new ThemeList{Dock=DockStyle.Fill};var templates=new Dictionary<string,string>{{"Blank note","# Untitled\n\n"},{"Project brief","# Project brief\n\n## Aim\n\n## Deliverables\n\n- [ ] First deliverable\n\n## References\n\n## Next steps\n"},{"Daily checklist","# "+DateTime.Now.ToString("dddd, d MMMM")+"\n\n- [ ] Priority\n- [ ] Next step\n\n## Notes\n"},{"README starter","# Project name\n\nA short explanation of what this project does.\n\n## Getting started\n\n## Usage\n\n## About & rights\n"}};foreach(string file in Directory.GetFiles(Path.Combine(store.Home,"Templates"),"*.md"))if(new FileInfo(file).Length<262144)templates[Path.GetFileNameWithoutExtension(file)]=File.ReadAllText(file);list.Items.AddRange(templates.Keys.Cast<object>().ToArray());var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=48};var use=new JagoButton{Text="Create note",AutoSize=true,Tag="go"};use.Click+=(s,e)=>{if(list.SelectedItem==null)return;string name=Convert.ToString(list.SelectedItem);f.Close();NewNote(name,templates[name]);};bottom.Controls.Add(use);var sig=new JagoButton{Text="Email signature / HTML…",AutoSize=true};sig.Click+=(s,e)=>{f.Close();SignatureBuilder();};bottom.Controls.Add(sig);f.Controls.Add(list);f.Controls.Add(bottom);ThemeControls(f);f.ShowDialog(this);}}

 internal void SignatureBuilder(){using(var f=new SignatureDesigner(this))f.ShowDialog(this);}

}
