namespace LR1TrackEditor
{
    using Avalonia.Controls;
    using Avalonia.Platform;
    using System;
    using System.Runtime.InteropServices;

    public sealed class GameSurfaceHost : NativeControlHost
    {
        private const int WS_CHILD = 0x40000000;
        private const int WS_VISIBLE = 0x10000000;
        private const int WS_CLIPSIBLINGS = 0x04000000;
        private const int WS_CLIPCHILDREN = 0x02000000;

        public event EventHandler NativeHandleCreated;

        public IntPtr NativeHandle { get; private set; }

        public void FocusNativeControl()
        {
            if (OperatingSystem.IsWindows() && NativeHandle != IntPtr.Zero)
                SetFocus(NativeHandle);
        }

        protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
        {
            if (!OperatingSystem.IsWindows())
            {
                IPlatformHandle control = base.CreateNativeControlCore(parent);
                if (OperatingSystem.IsLinux())
                {
                    if (control.Handle == IntPtr.Zero)
                        throw new InvalidOperationException("Avalonia returned an empty X11 game viewer host window.");
                    NativeHandle = control.Handle;
                    NativeHandleCreated?.Invoke(this, EventArgs.Empty);
                }
                return control;
            }

            NativeHandle = CreateWindowEx(
                0,
                "STATIC",
                "",
                WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS | WS_CLIPCHILDREN,
                0,
                0,
                Math.Max(1, (int)Bounds.Width),
                Math.Max(1, (int)Bounds.Height),
                parent.Handle,
                IntPtr.Zero,
                IntPtr.Zero,
                IntPtr.Zero);

            if (NativeHandle == IntPtr.Zero)
                throw new InvalidOperationException("Unable to create native game viewer host window.");

            NativeHandleCreated?.Invoke(this, EventArgs.Empty);
            return new PlatformHandle(NativeHandle, "HWND");
        }

        protected override void DestroyNativeControlCore(IPlatformHandle control)
        {
            if (OperatingSystem.IsWindows() && control?.Handle != IntPtr.Zero)
            {
                DestroyWindow(control.Handle);
                if (NativeHandle == control.Handle)
                    NativeHandle = IntPtr.Zero;
                return;
            }

            base.DestroyNativeControlCore(control);
            if (control != null && NativeHandle == control.Handle)
                NativeHandle = IntPtr.Zero;
        }

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateWindowEx(
            int dwExStyle,
            string lpClassName,
            string lpWindowName,
            int dwStyle,
            int x,
            int y,
            int nWidth,
            int nHeight,
            IntPtr hWndParent,
            IntPtr hMenu,
            IntPtr hInstance,
            IntPtr lpParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr SetFocus(IntPtr hWnd);
    }
}
