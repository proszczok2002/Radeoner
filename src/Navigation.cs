using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Radeoner
{
    internal sealed class NavigationComboBox : ComboBox
    {
        internal Action<int> Navigate;
        [StructLayout(LayoutKind.Sequential)]
        private struct ComboInfo
        {
            internal int Size, EditLeft, EditTop, EditRight, EditBottom, Left, Top, Right, Bottom, State;
            internal IntPtr Combo, Edit, List;
        }
        [DllImport("user32.dll")] private static extern bool GetComboBoxInfo(IntPtr window, ref ComboInfo info);
        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (DrawMode != DrawMode.OwnerDrawFixed || Appearance.HighContrast || IsDisposed || Disposing) return;
            using (var graphics = Appearance.NativePaint(message))
            {
                if (graphics == null) return;
                var info = new ComboInfo { Size = Marshal.SizeOf(typeof(ComboInfo)) };
                if (!GetComboBoxInfo(Handle, ref info)) return;
                var button = Rectangle.FromLTRB(info.Left, info.Top, info.Right, info.Bottom);
                button.Intersect(ClientRectangle);
                if (button.IsEmpty) return;
                Appearance.PaintArrow(graphics, button, false, Enabled);
                using (var border = new Pen(Appearance.DarkBorder))
                    graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (DrawMode == DrawMode.Normal || Radeoner.Appearance.HighContrast) { base.OnDrawItem(e); return; }
            bool selected = (e.State & DrawItemState.Selected) != 0;
            bool disabled = !Enabled || (e.State & DrawItemState.Disabled) != 0;
            var background = selected && !disabled ? Appearance.DarkHighlight : BackColor;
            var text = disabled ? System.Drawing.Color.FromArgb(175, 175, 180) : ForeColor;
            using (var fill = new System.Drawing.SolidBrush(background)) e.Graphics.FillRectangle(fill, e.Bounds);
            if (e.Index >= 0)
                TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, e.Bounds, text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if ((e.State & DrawItemState.Focus) != 0) ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, text, background);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            int direction = NavigationTabs.Direction(keys);
            if (direction != 0 && Navigate != null) { DroppedDown = false; Navigate(direction); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }
    internal sealed class NavigationTabs : TabControl
    {
        internal Action<int> Navigate;
        internal bool DarkTheme;
        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            // Preserve the native tab provider and keyboard handling.
            if (DarkTheme && DrawMode == TabDrawMode.OwnerDrawFixed && TabCount > 0 && !IsDisposed && !Disposing && !Radeoner.Appearance.HighContrast)
            {
                using (var graphics = Radeoner.Appearance.NativePaint(message))
                {
                    if (graphics == null) return;
                    var page = Rectangle.Intersect(DisplayRectangle, ClientRectangle);
                    using (var brush = new SolidBrush(Radeoner.Appearance.DarkSurface))
                    {
                        graphics.FillRectangle(brush, 0, 0, ClientSize.Width, page.Top);
                        graphics.FillRectangle(brush, 0, page.Top, page.Left, page.Height);
                        graphics.FillRectangle(brush, page.Right, page.Top, ClientSize.Width - page.Right, page.Height);
                        graphics.FillRectangle(brush, 0, page.Bottom, ClientSize.Width, ClientSize.Height - page.Bottom);
                    }
                    for (int i = 0; i < TabCount; i++)
                        Radeoner.Appearance.DrawTab(this, new DrawItemEventArgs(graphics, Font, GetTabRect(i), i, DrawItemState.Default));
                }
            }
        }
        internal static int Direction(Keys keys)
        { return keys == (Keys.Control | Keys.Tab) ? 1 : keys == (Keys.Control | Keys.Shift | Keys.Tab) ? -1 : 0; }
        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            int direction = Direction(keys);
            if (direction != 0 && Navigate != null) { Navigate(direction); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }
    internal sealed class SensorView : ListView
    {
        private string summary = "";
        internal SensorView()
        {
            View = View.Details; FullRowSelect = true; HideSelection = false; MultiSelect = true;
            HeaderStyle = ColumnHeaderStyle.Nonclickable; Dock = DockStyle.Fill;
            Columns.Add("", 260); Columns.Add("", 500);
            DrawColumnHeader += (s, e) =>
            {
                using (var fill = new System.Drawing.SolidBrush(BackColor)) e.Graphics.FillRectangle(fill, e.Bounds);
                using (var border = new System.Drawing.Pen(System.Drawing.Color.DimGray))
                    e.Graphics.DrawLine(border, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                var textBounds = System.Drawing.Rectangle.Inflate(e.Bounds, -6, 0);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, Font, textBounds, ForeColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            DrawItem += (s, e) => e.DrawDefault = true;
            DrawSubItem += (s, e) => e.DrawDefault = true;
            SizeChanged += (s, e) => { if (!Disposing && !IsDisposed && Columns.Count >= 2 && ClientSize.Width > 80) { Columns[0].Width = Math.Max(100, ClientSize.Width * 45 / 100); Columns[1].Width = Math.Max(100, ClientSize.Width - Columns[0].Width); } };
        }
        internal void Localize()
        { Columns[0].Text = L.T("sensors.parameter"); Columns[1].Text = L.T("sensors.value"); AccessibleName = L.T("ui.overviewName"); }
        public override string Text
        {
            get { return summary; }
            set
            {
                summary = value ?? ""; string[] rows = summary.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                BeginUpdate();
                try
                {
                    for (int i = 0; i < rows.Length; i++)
                    {
                        int split = rows[i].IndexOf(':'); string name = split < 0 ? rows[i] : rows[i].Substring(0, split);
                        string reading = split < 0 ? "" : rows[i].Substring(split + 1).Trim();
                        if (i >= Items.Count) Items.Add(new ListViewItem(new[] { name, reading }));
                        else { if (Items[i].Text != name) Items[i].Text = name; if (Items[i].SubItems[1].Text != reading) Items[i].SubItems[1].Text = reading; }
                    }
                    while (Items.Count > rows.Length) Items.RemoveAt(Items.Count - 1);
                }
                finally { EndUpdate(); }
            }
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == (Keys.Control | Keys.A)) { foreach (ListViewItem item in Items) item.Selected = true; return true; }
            if (keys == (Keys.Control | Keys.C))
            {
                var text = new StringBuilder(); foreach (ListViewItem item in SelectedItems) text.AppendLine(item.Text + ": " + item.SubItems[1].Text);
                if (text.Length > 0) try { Clipboard.SetText(text.ToString()); } catch (System.Runtime.InteropServices.ExternalException) { }
                return true;
            }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }
}
