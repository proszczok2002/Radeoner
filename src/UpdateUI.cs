using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Radeoner
{
    public sealed partial class MainForm
    {
        internal string UpdateCompletionPlan;
        internal bool UpdateWasRolledBack;
        private readonly FlowLayoutPanel updateFields = new FlowLayoutPanel();
        private readonly GroupBox updateGroup = new GroupBox();
        private readonly CheckBox automaticUpdates = new ThemedCheckBox { AutoSize = true }, updatesAtStartup = new ThemedCheckBox { AutoSize = true };
        private readonly NumericUpDown updateMinutes = new ThemedNumber { Minimum = 5, Maximum = 10080, Width = 130 };
        private readonly Label updateIntervalLabel = new Label { AutoSize = true }, updateVersionLabel = new Label { AutoSize = true }, updateNote = new Label { AutoSize = true, MaximumSize = new Size(820, 0) };
        private readonly Button checkUpdate = Button(), installUpdate = Button();
        private readonly Button driverUpdate = Button();
        private readonly TextBox updateStatus = ReadOnlyText();
        private readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer();
        private readonly System.Windows.Forms.Timer offerTimer = new System.Windows.Forms.Timer { Interval = 500 };
        private readonly CancellationTokenSource updateCancellation = new CancellationTokenSource();
        private AvailableUpdate availableUpdate;
        private bool updateChecking, updateInstalling;
        private string notifiedVersion;
        private bool pendingUpdateOffer, showingUpdateOffer;

        private void BuildUpdates()
        {
            var groupFields = SettingsGroup(updateGroup);
            ConfigureFields(updateFields); updateFields.Dock = DockStyle.None; updateFields.AutoSize = true; updateFields.AutoScroll = false;
            groupFields.Controls.Add(updateFields);
            automaticUpdates.Checked = settings.CheckUpdates; updatesAtStartup.Checked = settings.CheckUpdatesOnStartup; updateMinutes.Value = settings.UpdateIntervalMinutes;
            updateFields.Controls.Add(updateVersionLabel); updateFields.Controls.Add(automaticUpdates); updateFields.Controls.Add(updatesAtStartup);
            var interval = new FlowLayoutPanel { AutoSize = true, WrapContents = true }; interval.Controls.Add(updateIntervalLabel); interval.Controls.Add(updateMinutes); updateFields.Controls.Add(interval);
            var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true }; actions.Controls.Add(checkUpdate); actions.Controls.Add(installUpdate); updateFields.Controls.Add(actions);
            updateStatus.Dock = DockStyle.None; updateStatus.Size = new Size(800, 110); updateFields.Controls.Add(updateStatus); updateFields.Controls.Add(updateNote);
            updateFields.Controls.Add(driverUpdate);
            driverUpdate.Click += async (s, e) => await ShowDriverUpdater();
            automaticUpdates.CheckedChanged += (s, e) => SaveUpdatePreferences(); updatesAtStartup.CheckedChanged += (s, e) => SaveUpdatePreferences(); updateMinutes.ValueChanged += (s, e) => SaveUpdatePreferences();
            checkUpdate.Click += async (s, e) => await CheckUpdates(true); installUpdate.Click += async (s, e) => await DownloadAndInstallUpdate();
            updateTimer.Tick += async (s, e) => await CheckUpdates(false);
            offerTimer.Tick += (s, e) => QueueUpdateOffer();
        }
        private async Task ShowDriverUpdater(bool fromTray = false)
        {
            if (busy || disposed || showingUpdateOffer) return;
            if (!fromTray) ShowFromTray();
            var selected = snapshot == null ? null : snapshot.Gpu;
            bool offerBackgroundCleanup = false;
            SetBusy(true);
            try
            {
                await FinishSensorRead();
                if (disposed) return;
                using (var dialog = new DriverUpdateDialog(selected, Font, settings.Theme, dirty, true))
                {
                    ShowToolDialog(dialog);
                    if (dialog.RefreshDriver && !disposed)
                    {
                        offerBackgroundCleanup = dialog.OfferBackgroundCleanup;
                        if (backend != null) { backend.Dispose(); backend = null; }
                        loadingSelection = true;
                        gpu.Items.Clear();
                        loadingSelection = false;
                        snapshot = sensors = null;
                        lastApply = null;
                        dirty = false;
                        ClearFields(tuningFields);
                        ClearFields(fanFields);
                        await Initialize(selected == null ? null : selected.Id);
                    }
                }
            }
            finally { SetBusy(false); }
            if (offerBackgroundCleanup && !disposed) await ChangeAmdBackground(true);
        }
        private void LocalizeUpdates()
        {
            updateGroup.Text = updateGroup.AccessibleName = L.T("update.tab");
            automaticUpdates.Text = L.T("update.automatic"); automaticUpdates.AccessibleName = L.T("update.automaticName");
            updatesAtStartup.Text = L.T("update.onStartup"); updatesAtStartup.AccessibleName = L.T("update.onStartupName");
            updateIntervalLabel.Text = L.T("update.interval"); updateMinutes.AccessibleName = L.T("update.intervalName"); updateMinutes.AccessibleDescription = L.T("update.intervalRange");
            Accessibility.Number(updateMinutes);
            updateVersionLabel.Text = L.T("update.current", L.Version); updateNote.Text = L.T("update.note");
            SetButton(checkUpdate, "update.check", "update.checkName"); SetButton(installUpdate, "update.install", "update.installName");
            SetButton(driverUpdate, "amd.title", "amd.title");
            updateStatus.AccessibleName = L.T("update.statusName");
            updateStatus.Text = availableUpdate == null ? L.T("update.source") : L.T("update.available", availableUpdate.Manifest.DisplayVersion);
        }
        private void UpdateUpdateActions()
        {
            updateFields.Enabled = !busy && !updateInstalling;
            checkUpdate.Enabled = !busy && !updateChecking && !updateInstalling;
            trayAppUpdate.Enabled = menuAppUpdate.Enabled = checkUpdate.Enabled && !showingUpdateOffer;
            installUpdate.Enabled = !busy && !updateChecking && !updateInstalling && availableUpdate != null;
            updatesAtStartup.Enabled = automaticUpdates.Checked; updateMinutes.Enabled = automaticUpdates.Checked;
        }
        private void SaveUpdatePreferences()
        {
            if (changingPreferences) return;
            var next = settings.Copy(); next.CheckUpdates = automaticUpdates.Checked; next.CheckUpdatesOnStartup = updatesAtStartup.Checked; next.UpdateIntervalMinutes = (int)updateMinutes.Value;
            if (!Persist(next))
            {
                changingPreferences = true; automaticUpdates.Checked = settings.CheckUpdates; updatesAtStartup.Checked = settings.CheckUpdatesOnStartup;
                updateMinutes.Value = settings.UpdateIntervalMinutes; changingPreferences = false;
            }
            ConfigureUpdateTimer(); UpdateUpdateActions();
        }
        private void ConfigureUpdateTimer()
        {
            updateTimer.Stop(); updateTimer.Interval = settings.UpdateIntervalMinutes * 60000;
            updateTimer.Enabled = started && settings.CheckUpdates && !SuppressAutomaticUpdateChecks && !disposed;
        }
        private async void StartUpdateChecks()
        {
            ConfigureUpdateTimer();
            if (settings.CheckUpdates && settings.CheckUpdatesOnStartup && !SuppressAutomaticUpdateChecks && !disposed) await CheckUpdates(false);
        }
        private async Task CheckUpdates(bool manual, bool fromTray = false)
        {
            if (updateChecking || updateInstalling || showingUpdateOffer || disposed) return;
            updateChecking = true; UpdateUpdateActions(); updateStatus.Text = L.T("update.checking");
            if (manual) { if (!fromTray) SelectPage(4); Announce(updateStatus.Text); }
            try
            {
                using (var transport = new GithubTransport()) availableUpdate = await new UpdateFeed(transport).CheckAsync(new Version(BuildInfo.AssemblyVersion), updateCancellation.Token);
                if (disposed) return;
                updateStatus.Text = availableUpdate == null ? L.T("update.upToDate", L.Version, DateTime.Now.ToString("HH:mm:ss")) : L.T("update.available", availableUpdate.Manifest.DisplayVersion);
                if (manual || availableUpdate != null) Announce(updateStatus.Text);
                if (availableUpdate != null && (manual || notifiedVersion != availableUpdate.Manifest.Version)) pendingUpdateOffer = true;
                else if (manual && availableUpdate == null) SystemDialogs.Info(DialogOwner, updateStatus.Text, "Radeoner");
            }
            catch (OperationCanceledException) { if (!disposed) updateStatus.Text = L.T("update.cancelled"); }
            catch (Exception ex)
            {
                if (!disposed)
                {
                    updateStatus.Text = L.T("update.checkFailed", ex.Message);
                    if (manual) { Announce(updateStatus.Text); if (fromTray) SystemDialogs.Info(DialogOwner, updateStatus.Text, "Radeoner"); }
                }
            }
            finally { updateChecking = false; if (!disposed) { UpdateUpdateActions(); QueueUpdateOffer(); } }
        }
        private void QueueUpdateOffer()
        {
            if (disposed) return;
            offerTimer.Enabled = pendingUpdateOffer;
            if (!pendingUpdateOffer || disposed || busy || updateChecking || updateInstalling || showingUpdateOffer || !IsHandleCreated) return;
            BeginInvoke((Action)(async () => { if (!pendingUpdateOffer || disposed || busy || updateChecking || updateInstalling || showingUpdateOffer || !Enabled) return; pendingUpdateOffer = false; offerTimer.Stop(); await DownloadAndInstallUpdate(); }));
        }
        private async Task DownloadAndInstallUpdate()
        {
            if (availableUpdate == null || busy || updateChecking || updateInstalling || disposed || showingUpdateOffer) return;
            bool accepted; showingUpdateOffer = true; notifiedVersion = availableUpdate.Manifest.Version;
            var update = availableUpdate;
            string notes = UpdateFeed.ReadableNotes(update.ReleaseNotes);
            string summary = L.T("update.confirm", L.Version, update.Manifest.DisplayVersion) + (dirty ? "\r\n" + L.T("update.unsaved") : "");
            try
            {
                using (var dialog = new DetailsDialog(L.T("update.availableTitle", update.Manifest.DisplayVersion),
                    summary + "\r\n\r\n" + L.T("update.changes") + "\r\n" + notes, Font, settings.Theme, true))
                    accepted = ShowToolDialog(dialog) == DialogResult.Yes;
            }
            finally { showingUpdateOffer = false; }
            if (!accepted) return;
            updateInstalling = true; SetBusy(true); UpdatePlan plan = null; bool workerStarted = false;
            try
            {
                await FinishSensorRead(); Announce(L.T("update.downloading")); updateStatus.Text = status.Text;
                using (var cancellation = CancellationTokenSource.CreateLinkedTokenSource(updateCancellation.Token))
                using (var dialog = new UpdateDownloadDialog(update.Manifest.DisplayVersion, Font, settings.Theme, cancellation,
                    (progress, token) => PrepareUpdate(update, progress, token)))
                {
                    DialogResult result = ShowToolDialog(dialog);
                    plan = dialog.Plan;
                    if (dialog.Error != null) throw dialog.Error;
                    if (result != DialogResult.OK)
                    {
                        if (plan != null) UpdateInstall.CleanStaging(plan);
                        updateStatus.Text = L.T("update.downloadCancelled"); Announce(updateStatus.Text);
                        return;
                    }
                }
                Announce(L.T("update.restarting"));
                using (var worker = UpdateInstall.StartWorker(plan)) { if (worker == null) throw new IOException(L.T("update.workerFailed")); }
                workerStarted = true; exitRequested = true; timer.Stop(); updateTimer.Stop(); busy = false; Close();
            }
            catch (Exception ex)
            {
                if (plan != null && !workerStarted) try { UpdateInstall.CleanStaging(plan); } catch { }
                if (!disposed)
                {
                    updateStatus.Text = L.T("update.installFailed", ex.Message); Announce(updateStatus.Text);
                    SystemDialogs.Info(DialogOwner, updateStatus.Text, "Radeoner");
                }
            }
            finally { updateInstalling = false; SetBusy(false); }
        }
        private static async Task<UpdatePlan> PrepareUpdate(AvailableUpdate update, IProgress<int> progress, CancellationToken token)
        {
            byte[] archive;
            using (var transport = new GithubTransport())
                archive = await new UpdateFeed(transport).DownloadAsync(update, token, progress).ConfigureAwait(false);
            using (var parent = Process.GetCurrentProcess())
                return await Task.Run(() => UpdateInstall.Stage(update, archive, AppDomain.CurrentDomain.BaseDirectory, parent, true, false), token).ConfigureAwait(false);
        }
        private async Task CompleteUpdate()
        {
            SetBusy(true);
            try
            {
                var plan = await UpdateInstall.ConfirmAsync(UpdateCompletionPlan);
                Announce(L.T("update.completed", plan.DisplayVersion));
                SetBusy(false);
                if (plan.SmokeExit) await RequestExit();
                else
                {
                    string notes = plan.ReleaseNotes;
                    if (string.IsNullOrEmpty(notes))
                        using (var stream = typeof(MainForm).Assembly.GetManifestResourceStream("Radeoner.ReleaseNotes"))
                            if (stream != null)
                                using (var reader = new StreamReader(stream)) notes = UpdateFeed.ReadableNotes(reader.ReadToEnd());
                    using (var dialog = new DetailsDialog(L.T("update.completedTitle", plan.DisplayVersion),
                        string.IsNullOrWhiteSpace(notes) ? L.T("update.noNotes") : notes, Font, settings.Theme, updateCompleted: true))
                    {
                        if (ShowToolDialog(dialog) == DialogResult.Yes) ShowFromTray();
                    }
                    SuggestStartupMigration = new Version(plan.OldVersion) <= new Version(1, 0, 10, 0);
                    if (!Elevation.IsAdministrator)
                        await RestartApplication(Application.ExecutablePath, "--launch-user " + Elevation.UserSid
                            + (SuggestStartupMigration ? " --migrate-startup" : "") + (DialogOwner == null ? " --tray" : ""));
                }
            }
            catch (Exception ex)
            {
                Diagnostics.Log("update completion", ex);
                if (!disposed) Announce(L.T("update.installFailed", ex.Message));
            }
            finally { SetBusy(false); }
        }
        private void DisposeUpdates() { updateTimer.Dispose(); offerTimer.Dispose(); updateCancellation.Cancel(); updateCancellation.Dispose(); }
    }
}
