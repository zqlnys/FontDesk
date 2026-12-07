using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace FontDesk
{
    internal sealed partial class MainView
    {
        private bool resizingWindow, closingWindow, finishedClosing;
        private Rect normalBounds;
        [StructLayout(LayoutKind.Sequential)] private struct MonitorRect { public int Left,Top,Right,Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct MonitorData { public int Size; public MonitorRect Bounds,Work; public uint Flags; }
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfoW(IntPtr monitor,ref MonitorData data);

        private void InitializeWindowMotion()
        {
            Window.SourceInitialized+=(s,e)=>{
                var source=HwndSource.FromHwnd(new WindowInteropHelper(Window).Handle);
                source.AddHook(WindowMessage);
            };
            WindowState previous=Window.WindowState;
            Window.StateChanged+=(s,e)=>{
                if(previous==WindowState.Minimized && Window.WindowState!=WindowState.Minimized) RevealWindow();
                previous=Window.WindowState;
            };
            Window.Closing+=(s,e)=>{
                if(e.Cancel || finishedClosing || !Window.IsLoaded) return;
                e.Cancel=true;
                if(closingWindow) return;
                closingWindow=true;
                CloseSourceMenu(null);
                Window.IsHitTestVisible=false;
                var fade=Motion(Window.Opacity,0,170);
                fade.Completed+=(a,b)=>{finishedClosing=true;Window.Close();};
                Window.BeginAnimation(UIElement.OpacityProperty,fade);
                ScaleShell(1,.97,170);
            };
        }
        private IntPtr WindowMessage(IntPtr handle,int message,IntPtr wparam,IntPtr lparam,ref bool handled)
        {
            if(message==0x00A3 && wparam.ToInt32()==2)
            {
                handled=true;ToggleWindowSize();
            }
            if(message==0x0112 && !resizingWindow && !closingWindow)
            {
                int command=wparam.ToInt32() & 0xFFF0;
                if(command==0xF020) {handled=true;MinimizeSmoothly();}
                if(command==0xF030 || (command==0xF120 && Window.WindowState==WindowState.Maximized))
                {handled=true;ToggleWindowSize();}
            }
            return IntPtr.Zero;
        }
        private static DoubleAnimation Motion(double from,double to,int milliseconds)
        {
            return new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(milliseconds)) {
                EasingFunction=new CubicEase {EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.HoldEnd
            };
        }
        private void ScaleShell(double from,double to,int duration)
        {
            var shell=Element<System.Windows.Controls.Border>("Shell");
            var scale=new ScaleTransform();
            shell.RenderTransformOrigin=new Point(.5,.5); shell.RenderTransform=scale;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,Motion(from,to,duration));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,Motion(from,to,duration));
        }
        private void RevealWindow()
        {
            if(closingWindow) return;
            var reveal=Motion(0,1,190);
            reveal.Completed+=(s,e)=>{
                Window.BeginAnimation(UIElement.OpacityProperty,null);Window.Opacity=1;
                Element<System.Windows.Controls.Border>("Shell").RenderTransform=Transform.Identity;
            };
            Window.BeginAnimation(UIElement.OpacityProperty,reveal);
            ScaleShell(.96,1,190);
        }
        private void MinimizeSmoothly()
        {
            if(resizingWindow || closingWindow) return;
            resizingWindow=true;
            CloseSourceMenu(null);
            var fade=Motion(Window.Opacity,0,150);
            fade.Completed+=(s,e)=>{
                if(closingWindow) {resizingWindow=false;return;}
                Window.WindowState=WindowState.Minimized;
                Window.BeginAnimation(UIElement.OpacityProperty,null);Window.Opacity=1;
                Element<System.Windows.Controls.Border>("Shell").RenderTransform=Transform.Identity;
                resizingWindow=false;
            };
            Window.BeginAnimation(UIElement.OpacityProperty,fade);
            ScaleShell(1,.95,150);
        }
        private Rect WorkArea()
        {
            var handle=new WindowInteropHelper(Window).Handle;
            var data=new MonitorData { Size=Marshal.SizeOf(typeof(MonitorData)) };
            if(!GetMonitorInfoW(MonitorFromWindow(handle,2),ref data)) return SystemParameters.WorkArea;
            var matrix=PresentationSource.FromVisual(Window).CompositionTarget.TransformFromDevice;
            return new Rect(matrix.Transform(new Point(data.Work.Left,data.Work.Top)),
                matrix.Transform(new Point(data.Work.Right,data.Work.Bottom)));
        }
        private void ToggleWindowSize()
        {
            if(resizingWindow || closingWindow) return;
            CloseSourceMenu(null);
            bool maximize=Window.WindowState!=WindowState.Maximized;
            Rect start=new Rect(Window.Left,Window.Top,Window.ActualWidth,Window.ActualHeight);
            Rect target;
            if(maximize)
            {
                normalBounds=start;
                target=WorkArea();
            }
            else
            {
                target=normalBounds.IsEmpty || normalBounds.Width<1 ? Window.RestoreBounds : normalBounds;
                normalBounds=target;
                var matrix=PresentationSource.FromVisual(Window).CompositionTarget.TransformFromDevice;
                var screen=matrix.Transform(Window.PointToScreen(new Point(0,0)));
                start=new Rect(screen.X,screen.Y,Window.ActualWidth,Window.ActualHeight);
                Window.WindowState=WindowState.Normal;
                Window.Left=start.Left;Window.Top=start.Top;Window.Width=start.Width;Window.Height=start.Height;
            }
            resizingWindow=true;
            var timeline=Motion(start.Width,target.Width,230);
            timeline.Completed+=(s,e)=>{
                if(closingWindow) {resizingWindow=false;return;}
                Window.BeginAnimation(Window.LeftProperty,null);Window.BeginAnimation(Window.TopProperty,null);
                Window.BeginAnimation(Window.WidthProperty,null);Window.BeginAnimation(Window.HeightProperty,null);
                Window.Left=normalBounds.Left;Window.Top=normalBounds.Top;
                Window.Width=normalBounds.Width;Window.Height=normalBounds.Height;
                if(maximize) Window.WindowState=WindowState.Maximized;
                else {Window.Left=target.Left;Window.Top=target.Top;Window.Width=target.Width;Window.Height=target.Height;}
                resizingWindow=false;
            };
            Window.BeginAnimation(Window.LeftProperty,Motion(start.Left,target.Left,230));
            Window.BeginAnimation(Window.TopProperty,Motion(start.Top,target.Top,230));
            Window.BeginAnimation(Window.HeightProperty,Motion(start.Height,target.Height,230));
            Window.BeginAnimation(Window.WidthProperty,timeline);
        }
    }
}
