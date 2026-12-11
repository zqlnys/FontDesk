using System;
using System.Runtime.InteropServices;
using System.Windows;

namespace FontDesk
{
    internal sealed partial class MainView
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        private static void SetDwm(Window window, int attribute, int value)
        {
            DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(window).Handle,
                attribute, ref value, sizeof(int));
        }

        private static void ConfigureNativeWindow(Window window)
        {
            window.SourceInitialized += (s,e) => {
                SetDwm(window,33,2); // DWMWCP_ROUND
                SetDwm(window,3,0);  // Allow system-controlled DWM transitions.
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
            if (Window.WindowState == WindowState.Maximized)
                SystemCommands.RestoreWindow(Window);
            else
                SystemCommands.MaximizeWindow(Window);
        }
    }
}
