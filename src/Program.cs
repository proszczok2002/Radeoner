using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Radeoner")]
[assembly: AssemblyDescription("Lekki, dostępny panel sterownika AMD dla Windows")]
[assembly: AssemblyProduct("Radeoner")]
[assembly: InternalsVisibleTo("Radeoner.Tests")]

namespace Radeoner
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--apply-update") return UpdateInstall.RunWorker(Path.GetFullPath(args[1]));
            if (args.Length == 2 && args[0] == "--driver-worker") return DriverHost.Run(int.Parse(args[1]), DriverHost.CreateBackend);
            if ((args.Length == 6 || (args.Length == 7 && args[6] == "--offline")) && args[0] == "--install-amd-driver")
                return AmdDriverPackage.Install(args[1], args[2], args[3], args[4], args[5], args.Length == 7);
            if (args.Length == 2 && args[0] == "--amd-background" && (args[1] == "pause" || args[1] == "restore"))
                return AmdBackground.Run(args[1] == "pause");
            L.Load(AppSettings.Load(AppSettings.DefaultPath).Language);
            if ((args.Length == 1 || args.Length == 3) && args[0] == "--test-update") return UpdateDiagnostics.RunAsync(args).GetAwaiter().GetResult();
            if (args.Length == 2 && args[0] == "--report")
            {
                // Read-only diagnostic entry point. No tuning setter is called here.
                try
                {
                    IBackend backend;
                    try { backend = new AmdBackend(); } catch (Exception ex) { backend = new UnavailableBackend(ex.Message); }
                    using (backend)
                    {
                        var text = new StringBuilder(backend.Status + "\r\n\r\n");
                        foreach (var gpu in backend.Gpus) text.AppendLine(backend.Read(gpu.Index).Report());
                        File.WriteAllText(Path.GetFullPath(args[1]), text.ToString(), new UTF8Encoding(true));
                        return 0;
                    }
                }
                catch (Exception ex)
                {
                    try { File.WriteAllText(Path.GetFullPath(args[1]), L.T("driver.122") + ex, new UTF8Encoding(true)); } catch { }
                    return 1;
                }
            }
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (sender, e) => { Diagnostics.Log("UI exception", e.Exception); SystemDialogs.Info(null, e.Exception.Message, L.T("driver.123")); };
            AppDomain.CurrentDomain.UnhandledException += (sender, e) => Diagnostics.Log("unhandled exception", e.ExceptionObject as Exception ?? new Exception(Convert.ToString(e.ExceptionObject)));
            string completePlan = null;
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--complete-update") completePlan = Path.GetFullPath(args[i + 1]);
            string mutexName = @"Local\Radeoner-SingleInstance";
            if (completePlan != null && UpdateInstall.ReadPlan(completePlan).SmokeExit) mutexName += "-Smoke-" + UpdateFeed.Hash(System.Text.Encoding.UTF8.GetBytes(completePlan));
            string executable = Application.ExecutablePath;
            string arguments = string.Join(" ", Array.ConvertAll(args, UpdateInstall.Quote));
            int launchUserIndex = Array.IndexOf(args, "--launch-user");
            string launchUser = launchUserIndex >= 0 && launchUserIndex + 1 < args.Length ? args[launchUserIndex + 1] : null;
            if (completePlan == null && !Elevation.IsAdministrator && Array.IndexOf(args, "--tray") < 0
                && TrayIcon.SignalShow(Array.IndexOf(args, "--driver-update") >= 0)) return 0;
            MainForm form;
            using (var mutex = new Mutex(false, mutexName))
            {
                bool acquired;
                try { acquired = mutex.WaitOne(0, false); } catch (AbandonedMutexException) { acquired = true; }
                if (!acquired)
                {
                    if (Array.IndexOf(args, "--tray") < 0) TrayIcon.SignalShow(Array.IndexOf(args, "--driver-update") >= 0);
                    return 0;
                }
                try
                {
                    if (completePlan == null)
                    {
                        string installed = null;
                        try { installed = ScheduledStartup.InstalledCopyFor(executable); }
                        catch (Exception ex) { Diagnostics.Log("autostart location", ex); }
                        if (installed != null || !Elevation.IsAdministrator)
                        {
                            mutex.ReleaseMutex();
                            acquired = false;
                            if (launchUser == null && !Elevation.IsAdministrator)
                                arguments += " --launch-user " + Elevation.UserSid;
                            return Elevation.Launch(installed ?? executable, arguments);
                        }
                    }
                    form = new MainForm(Array.IndexOf(args, "--tray") >= 0)
                    {
                        UpdateCompletionPlan = completePlan, UpdateWasRolledBack = Array.IndexOf(args, "--update-rolled-back") >= 0,
                        SuggestStartupMigration = Array.IndexOf(args, "--migrate-startup") >= 0,
                        OpenDriverUpdater = Array.IndexOf(args, "--driver-update") >= 0,
                        DifferentAdministrator = launchUser != null && launchUser != Elevation.UserSid
                    };
                    using (form) Application.Run(form);
                }
                finally { if (acquired) mutex.ReleaseMutex(); }
            }
            if (form.RestartExecutable != null) return Elevation.Launch(form.RestartExecutable, form.RestartArguments ?? "");
            return 0;
        }
    }
}
