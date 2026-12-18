using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Radeoner
{
    internal sealed class UpdateDownloadDialog : Form
    {
        private readonly CancellationTokenSource cancellation;
        private readonly Func<IProgress<int>, CancellationToken, Task<UpdatePlan>> download;
        private readonly DownloadBar progress = new DownloadBar { Dock = DockStyle.Fill };
        private readonly Label status = new Label { AutoSize = true, Dock = DockStyle.Fill };
        private bool finished;
        internal UpdatePlan Plan { get; private set; }
        internal Exception Error { get; private set; }

        internal UpdateDownloadDialog(string version, Font font, string theme, CancellationTokenSource cancellation,
            Func<IProgress<int>, CancellationToken, Task<UpdatePlan>> download)
        {
            this.cancellation = cancellation;
            this.download = download;
            Text = AccessibleName = L.T("update.downloadTitle", version);
            Font = font; AutoScaleMode = AutoScaleMode.Dpi; StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(450, Math.Max(135, font.Height * 8));
            MinimumSize = new Size(410, 145);
            status.Text = L.T("update.downloading"); status.MaximumSize = new Size(420, 0);
            progress.AccessibleName = L.T("update.downloadProgress");
            progress.MinimumSize = new Size(0, font.Height + 4);
            var cancel = new ThemedButton { AutoSize = true, Anchor = AnchorStyles.Right, Padding = new Padding(6, 3, 6, 3),
                Text = L.T("update.downloadCancel"), AccessibleName = L.T("update.downloadCancel").Replace("&", "") };
            cancel.Click += (s, e) => { cancel.Enabled = false; status.Text = L.T("update.downloadCancelling"); cancellation.Cancel(); };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 4 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(status, 0, 0); layout.Controls.Add(progress, 0, 1); layout.Controls.Add(cancel, 0, 3);
            Controls.Add(layout); CancelButton = cancel;
            cancel.DialogResult = DialogResult.None;
            Accessibility.Order(this); Appearance.Apply(this, theme); Appearance.FollowSystem(this, theme);
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            var meter = new Progress<int>(value =>
            {
                if (finished || IsDisposed || cancellation.IsCancellationRequested) return;
                progress.SetPercentage(value);
                status.Text = value == 100 ? L.T("update.preparing") : L.T("update.downloadPercent", value);
            });
            try { Plan = await download(meter, cancellation.Token); }
            catch (OperationCanceledException ex) { if (!cancellation.IsCancellationRequested) Error = ex; }
            catch (Exception ex) { Error = ex; }
            finally
            {
                finished = true;
                if (!IsDisposed) DialogResult = Plan != null && !cancellation.IsCancellationRequested ? DialogResult.OK : DialogResult.Cancel;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!finished)
            {
                cancellation.Cancel();
                if (e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            }
            base.OnFormClosing(e);
        }

        private sealed class DownloadBar : ProgressBar
        {
            private int milestone;
            internal DownloadBar() { SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true); }
            internal void SetPercentage(int value)
            {
                Value = value;
                Invalidate();
                int next = value / 25;
                if (next != milestone) { milestone = next; AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1); }
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                bool dark = BackColor.GetBrightness() < 0.5 && !Appearance.HighContrast;
                e.Graphics.Clear(dark ? Appearance.DarkField : SystemColors.Window);
                using (var fill = new SolidBrush(dark ? Appearance.DarkBorder : SystemColors.Highlight))
                    e.Graphics.FillRectangle(fill, 1, 1, Math.Max(0, (Width - 2) * Value / 100), Math.Max(0, Height - 2));
                using (var border = new Pen(dark ? Appearance.DarkBorder : SystemColors.WindowText))
                    e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            }
        }
    }
}
