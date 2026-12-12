using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shell;
using System.Windows.Threading;

namespace FontDesk
{
    internal sealed partial class MainView
    {
        private static T Resource<T>(string filename)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(filename))
                return (T)XamlReader.Load(stream);
        }
        private static void LoadTheme()
        {
            var app = Application.Current;
            if (!app.Resources.Contains("WindowGlass"))
                app.Resources.MergedDictionaries.Add(Resource<ResourceDictionary>("Glass.xaml"));
        }
        private static void Frame(Window w, double caption, bool resizable)
        {
            WindowChrome.SetWindowChrome(w, new WindowChrome { CaptionHeight = caption, ResizeBorderThickness = new Thickness(resizable ? 6 : 0),
                CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false });
        }
        private void InitializeGlass()
        {
            Frame(Window, 48, true);
            WindowChrome.SetIsHitTestVisibleInChrome(Element<StackPanel>("CaptionButtons"),true);
            Element<Button>("Minimize").Click += (s,e) => MinimizeSmoothly();
            Element<Button>("Maximize").Click += (s,e) => ToggleWindowSize();
            Element<Button>("Close").Click += (s,e) => Window.Close();
            Window.StateChanged += (s,e) => {
                bool max = Window.WindowState == WindowState.Maximized;
                Element<Border>("Shell").CornerRadius = new CornerRadius(max ? 0 : 10);
                Element<Button>("Maximize").ToolTip = max ? "还原" : "最大化";
                Element<System.Windows.Shapes.Path>("MaxGlyph").Data = Geometry.Parse(max ? "M1,4 L9,4 9,12 1,12 Z M4,1 L12,1 12,9" : "M1,1 L12,1 12,12 1,12 Z");
            };
            InitializeSourceMenu();
            Element<Button>("AddSource").Click += (s,e) => SourceDialog(null);
            Element<Button>("EditSource").Click += (s,e) => SourceDialog(preferences.Selected);
            RebuildSourceButtons();
            Window.Loaded += (s,e) => {
                PositionPills(false);
                SmoothScroll.Attach(list);
                SmoothScroll.Attach(preview);
            };
            Element<Grid>("ModeTrack").SizeChanged += (s,e) => PositionPills(false);
        }
        private void SourceChanged()
        {
            StopCatalogLoad();
            hosted.Clear(); catalogReady = false; catalogError = null;
            SwitchTab(true);
            AnimatePageIn();
        }
        private void PositionPills(bool animate)
        {
            var mode = Element<Button>(online ? "OnlineTab" : "LocalTab");
            MovePill(Element<Border>("ModeThumb"),Element<Grid>("ModeTrack"),mode,animate);
        }
        private static void MovePill(Border thumb, Grid track, Button button, bool animate)
        {
            if (!button.IsArrangeValid || button.ActualWidth < 1) return;
            var target = button.TranslatePoint(new Point(0,0),track);
            var move = thumb.RenderTransform as TranslateTransform;
            if (move == null) { move = new TranslateTransform(); thumb.RenderTransform = move; }
            double previous = move.X, previousY = move.Y, width = thumb.Width;
            move.BeginAnimation(TranslateTransform.XProperty,null);
            move.BeginAnimation(TranslateTransform.YProperty,null);
            thumb.BeginAnimation(FrameworkElement.WidthProperty,null);
            move.X = target.X; move.Y = target.Y; thumb.Width = button.ActualWidth; thumb.Height = button.ActualHeight;
            if (animate && SystemParameters.ClientAreaAnimation && !Double.IsNaN(width) && width > 0)
            {
                move.BeginAnimation(TranslateTransform.XProperty,Fade(previous,target.X,165));
                move.BeginAnimation(TranslateTransform.YProperty,Fade(previousY,target.Y,165));
                thumb.BeginAnimation(FrameworkElement.WidthProperty,Fade(width,button.ActualWidth,165));
            }
        }

        private Window Dialog(string title)
        {
            var dialog = Resource<Window>("Dialog.xaml");
            dialog.Owner = Window; dialog.Title = title; dialog.Width = Math.Min(dialog.Width,SystemParameters.WorkArea.Width);
            var surface = (FrameworkElement)dialog.Content;
            var slide = new TranslateTransform();
            surface.RenderTransform = slide;
            ((TextBlock)dialog.FindName("Heading")).Text = title;
            var dismiss=(Button)dialog.FindName("Dismiss");
            WindowChrome.SetIsHitTestVisibleInChrome(dismiss,true);
            bool canClose=false, closing=false;
            surface.Opacity=0;
            Action<bool?> finish = result => {
                if (closing) return;
                closing=true;
                dialog.IsHitTestVisible=false;
                double opacity=surface.Opacity;
                surface.Opacity=0;
                if (!SystemParameters.ClientAreaAnimation)
                {
                    canClose = true;
                    dialog.Dispatcher.BeginInvoke(new Action(() => {
                        if (result.HasValue) dialog.DialogResult = result.Value;
                        else dialog.Close();
                    }));
                    return;
                }
                var fade=Fade(opacity,0,100);
                fade.Completed+=(s,e)=>{
                    canClose=true;
                    if(result.HasValue) dialog.DialogResult=result.Value; else dialog.Close();
                };
                surface.BeginAnimation(UIElement.OpacityProperty,fade);
                slide.BeginAnimation(TranslateTransform.YProperty,Fade(slide.Y,4,100));
            };
            dialog.Tag=finish;
            dismiss.Click += (s,e) => finish(false);
            var back=(Button)dialog.FindName("Back");
            back.IsCancel=false;
            back.Click+=(s,e)=>finish(false);
            dialog.PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape){finish(false);e.Handled=true;}
            };
            dialog.Closing+=(s,e)=>{
                if(canClose) return;
                e.Cancel=true; finish(false);
            };
            dialog.Loaded+=(s,e)=>{
                surface.Opacity=1;
                if (!SystemParameters.ClientAreaAnimation) return;
                surface.BeginAnimation(UIElement.OpacityProperty,Fade(0,1,140));
                slide.BeginAnimation(TranslateTransform.YProperty,Fade(7,0,160));
            };
            Frame(dialog,48,false);
            ConfigureNativeWindow(dialog);
            return dialog;
        }
        private static void FinishDialog(Window dialog,bool result)
        {
            ((Action<bool?>)dialog.Tag)(result);
        }
        private Uri LinkDialog(bool library, CatalogSource source)
        {
            var dialog = Dialog(library ? (source == null ? "添加字体源" : "编辑字体源") : "从链接下载字体");
            var name = (TextBox)dialog.FindName("SourceName");
            var address = (TextBox)dialog.FindName("Address");
            var ok = (Button)dialog.FindName("Accept");
            ((StackPanel)dialog.FindName("NameField")).Visibility = library ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)dialog.FindName("AddressLabel")).Text = library ? "字体库地址" : "字体文件地址";
            ((TextBlock)dialog.FindName("Help")).Text = library ? "支持 HTTPS 字体清单链接，或含 fonts.json 的目录。" : "支持 TTF、OTF、TTC 字体文件的 HTTPS 直链。";
            name.Text = source == null ? "" : source.Name;
            address.Text = source == null ? "" : source.Address;
            ok.Content = library ? (source == null ? "添加并切换" : "保存") : "下载并导入";
            Uri chosen = null;
            ok.Click += (s,e) => {
                try
                {
                    Uri value;
                    if (!Uri.TryCreate(address.Text.Trim(),UriKind.Absolute,out value) || value.Scheme != Uri.UriSchemeHttps)
                        throw new InvalidDataException("请输入以 https:// 开头的地址。");
                    if (library) preferences.SaveSource(source == null ? null : source.Id,name.Text,value.AbsoluteUri);
                    chosen = value; FinishDialog(dialog,true);
                }
                catch (Exception ex)
                {
                    var error = (TextBlock)dialog.FindName("Feedback");
                    error.Text = ex.Message; error.Visibility = Visibility.Visible;
                    error.BeginAnimation(UIElement.OpacityProperty,Fade(0,1,150));
                }
            };
            dialog.ContentRendered += (s,e) => { if (library && source == null) name.Focus(); else address.Focus(); };
            return dialog.ShowDialog() == true ? chosen : null;
        }
        private void SourceDialog(CatalogSource source)
        {
            if (LinkDialog(true,source) == null) return;
            RebuildSourceButtons(); SourceChanged();
            Window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(() => PositionPills(false)));
        }
        private void ShowDocument(string title,string body)
        {
            var dialog = Dialog(title);
            dialog.Width = Math.Min(610,SystemParameters.WorkArea.Width);
            ((StackPanel)dialog.FindName("Form")).Visibility = Visibility.Collapsed;
            var doc = (TextBox)dialog.FindName("Document"); doc.Text = body; doc.Visibility = Visibility.Visible;
            ((Button)dialog.FindName("Back")).Visibility = Visibility.Collapsed;
            var ok = (Button)dialog.FindName("Accept"); ok.Content = "关闭"; ok.Click += (s,e) => FinishDialog(dialog,false);
            dialog.ShowDialog();
        }
    }
}
