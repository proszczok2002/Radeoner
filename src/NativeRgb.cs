using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Radeoner
{
    internal interface INativeRgb
    {
        int ReadLighting(int gpu, string id);
        void SetLighting(int gpu, string id, int color);
    }

    internal sealed class EneLighting
    {
        internal const string BoardName = "ASUS TUF Gaming Radeon RX 9070 XT";
        private const int DirectMode = 0x8020, EffectMode = 0x8021, Commit = 0x80A0;
        private const int DirectColors = 0x8100, ColorBytes = 4 * 3;
        private readonly Func<int, byte> read;
        private readonly Action<byte[]> write;

        internal EneLighting(Func<int, byte> read, Action<byte[]> write)
        {
            this.read = read;
            this.write = write;
        }

        internal static bool SupportsBoard(string id)
        {
            return id != null && Regex.IsMatch(id, @"^PCI[\\_]VEN_1002&DEV_7550&SUBSYS_06131043(?:[&\\]|$)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        internal static int Color(int red, int green, int blue, int brightness)
        {
            return ((red * brightness + 50) / 100) |
                   ((green * brightness + 50) / 100 << 8) |
                   ((blue * brightness + 50) / 100 << 16);
        }

        internal static void RequireExclusiveAccess()
        {
            foreach (string name in new[] { "OpenRGB", "LightingService", "SignalRgb", "SignalRgbCore" })
            {
                var processes = Process.GetProcessesByName(name);
                foreach (var process in processes) process.Dispose();
                if (processes.Length != 0) throw new IOException(L.T("rgb.nativeInUse", name));
            }
        }

        internal bool HasSignature()
        {
            for (int i = 0; i < 4; i++)
                if (read(0xA0 + i) != i) return false;
            return true;
        }

        internal byte Register(int address)
        {
            Select(address);
            return read(0x81);
        }

        private void Select(int address)
        {
            write(new[] { (byte)0, (byte)(address >> 8), (byte)address });
        }

        private void SetRegister(int address, byte value)
        {
            Select(address);
            write(new[] { (byte)1, value });
        }

        internal int ReadColor()
        {
            if (Register(DirectMode) != 1) return 0xFFFFFF;
            return Register(DirectColors) | Register(DirectColors + 2) << 8 | Register(DirectColors + 1) << 16;
        }

        internal byte[] Capture()
        {
            var state = new byte[ColorBytes + 2];
            state[0] = Register(EffectMode);
            state[1] = Register(DirectMode);
            for (int i = 0; i < ColorBytes; i++) state[i + 2] = Register(DirectColors + i);
            return state;
        }

        internal void Restore(byte[] state)
        {
            for (int i = 0; i < ColorBytes; i++) SetRegister(DirectColors + i, state[i + 2]);
            SetRegister(EffectMode, state[0]);
            SetRegister(DirectMode, state[1]);
            SetRegister(Commit, 1);
            byte[] restored = Capture();
            for (int i = 0; i < state.Length; i++)
                if (restored[i] != state[i])
                    throw new IOException(L.T("rgb.nativeUnconfirmed"));
        }

        internal void Apply(int color)
        {
            if (color < 0 || color > 0xFFFFFF) throw new ArgumentOutOfRangeException("color");
            var previous = Capture();
            byte[] channels = { (byte)color, (byte)(color >> 16), (byte)(color >> 8) };
            try
            {
                for (int i = 0; i < ColorBytes; i++) SetRegister(DirectColors + i, channels[i % 3]);
                // A controller left in its firmware Off effect may ignore direct mode.
                if (previous[0] == 0) SetRegister(EffectMode, 1);
                SetRegister(DirectMode, 1);
                SetRegister(Commit, 1);
                if (Register(DirectMode) != 1) throw new IOException(L.T("rgb.nativeUnconfirmed"));
                for (int i = 0; i < ColorBytes; i++)
                    if (Register(DirectColors + i) != channels[i % 3])
                        throw new IOException(L.T("rgb.nativeUnconfirmed"));
            }
            catch (Exception failure)
            {
                try { Restore(previous); }
                catch (Exception rollback) { throw new IOException(L.T("rgb.nativeRollback", failure.Message, rollback.Message), failure); }
                throw;
            }
        }
    }

    internal static class AdlxLighting
    {
        private const int DeviceAddress = 0x67 << 1, SpeedKhz = 100;
        // ADLX OEM lines. Line 2 belongs to OverDrive and is not an OEM line.
        private static readonly int[] OemLines = { 1, 3, 4, 5, 6, 7 };

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int Supported(IntPtr self, int line, int address, out byte supported);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int Transfer(IntPtr self, int line, int speed, int address, int offset,
            int size, [In, Out] byte[] bytes);

        internal static TResult WithController<TResult>(IntPtr system, AdlxObject gpu, Func<EneLighting, TResult> action)
        {
            IntPtr pointer;
            int result = Native.Method<Native.GpuPtr>(system, Slots.IADLXSystem.GetI2C)(system, gpu.Pointer, out pointer);
            using (var bus = new AdlxObject(pointer))
            {
                Native.Check(result, L.T("rgb.nativeUnavailable"));
                if (pointer == IntPtr.Zero) throw new IOException(L.T("rgb.nativeUnavailable"));
                var supported = bus.Method<Supported>(Slots.IADLXI2C.IsSupported);
                var read = bus.Method<Transfer>(Slots.IADLXI2C.Read);
                var repeatedRead = bus.Method<Transfer>(Slots.IADLXI2C.RepeatedStartRead);
                var write = bus.Method<Transfer>(Slots.IADLXI2C.Write);
                foreach (int candidate in OemLines)
                {
                    byte present;
                    if (supported(pointer, candidate, DeviceAddress, out present) != 0 || present == 0) continue;
                    foreach (var transfer in new[] { repeatedRead, read })
                    {
                        var controller = new EneLighting(offset =>
                        {
                            var bytes = new byte[1];
                            Native.Check(transfer(pointer, candidate, SpeedKhz, DeviceAddress, offset, bytes.Length, bytes),
                                L.T("rgb.nativeTransfer", L.T("rgb.nativeRead"), offset.ToString("X2", CultureInfo.InvariantCulture)));
                            return bytes[0];
                        }, bytes => Native.Check(write(pointer, candidate, SpeedKhz, DeviceAddress, 0, bytes.Length, bytes),
                            L.T("rgb.nativeTransfer", L.T("rgb.nativeWrite"), bytes[0].ToString("X2", CultureInfo.InvariantCulture))));
                        try { if (!controller.HasSignature()) continue; }
                        catch (InvalidOperationException) { continue; }
                        return action(controller);
                    }
                }
                throw new IOException(L.T("rgb.nativeUnavailable"));
            }
        }
    }
}
