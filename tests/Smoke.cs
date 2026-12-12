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
                var profile = Path.Combine(directory, "profile-" + Guid.NewGuid().ToString("N"));
                var settings=new FontSettings(desktop,profile);
                var view=new MainView(settings,profile);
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
                var slider = (Slider)window.FindName("SizeSlider");
                var sample = (TextBox)window.FindName("Sample");
                string sampleText = sample.Text;
                sample.Text = "字选 Test 123"; slider.Value = 46;
                Check(sample.FontSize == 46, "sample size follows the slider");
                Click(window,"ResetSample");
                Check(sample.FontSize == 36 && sample.Text == sampleText, "preview reset restores original text and size");
                var search = (TextBox)window.FindName("Search");
                search.Text = "fontdesk_no_such_font_12"; Settle(210);
                Check(list.Items.Count == 0 && ((Border)window.FindName("NoResults")).IsVisible &&
                    !((Button)window.FindName("Action")).IsEnabled,"empty search hides stale preview and disables apply");
                Click(window, "NoResultsAction"); Settle(280);
                list.SelectedIndex = Math.Min(list.Items.Count-1,list.SelectedIndex+1); Settle(310);
                var choice = (FontItem)list.SelectedItem;
                Check(sample.FontFamily == choice.Preview && ((TextBlock)window.FindName("SelectedName")).Text == choice.Title,
                    "selection updates specimen and comparison");
                Capture(window,Path.Combine(directory,"local.png"));
                Click(window, "Favorite");
                Click(window, "FavoritesFilter"); Settle(240);
                Check(list.Items.Count == 1 && File.ReadAllLines(Path.Combine(profile,"favorites.txt")).Single() == choice.Face,
                    "favorites are persisted and filtered");
                Click(window, "Favorite"); Settle(220);
                Check(list.Items.Count == 0 && ((Border)window.FindName("NoResults")).IsVisible, "removing last favorite shows a reset route");
                Click(window,"NoResultsAction"); Settle(250);
                var original = desktop.Value;
                list.SelectedItem = choice; Settle(260);
                Click(window,"Action"); Settle(350);
                Check(settings.CanRestore && desktop.Value.Roles.All(r=>r.Face == choice.Face), "current account action uses desktop fixture");
                Click(window,"Restore"); Settle(250);
                Check(FontSettings.SameFaces(original.Roles,desktop.Value.Roles), "desktop restore uses original backup");
                Click(window,"OnlineTab");Settle(280);
                Check(((TextBlock)window.FindName("PageTitle")).Text=="在线字体","online navigation completes");
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    var dialog=Application.Current.Windows.OfType<Window>().Single(w=>w.Title=="从链接下载字体");
                    ((TextBox)dialog.FindName("Address")).Text="http://example.invalid/file.ttf";
                    Click(dialog,"Accept");Settle(150);
                    Check(((TextBlock)dialog.FindName("Feedback")).IsVisible,"link dialog rejects non-HTTPS addresses");
                    Click(dialog,"Back");
                }));
                Click(window,"FromLink"); Settle(200);
                Check(((Button)window.FindName("UseBuiltIn")).IsVisible, "unconfigured source offers the built-in catalog");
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
                Check(((ScrollViewer)window.FindName("PreviewArea")).ScrollableHeight < 1,"compact view fits both comparison and application rows");
                window.Width=880;window.Height=650;Settle(120);
                Check(((ScrollViewer)window.FindName("PreviewArea")).ScrollableHeight < 1,"minimum window fits default specimen and comparison");
                Check(((Button)window.FindName("Enhance")).ActualWidth>0,"compact window keeps application controls");
                string activeBefore = EnhancedFonts.Active;
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    var dialog=Application.Current.Windows.OfType<Window>().Single(w=>w.Title=="全局应用");
                    var form=(StackPanel)dialog.FindName("Form");
                    var opts=(Grid)((ScrollViewer)form.Children[0]).Content;
                    Check(((CheckBox)opts.FindName("RefreshFont")).IsChecked==true &&
                        ((CheckBox)opts.FindName("ForceRegistration")).IsChecked==false, "global confirmation has separate conservative defaults");
                    Settle(240); Capture(dialog,Path.Combine(directory,"confirm.png"));
                    Click(dialog,"Back");
                }));
                Click(window,"Enhance"); Settle(180);
                Check(EnhancedFonts.Active==activeBefore,"cancelled global changes leave settings unchanged");
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    var dialog=Application.Current.Windows.OfType<Window>().Single(w=>w.Title=="关于与许可");
                    var form=(StackPanel)dialog.FindName("Form");
                    var tabs=(WrapPanel)form.Children[2];
                    var files=(WrapPanel)form.Children[3];
                    var doc=(TextBox)dialog.FindName("Document");
                    Action<WrapPanel,int> choose = (panel,n) => ((Button)panel.Children[n]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    for(int i=0;i<3;i++)
                    {
                        choose(files,i);
                        Check(doc.Text.ToLowerInvariant().Contains("open font license"),"font notice " + i);
                    }
                    for (int i=1;i<=2;i++)
                    {
                        choose(tabs,i);
                        Check(doc.Text.Contains("M2-Team and Contributors") && doc.Text.Contains("MIT License"), "main license " + i);
                        choose(files,1);
                        Check(doc.Text.Contains(i==1?"5.0.1-Beta4":"4.1.3-Beta1"), "version-specific notice " + i);
                        if (i==1) { Settle(260); Capture(dialog,Path.Combine(directory,"notices.png")); }
                        choose(files,2);
                        Check(doc.Text.Contains("Mouri_Naruto"),"credits " + i);
                        choose(files,3);
                        Check(doc.Text.Contains("Eclipse Public License") && doc.Text.Contains("Exhibit A"), "EPL text " + i);
                    }
                    Click(dialog,"Accept");
                }));
                Click(window,"Notices");Settle(200);
                Check(!System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceNames().Any(n=>n.EndsWith(".dll")),
                    "preview packages only data resources");
                window.Close();
                return 0;
            }
            catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}
