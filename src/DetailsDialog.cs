using System;
using System.Drawing;
using System.Windows.Forms;

namespace Radeoner
{
    internal sealed class DetailsDialog : Form
    {
        private readonly TextBox body;
        private readonly string theme;
        internal DetailsDialog(string title, string text, Font font, string selectedTheme, bool update = false,
            bool? question = null, DialogAction[] extraActions = null, bool updateCompleted = false)
        {
            theme = selectedTheme; Text = AccessibleName = title; Font = font;
            AutoScaleMode = AutoScaleMode.Dpi; Size = update || updateCompleted ? new Size(640, 400) : new Size(700, 540);
            MinimumSize = new Size(420, 300);
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 2 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Text = text, AccessibleName = title };
            string closeText = L.T(update || question == true ? "dialog.no" : question == false ? "amd.ok" : "dialog.close");
            var feedback = new Label { AutoSize = true, Dock = DockStyle.Fill };
            var close = new ThemedButton { Text = closeText, AccessibleName = closeText.Replace("&", ""), AutoSize = true, Padding = new Padding(10, 6, 10, 6), DialogResult = question == false ? DialogResult.OK : DialogResult.Cancel };
            var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
            if (update || updateCompleted)
            {
                body.AccessibleName = L.T("update.changes");
                string textKey = update ? "dialog.yes" : "tray.show";
                var proceed = new ThemedButton { Text = L.T(textKey), AccessibleName = L.T(textKey).Replace("&", ""), AutoSize = true, Padding = close.Padding, DialogResult = DialogResult.Yes };
                actions.Controls.Add(proceed);
                if (updateCompleted)
                {
                    var copy = new ThemedButton { Text = L.T("update.copyNotes"), AccessibleName = L.T("update.copyNotes").Replace("&", ""), AutoSize = true, Padding = close.Padding };
                    copy.Click += (s, e) =>
                    {
                        try { Clipboard.SetText(body.Text); feedback.Text = L.T("update.notesCopied"); }
                        catch (System.Runtime.InteropServices.ExternalException ex) { SystemDialogs.Info(this, ex.Message, Text); }
                    };
                    actions.Controls.Add(copy);
                }
            }
            if (extraActions != null)
                foreach (var action in extraActions)
                {
                    if (action.Invoke == null) continue;
                    var more = new ThemedButton { Text = action.Text, AccessibleName = action.Text.Replace("&", ""), AutoSize = true, Padding = close.Padding };
                    more.Click += (s, e) =>
                    {
                        try { action.Invoke(Handle); } catch (Exception ex) { SystemDialogs.Info(this, ex.Message, Text); }
                    };
                    actions.Controls.Add(more);
                }
            if (question == true)
            {
                string yes = L.T("dialog.yes");
                actions.Controls.Add(new ThemedButton { Text = yes, AccessibleName = yes.Replace("&", ""), AutoSize = true, Padding = close.Padding, DialogResult = DialogResult.Yes });
            }
            actions.Controls.Add(close);
            if (question.HasValue || update) AcceptButton = close;
            layout.Controls.Add(body, 0, 0);
            if (updateCompleted)
            {
                layout.RowCount = 3; layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.Controls.Add(feedback, 0, 1);
            }
            else feedback.Dispose();
            layout.Controls.Add(actions, 0, updateCompleted ? 2 : 1); Controls.Add(layout); CancelButton = close;
            Shown += (s, e) => { body.Focus(); body.Select(0, 0); };
            Accessibility.Order(this); Appearance.Apply(this, theme); Appearance.FollowSystem(this, theme);
        }
        protected override bool ProcessCmdKey(ref Message message, Keys keys)
        {
            if (keys == Keys.F6) { body.Focus(); body.SelectAll(); return true; }
            return base.ProcessCmdKey(ref message, keys);
        }
        protected override void OnSystemColorsChanged(EventArgs e)
        { base.OnSystemColorsChanged(e); if (theme != null) Appearance.Apply(this, theme); }
    }
}
