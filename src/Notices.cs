using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FontDesk
{
    internal sealed partial class MainView
    {
        private static string Notice(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Notices." + name))
            using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
        }

        private void ShowNotices()
        {
            var dialog = Dialog("关于与许可");
            dialog.Width = Math.Min(700, SystemParameters.WorkArea.Width);
            var form = (StackPanel)dialog.FindName("Form");
            form.Children.Clear();
            form.Children.Add(new TextBlock {
                Text = "字选  FontDesk    3.3 预览 2", FontSize = 16, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0,5,0,7)
            });
            form.Children.Add(new TextBlock {
                Text = "内置字体库提供三款字体的许可。NSudo 仅保留版本资料和版权声明，本版未集成其程序或组件。",
                TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(0,0,0,12)
            });
            var tabs = new WrapPanel { Margin = new Thickness(0,0,0,6) };
            var files = new WrapPanel { Margin = new Thickness(0,0,0,8) };
            form.Children.Add(tabs); form.Children.Add(files);
            var doc = (TextBox)dialog.FindName("Document");
            doc.Visibility = Visibility.Visible;
            doc.Height = Math.Min(315, Math.Max(110, SystemParameters.WorkArea.Height-350));
            doc.MaxHeight = doc.Height;
            doc.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            doc.FontSize = 13;
            doc.Background = Brushes.White;

            Action<WrapPanel, string, Action> add = (row,title,onClick) => {
                var option = new Button {
                    Content = title, Style = (Style)dialog.FindResource("Quiet"),
                    Margin = new Thickness(0,0,5,4), FontSize = 12, Height = 32, Padding = new Thickness(8,2,8,2)
                };
                option.Click += (s,e) => {
                    foreach (Button b in row.Children)
                        b.Style = (Style)dialog.FindResource(b == option ? "Primary" : "Quiet");
                    onClick();
                };
                row.Children.Add(option);
            };
            Action<string> read = text => { doc.Text = text; doc.Select(0,0); doc.ScrollToHome(); };
            Action showFirst = () => ((Button)files.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            add(tabs, "字体许可", () => {
                files.Children.Clear();
                foreach (var item in CatalogFont.Entries)
                    add(files, item.Title, () => read(item.LicenseText()));
                showFirst();
            });
            foreach (var version in new[]{"9.0-Preview1", "8.2"})
            {
                string prefix = "NSudo-" + version + ".";
                add(tabs, "NSudo " + version.Replace("-Preview1", " Preview 1"), () => {
                    files.Children.Clear();
                    add(files, "主许可", () => read(Notice(prefix + "License.txt")));
                    add(files, "第三方声明", () => read(Notice(prefix + "THIRD-PARTY-NOTICES.txt")));
                    add(files, "贡献者", () => read(Notice(prefix + "People.txt")));
                    add(files, "EPL-2.0", () => read(Notice(prefix + "EPL-2.0.txt")));
                    showFirst();
                });
            }
            ((Button)tabs.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ((Button)dialog.FindName("Back")).Visibility = Visibility.Collapsed;
            var close = (Button)dialog.FindName("Accept");
            close.Content = "关闭";
            close.Click += (s,e) => FinishDialog(dialog, false);
            dialog.ShowDialog();
        }
    }
}
