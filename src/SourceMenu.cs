using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace FontDesk
{
    internal sealed partial class MainView
    {
        private bool sourceMenuOpen;
        private int menuGeneration, navigationGeneration;
        private void InitializeSourceMenu()
        {
            Element<Button>("SourceToggle").Click += (s,e) => {
                if (sourceMenuOpen) CloseSourceMenu(null); else OpenSourceMenu();
            };
            Element<Grid>("SourceOverlay").MouseLeftButtonDown += (s,e) => {
                if (!Element<Border>("SourceMenu").IsMouseOver) { CloseSourceMenu(null); e.Handled = true; }
            };
            Window.PreviewKeyDown += (s,e) => {
                if (sourceMenuOpen && e.Key == Key.Escape) { CloseSourceMenu(null); e.Handled = true; }
                if (sourceMenuOpen && (e.Key == Key.Down || e.Key == Key.Up || e.Key == Key.Home || e.Key == Key.End))
                {
                    var options=Element<StackPanel>("SourceButtons").Children.OfType<Button>().ToArray();
                    int index=Array.FindIndex(options,b=>b.IsKeyboardFocusWithin);
                    if (e.Key==Key.Home) index=0;
                    else if(e.Key==Key.End) index=options.Length-1;
                    else index=(index+(e.Key==Key.Down ? 1 : options.Length-1))%options.Length;
                    options[index].Focus(); e.Handled=true;
                }
            };
            Window.Deactivated += (s,e) => { if (sourceMenuOpen) CloseSourceMenu(null); };
            Window.SizeChanged += (s,e) => { if (sourceMenuOpen) CloseSourceMenu(null); };
        }
        private void RebuildSourceButtons()
        {
            Element<TextBlock>("SourceLabel").Text = preferences.Selected.Name;
            var bar = Element<StackPanel>("SourceButtons");
            bar.Children.Clear();
            foreach (var source in preferences.Sources)
            {
                bool selected = source.Id == preferences.Selected.Id;
                var content = new Grid();
                content.Children.Add(new Border { Width=3, Background=new SolidColorBrush(Color.FromRgb(141,175,205)),
                    Height=18, VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Left,
                    CornerRadius=new CornerRadius(2), Margin=new Thickness(-9,0,0,0),
                    Visibility=selected ? Visibility.Visible : Visibility.Collapsed });
                content.Children.Add(new TextBlock { Text=source.Name, TextTrimming=TextTrimming.CharacterEllipsis, VerticalAlignment=VerticalAlignment.Center });
                var button = new Button { Content=content, Tag=source.Id, ToolTip=source.Name,
                    Style=(Style)Window.FindResource("SourceOption"), Background=selected ? new SolidColorBrush(Color.FromArgb(130,218,229,240)) : Brushes.Transparent };
                AutomationProperties.SetName(button,source.Name);
                AutomationProperties.SetAutomationId(button,"Source_"+source.Id);
                button.Click += (s,e) => CloseSourceMenu(() => {
                    if (source.Id==preferences.Selected.Id) return;
                    try { preferences.Select(source.Id); }
                    catch (Exception error) { status.Text="保存字体源失败："+error.Message; return; }
                    RebuildSourceButtons(); SourceChanged();
                });
                bar.Children.Add(button);
            }
        }
        private void OpenSourceMenu()
        {
            var overlay=Element<Grid>("SourceOverlay");
            var menu=Element<Border>("SourceMenu");
            var trigger=Element<Button>("SourceToggle");
            var point=trigger.TranslatePoint(new Point(0,trigger.ActualHeight+4),overlay);
            Canvas.SetLeft(menu,Math.Min(point.X,Window.ActualWidth-menu.Width-10));
            Canvas.SetTop(menu,point.Y);
            ++menuGeneration; sourceMenuOpen=true;
            overlay.Visibility=Visibility.Visible; overlay.IsHitTestVisible=true;
            menu.BeginAnimation(UIElement.OpacityProperty,null); menu.Opacity=1;
            var slide=new TranslateTransform(); menu.RenderTransform=slide;
            if (SystemParameters.ClientAreaAnimation)
            {
                menu.BeginAnimation(UIElement.OpacityProperty,Fade(0,1,160));
                slide.BeginAnimation(TranslateTransform.YProperty,Fade(-10,0,190));
                int i=0;
                foreach(var button in Element<StackPanel>("SourceButtons").Children.OfType<Button>())
                {
                    var move=new TranslateTransform(); button.RenderTransform=move;
                    var opacity=Fade(0,1,120); opacity.BeginTime=TimeSpan.FromMilliseconds(Math.Min(i,5)*14);
                    button.BeginAnimation(UIElement.OpacityProperty,opacity);
                    var motion=Fade(-5,0,160); motion.BeginTime=opacity.BeginTime;
                    move.BeginAnimation(TranslateTransform.YProperty,motion); i++;
                }
            }
            Element<StackPanel>("SourceButtons").Children.OfType<Button>().First(b=>(string)b.Tag==preferences.Selected.Id).Focus();
        }
        private void CloseSourceMenu(Action after)
        {
            if (!sourceMenuOpen) { if (after!=null) after(); return; }
            sourceMenuOpen=false; int generation=++menuGeneration;
            var menu=Element<Border>("SourceMenu");
            Element<Grid>("SourceOverlay").IsHitTestVisible=false;
            if (!SystemParameters.ClientAreaAnimation)
            {
                Element<Grid>("SourceOverlay").Visibility = Visibility.Collapsed;
                Element<Button>("SourceToggle").Focus();
                if (after!=null) after();
                return;
            }
            var fade=Fade(menu.Opacity,0,110);
            fade.Completed+=(s,e)=>{
                if (generation!=menuGeneration) return;
                Element<Grid>("SourceOverlay").Visibility=Visibility.Collapsed;
                Element<Button>("SourceToggle").Focus();
                if (after!=null) after();
            };
            menu.BeginAnimation(UIElement.OpacityProperty,fade);
            var move=(TranslateTransform)menu.RenderTransform;
            move.BeginAnimation(TranslateTransform.YProperty,Fade(move.Y,-5,110));
        }
        private void Navigate(bool nextOnline)
        {
            int generation=++navigationGeneration;
            if (nextOnline==online)
            {
                Element<Grid>("PageContent").BeginAnimation(UIElement.OpacityProperty, null);
                list.BeginAnimation(UIElement.OpacityProperty, null);
                return;
            }
            CloseSourceMenu(null);
            if (!SystemParameters.ClientAreaAnimation) { SwitchTab(nextOnline); return; }
            var page=Element<Grid>("PageContent");
            var fade=Fade(page.Opacity,.12,55);
            fade.Completed+=(s,e)=>{
                if (generation!=navigationGeneration) return;
                SwitchTab(nextOnline); AnimatePageIn();
            };
            page.BeginAnimation(UIElement.OpacityProperty,fade);
            list.BeginAnimation(UIElement.OpacityProperty,Fade(list.Opacity,.2,55));
        }
        private void AnimatePageIn()
        {
            var page=Element<Grid>("PageContent");
            if (!SystemParameters.ClientAreaAnimation) return;
            var slide = new TranslateTransform();
            page.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.YProperty, Fade(online ? 5 : -5, 0, 165));
            page.BeginAnimation(UIElement.OpacityProperty,Fade(.12,1,130));
            list.BeginAnimation(UIElement.OpacityProperty,Fade(.2,1,130));
        }
    }
}
