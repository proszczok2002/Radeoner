using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Radeoner
{
    public sealed partial class MainForm
    {
        private readonly MenuStrip mainMenu = new MenuStrip { Dock = DockStyle.Fill };
        private readonly ToolStripMenuItem fileMenu = new ToolStripMenuItem(), helpMenu = new ToolStripMenuItem();
        private readonly ToolStripMenuItem menuImport = new ToolStripMenuItem(), menuExport = new ToolStripMenuItem(), menuHelp = new ToolStripMenuItem();
        private readonly ToolStripMenuItem menuAppUpdate = new ToolStripMenuItem(), menuDriverUpdate = new ToolStripMenuItem();
        private readonly ToolStripMenuItem mainProfiles = new ToolStripMenuItem(), trayProfiles = new ToolStripMenuItem();
        private string activeProfilePath;
        private GpuProfile activeProfile;

        private Form DialogOwner { get { return Visible && WindowState != FormWindowState.Minimized ? this : null; } }

        private DialogResult ShowToolDialog(Form dialog)
        {
            var owner = DialogOwner;
            if (owner != null) return dialog.ShowDialog(owner);
            dialog.StartPosition = FormStartPosition.CenterScreen;
            dialog.ShowInTaskbar = true;
            return dialog.ShowDialog();
        }

        private void BuildMainMenu()
        {
            MainMenuStrip = mainMenu;
            mainMenu.Items.AddRange(new ToolStripItem[] { fileMenu, mainProfiles, helpMenu });
            fileMenu.DropDownItems.AddRange(new ToolStripItem[] { menuImport, menuExport });
            helpMenu.DropDownItems.AddRange(new ToolStripItem[] { menuHelp, new ToolStripSeparator(), menuAppUpdate, menuDriverUpdate });
            menuImport.Click += async (s, e) => await ImportProfile();
            menuExport.Click += (s, e) => ExportProfile();
            menuHelp.Click += (s, e) => ShowHelp();
            menuAppUpdate.Click += async (s, e) => await CheckUpdates(true);
            menuDriverUpdate.Click += async (s, e) => await ShowDriverUpdater();
            mainProfiles.DropDownOpening += (s, e) => BuildProfileMenu(mainProfiles);
            trayProfiles.DropDownOpening += (s, e) => BuildProfileMenu(trayProfiles);
        }

        private void LocalizeMainMenu()
        {
            MenuText(fileMenu, "menu.file"); MenuText(helpMenu, "menu.help");
            MenuText(mainProfiles, "menu.profiles"); MenuText(trayProfiles, "menu.profiles");
            MenuText(menuImport, "ui.import"); MenuText(menuExport, "ui.export");
            MenuText(menuHelp, "ui.help"); MenuText(menuAppUpdate, "tray.appUpdate");
            MenuText(menuDriverUpdate, "amd.check");
            BuildProfileMenu(mainProfiles);
            BuildProfileMenu(trayProfiles);
        }

        private static void MenuText(ToolStripItem item, string key)
        {
            item.Text = L.T(key);
            item.AccessibleName = item.Text.Replace("&", "");
        }

        private void UpdateMenuActions()
        {
            menuImport.Enabled = import.Enabled;
            menuExport.Enabled = export.Enabled;
            trayDriverUpdate.Enabled = menuDriverUpdate.Enabled = !busy && !showingUpdateOffer && !updateChecking;
            mainProfiles.Enabled = trayProfiles.Enabled = !busy && !showingUpdateOffer;
        }

        private string[] ProfilePaths { get { return settings.TrayProfiles ?? new string[0]; } }

        private void BuildProfileMenu(ToolStripMenuItem menu)
        {
            var oldItems = menu.DropDownItems.Cast<ToolStripItem>().ToArray();
            menu.DropDownItems.Clear();
            foreach (var old in oldItems) old.Dispose();
            var paths = ProfilePaths;
            bool markActive = activeProfile != null && snapshot != null && ProfileMatchesCurrent();
            foreach (var path in paths)
            {
                string name = ProfileLabel(path, paths);
                var item = ProfileItem(name);
                item.Enabled = snapshot != null && backend != null;
                item.Checked = markActive && string.Equals(path, activeProfilePath, StringComparison.OrdinalIgnoreCase);
                item.Click += async (s, e) => await ApplyMenuProfile(path, name);
                menu.DropDownItems.Add(item);
            }
            if (paths.Length > 0) menu.DropDownItems.Add(new ToolStripSeparator());
            var add = new ToolStripMenuItem();
            MenuText(add, "menu.profileAdd");
            add.Click += (s, e) => AddMenuProfiles();
            menu.DropDownItems.Add(add);
            if (paths.Length > 0)
            {
                var remove = new ToolStripMenuItem();
                MenuText(remove, "menu.profileRemove");
                foreach (var path in paths)
                {
                    var item = ProfileItem(ProfileLabel(path, paths));
                    item.Click += (s, e) => SaveMenuProfiles(ProfilePaths.Where(p => !string.Equals(p, path, StringComparison.OrdinalIgnoreCase)).ToArray());
                    remove.DropDownItems.Add(item);
                }
                menu.DropDownItems.Add(remove);
            }
            Appearance.ApplyMenu((ToolStrip)menu.Owner ?? mainMenu, settings.Theme);
        }

        private bool ProfileMatchesCurrent()
        {
            try { return Profiles.Prepare(snapshot, activeProfile).Empty; }
            catch (InvalidOperationException) { return false; }
        }

        private static string ProfileLabel(string path, string[] paths)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (paths.Count(p => string.Equals(Path.GetFileNameWithoutExtension(p), name, StringComparison.OrdinalIgnoreCase)) > 1)
                return name + " (" + Path.GetDirectoryName(path) + ")";
            return name;
        }

        private static ToolStripMenuItem ProfileItem(string name)
        { return new ToolStripMenuItem(name.Replace("&", "&&")) { AccessibleName = name }; }

        private void AddMenuProfiles()
        {
            using (var dialog = new OpenFileDialog { Title = L.T("menu.profileAdd").Replace("&", ""),
                Filter = L.T("profile.filter"), CheckFileExists = true, Multiselect = true, RestoreDirectory = true })
            {
                var owner = DialogOwner;
                if ((owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) != DialogResult.OK) return;
                var paths = ProfilePaths.Concat(dialog.FileNames).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (paths.Length > 64 || paths.Sum(p => p.Length) > 16000)
                { SystemDialogs.Info(owner, L.T("menu.profileLimit"), L.T("menu.profiles").Replace("&", "")); return; }
                SaveMenuProfiles(paths);
            }
        }

        private void SaveMenuProfiles(string[] paths)
        {
            var next = settings.Copy();
            next.TrayProfiles = paths.Length == 0 ? null : paths;
            if (Persist(next)) Announce(L.T("menu.profileListSaved"));
        }

        private async Task ApplyMenuProfile(string path, string name)
        {
            if (busy || snapshot == null || backend == null) return;
            SetBusy(true);
            bool applying = false;
            try
            {
                int index = snapshot.Gpu.Index;
                string device = snapshot.Gpu.Id;
                var profile = Profiles.Load(path);
                await FinishSensorRead();
                var reviewed = await Task.Run(() => backend.Read(index));
                if (disposed) return;
                if (reviewed.Gpu.Id != device) throw new InvalidOperationException(L.T("driver.110"));
                var changes = Profiles.Prepare(reviewed, profile);
                if (!changes.Empty)
                {
                    string question = L.T("menu.profileConfirm", name) + "\r\n\r\n" + Validation.Describe(reviewed, changes);
                    if (dirty) question += "\r\n\r\n" + L.T("menu.profileDraft");
                    if (!SystemDialogs.Confirm(DialogOwner, question, L.T("ui.applyTitle"))) return;
                    applying = true;
                    await ApplyReviewedChanges(reviewed, changes);
                    if (disposed) return;
                }
                activeProfilePath = path;
                activeProfile = profile;
                string result = L.T(changes.Empty ? "profile.same" : "menu.profileApplied", name);
                Announce(result);
                if (DialogOwner == null && tray != null) tray.Notice("Radeoner", result);
            }
            catch (Exception ex)
            {
                if (applying) lastApply = null;
                if (!disposed)
                {
                    Announce(ex.Message);
                    SystemDialogs.Info(DialogOwner, ex.Message, L.T("ui.messageTitle"));
                }
            }
            finally { SetBusy(false); }
        }
    }
}
