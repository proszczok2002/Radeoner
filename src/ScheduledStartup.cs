using System;
using System.IO;

namespace Radeoner
{
    internal static class ScheduledStartup
    {
        private const int FileNotFound = unchecked((int)0x80070002);
        private const string SourceName = "startup-source.txt";
        private const string ExeName = "Radeoner.exe";
        private static string TaskName { get { return "Radeoner-" + Elevation.UserSid; } }
        private static bool SamePath(string first, string second)
        { return string.Equals(first, second, StringComparison.OrdinalIgnoreCase); }

        private static dynamic TaskFolder()
        {
            dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            scheduler.Connect();
            return scheduler.GetFolder(@"\");
        }
        // COM interop maps HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND) to FileNotFoundException.
        internal static bool IsMissingTask(Exception error) { return error.HResult == FileNotFound; }
        internal static bool Enabled
        {
            get
            {
                dynamic folder = TaskFolder();
                try { return (bool)folder.GetTask(TaskName).Enabled; }
                catch (Exception ex) { if (IsMissingTask(ex)) return false; throw; }
            }
        }
        internal static bool IsInstalledExecutable(string path)
        {
            string directory = Elevation.UserDirectory(false);
            return directory != null && SamePath(path, Path.Combine(directory, ExeName));
        }
        internal static string InstalledCopyFor(string source)
        {
            string directory = Elevation.UserDirectory(false);
            if (directory == null) return null;
            string executable = Path.Combine(directory, ExeName), origin = Path.Combine(directory, SourceName);
            return !SamePath(source, executable) && File.Exists(executable) && File.Exists(origin)
                && SamePath(File.ReadAllText(origin), source) ? executable : null;
        }
        internal static void SetEnabled(string source, bool enabled)
        {
            if (!Elevation.IsAdministrator) throw new UnauthorizedAccessException(L.T("startup.adminRequired"));
            if (!enabled)
            {
                dynamic folder = TaskFolder();
                try { folder.DeleteTask(TaskName, 0); }
                catch (Exception ex) { if (!IsMissingTask(ex)) throw; }
                return;
            }
            string target = InstallCopy(source);
            dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            scheduler.Connect();
            dynamic task = scheduler.NewTask(0);
            string sid = Elevation.UserSid;
            task.Principal.UserId = sid;
            task.Principal.LogonType = 3; // Interactive token.
            task.Principal.RunLevel = 1;
            task.Settings.DisallowStartIfOnBatteries = false;
            task.Settings.StopIfGoingOnBatteries = false;
            task.Settings.ExecutionTimeLimit = "PT0S";
            dynamic trigger = task.Triggers.Create(9); // Logon.
            trigger.UserId = sid;
            dynamic action = task.Actions.Create(0); // Executable.
            action.Path = target;
            action.Arguments = "--tray";
            action.WorkingDirectory = Path.GetDirectoryName(target);
            string taskSecurity = "O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FRFX;;;" + sid + ")";
            scheduler.GetFolder(@"\").RegisterTaskDefinition(TaskName, task, 6, sid, null, 3, taskSecurity);
            if (!SamePath(source, target)) File.WriteAllText(Path.Combine(Path.GetDirectoryName(target), SourceName), source);
        }
        private static string InstallCopy(string source)
        {
            string directory = Elevation.UserDirectory(true);
            string target = Path.Combine(directory, ExeName);
            if (SamePath(source, target) || InstalledCopyFor(source) != null) return target;
            if (File.Exists(target) && File.Exists(Path.Combine(directory, SourceName)))
                throw new IOException(L.T("startup.otherCopy"));
            string originalDirectory = Path.GetDirectoryName(source);
            foreach (string name in new[] { "Radeoner.settings.json", "Czytaj.txt", "Readme.en.txt", "LICENSE", "THIRD_PARTY_NOTICES.md" })
            {
                string original = Path.Combine(originalDirectory, name), destination = Path.Combine(directory, name);
                if (File.Exists(original) && !File.Exists(destination)) File.Copy(original, destination);
            }
            using (var config = typeof(ScheduledStartup).Assembly.GetManifestResourceStream("Radeoner.AppConfig"))
            using (var output = File.Create(target + ".config"))
                config.CopyTo(output);
            File.Copy(source, target, true);
            return target;
        }
    }
}
