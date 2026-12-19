using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Radeoner
{
    internal sealed class DriverUpdateDialog : Form
    {
        private readonly TextBox details = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
        private readonly TextBox page = new TextBox { Dock = DockStyle.Fill };
        private readonly DriverProgressBar progressBar = new DriverProgressBar
        {
            Dock = DockStyle.Fill, Height = 18, Visible = false, AccessibleRole = AccessibleRole.ProgressBar
        };
        private readonly Button check = Action("amd.check"), download = Action("amd.prepare"), install = Action("amd.install"),
            website = Action("amd.website"), terms = Action("amd.license"), close = Action("dialog.close"),
            choosePage = Action("amd.changePage"), localFile = Action("amd.localOpen");
        private readonly Label pageLabel = new Label { AutoSize = true }, licenseNotice = new Label { AutoSize = true };
        private readonly string introduction, instanceId;
        private readonly Version installedVersion;
        private readonly bool draftChanges;
        private CancellationTokenSource currentWork;
        private AmdDriverOffer offer;
        private AmdDriverPackage prepared;
        private bool installing, closeAfterWork, current, findingPage;
        private bool preparedFromFile;
        internal Func<Uri, CancellationToken, Task<AmdDriverOffer>> CheckOffer = AmdDriverPackage.Check;
        internal Func<AmdDriverPackage, AmdDriverOffer, IProgress<int>, CancellationToken, Task> DownloadPackage =
            (package, found, progress, token) => package.Download(found, progress, token);
        internal Func<string, AmdDriverPackage, int> InstallPackage = AmdDriverPackage.RequestInstall;
        internal bool RefreshDriver { get; private set; }
        internal bool OfferBackgroundCleanup { get; private set; }

        internal DriverUpdateDialog(GpuInfo gpu, Font font, string theme, bool draftChanges = false, bool startCheck = false)
        {
            this.draftChanges = draftChanges;
            instanceId = gpu == null ? null : gpu.Id;
            Version.TryParse(gpu == null ? null : gpu.Driver, out installedVersion);
            Text = AccessibleName = L.T("amd.title");
            Font = font;
            AutoScaleMode = AutoScaleMode.Dpi;
            Size = new Size(760, 500);
            MinimumSize = new Size(460, 360);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;

            introduction = (gpu == null ? L.T("amd.noGpu") : L.T("amd.installed", gpu.Name, gpu.DriverDescription))
                + "\r\n\r\n" + L.T(gpu != null && gpu.NeedsDriver ? "amd.firstInstructions" : "amd.instructions")
                + "\r\n" + L.T("amd.localTip");
            details.AccessibleName = L.T("amd.details");
            details.Text = introduction;
            page.AccessibleName = L.T("amd.page");
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(12), ColumnCount = 1, RowCount = 7
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, Math.Max(160, Font.Height * 6)));
            for (int i = 1; i < table.RowCount; i++) table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
            actions.Controls.AddRange(new Control[] { check, download, localFile, install, close });
            var links = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
            links.Controls.AddRange(new Control[] { choosePage, website, terms });
            pageLabel.Text = page.AccessibleName;
            licenseNotice.Text = L.T("amd.licenseNotice");
            table.Controls.Add(details, 0, 0);
            table.Controls.Add(progressBar, 0, 1);
            table.Controls.Add(licenseNotice, 0, 2);
            table.Controls.Add(actions, 0, 3);
            table.Controls.Add(links, 0, 4);
            table.Controls.Add(pageLabel, 0, 5);
            table.Controls.Add(page, 0, 6);
            pageLabel.Visible = page.Visible = false;
            scroll.Controls.Add(table);
            Controls.Add(scroll);
            CancelButton = close;
            close.DialogResult = DialogResult.None;
            close.Click += (s, e) =>
            {
                if (currentWork == null) { Close(); return; }
                if (installing || currentWork.IsCancellationRequested) return;
                currentWork.Cancel();
                UpdateActions();
                Status(L.T("amd.cancelling"));
            };
            website.Click += (s, e) => OpenSite(AmdDriverPackage.SupportUrl);
            terms.Click += (s, e) => OpenSite(AmdDriverPackage.LicenseUrl);
            choosePage.Click += (s, e) => ShowPageEditor();
            check.Click += async (s, e) => await Check();
            download.Click += async (s, e) => await Prepare();
            localFile.Click += async (s, e) => await ChooseLocalFile();
            install.Click += async (s, e) => await Install();
            page.TextChanged += (s, e) =>
            {
                offer = null; current = false; ClearPrepared(); UpdateActions(); Status(introduction, false);
            };
            FormClosing += (s, e) =>
            {
                if (currentWork == null) return;
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    if (!installing) { closeAfterWork = true; currentWork.Cancel(); }
                }
                else if (!installing) currentWork.Cancel();
            };
            Action fit = () =>
            {
                int width = table.ClientSize.Width - table.Padding.Horizontal - actions.Margin.Horizontal;
                foreach (Label label in new[] { pageLabel, licenseNotice })
                    label.MaximumSize = new Size(Math.Max(1, width - label.Margin.Horizontal), 0);
                foreach (Button button in actions.Controls.Cast<Button>().Concat(links.Controls.Cast<Button>()))
                    button.MaximumSize = new Size(Math.Max(1, width - button.Margin.Horizontal - 4), 0);
            };
            scroll.ClientSizeChanged += (s, e) => fit();
            Shown += (s, e) => { fit(); FocusDetails(); };
            Shown += async (s, e) =>
            {
                await FindPage(gpu, startCheck);
            };
            Accessibility.Order(this);
            Appearance.Apply(this, theme);
            Appearance.FollowSystem(this, theme);
            UpdateActions();
        }

        private async Task FindPage(GpuInfo gpu, bool startCheck)
        {
            if (!AmdDisplayInf.IsAmdInstance(instanceId)) return;
            findingPage = true;
            UpdateActions();
            string suggestion;
            try { suggestion = await Task.Run(() => AmdDriverPackage.SuggestedPage(gpu)); }
            catch (Exception ex) { Diagnostics.Log("AMD product lookup", ex); suggestion = ""; }
            findingPage = false;
            if (!IsDisposed) UpdateActions();
            if (IsDisposed || currentWork != null || page.TextLength != 0 || page.Visible) return;
            page.Text = suggestion;
            if (startCheck && !gpu.NeedsDriver && suggestion.Length != 0 && installedVersion != null
                && System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
                await Check();
        }

        private void ShowPageEditor()
        {
            pageLabel.Show(); page.Show(); UpdateActions(); page.Focus();
        }

        private static Button Action(string key)
        {
            return new ThemedButton
            {
                Text = L.T(key), AccessibleName = L.T(key).Replace("&", ""),
                AutoSize = true, Padding = new Padding(7, 5, 7, 5)
            };
        }

        private void UpdateActions()
        {
            bool ready = currentWork == null;
            page.ReadOnly = !ready;
            check.Enabled = ready && (!findingPage || page.Visible) && !current && !RefreshDriver && AmdDisplayInf.IsAmdInstance(instanceId);
            download.Enabled = ready && !current && offer != null && prepared == null && !RefreshDriver;
            localFile.Enabled = ready && !RefreshDriver && AmdDisplayInf.IsAmdInstance(instanceId);
            install.Enabled = ready && prepared != null && !RefreshDriver;
            licenseNotice.Visible = download.Enabled;
            choosePage.Enabled = terms.Enabled = website.Enabled = ready;
            close.Enabled = !installing && (ready || !currentWork.IsCancellationRequested);
            close.Text = L.T(!ready && !installing ? "amd.cancel" : current || RefreshDriver ? "amd.ok" : "dialog.close");
            close.AccessibleName = close.Text.Replace("&", "");
            AcceptButton = current || RefreshDriver ? close : page.Visible && check.Enabled ? check : null;
        }

        private void FocusDetails() { details.Focus(); details.Select(0, 0); }
        private void ShowProgress(string name)
        {
            progressBar.Value = 0;
            progressBar.AccessibleName = L.T(name);
            progressBar.Style = ProgressBarStyle.Marquee;
            progressBar.Show();
        }

        private void Status(string message, bool focus = true)
        {
            details.Text = message;
            if (focus) FocusDetails();
            else details.Select(0, 0);
        }

        private void OpenSite(string url)
        {
            try { using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { } }
            catch (Win32Exception ex) { Status(L.T("amd.error", ex.Message)); }
        }

        private async Task Run(string initial, Func<CancellationToken, Task<string>> work)
        {
            using (var cancellation = new CancellationTokenSource())
            {
                currentWork = cancellation;
                UpdateActions();
                Status(initial);
                string message;
                try { message = await work(cancellation.Token); }
                catch (OperationCanceledException) { message = L.T(cancellation.IsCancellationRequested ? "amd.cancelled" : "amd.timeout"); }
                catch (Win32Exception ex) { message = ex.NativeErrorCode == 1223 ? L.T("amd.cancelled") : L.T("amd.error", ex.Message); }
                catch (Exception ex) { message = L.T("amd.error", ex.Message); }
                if (IsDisposed) return;
                currentWork = null; installing = false;
                progressBar.Hide();
                progressBar.Style = ProgressBarStyle.Blocks;
                if (closeAfterWork) { Close(); return; }
                UpdateActions();
                Status(message);
            }
        }

        private Task Check()
        {
            Uri address;
            if (!Uri.TryCreate(page.Text.Trim(), UriKind.Absolute, out address) || !AmdDriverPackage.IsProductPage(address))
            {
                ShowPageEditor();
                Status(L.T("amd.pageError"));
                return Task.FromResult(0);
            }
            ClearPrepared(); offer = null; current = false;
            return Run(L.T("amd.checking"), async token =>
            {
                var found = await CheckOffer(address, token);
                token.ThrowIfCancellationRequested();
                offer = found;
                current = installedVersion != null && offer.StoreVersions.Length > 0 && offer.StoreVersions.All(v => v <= installedVersion);
                if (current) { offer = null; return L.T("amd.current"); }
                string versions = offer.StoreVersions.Length == 0 ? L.T("common.unavailable") : string.Join(", ", offer.StoreVersions.Select(v => v.ToString()));
                return L.T("amd.available", offer.Release, versions);
            });
        }

        private async Task ChooseLocalFile()
        {
            using (var picker = new OpenFileDialog
            {
                Title = L.T("amd.localOpen"), Filter = L.T("amd.localFilter"),
                CheckFileExists = true, RestoreDirectory = true
            })
                if (picker.ShowDialog(this) == DialogResult.OK) await PreparePackage(picker.FileName);
        }

        private Task Prepare() { return PreparePackage(null); }

        private Task PreparePackage(string source)
        {
            var found = offer;
            bool local = source != null;
            if (!local && found == null) return Task.FromResult(0);
            ClearPrepared();
            current = false;
            return Run(L.T(local ? "amd.localCopying" : "amd.downloading"), async token =>
            {
                AmdDriverPackage stage = new AmdDriverPackage(Elevation.IsAdministrator);
                try
                {
                    ShowProgress(local ? "amd.localCopyProgress" : "amd.downloadProgress");
                    bool downloading = true;
                    var progress = new Progress<int>(percent =>
                    {
                        if (!downloading || token.IsCancellationRequested || currentWork == null || currentWork.Token != token || IsDisposed) return;
                        progressBar.Style = ProgressBarStyle.Blocks;
                        progressBar.Value = percent;
                        Status(L.T(local ? "amd.localCopyPercent" : "amd.downloadPercent", percent), false);
                    });
                    if (local) await stage.Import(source, progress, token);
                    else await DownloadPackage(stage, found, progress, token);
                    downloading = false;
                    token.ThrowIfCancellationRequested();
                    if (!IsDisposed)
                    {
                        ShowProgress("amd.verifyProgress");
                        Status(L.T("amd.verifying"));
                    }
                    await Task.Run(() => stage.Prepare(instanceId, null, token));
                    token.ThrowIfCancellationRequested();
                    if (stage.Driver == null) return L.T("amd.incompatible");
                    if (stage.Driver.CurrentVersion == null && !stage.Driver.FirstInstall) return L.T("amd.unknownInstalled");
                    if (!stage.Driver.Newer)
                    {
                        current = true; offer = null;
                        return L.T("amd.notNewer", stage.Driver.Version, stage.Driver.CurrentVersion);
                    }
                    preparedFromFile = local;
                    prepared = stage; stage = null;
                    if (prepared.Driver.FirstInstall) return L.T("amd.firstReady", prepared.Driver.Version);
                    return L.T("amd.ready", prepared.Driver.CurrentVersion, prepared.Driver.Version);
                }
                finally { if (stage != null) stage.Dispose(); }
            });
        }

        private Task Install()
        {
            var selected = prepared;
            if (selected == null) return Task.FromResult(0);
            bool local = preparedFromFile;
            if (local || draftChanges)
            {
                string message = local ? L.T("amd.localInstallConfirm", selected.Driver.Version) : L.T("amd.discardDraft");
                if (local && draftChanges) message += Environment.NewLine + Environment.NewLine + L.T("amd.discardDraft");
                if (!SystemDialogs.Confirm(this, message, Text)) return Task.FromResult(0);
            }
            installing = true;
            return Run(L.T("amd.installing"), async token =>
            {
                ShowProgress("amd.installProgress");
                int result;
                try { result = await Task.Run(() => InstallPackage(instanceId, selected)); }
                finally { ClearPrepared(); offer = null; }
                RefreshDriver = result == AmdDisplayInf.Installed || result == AmdDisplayInf.RestartRequired;
                OfferBackgroundCleanup = local && RefreshDriver;
                switch (result)
                {
                    case AmdDisplayInf.Installed: return L.T("amd.installedOk");
                    case AmdDisplayInf.RestartRequired: return L.T("amd.restart");
                    case AmdDisplayInf.Changed: return L.T("amd.changed");
                    case AmdDisplayInf.NotBetter: current = true; return L.T("amd.windowsKeptDriver");
                    default: return L.T("amd.error", "0x" + result.ToString("X8"));
                }
            });
        }

        private void ClearPrepared()
        {
            if (prepared == null) return;
            prepared.Dispose(); prepared = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !installing) ClearPrepared();
            base.Dispose(disposing);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keys)
        {
            if (keys == Keys.F6) { FocusDetails(); return true; }
            return base.ProcessCmdKey(ref message, keys);
        }

        private sealed class DriverProgressBar : ProgressBar
        {
            protected override AccessibleObject CreateAccessibilityInstance()
            {
                return new ProgressAccessibility(this);
            }

            private sealed class ProgressAccessibility : ControlAccessibleObject
            {
                private readonly DriverProgressBar bar;
                internal ProgressAccessibility(DriverProgressBar bar) : base(bar) { this.bar = bar; }

                public override string Value
                {
                    get { return bar.Style == ProgressBarStyle.Marquee ? null : base.Value; }
                    set { base.Value = value; }
                }
            }
        }
    }
}
