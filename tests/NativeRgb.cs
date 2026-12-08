using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Radeoner;

internal static partial class Tests
{
    private const string AsusPciId = @"PCI\VEN_1002&DEV_7550&SUBSYS_06131043&REV_C0\4&01234567&0&0019";

    private sealed class EneFixture
    {
        internal readonly Dictionary<int, byte> Registers = new Dictionary<int, byte>();
        private int selected;
        internal int FailOnce = -1;
        internal int IgnoreAfterFailure = -1;
        private bool failed;
        internal int Commits;

        internal EneFixture()
        {
            Registers[0x8020] = 0;
            Registers[0x8021] = 0;
            for (int i = 0; i < 12; i++) Registers[0x8100 + i] = (byte)(100 + i);
        }

        internal EneLighting Controller()
        {
            return new EneLighting(command =>
            {
                if (command == 0x81) return Registers[selected];
                Check(command >= 0xA0 && command <= 0xA3, "Unexpected signature command");
                return (byte)(command - 0xA0);
            }, bytes =>
            {
                if (bytes[0] == 0)
                {
                    Check(bytes.Length == 3, "Invalid 16-bit ENE selector");
                    selected = bytes[1] << 8 | bytes[2];
                    return;
                }
                Check(bytes[0] == 1 && bytes.Length == 2, "Invalid ENE data command");
                if (selected == FailOnce) { FailOnce = -1; failed = true; throw new IOException("Fixture transfer failed."); }
                if (failed && selected == IgnoreAfterFailure) return;
                if (selected == 0x80A0) { Check(bytes[1] == 1, "Invalid ENE commit"); Commits++; }
                else Registers[selected] = bytes[1];
            });
        }
    }

    private sealed class NativeRgbFixture : INativeRgb
    {
        internal int Reads;
        internal readonly List<int> Writes = new List<int>();
        public int ReadLighting(int gpu, string id)
        {
            Check(gpu == 2 && id == AsusPciId, "Native RGB read targeted another GPU");
            Reads++;
            return 0x434241;
        }
        public void SetLighting(int gpu, string id, int color)
        {
            Check(gpu == 2 && id == AsusPciId, "Native RGB write targeted another GPU");
            Writes.Add(color);
        }
    }

    private static void RunNativeRgbTests()
    {
        Test("Native RGB uses the ASUS PCI subsystem and confirms all four ENE LEDs", () =>
        {
            Check(EneLighting.SupportsBoard(AsusPciId) && EneLighting.SupportsBoard(AsusPciId.ToLowerInvariant()), "ASUS PCI identity missed");
            foreach (string wrong in new[] { null, "AMD Radeon RX 9070 XT", AsusPciId.Replace("0613", "0608"),
                AsusPciId.Replace("1043", "1458"), AsusPciId.Replace("7550", "7590"), AsusPciId.Replace("0613", "06130") })
                Check(!EneLighting.SupportsBoard(wrong), "Unsupported PCI identity accepted");
            var fixture = new EneFixture();
            var controller = fixture.Controller();
            Check(controller.HasSignature() && controller.ReadColor() == 0xFFFFFF && fixture.Commits == 0, "Discovery modified lighting");
            int color = EneLighting.Color(255, 160, 62, 50);
            controller.Apply(color);
            Check(controller.ReadColor() == 0x1F5080 && fixture.Commits == 1, "Wrong software dimming or ENE wire order");
            for (int i = 0; i < 12; i += 3)
                Check(fixture.Registers[0x8100 + i] == 128 && fixture.Registers[0x8101 + i] == 31 &&
                    fixture.Registers[0x8102 + i] == 80, "LED did not receive R/B/G");
            controller.Apply(0);
            Check(controller.ReadColor() == 0 && fixture.Commits == 2, "Off did not write black");
        });
        Test("Native RGB restores all changed registers after an interrupted write", () =>
        {
            var fixture = new EneFixture();
            var controller = fixture.Controller();
            byte[] before = controller.Capture();
            fixture.FailOnce = 0x8105;
            bool failed = false;
            try { controller.Apply(0x563412); }
            catch (IOException) { failed = true; }
            Check(failed && before.SequenceEqual(controller.Capture()) && fixture.Commits == 1, "Partial change was retained");

            var ignored = new EneFixture { FailOnce = 0x8105, IgnoreAfterFailure = 0x8100 };
            string expected = L.T("rgb.nativeRollback", "Fixture transfer failed.", L.T("rgb.nativeUnconfirmed"));
            try { ignored.Controller().Apply(0x563412); }
            catch (IOException ex) { Check(ex.Message == expected, "Unconfirmed rollback was reported as restored"); return; }
            throw new Exception("Unconfirmed rollback was not reported");
        });
        Test("Direct RGB dialog is keyboard accessible and applies color and off to the selected card", () =>
        {
            var fixture = new NativeRgbFixture();
            using (var dialog = new RgbDialog(SystemFonts.MessageBoxFont, "system", fixture, new GpuInfo { Index = 2, Id = AsusPciId }))
            {
                dialog.Opacity = 0; dialog.Show();
                var button = Descendants(dialog).OfType<Button>().Single(c => c.AccessibleName == L.T("rgb.connectNative"));
                Check(button.Focused && fixture.Reads == 0, "Direct connect is not initially focused or performed I/O");
                Pump((Task)typeof(RgbDialog).GetMethod("ConnectNative", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(dialog, null));
                var controls = Descendants(dialog).ToArray();
                var devices = controls.OfType<ComboBox>().Single(c => c.AccessibleName == L.T("rgb.device"));
                Check(devices.Focused && devices.Text == EneLighting.BoardName, "Native discovery did not focus the GPU list");
                controls.OfType<NumericUpDown>().Single(c => c.AccessibleName == L.T("rgb.brightness")).Value = 50;
                var apply = typeof(RgbDialog).GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic);
                Pump((Task)apply.Invoke(dialog, new object[] { false }));
                Pump((Task)apply.Invoke(dialog, new object[] { true }));
                Check(fixture.Reads == 1 && fixture.Writes.SequenceEqual(new[] { 0x222121, 0 }), "Dialog did not route native RGB writes");
                var status = controls.OfType<TextBox>().Single(c => c.AccessibleName == L.T("rgb.status"));
                Check(status.Text == L.T("rgb.nativeSent"), "Unexpected status: " + status.Text);
                Check(dialog.ActiveControl == status, "The dialog did not select the native confirmation");
                if (Form.ActiveForm == dialog) Check(status.Focused, "Native confirmation did not receive keyboard focus");
                dialog.Close();
            }
        });
    }

    private static int LiveNativeRgb(bool apply)
    {
        EneLighting.RequireExclusiveAccess();
        GpuInfo gpu;
        byte[] original;
        using (var backend = new AmdBackend())
        {
            gpu = backend.Gpus.Single(g => EneLighting.SupportsBoard(g.Id));
            original = backend.WithLighting(gpu.Index, gpu.Id, c => c.Capture());
        }
        Console.WriteLine("PASS board identity and ENE read: " + gpu.Id + ", mode=" + original[0] + ", direct=" + original[1]);
        if (!apply) return 0;
        try
        {
            using (var worker = new IsolatedBackend())
            {
                worker.ReadLighting(gpu.Index, gpu.Id);
                foreach (int color in new[] { 0x19C74D, EneLighting.Color(77, 199, 25, 50), 0 })
                {
                    worker.SetLighting(gpu.Index, gpu.Id, color);
                    Check(worker.ReadLighting(gpu.Index, gpu.Id) == color, "Live ENE color did not match");
                    Console.WriteLine("PASS live ENE readback R/G/B={0}/{1}/{2}", color & 255, (color >> 8) & 255, color >> 16);
                }
            }
        }
        finally
        {
            using (var backend = new AmdBackend())
            {
                backend.WithLighting(gpu.Index, gpu.Id, c =>
                {
                    c.Restore(original);
                    Check(original.SequenceEqual(c.Capture()), "The original lighting registers could not be restored.");
                    return true;
                });
            }
            Console.WriteLine("PASS original ENE state restored");
        }
        return 0;
    }

    private static int LiveNvdaNativeRgb(string output)
    {
        L.Load("pl");
        var speech = new NvdaSpeech(output);
        Exception failure = null;
        using (var dialog = new RgbDialog(SystemFonts.MessageBoxFont, "system",
            new NativeRgbFixture(), new GpuInfo { Index = 2, Id = AsusPciId }))
        {
            dialog.Shown += async (sender, args) =>
            {
                try
                {
                    var controls = Descendants(dialog).ToArray();
                    var connect = controls.OfType<Button>().Single(c => c.AccessibleName == L.T("rgb.connectNative"));
                    var apply = controls.OfType<Button>().Single(c => c.AccessibleName == L.T("rgb.apply"));
                    await speech.Focus(dialog, connect, "native-rgb/connect");
                    string before = await speech.SnapshotAsync();
                    await (Task)typeof(RgbDialog).GetMethod("ConnectNative", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(dialog, null);
                    await speech.Native(dialog.Handle, before, "native-rgb/connected", EneLighting.BoardName);
                    await speech.Focus(dialog, apply, "native-rgb/apply");
                    before = await speech.SnapshotAsync();
                    await (Task)typeof(RgbDialog).GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(dialog, new object[] { false });
                    await speech.Native(dialog.Handle, before, "native-rgb/confirmed", L.T("rgb.nativeSent"));
                }
                catch (Exception ex) { failure = ex; }
                finally { dialog.Close(); }
            };
            Application.Run(dialog);
            if (failure != null) throw failure;
        }
        File.AppendAllText(output, "\r\nPASS NVDA direct RGB with the simulated controller.\r\n");
        return 0;
    }
}
