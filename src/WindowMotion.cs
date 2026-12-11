using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FontDesk
{
    internal sealed partial class MainView
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        private static void ConfigureNativeWindow(Window window)
        {
            window.SourceInitialized += (s,e) => {
                var handle = new WindowInteropHelper(window).Handle;
                int rounded = 2, enabled = 0;
                DwmSetWindowAttribute(handle, 33, ref rounded, sizeof(int));
                DwmSetWindowAttribute(handle, 3, ref enabled, sizeof(int));
            };
        }
        private void InitializeWindowMotion()
        {
            ConfigureNativeWindow(Window);
        }
        private void MinimizeSmoothly()
        {
            CloseSourceMenu(null);
            SystemCommands.MinimizeWindow(Window);
        }
        private void ToggleWindowSize()
        {
            CloseSourceMenu(null);
            if (Window.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(Window);
            else SystemCommands.MaximizeWindow(Window);
        }
    }
}
