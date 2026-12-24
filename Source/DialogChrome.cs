// SPDX-License-Identifier: MIT
// Every dialog wears the same coloured band as the main window: its name, a place to drag it by, and Close.
using System; using System.Drawing; using System.Linq; using System.Windows.Forms;

sealed class DialogBand : SkinnedBand {
  internal const int Tall = 44;
  JagoSkin skin; readonly WindowGlyph close = new WindowGlyph("Close") { Width = 34, Height = 30 };
  internal DialogBand(Form form, JagoSkin first) {
    Dock = DockStyle.None; Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top; DoubleBuffered = true; Bounds = new Rectangle(0, 0, form.ClientSize.Width, Tall);
    close.Anchor = AnchorStyles.Right | AnchorStyles.Top; close.Location = new Point(Width - 43, 7); close.TabStop = false; Controls.Add(close);
    close.Click += (s, e) => form.Close(); form.TextChanged += (s, e) => Invalidate();
    MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { Native.ReleaseCapture(); Native.DragWindow(form.Handle); } };
    Paint += (s, e) => TextRenderer.DrawText(e.Graphics, form.Text, Font, new Rectangle(18, 0, Width - 70, Height), skin.BarText, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    Font = new Font("Segoe UI Semibold", 11.5f); AccessibleName = form.Text; Colour(first);
  }
  internal override void Colour(JagoSkin next) { skin = next; if (skin.Name == "Sketchbook") skin.Bar = JagoPlate.For("companion").Bar; BackColor = close.BackColor = skin.Bar; ForeColor = close.ForeColor = skin.BarText; Invalidate(true); }
}

sealed partial class Companion {
  internal void DialogChrome(Form form) {
    form.FormBorderStyle = FormBorderStyle.None; form.Padding = new Padding(20, DialogBand.Tall + 14, 20, 18); form.KeyPreview = true;
    form.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape && !e.Handled) { e.SuppressKeyPress = true; form.Close(); } };
    form.Paint += (s, e) => { using (var p = new Pen(JagoLook.Mix(form.BackColor, form.ForeColor, .28f))) e.Graphics.DrawRectangle(p, 0, 0, form.ClientSize.Width - 1, form.ClientSize.Height - 1); };
    form.Load += (s, e) => { var band = new DialogBand(form, BarSkin()); form.Controls.Add(band); band.BringToFront(); foreach (var b in form.AcceptButton == null ? new Button[0] : new[] { form.AcceptButton as Button }) if (b != null && Convert.ToString(b.Tag) == "") { b.Tag = "go"; var skin = JagoSkin.For(store.Pref.Theme); b.BackColor = skin.Go; b.ForeColor = skin.GoText; } };
  }
}
