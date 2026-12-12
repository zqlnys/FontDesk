using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace FontDesk
{
    internal static class Smoke
    {
        private sealed class MemoryMaps : IFontMapStore
        {
            public readonly Dictionary<string,string> Values = new Dictionary<string,string>();
            public string FailOnce;
            public string Backup { get; set; }
            public string Active { get; set; }
            public string Pending { get; set; }
            public string Read(string name) { string value; return Values.TryGetValue(name,out value) ? value : null; }
            public void Write(string name,string value)
            {
                if (name == FailOnce) { FailOnce=null; throw new IOException("simulated failure"); }
                if (value == null) Values.Remove(name); else Values[name]=value;
            }
        }
        private sealed class MemoryDesktop : IDesktop
        {
            public DesktopFonts Value;
            public DesktopFonts Read() { return Value; }
            public void SetMetrics(Metrics value) { Value.Metrics=value; }
            public void SetIcon(LogFont value) { Value.Icon=value; }
        }
        private static void Check(bool ok,string name)
        {
            if (!ok) throw new Exception(name);
            Console.WriteLine("PASS " + name);
        }
        private static void Settle(int milliseconds)
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < milliseconds)
            {
                var frame=new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.SystemIdle,new Action(()=>frame.Continue=false));
                Dispatcher.PushFrame(frame);
                Thread.Sleep(5);
            }
        }
        private static void Click(Window window,string name)
        {
            ((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        private static void Capture(Window window,string path)
        {
            window.UpdateLayout();
            var dpi=VisualTreeHelper.GetDpi(window);
            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth*dpi.DpiScaleX),
                (int)Math.Ceiling(window.ActualHeight*dpi.DpiScaleY),dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);
            bitmap.Render(window);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var stream=File.Create(path)) png.Save(stream);
        }
        [DllImport("user32.dll")] private static extern int GetWindowLongW(IntPtr handle,int index);
        [DllImport("user32.dll")] private static extern IntPtr GetWindowDpiAwarenessContext(IntPtr handle);
        [DllImport("user32.dll")] private static extern bool AreDpiAwarenessContextsEqual(IntPtr a,IntPtr b);
        private static void VerifyNativeCommands(MainView view)
        {
            var window=view.Window;
            var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;
            Check((GetWindowLongW(handle,-16)&0x00CF0000)==0x00CF0000,
                "custom chrome retains caption, system menu, resize and minimize/maximize styles");
            Check(System.Windows.Shell.WindowChrome.GetWindowChrome(window)!=null,
                "WindowChrome owns the custom frame while Windows owns transitions");
            Click(window,"Maximize");Settle(350);
            Check(window.WindowState==WindowState.Maximized,"caption maximize follows the native system command");
            Check(!window.HasAnimatedProperties && Application.Current.Windows.Count==1,
                "native maximize creates no snapshot overlay or WPF window animation");
            Click(window,"Maximize");Settle(350);
            Check(window.WindowState==WindowState.Normal && Math.Abs(window.Width-890)<1,
                "caption restore recovers the original window bounds");
            Click(window,"Minimize");Settle(350);
            Check(window.WindowState==WindowState.Minimized,"caption minimize follows the native system command");
            SystemCommands.RestoreWindow(window);Settle(350);
            Check(window.WindowState==WindowState.Normal,"taskbar-style restore returns from minimized");
            SystemCommands.MaximizeWindow(window);Settle(300);
            SystemCommands.MinimizeWindow(window);Settle(300);
            SystemCommands.RestoreWindow(window);Settle(350);
            Check(window.WindowState==WindowState.Maximized,"restoring a minimized maximized window retains its maximized state");
            SystemCommands.RestoreWindow(window);Settle(300);
        }
        [STAThread] public static int Main(string[] args)
        {
            try
            {
                bool nativeOnly=args.Length==2 && args[0]=="native-window";
                bool privateUi=args.Length==2 && args[0]=="ui";
                if(privateUi) RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
                if(nativeOnly || privateUi) args=new[]{args[1]};
                if(args.Length==1)
                {
                    Directory.CreateDirectory(Path.GetFullPath(args[0]));
                    Console.SetOut(new StreamWriter(Path.Combine(Path.GetFullPath(args[0]),"checks.log")){AutoFlush=true});
                    Console.SetError(Console.Out);
                }
                AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
                AppContext.SetSwitch("Switch.System.Windows.DoNotUsePresentationDpiCapabilityTier2OrGreater", false);
                if(args.Length==2 && args[0]=="list-processes")
                {
                    var running=ProcessFonts.List();
                    File.WriteAllText(Path.GetFullPath(args[1]),new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(running));
                    Check(running.Length>0,"target program enumeration finds current-user window processes");
                    return 0;
                }
                if(args.Length==2 && args[0]=="--font-job")
                { Entry.Main(args); return Environment.ExitCode; }
                if(args.Length>=2 && args[0]=="elevation")
                {
                    var result=FontJobs.Run(new FontJob {Probe=true},true,args.Length>2 ? args[2] : null).GetAwaiter().GetResult();
                    File.WriteAllText(Path.GetFullPath(args[1]),new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(result));
                    Check(result.Success,result.Message);
                    return 0;
                }
                if(!new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
                    .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
                {
                    var noElevation=FontJobs.Run(new FontJob {Probe=true},false,null).GetAwaiter().GetResult();
                    Check(!noElevation.Success && noElevation.Message.Contains("UAC"),"permission probe rejects an unelevated worker without changing fonts");
                }
                if(args.Length>0 && args[0]=="process")
                {
                    string result=Path.GetFullPath(args[2]);
                    var info=new System.Diagnostics.ProcessStartInfo(Path.GetFullPath(args[1]),"\""+result+"\"") {
                        UseShellExecute=false,CreateNoWindow=true
                    };
                    using(var fixture=System.Diagnostics.Process.Start(info))
                    try
                    {
                        for(int i=0;i<100 && !File.Exists(result);i++) Thread.Sleep(30);
                        Check(File.ReadAllText(result)=="Arial","hidden target starts with Arial");
                        long started=fixture.StartTime.ToUniversalTime().Ticks;
                        string owner=System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
                        uint changed=ProcessFonts.Apply(fixture.Id,started,owner,"Georgia",false,false);
                        Thread.Sleep(150);
                        Check(changed>0 && File.ReadAllText(result)=="Georgia","in-process font replacement works without redraw");
                        uint restored=ProcessFonts.Apply(fixture.Id,started,owner,"Georgia",true,true);
                        Thread.Sleep(150);
                        Check(restored>0 && File.ReadAllText(result)=="Arial","process font restoration reproduces original");
                    }
                    finally {if(!fixture.HasExited) {fixture.Kill();fixture.WaitForExit();} if(File.Exists(result)) File.Delete(result);}
                    return 0;
                }
                string testKey=@"Software\FontDeskTests\"+Guid.NewGuid().ToString("N");
                using(var fonts=Registry.CurrentUser.CreateSubKey(testKey+@"\Fonts"))
                {
                    fonts.SetValue("Segoe UI (TrueType)","segoeui.ttf");
                    fonts.SetValue("Tahoma (TrueType)","tahoma.ttf");
                    fonts.SetValue("Segoe UI Emoji (TrueType)","seguiemj.ttf");
                }
                try
                {
                    FontRegistrations.Apply("tahoma.ttf",false,RegistryHive.CurrentUser,testKey+@"\Fonts",testKey+@"\State");
                    using(var fonts=Registry.CurrentUser.OpenSubKey(testKey+@"\Fonts"))
                        Check((string)fonts.GetValue("Segoe UI (TrueType)")=="" &&
                            (string)fonts.GetValue("Tahoma (TrueType)")=="tahoma.ttf" &&
                            (string)fonts.GetValue("Segoe UI Emoji (TrueType)")=="seguiemj.ttf","force registration preserves target and emoji");
                    FontRegistrations.Apply(null,true,RegistryHive.CurrentUser,testKey+@"\Fonts",testKey+@"\State");
                    using(var fonts=Registry.CurrentUser.OpenSubKey(testKey+@"\Fonts"))
                        Check((string)fonts.GetValue("Segoe UI (TrueType)")=="segoeui.ttf","registration override restores originals");
                }
                finally {Registry.CurrentUser.DeleteSubKeyTree(testKey);}
                var maps=new MemoryMaps();
                maps.Write("MS Shell Dlg","Original Font");
                FontMapTransaction.Apply(maps,"Test Font");
                string backup=maps.Backup;
                Check(maps.Active=="Test Font" && FontMapTransaction.Aliases.All(k=>maps.Read(k)=="Test Font"),"enhanced mappings cover declared aliases");
                FontMapTransaction.Apply(maps,"Tahoma");
                Check(maps.Backup==backup && maps.Read("Tahoma")==null,"reapply preserves original backup and avoids self references");
                maps.FailOnce="Segoe UI";
                try { FontMapTransaction.Apply(maps,"Broken Font"); throw new Exception("expected failure"); }
                catch(IOException) {}
                Check(maps.Active=="Tahoma" && maps.Read("MS Shell Dlg")=="Tahoma" && maps.Pending==null,"partial mapping failure rolls back");
                maps.Write("SimSun","Other App");
                try { FontMapTransaction.Restore(maps); throw new Exception("conflict accepted"); }
                catch(IOException) {}
                Check(maps.Read("SimSun")=="Other App","external changes produce conflict without overwriting");
                maps.Write("SimSun","Tahoma");
                FontMapTransaction.Restore(maps);
                Check(maps.Active==null && maps.Values.Count==1 && maps.Read("MS Shell Dlg")=="Original Font","restore reproduces original values and missing entries");
                maps.Pending="<Pending active=''>" + String.Join("",FontMapTransaction.Aliases.Select(k=>
                    "<Map name='"+k+"' exists='"+(k=="MS Shell Dlg" ? "true" : "false")+"'>"+(k=="MS Shell Dlg" ? "Original Font" : "")+"</Map>")) + "</Pending>";
                maps.Write("Segoe UI","Interrupted");
                FontMapTransaction.Restore(maps);
                Check(maps.Pending==null && maps.Values.Count==1,"interrupted transaction journal recovers");

                new Application();
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                var desktop=new MemoryDesktop {Value=new WindowsDesktop().Read()};
                string directory=args.Length==0 ? Path.Combine(Path.GetTempPath(),"FontDesk-verify-"+Guid.NewGuid().ToString("N")) : Path.GetFullPath(args[0]);
                Directory.CreateDirectory(directory);
                var settings=new FontSettings(desktop,directory);
                var view=new MainView(settings,directory);
                var window=view.Window;
                window.WindowStartupLocation=WindowStartupLocation.Manual;
                window.Left=-10000;window.Top=-10000;window.ShowInTaskbar=false;window.ShowActivated=false;
                window.Show();Settle(200);
                Check(!window.AllowsTransparency && (GetWindowLongW(new System.Windows.Interop.WindowInteropHelper(window).Handle,-20)&0x80000)==0,
                    "main window uses a non-layered native surface");
                Check(AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(new System.Windows.Interop.WindowInteropHelper(window).Handle),new IntPtr(-4)),
                    "window opts into per-monitor-v2 DPI awareness");
                Console.WriteLine("WPF rendering tier " + (RenderCapability.Tier >> 16));
                if(nativeOnly)
                {
                    window.Width=890;window.Height=670;Settle(150);
                    VerifyNativeCommands(view);
                    window.Close();return 0;
                }
                var list=(ListBox)window.FindName("FontList");
                Check(list.Items.Count>20 && ((Button)window.FindName("Enhance")).IsEnabled,"local library and enhanced action available");
                Capture(window,Path.Combine(directory,"local.png"));
                Click(window,"OnlineTab");Settle(280);
                Check(((TextBlock)window.FindName("PageTitle")).Text=="在线字体","online navigation completes");
                Click(window,"SourceToggle");Settle(220);
                Check(((Grid)window.FindName("SourceOverlay")).IsVisible,"custom source selector opens");
                Capture(window,Path.Combine(directory,"dropdown.png"));
                var buttons=(StackPanel)window.FindName("SourceButtons");
                buttons.Children.OfType<Button>().Single(b=>(string)b.Tag=="builtin").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Settle(300);
                Check(list.Items.Count==3,"built-in catalog loads after source switch");
                Capture(window,Path.Combine(directory,"online.png"));
                Click(window,"LocalTab");Settle(20);Click(window,"OnlineTab");Settle(20);Click(window,"LocalTab");Settle(280);
                Check(((TextBlock)window.FindName("PageTitle")).Text=="本机字体" &&
                    Math.Abs(((Grid)window.FindName("PageContent")).Opacity-1)<.001,"rapid navigation settles on last page");
                window.Width=890;window.Height=670;Settle(150);
                Capture(window,Path.Combine(directory,"compact.png"));
                Check(((Button)window.FindName("Enhance")).ActualWidth>0,"compact window keeps application controls");
                string activeBefore = EnhancedFonts.Active;
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    var dialog=Application.Current.Windows.OfType<Window>().Single(w=>w.Title=="字体高级应用");
                    Check(!dialog.AllowsTransparency && dialog.ActualWidth>500,"advanced font options open");
                    var form=(StackPanel)dialog.FindName("Form");
                    var options=(Grid)((ScrollViewer)form.Children[0]).Content;
                    Check(((CheckBox)options.FindName("RefreshFont")).IsChecked==true &&
                        ((CheckBox)options.FindName("ForceRegistration")).IsChecked!=true,"advanced options have separate refresh and force defaults");
                    ((CheckBox)options.FindName("RefreshFont")).IsChecked=false;
                    ((RadioButton)options.FindName("ProcessScope")).IsChecked=true;
                    Settle(100);
                    Check(((StackPanel)options.FindName("ProcessPanel")).Visibility==Visibility.Visible &&
                        ((CheckBox)options.FindName("ForceRegistration")).Visibility==Visibility.Collapsed &&
                        ((CheckBox)options.FindName("Administrator")).IsChecked!=true,"process scope exposes selector and uses user permissions");
                    ((RadioButton)options.FindName("GlobalScope")).IsChecked=true;
                    ((CheckBox)options.FindName("UseNSudo")).IsChecked=true;
                    Check(((DockPanel)options.FindName("NSudoPanel")).Visibility==Visibility.Visible &&
                        !((CheckBox)options.FindName("Administrator")).IsEnabled,"NSudo selection requires elevation and exposes its path");
                    ((CheckBox)options.FindName("UseNSudo")).IsChecked=false;
                    ((CheckBox)options.FindName("Administrator")).IsChecked=false;
                    ((Button)options.FindName("VerifyPermissions")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    for(int i=0;i<40 && !((Button)options.FindName("VerifyPermissions")).IsEnabled;i++) Settle(50);
                    Check(((TextBlock)options.FindName("PermissionResult")).Text.Contains("UAC"),
                        "permission verification reports missing elevation without opening UAC: "+((TextBlock)options.FindName("PermissionResult")).Text);
                    ((TextBlock)options.FindName("PermissionResult")).Visibility=Visibility.Collapsed;
                    ((CheckBox)options.FindName("Administrator")).IsChecked=true;
                    ((CheckBox)options.FindName("RefreshFont")).IsChecked=true;
                    Settle(150);
                    Capture(dialog,Path.Combine(directory,"confirm.png"));
                    Click(dialog,"Back");
                }));
                Click(window,"Enhance");
                Settle(180);
                Check(EnhancedFonts.Active==activeBefore,"cancelled enhancement never changes active mappings");
                Check(((Button)window.FindName("TargetProgram")).IsEnabled,
                    "main page exposes a separate target program entry");
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    var dialog=Application.Current.Windows.OfType<Window>().Single(w=>w.Title=="字体高级应用");
                    var form=(StackPanel)dialog.FindName("Form");
                    var options=(Grid)((ScrollViewer)form.Children[0]).Content;
                    Check(((RadioButton)options.FindName("ProcessScope")).IsChecked==true &&
                        ((StackPanel)options.FindName("ProcessPanel")).Visibility==Visibility.Visible,
                        "target program entry opens the running program selector directly");
                    Check((string)((Button)dialog.FindName("Accept")).Content=="注入字体" &&
                        ((TextBlock)options.FindName("ProcessMethod")).Visibility==Visibility.Visible,
                        "target mode explicitly exposes font injection");
                    ((CheckBox)options.FindName("RefreshFont")).IsChecked=false;
                    ((CheckBox)options.FindName("RestoreOperation")).IsChecked=true;
                    Check((string)((Button)dialog.FindName("Accept")).Content=="恢复",
                        "target mode retains independent refresh and restore controls");
                    ((CheckBox)options.FindName("RestoreOperation")).IsChecked=false;
                    Settle(250);
                    Capture(dialog,Path.Combine(directory,"process.png"));
                    Click(dialog,"Back");
                }));
                Click(window,"TargetProgram");Settle(180);
                Check(EnhancedFonts.Active==activeBefore,"cancelled target selection never mutates global mappings");
                window.Close();
                return 0;
            }
            catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}
