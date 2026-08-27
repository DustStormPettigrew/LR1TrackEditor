namespace LR1TrackEditor
{
    using System;
    using System.Runtime.InteropServices;
    using XnaButtonState = Microsoft.Xna.Framework.Input.ButtonState;
    using Microsoft.Xna.Framework.Input;

    public static class MouseHelper
    {
        private const int VK_LBUTTON = 0x01;
        private const int VK_RBUTTON = 0x02;
        private const int VK_MBUTTON = 0x04;

        public static void Install() { }

        public static bool IsPointerOverWindow(IntPtr windowHandle)
        {
            if (!OperatingSystem.IsWindows()) return true;
            if (windowHandle == IntPtr.Zero || !GetCursorPos(out POINT screenPt)) return false;

            // Bounds alone include popups and other windows covering the native viewer.
            IntPtr hitWindow = WindowFromPoint(screenPt);
            return hitWindow == windowHandle || IsChild(windowHandle, hitWindow);
        }

        public static MouseState GetState(IntPtr windowHandle)
        {
            if (!OperatingSystem.IsWindows() || windowHandle == IntPtr.Zero)
                return Mouse.GetState();

            GetCursorPos(out POINT screenPt);
            POINT clientPt = screenPt;
            ScreenToClient(windowHandle, ref clientPt);

            return new MouseState(
                clientPt.X,
                clientPt.Y,
                Mouse.GetState().ScrollWheelValue,
                IsDown(VK_LBUTTON) ? XnaButtonState.Pressed : XnaButtonState.Released,
                IsDown(VK_MBUTTON) ? XnaButtonState.Pressed : XnaButtonState.Released,
                IsDown(VK_RBUTTON) ? XnaButtonState.Pressed : XnaButtonState.Released,
                XnaButtonState.Released,
                XnaButtonState.Released);
        }

        public static void SetPosition(IntPtr windowHandle, int x, int y)
        {
            if (!OperatingSystem.IsWindows() || windowHandle == IntPtr.Zero)
            {
                Mouse.SetPosition(x, y);
                return;
            }

            POINT pt = new POINT { X = x, Y = y };
            ClientToScreen(windowHandle, ref pt);
            SetCursorPos(pt.X, pt.Y);
        }

        private static bool IsDown(int vKey) => (GetAsyncKeyState(vKey) & 0x8000) != 0;

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT point);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsChild(IntPtr parent, IntPtr window);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetCursorPos(int x, int y);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }
    }
}
