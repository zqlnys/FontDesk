using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace FontDesk
{
    internal sealed partial class MainView
    {
        private bool windowTransition, nativeWindowChange;
        private Window transitionOverlay;
        private Rect normalWindowBounds;
        private WindowState stateBeforeMinimize;

        [StructLayout(LayoutKind.Sequential)] private struct ScreenRect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo
        {
            public int Size;
            public ScreenRect Monitor, Work;
            public uint Flags;
        }
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfoW(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out ScreenRect rect);
        [DllImport("user32.dll")] private static extern IntPtr FindWindowW(string className, string title);
        [DllImport("user32.dll")] private static extern int GetWindowLongW(IntPtr window, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLongW(IntPtr window, int index, int value);

        private static void SetDwm(Window window, int attribute, int value)
        {
            DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, attribute, ref value, sizeof(int));
        }
        private static void ConfigureNativeWindow(Window window)
        {
            window.SourceInitialized += (s,e) => {
                SetDwm(window,33,2);
                SetDwm(window,3,0);
            };
        }
        private void InitializeWindowMotion()
        {
            ConfigureNativeWindow(Window);
            Window.SourceInitialized += (s,e) =>
                HwndSource.FromHwnd(new WindowInteropHelper(Window).Handle).AddHook(WindowMotionMessage);
            Window.Closing += (s,e) => {
                if (e.Cancel) return;
                if (transitionOverlay != null) transitionOverlay.Close();
                SetDwm(Window,13,0);
            };
        }
        private IntPtr WindowMotionMessage(IntPtr handle,int message,IntPtr wp,IntPtr lp,ref bool handled)
        {
            if (nativeWindowChange) return IntPtr.Zero;
            if (message == 0x00A3 && wp.ToInt32() == 2)
            {
                handled = true; ToggleWindowSize();
            }
            if (message == 0x0112)
            {
                int command = wp.ToInt32() & 0xFFF0;
                if (command == 0xF020) { handled = true; MinimizeSmoothly(); }
                if (command == 0xF030 && Window.WindowState == WindowState.Minimized)
                { handled = true; MaximizeFromTaskbar(); }
                else if (command == 0xF030 || (command == 0xF120 && Window.WindowState == WindowState.Maximized))
                { handled = true; ToggleWindowSize(); }
                if (command == 0xF120 && Window.WindowState == WindowState.Minimized)
                { handled = true; RestoreFromTaskbar(); }
            }
            return IntPtr.Zero;
        }
        private Rect WindowBounds()
        {
            var dpi = VisualTreeHelper.GetDpi(Window);
            var point = Window.PointToScreen(new Point(0,0));
            return new Rect(point.X/dpi.DpiScaleX,point.Y/dpi.DpiScaleY,Window.ActualWidth,Window.ActualHeight);
        }
        private Rect MonitorWorkArea()
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            var handle = new WindowInteropHelper(Window).Handle;
            if (!GetMonitorInfoW(MonitorFromWindow(handle,2),ref info)) return SystemParameters.WorkArea;
            var dpi = VisualTreeHelper.GetDpi(Window);
            return new Rect(info.Work.Left/dpi.DpiScaleX,info.Work.Top/dpi.DpiScaleY,
                (info.Work.Right-info.Work.Left)/dpi.DpiScaleX,(info.Work.Bottom-info.Work.Top)/dpi.DpiScaleY);
        }
        private Rect TaskbarTarget()
        {
            Rect work = MonitorWorkArea();
            var dpi = VisualTreeHelper.GetDpi(Window);
            ScreenRect rect;
            if (GetWindowRect(FindWindowW("Shell_TrayWnd",null),out rect))
            {
                var taskbar = new Rect(rect.Left/dpi.DpiScaleX,rect.Top/dpi.DpiScaleY,
                    (rect.Right-rect.Left)/dpi.DpiScaleX,(rect.Bottom-rect.Top)/dpi.DpiScaleY);
                if (new Rect(work.Left-80,work.Top-80,work.Width+160,work.Height+160).Contains(
                    new Point(taskbar.Left+taskbar.Width/2,taskbar.Top+taskbar.Height/2)))
                    return new Rect(taskbar.Left+taskbar.Width/2-30,taskbar.Top+taskbar.Height/2-6,60,12);
            }
            return new Rect(work.Left+work.Width/2-30,work.Bottom-4,60,12);
        }
        private void ChangeNativeState(WindowState state, Rect normal)
        {
            nativeWindowChange = true;
            try
            {
                SetDwm(Window,3,1);
                Window.WindowState = state;
                if (state == WindowState.Normal && !normal.IsEmpty && normal.Width > 0)
                {
                    Window.Left=normal.Left;Window.Top=normal.Top;
                    Window.Width=normal.Width;Window.Height=normal.Height;
                }
                Window.UpdateLayout();
            }
            finally { SetDwm(Window,3,0); nativeWindowChange=false; }
        }
        private void MinimizeSmoothly()
        {
            if (windowTransition || Window.WindowState == WindowState.Minimized) return;
            CloseSourceMenu(null);
            stateBeforeMinimize = Window.WindowState;
            BeginWindowTransition(WindowBounds(),TaskbarTarget(),true,() =>
                ChangeNativeState(WindowState.Minimized,Rect.Empty));
        }
        private void ToggleWindowSize()
        {
            if (windowTransition) return;
            CloseSourceMenu(null);
            bool maximize = Window.WindowState != WindowState.Maximized;
            Rect from = WindowBounds();
            if (maximize) normalWindowBounds = from;
            Rect to = maximize ? MonitorWorkArea() :
                (normalWindowBounds.Width > 0 ? normalWindowBounds : Window.RestoreBounds);
            BeginWindowTransition(from,to,false,() =>
                ChangeNativeState(maximize ? WindowState.Maximized : WindowState.Normal,normalWindowBounds));
        }
        private void RestoreFromTaskbar()
        {
            if (windowTransition) return;
            SetDwm(Window,13,1);
            ChangeNativeState(stateBeforeMinimize,Rect.Empty);
            BeginWindowTransition(TaskbarTarget(),WindowBounds(),false,() => { });
        }
        private void MaximizeFromTaskbar()
        {
            if (windowTransition) return;
            SetDwm(Window,13,1);
            ChangeNativeState(WindowState.Normal,Rect.Empty);
            normalWindowBounds=WindowBounds();
            BeginWindowTransition(TaskbarTarget(),MonitorWorkArea(),false,() =>
                ChangeNativeState(WindowState.Maximized,normalWindowBounds));
        }
        private void BeginWindowTransition(Rect from,Rect to,bool fading,Action complete)
        {
            if (windowTransition) return;
            windowTransition = true;
            Window overlay = null;
            bool finished = false;
            Action finish = () => {
                if (finished) return;
                finished = true;
                try { complete(); }
                finally
                {
                    SetDwm(Window,13,0);
                    if (overlay != null) overlay.Close();
                    transitionOverlay=null;windowTransition=false;
                }
            };
            try
            {
                Window.UpdateLayout();
                var dpi = VisualTreeHelper.GetDpi(Window);
                var snapshot = new RenderTargetBitmap((int)Math.Ceiling(Window.ActualWidth*dpi.DpiScaleX),
                    (int)Math.Ceiling(Window.ActualHeight*dpi.DpiScaleY),dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
                snapshot.Render((Visual)Window.Content); snapshot.Freeze();
                var bounds = Rect.Union(from,to);
                var picture = new Image { Source=snapshot,Width=from.Width,Height=from.Height,Stretch=Stretch.Fill };
                var scale = new ScaleTransform(1,1);
                var move = new TranslateTransform(from.Left-bounds.Left,from.Top-bounds.Top);
                var transforms = new TransformGroup();
                transforms.Children.Add(scale);transforms.Children.Add(move);
                picture.RenderTransform=transforms;
                var canvas = new Canvas { ClipToBounds=false,IsHitTestVisible=false };
                canvas.Children.Add(picture);
                overlay = new Window { WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,
                    ShowInTaskbar=false,ShowActivated=false,ResizeMode=ResizeMode.NoResize,Focusable=false,
                    Left=bounds.Left,Top=bounds.Top,Width=bounds.Width,Height=bounds.Height,
                    WindowStartupLocation=WindowStartupLocation.Manual,Content=canvas,Owner=Window };
                transitionOverlay=overlay;
                overlay.Closed += (s,e) => {
                    picture.BeginAnimation(UIElement.OpacityProperty,null);
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
                    move.BeginAnimation(TranslateTransform.XProperty,null);
                    move.BeginAnimation(TranslateTransform.YProperty,null);
                    picture.Source=null;
                    if (finished) return;
                    finished=true;
                    SetDwm(Window,13,0);
                    transitionOverlay=null;windowTransition=false;
                };
                overlay.SourceInitialized += (s,e) => {
                    var handle = new WindowInteropHelper(overlay).Handle;
                    SetWindowLongW(handle,-20,GetWindowLongW(handle,-20) | 0x08000020);
                };
                overlay.ContentRendered += (s,e) => {
                    if (finished) return;
                    SetDwm(Window,13,1);
                    int milliseconds = fading ? 170 : 145;
                    Func<double,double,DoubleAnimation> animation = (a,b) => new DoubleAnimation(a,b,TimeSpan.FromMilliseconds(milliseconds)) {
                        EasingFunction=new CubicEase { EasingMode=fading ? EasingMode.EaseIn : EasingMode.EaseOut },FillBehavior=FillBehavior.HoldEnd
                    };
                    var timing=animation(1,to.Width/from.Width);
                    timing.Completed += (a,b) => finish();
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty,timing);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty,animation(1,to.Height/from.Height));
                    move.BeginAnimation(TranslateTransform.XProperty,animation(from.Left-bounds.Left,to.Left-bounds.Left));
                    move.BeginAnimation(TranslateTransform.YProperty,animation(from.Top-bounds.Top,to.Top-bounds.Top));
                    if (fading) picture.BeginAnimation(UIElement.OpacityProperty,animation(1,0));
                };
                overlay.Show();
            }
            catch (Exception error)
            {
                if (!(error is InvalidOperationException) && !(error is OutOfMemoryException) && !(error is ArgumentException))
                { finish(); throw; }
                finish();
            }
        }
    }
}
