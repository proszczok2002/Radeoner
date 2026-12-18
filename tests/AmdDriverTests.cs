using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Radeoner;

internal static partial class Tests
{
    private const string TestInstanceId = @"PCI\VEN_1002&DEV_150E&SUBSYS_3A191043&REV_E3\4&35FE04F8&0&0041";
    private const string TestAmdPage = "https://www.amd.com/en/support/downloads/drivers.html/graphics/radeon-rx/radeon-rx-9000-series/amd-radeon-rx-9070-xt.html";

    private static void RunAmdDriverTests()
    {
        Test("AMD download progress follows known length and stays indeterminate without it", () =>
        {
            byte[] data = new byte[512 * 1024];
            var progress = new DriverProgress();
            using (var input = new MemoryStream(data))
            using (var output = new MemoryStream())
            {
                Check(AmdDriverPackage.Copy(input, output, data.Length, progress, CancellationToken.None).GetAwaiter().GetResult()
                    == data.Length && output.Length == data.Length, "Incorrect copy length");
                Check(progress.Values.SequenceEqual(new[] { 0, 25, 50, 75, 99 }), "Incorrect or repeated percentage");
                input.Position = 0;
                output.SetLength(0);
                progress.Values.Clear();
                AmdDriverPackage.Copy(input, output, null, progress, CancellationToken.None).GetAwaiter().GetResult();
                Check(progress.Values.Count == 0 && output.Length == data.Length, "Unknown size produced a made-up percentage");
            }
        });
        Test("AMD product lookup selects the newest full AMD package in the matching Windows section", () =>
        {
            var address = new Uri(TestAmdPage);
            Check(AmdDriverPackage.SuggestedPage(new GpuInfo { Name = "AMD Radeon RX 9070 XT" }) == TestAmdPage, "RX 9070 XT page was not recognized");
            Check(AmdDriverPackage.SuggestedPage(new GpuInfo { Name = "AMD Radeon RX 9060 XT", Memory = "8192 MB, GDDR6" })
                .EndsWith("amd-radeon-rx-9060-xt-8gb.html", StringComparison.Ordinal), "RX 9060 XT 8GB page was not recognized");
            const string marker = "<h2><button>Windows 11 - 64-Bit Edition</button></h2>";
            const string note = "/en/resources/support-articles/release-notes/RN-RAD-WIN-26-11-2.html";
            Func<string, string> entry = url => "<article><a href='" + url + "'>Download</a><a href='" + note + "'>Notes</a></article>";
            const string prefix = "https://drivers.amd.com/drivers/";
            const string older = "whql-amd-software-adrenalin-edition-26.9.2-win11.exe";
            const string newer = "whql-amd-software-adrenalin-edition-26.11.2-win11.exe";
            string bad = entry("https://drivers.amd.com.example/drivers/" + newer)
                + entry(prefix + "whql-amd-software-adrenalin-edition-27.1.0-minimalsetup_web.exe");
            var offer = AmdDriverPackage.ParseProductPage(address, marker + bad + entry(prefix + older) + entry(prefix + newer)
                + "<h2><button>Windows 10 - 64-Bit Edition</button></h2>" + entry(prefix + newer.Replace("26.11.2", "29.10.0")), 11);
            Check(offer.Package.AbsoluteUri == prefix + newer && offer.Notes.AbsolutePath == note && offer.Release == new Version(26, 11, 2), "Incorrect AMD package");
            try { AmdDriverPackage.ParseProductPage(address, marker + bad, 11); throw new InvalidOperationException("Unexpected package was accepted"); }
            catch (IOException) { }
            Check(!AmdDriverPackage.IsProductPage(new Uri("https://www.amd.com.example" + address.AbsolutePath)), "Foreign product page accepted");
            Check(AmdDriverPackage.ContainsOnlyDisplaySoftware("SoftwareType=1\nSoftwareBinary=regamdcomp.exe"), "Driver runtime registration rejected");
            Check(!AmdDriverPackage.ContainsOnlyDisplaySoftware("SoftwareType=2\nSoftwareID=pfn://Radeon"), "Store app accepted");
            Check(!AmdDriverPackage.ContainsOnlyDisplaySoftware("SoftwareType=1\nSoftwareBinary=setup.exe"), "Additional installer accepted");
        });
        Test("Elevated AMD worker rejects malformed inputs before touching drivers", () =>
        {
            Check(AmdDisplayInf.DecodeVersion((32UL << 48) | (32029UL << 16) | 2010UL) == new Version(32, 0, 32029, 2010), "Windows PnP driver version ABI is wrong");
            Check(AmdDisplayInf.IsAmdInstance(TestInstanceId), "Valid GPU instance rejected");
            string hash = new string('a', 64);
            Check(AmdDriverPackage.Install(TestInstanceId, @"C:\unrelated.exe", hash, hash, "32.0.32029.2010") == AmdDisplayInf.Changed,
                "Unexpected input path reached privileged work");
            Check(AmdDriverPackage.Install(TestInstanceId + "\" extra", "", hash, hash, "32.0.32029.2010") == AmdDisplayInf.Changed,
                "Invalid GPU instance advanced");
        });
        Test("AMD package dialog keeps keyboard controls visible and installation locked in all six languages", () =>
        {
            foreach (string language in L.Languages)
            {
                L.Load(language);
                using (var font = new Font(SystemFonts.MessageBoxFont.FontFamily, SystemFonts.MessageBoxFont.Size * 2))
                using (var dialog = new DriverUpdateDialog(new GpuInfo { Name = "Radeon test GPU", Id = TestInstanceId, Driver = "32.0.12345.67" }, font, "system"))
                {
                    dialog.Size = new Size(600, 500);
                    dialog.Opacity = 0;
                    dialog.Show(); Application.DoEvents();
                    var controls = Descendants(dialog).ToList();
                    var details = controls.OfType<TextBox>().Single(t => t.Multiline);
                    var prepare = controls.OfType<Button>().Single(b => b.AccessibleName == L.T("amd.prepare"));
                    var install = controls.OfType<Button>().Single(b => b.AccessibleName == L.T("amd.install"));
                    Check(details.ReadOnly && details.Text.Contains("32.0.12345.67") && details.Focused, "Installed driver is not readable at first focus");
                    Check(!prepare.Enabled && !install.Enabled, "Unverified package could be installed");
                    foreach (Control control in controls.Where(c => c.Visible && c.Enabled && (c is Button || c is TextBox)))
                        CheckFocusVisible(control, "AMD packages/" + language);
                    dialog.Close();
                }
            }
            L.Load("pl");
        });
        Test("Driver check shows an inline result and only enables the next available action", () =>
        {
            L.Load("en");
            try
            {
                SystemDialogs.TestShow = (title, body, question) => { throw new Exception("Driver check opened a modal dialog"); };
                using (var dialog = new DriverUpdateDialog(new GpuInfo { Name = "Fixture", Id = TestInstanceId, Driver = "32.0.10000.0" },
                    SystemFonts.MessageBoxFont, "dark"))
                {
                    dialog.Opacity = 0;
                    dialog.Show(); Application.DoEvents();
                    var page = Field<TextBox>(dialog, "page"); var status = Field<TextBox>(dialog, "details");
                    var download = Field<Button>(dialog, "download"); var install = Field<Button>(dialog, "install");
                    var close = Field<Button>(dialog, "close"); var check = Field<Button>(dialog, "check");
                    Field<Button>(dialog, "choosePage").PerformClick();
                    Check(page.Visible && page.Focused && dialog.AcceptButton == check, "Manual AMD page is not reachable by keyboard");
                    page.Text = TestAmdPage;
                    dialog.CheckOffer = (address, token) => System.Threading.Tasks.Task.FromResult(new AmdDriverOffer
                    { Release = new Version(26, 11, 2), StoreVersions = new[] { new Version(32, 0, 11000, 0) } });
                    Pump((System.Threading.Tasks.Task)Call(dialog, "Check"));
                    Check(download.Enabled && !install.Enabled && status.Focused && status.Text.Contains("26.11.2"), "Update does not offer download inline");
                    dialog.CheckOffer = (address, token) => System.Threading.Tasks.Task.FromResult(new AmdDriverOffer
                    { Release = new Version(26, 11, 2), StoreVersions = new[] { new Version(32, 0, 10000, 0) } });
                    Pump((System.Threading.Tasks.Task)Call(dialog, "Check"));
                    Check(status.Text == L.T("amd.current") && !download.Enabled && !install.Enabled
                        && close.AccessibleName == L.T("amd.ok") && dialog.AcceptButton == close, "Up-to-date state does not end in a single OK");
                    close.PerformClick();
                }
            }
            finally { SystemDialogs.TestShow = null; L.Load("pl"); }
        });
        Test("AMD download reports percentage and Cancel returns to the offer without closing", () =>
        {
            using (var dialog = new DriverUpdateDialog(new GpuInfo { Name = "Fixture", Id = TestInstanceId },
                SystemFonts.MessageBoxFont, "system"))
            {
                dialog.Opacity = 0; dialog.Show();
                Call(dialog, "ShowPageEditor");
                Field<TextBox>(dialog, "page").Text = TestAmdPage;
                dialog.CheckOffer = (address, token) => Task.FromResult(new AmdDriverOffer { Release = new Version(26, 11, 2) });
                Pump((Task)Call(dialog, "Check"));
                string stagedPath = null;
                dialog.DownloadPackage = async (package, offer, progress, token) =>
                {
                    stagedPath = package.FilePath;
                    File.WriteAllText(stagedPath, "partial download");
                    progress.Report(42);
                    await Task.Delay(Timeout.Infinite, token);
                };
                var preparation = (Task)Call(dialog, "Prepare");
                Application.DoEvents();
                var details = Field<TextBox>(dialog, "details");
                var cancel = Field<Button>(dialog, "close");
                var bar = Field<ProgressBar>(dialog, "progressBar");
                Check(details.Text == L.T("amd.downloadPercent", 42) && cancel.AccessibleName == L.T("amd.cancel").Replace("&", ""),
                    "Percentage or Cancel is missing");
                Check(bar.Visible && bar.Style != ProgressBarStyle.Marquee && bar.Value == 42 &&
                    bar.AccessibilityObject.Role == AccessibleRole.ProgressBar && bar.AccessibilityObject.Name == L.T("amd.downloadProgress") &&
                    (bar.AccessibilityObject.Value ?? "").Contains("42"),
                    "Download progress is not exposed as a named progress bar");
                Check(cancel.Enabled && dialog.CancelButton == cancel && cancel.DialogResult == DialogResult.None
                    && !Field<Button>(dialog, "install").Enabled,
                    "Cancellation is not reachable or installation is enabled too soon");
                cancel.PerformClick();
                Pump(preparation);
                Check(dialog.Visible && !bar.Visible && details.Text == L.T("amd.cancelled") && Field<Button>(dialog, "download").Enabled,
                    "Cancellation did not return to the offer");
                Check(!File.Exists(stagedPath), "A partially downloaded driver was retained");
                dialog.Close();
            }
        });
        Test("Driver installation shows a named indeterminate bar until Windows reports a result", () =>
        {
            using (var dialog = new DriverUpdateDialog(new GpuInfo { Name = "Fixture", Id = TestInstanceId },
                SystemFonts.MessageBoxFont, "system"))
            using (var finish = new ManualResetEventSlim())
            {
                dialog.Opacity = 0; dialog.Show();
                typeof(DriverUpdateDialog).GetField("prepared", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .SetValue(dialog, new AmdDriverPackage());
                dialog.InstallPackage = (id, selected) =>
                {
                    if (!finish.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
                    return AmdDisplayInf.Installed;
                };
                var installation = (Task)Call(dialog, "Install");
                var bar = Field<ProgressBar>(dialog, "progressBar");
                try
                {
                    Check(bar.Visible && bar.Style == ProgressBarStyle.Marquee &&
                        bar.AccessibilityObject.Role == AccessibleRole.ProgressBar && bar.AccessibilityObject.Name == L.T("amd.installProgress") &&
                        string.IsNullOrEmpty(bar.AccessibilityObject.Value),
                        "Installation is missing a named indeterminate bar");
                    Check(!Field<Button>(dialog, "close").Enabled && Field<TextBox>(dialog, "details").Text == L.T("amd.installing"),
                        "Installation offers cancellation or has the wrong status");
                }
                finally { finish.Set(); Pump(installation); }
                Check(!bar.Visible && Field<TextBox>(dialog, "details").Text == L.T("amd.installedOk"), "Installation result is missing");
                dialog.Close();
            }
        });
    }

    private sealed class DriverProgress : IProgress<int>
    {
        internal readonly List<int> Values = new List<int>();
        public void Report(int value) { Values.Add(value); }
    }
}
