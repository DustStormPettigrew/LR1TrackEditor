namespace LR1TrackEditor
{
    using System;
    using System.Runtime.InteropServices;

    internal static class LinuxWindowEmbedder
    {
        private const int SDL_SYSWM_X11 = 2;
        private const int SDL_SYSWMINFO_SUBSYSTEM_OFFSET = 4;
        private const int SDL_SYSWMINFO_UNION_OFFSET = 8;
        private static readonly int ms_sdlSysWmInfoX11WindowOffset = SDL_SYSWMINFO_UNION_OFFSET + IntPtr.Size;
        private const int SDL_SYSWMINFO_BUFFER_SIZE = 256;
        private const int REVERT_TO_PARENT = 2;
        private static readonly object ms_lock = new object();
        private static IntPtr ms_sdlWindow;
        private static UIntPtr ms_x11Window;

        public static void Attach(IntPtr sdlWindow, IntPtr parentWindow, int width, int height)
        {
            if (!OperatingSystem.IsLinux() || sdlWindow == IntPtr.Zero || parentWindow == IntPtr.Zero)
                return;

            lock (ms_lock)
            {
                UIntPtr childWindow = GetX11Window(sdlWindow);
                WithDisplay(display =>
                {
                    UIntPtr parent = ToX11Window(parentWindow);
                    if (ms_sdlWindow != sdlWindow || !ms_x11Window.Equals(childWindow))
                    {
                        if (XReparentWindow(display, childWindow, parent, 0, 0) == 0)
                            throw new InvalidOperationException("Unable to embed the MonoGame viewer in the X11 host window.");
                        ms_sdlWindow = sdlWindow;
                        ms_x11Window = childWindow;
                    }

                    XResizeWindow(display, childWindow, (uint)Math.Max(1, width), (uint)Math.Max(1, height));
                    XMapWindow(display, childWindow);
                    XFlush(display);
                });
            }
        }

        public static void Focus(IntPtr sdlWindow)
        {
            if (!OperatingSystem.IsLinux() || sdlWindow == IntPtr.Zero)
                return;

            lock (ms_lock)
            {
                UIntPtr childWindow = ms_sdlWindow == sdlWindow && ms_x11Window != UIntPtr.Zero
                    ? ms_x11Window
                    : GetX11Window(sdlWindow);
                WithDisplay(display =>
                {
                    XRaiseWindow(display, childWindow);
                    XSetInputFocus(display, childWindow, REVERT_TO_PARENT, IntPtr.Zero);
                    XFlush(display);
                });
            }
        }

        private static UIntPtr GetX11Window(IntPtr sdlWindow)
        {
            IntPtr info = Marshal.AllocHGlobal(SDL_SYSWMINFO_BUFFER_SIZE);
            try
            {
                for (int offset = 0; offset < SDL_SYSWMINFO_BUFFER_SIZE; offset += sizeof(long))
                    Marshal.WriteInt64(info, offset, 0);

                SDL_GetVersion(out SDLVersion version);
                Marshal.WriteByte(info, 0, version.Major);
                Marshal.WriteByte(info, 1, version.Minor);
                Marshal.WriteByte(info, 2, version.Patch);

                if (SDL_GetWindowWMInfo(sdlWindow, info) == 0)
                    throw new InvalidOperationException("Unable to read the MonoGame SDL window: " + GetSdlError());

                int subsystem = Marshal.ReadInt32(info, SDL_SYSWMINFO_SUBSYSTEM_OFFSET);
                if (subsystem != SDL_SYSWM_X11)
                    throw new PlatformNotSupportedException("The embedded Linux viewer requires SDL's X11 video backend.");

                long window = Marshal.ReadInt64(info, ms_sdlSysWmInfoX11WindowOffset);
                if (window == 0)
                    throw new InvalidOperationException("SDL returned an empty X11 window handle.");

                return new UIntPtr(unchecked((ulong)window));
            }
            finally
            {
                Marshal.FreeHGlobal(info);
            }
        }

        private static string GetSdlError()
        {
            IntPtr error = SDL_GetError();
            return error == IntPtr.Zero ? "unknown SDL error" : Marshal.PtrToStringUTF8(error);
        }

        private static UIntPtr ToX11Window(IntPtr window) =>
            new UIntPtr(unchecked((ulong)window.ToInt64()));

        private static void WithDisplay(Action<IntPtr> action)
        {
            IntPtr display = XOpenDisplay(IntPtr.Zero);
            if (display == IntPtr.Zero)
                throw new InvalidOperationException("Unable to open the X11 display for the embedded viewer.");

            try
            {
                action(display);
            }
            finally
            {
                XCloseDisplay(display);
            }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct SDLVersion
        {
            public byte Major;
            public byte Minor;
            public byte Patch;
        }

        [DllImport("libSDL2-2.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        private static extern void SDL_GetVersion(out SDLVersion version);

        [DllImport("libSDL2-2.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        private static extern int SDL_GetWindowWMInfo(IntPtr window, IntPtr info);

        [DllImport("libSDL2-2.0.so.0", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr SDL_GetError();

        [DllImport("libX11.so.6", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr XOpenDisplay(IntPtr displayName);

        [DllImport("libX11.so.6", CallingConvention = CallingConvention.Cdecl)]
        private static extern int XCloseDisplay(IntPtr display);

        [DllImport("libX11.so.6", CallingConvention = CallingConvention.Cdecl)]
        private static extern int XReparentWindow(IntPtr display, UIntPtr window, UIntPtr parent, int x, int y);

        [DllImport("libX11.so.6", CallingConvention = CallingConvention.Cdecl)]
        private static extern int XResizeWindow(IntPtr display, UIntPtr window, uint width, uint height);

        [DllImport("libX11.so.6", CallingConvention = CallingConvention.Cdecl)]
        private static extern int XMapWindow(IntPtr display, UIntPtr window);

        [DllImport("libX11.so.6", CallingConvention = CallingConvention.Cdecl)]
        private static extern int XRaiseWindow(IntPtr display, UIntPtr window);

        [DllImport("libX11.so.6", CallingConvention = CallingConvention.Cdecl)]
        private static extern int XSetInputFocus(IntPtr display, UIntPtr focus, int revertTo, IntPtr time);

        [DllImport("libX11.so.6", CallingConvention = CallingConvention.Cdecl)]
        private static extern int XFlush(IntPtr display);
    }
}
