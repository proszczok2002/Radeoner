using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Radeoner
{
    // Keep Windows scroll positions, hit testing and accessibility. Paint only the native non-client track.
    internal sealed class DarkScrollbars : NativeWindow
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Bounds
        {
            internal int Left, Top, Right, Bottom;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct ScrollInfo
        {
            internal int Size;
            internal Bounds Bounds;
            internal int Button, ThumbStart, ThumbEnd, Reserved;
            internal uint State, StartButton, BeforeThumb, Thumb, AfterThumb, EndButton;
        }
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Bounds bounds);
        [DllImport("user32.dll")] private static extern bool GetScrollBarInfo(IntPtr window, int id, ref ScrollInfo info);
        [DllImport("user32.dll")] private static extern IntPtr GetWindowDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);

        private readonly Control control;
        internal bool Dark;
        internal DarkScrollbars(Control control)
        {
            this.control = control;
            control.HandleCreated += (s, e) => AssignHandle(control.Handle);
            if (control.IsHandleCreated) AssignHandle(control.Handle);
        }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (!Dark || Appearance.HighContrast || control.Disposing || control.IsDisposed) return;
            bool print = message.Msg == 0x0317 && message.WParam != IntPtr.Zero;
            if (!print && message.Msg != 0x0085 && message.Msg != 0x000F
                && message.Msg != 0x0114 && message.Msg != 0x0115 && message.Msg != 0x020A) return;
            DrawTracks(message.HWnd, print ? message.WParam : IntPtr.Zero);
        }

        private static void DrawTracks(IntPtr window, IntPtr printDc)
        {
            var vertical = ReadTrack(window, -5);
            var horizontal = ReadTrack(window, -6);
            if (vertical.Size == 0 && horizontal.Size == 0) return;
            Bounds bounds;
            if (!GetWindowRect(window, out bounds)) return;
            IntPtr dc = printDc != IntPtr.Zero ? printDc : GetWindowDC(window);
            if (dc == IntPtr.Zero) return;
            try
            {
                using (var graphics = Graphics.FromHdc(dc))
                {
                    if (vertical.Size != 0) DrawTrack(graphics, vertical, bounds, true);
                    if (horizontal.Size != 0) DrawTrack(graphics, horizontal, bounds, false);
                    if (vertical.Size != 0 && horizontal.Size != 0)
                        using (var fill = new SolidBrush(Appearance.DarkField))
                            graphics.FillRectangle(fill, vertical.Bounds.Left - bounds.Left, horizontal.Bounds.Top - bounds.Top,
                                vertical.Bounds.Right - vertical.Bounds.Left, horizontal.Bounds.Bottom - horizontal.Bounds.Top);
                }
            }
            finally { if (printDc == IntPtr.Zero) ReleaseDC(window, dc); }
        }

        private static ScrollInfo ReadTrack(IntPtr window, int id)
        {
            var info = new ScrollInfo { Size = Marshal.SizeOf(typeof(ScrollInfo)) };
            const uint hidden = 0x00008000 | 0x00010000;
            if (!GetScrollBarInfo(window, id, ref info) || (info.State & hidden) != 0) info.Size = 0;
            return info;
        }

        private static void DrawTrack(Graphics graphics, ScrollInfo info, Bounds window, bool vertical)
        {
            var track = Rectangle.FromLTRB(info.Bounds.Left - window.Left, info.Bounds.Top - window.Top,
                info.Bounds.Right - window.Left, info.Bounds.Bottom - window.Top);
            using (var fill = new SolidBrush(Appearance.DarkField)) graphics.FillRectangle(fill, track);
            int length = vertical ? track.Height : track.Width;
            int button = Math.Min(info.Button, length / 2);
            int thumbStart = Math.Max(button, info.ThumbStart);
            int thumbEnd = Math.Min(length - button, info.ThumbEnd);
            if (thumbEnd > thumbStart)
            {
                var thumb = vertical
                    ? new Rectangle(track.X + 2, track.Y + thumbStart, Math.Max(1, track.Width - 4), thumbEnd - thumbStart)
                    : new Rectangle(track.X + thumbStart, track.Y + 2, thumbEnd - thumbStart, Math.Max(1, track.Height - 4));
                using (var fill = new SolidBrush(Appearance.DarkBorder)) graphics.FillRectangle(fill, thumb);
            }
            if (vertical && button > 0)
            {
                Appearance.PaintArrow(graphics, new Rectangle(track.X, track.Y, track.Width, button), true, (info.StartButton & 1) == 0);
                Appearance.PaintArrow(graphics, new Rectangle(track.X, track.Bottom - button, track.Width, button), false, (info.EndButton & 1) == 0);
            }
            if (!vertical && button > 0)
            {
                Appearance.PaintArrow(graphics, new Rectangle(track.X, track.Y, button, track.Height), true, (info.StartButton & 1) == 0, true);
                Appearance.PaintArrow(graphics, new Rectangle(track.Right - button, track.Y, button, track.Height), false, (info.EndButton & 1) == 0, true);
            }
        }
    }
}
