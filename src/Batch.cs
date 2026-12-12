using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FontDesk
{
    internal sealed partial class MainView
    {
        private string webDirectory;

        private sealed class BatchItem
        {
            internal string Name;
            internal bool Done;
            internal string Result;
        }

        private Grid BatchPanel(Window dialog, FontItem font)
        {
            dialog.Width = Math.Min(548, SystemParameters.WorkArea.Width);
            var panel = Resource<Grid>("Batch.xaml");
            var form = (StackPanel)dialog.FindName("Form");
            form.Children.Clear();
            form.Children.Add(new ScrollViewer {
                Content = panel, MaxHeight = Math.Max(160, SystemParameters.WorkArea.Height - 170),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            });
            ((TextBlock)panel.FindName("Preview")).FontFamily = font.Preview;
            ((TextBlock)panel.FindName("Name")).Text = font.Title;
            return panel;
        }

        private async void OpenBatch(bool webOnly = false)
        {
            var font = list.SelectedItem as FontItem;
            if (busy || online || font == null) return;
            var dialog = Dialog("批量应用");
            var panel = BatchPanel(dialog,font);
            var ok = (Button)dialog.FindName("Accept");
            var mode = (Button)panel.FindName("Mode");
            var all = (Button)panel.FindName("SelectAll");
            var user = (CheckBox)panel.FindName("User");
            var global = (CheckBox)panel.FindName("Global");
            var web = (CheckBox)panel.FindName("Web");
            var overrides = (CheckBox)panel.FindName("Overrides");
            var apps = (StackPanel)panel.FindName("Apps");
            var loading = (TextBlock)panel.FindName("Loading");
            var excluded = (TextBlock)panel.FindName("Excluded");
            bool restoring = false, loaded = false, registrations = FontRegistrations.HasBackup;
            string limits = "仅更改已选项目，应用内置字体可能保持不变。";
            user.IsChecked = !webOnly;
            web.IsChecked = webOnly;
            var entries = new Dictionary<CheckBox,AppChoice>();
            var boxes = new List<CheckBox>{user, global, web};
            Func<CheckBox,bool> chosen = box => box.IsEnabled && box.IsChecked == true;

            Action sync = () => {
                int count = boxes.Count(chosen);
                ok.Content = (restoring ? "恢复所选" : "应用所选") + " (" + count + ")";
                ok.IsEnabled = loaded && count > 0;
                all.Content = boxes.All(b=>!b.IsEnabled || chosen(b)) ? "取消全选" : "全选";
                all.IsEnabled = loaded && boxes.Any(b=>b.IsEnabled);
                overrides.IsEnabled = entries.Keys.Any(chosen);
            };
            Action updateMode = () => {
                mode.Content = restoring ? "切换到应用" : "切换到恢复";
                ((TextBlock)panel.FindName("ListTitle")).Text = restoring ? "恢复范围" : "应用范围";
                ((TextBlock)panel.FindName("Caption")).Text = restoring ? "按每项备份还原" : "所选字体";
                ((TextBlock)panel.FindName("Name")).Text = restoring ? "恢复各自的原字体" : font.Title;
                ((TextBlock)panel.FindName("Preview")).Visibility = restoring ? Visibility.Collapsed : Visibility.Visible;
                ((TextBlock)panel.FindName("GlobalHint")).Text = restoring ?
                    "需管理员授权，将恢复全局映射与原字体登记。" :
                    (registrations ? "需管理员授权。使用普通映射，同时还原之前替换的字体登记。" :
                    "需管理员授权。仅支持系统映射的应用生效，必要时为所有账户安装字体。");
                ((Border)panel.FindName("WebRow")).Visibility = restoring ? Visibility.Collapsed : Visibility.Visible;
                ((Border)panel.FindName("Advanced")).Visibility = !restoring && entries.Count>0 ? Visibility.Visible : Visibility.Collapsed;
                user.IsEnabled = !restoring || settings.CanRestore;
                global.IsEnabled = !restoring || EnhancedFonts.HasChanges;
                web.IsEnabled = !restoring;
                foreach (var entry in entries)
                    entry.Key.IsEnabled = !restoring || entry.Value.Settings.CanRestore;
                foreach (var box in boxes) if (!box.IsEnabled) box.IsChecked = false;
                excluded.Text = restoring ?
                    "仅可恢复已有备份的项目。要恢复网页，请在浏览器中停用「字选 · 网页字体」扩展。" :
                    limits;
                sync();
            };
            Action<CheckBox> bind = box => {
                box.Checked += (s,e) => sync();
                box.Unchecked += (s,e) => sync();
            };
            foreach (var box in boxes) bind(box);
            mode.Click += (s,e) => {
                restoring = !restoring;
                overrides.IsChecked = false;
                foreach (var box in boxes) box.IsChecked = false;
                updateMode();
            };
            all.Click += (s,e) => {
                bool select = boxes.Any(b => b.IsEnabled && !chosen(b));
                foreach (var box in boxes) box.IsChecked = box.IsEnabled && select;
            };
            ok.IsDefault = false;
            ok.Click += (s,e) => FinishDialog(dialog,true);
            mode.IsEnabled = false;
            sync();
            dialog.Loaded += async (s,e) => {
                AppChoice[] found;
                try { found = await Task.Run(GetApplications); }
                catch (Exception)
                {
                    loading.Text = "应用列表读取失败，仍可选择 Windows 和网页。";
                    found = null;
                }
                if (!dialog.IsVisible) return;
                if (found != null)
                {
                    var manual = found.Where(a=>!a.Supported && !a.IsBrowser).ToArray();
                    if (manual.Length>0)
                    {
                        var names = manual.Select(a=>a.Name).Where(n=>n=="微信" || n=="OpenFrp").Distinct().ToArray();
                        limits = (names.Length>0 ? String.Join("、",names) + (manual.Length>names.Length ? "等 " : "共 ") : "另有 ") +
                            manual.Length + " 个打开的程序未直接适配。全局映射只影响跟随系统的文字。";
                    }
                    foreach (var app in found.Where(a=>a.Supported))
                    {
                        var box = new CheckBox { Content=app.Name, ToolTip=app.Hint, Margin=new Thickness(0,0,0,10),
                            IsChecked=!webOnly };
                        apps.Children.Add(box);
                        entries.Add(box,app); boxes.Add(box); bind(box);
                    }
                    loading.Text = "未发现 Windows Terminal 或 VS Code 的默认设置文件。";
                    if (entries.Count>0) loading.Visibility = Visibility.Collapsed;
                }
                loaded = true; mode.IsEnabled = true; updateMode();
            };
            if (dialog.ShowDialog()!=true) return;

            bool desktop = chosen(user), mapping = chosen(global), export = chosen(web);
            bool include = !restoring && chosen(overrides);
            var selected = entries.Where(pair=>chosen(pair.Key)).Select(pair=>pair.Value).ToArray();
            string next = restoring ? null : font.Face;
            var report = new List<BatchItem>();
            await Run(async () => {
                status.Text = restoring ? "正在恢复各项字体设置…" : "正在应用所选字体…";
                if (mapping)
                {
                    await BatchStep(report, "所有账户", async item => {
                        await EnhancedFonts.Run(next,true,false);
                        item.Result = restoring ? "已恢复映射与登记" : "已保存系统映射并发送刷新通知";
                    });
                    UpdateEnhancedState();
                }
                if (desktop)
                {
                    await BatchStep(report, "当前账户", async item => {
                        await Task.Run(() => { if (restoring) settings.Restore(); else settings.Apply(next); });
                        ReadCurrent();
                        item.Result = restoring ? "已恢复界面字体" : "已更新桌面图标、菜单和对话框字体";
                    });
                }
                foreach (var app in selected)
                {
                    await BatchStep(report,app.Name,async item => {
                        int count = await Task.Run(() => app.Settings.Apply(next,include));
                        item.Result = (restoring ? "已恢复默认设置" : "已保存默认字体") +
                            (count>0 ? "，含 " + count + " 项独立配置" : "");
                    });
                }
                bool guide = false;
                if (export)
                {
                    await BatchStep(report, "网页字体", async item => {
                        await Task.Run(() => WebFont.Export(webDirectory,font.Face));
                        guide = true;
                        item.Result = "已导出样式，需在浏览器加载后生效";
                    });
                }
                int failed = report.Count(r=>!r.Done);
                status.Text = (restoring ? "恢复" : "批量操作") + "完成，" + (report.Count-failed) + " 项成功，" +
                    failed + " 项未完成。" + (guide ? "网页扩展需要手动加载。" : "部分应用需重启后查看效果。");
                if (!closeAfterTask) ShowBatchReport(report,font,restoring,guide);
            });
        }

        private static async Task BatchStep(List<BatchItem> report, string name, Func<BatchItem,Task> operation)
        {
            var item = new BatchItem {Name=name};
            report.Add(item);
            try { await operation(item); item.Done=true; }
            catch (OperationCanceledException) { item.Result = "已取消该项授权"; }
            catch (Exception error) { item.Result = error.GetBaseException().Message; }
        }

        private void ShowBatchReport(List<BatchItem> report, FontItem font, bool restoring, bool guide)
        {
            var dialog = Dialog(restoring ? "恢复结果" : "批量应用结果");
            var panel = BatchPanel(dialog,font);
            ((StackPanel)panel.FindName("Options")).Visibility = Visibility.Collapsed;
            ((StackPanel)panel.FindName("Report")).Visibility = Visibility.Visible;
            ((TextBlock)panel.FindName("Caption")).Text = report.Count(x=>x.Done) + " / " + report.Count + " 项完成";
            if (restoring)
            {
                ((TextBlock)panel.FindName("Preview")).Visibility = Visibility.Collapsed;
                ((TextBlock)panel.FindName("Name")).Text = "按各项备份还原";
            }
            var rows = (StackPanel)panel.FindName("Results");
            foreach (var item in report)
            {
                var line = new StackPanel();
                line.Children.Add(new TextBlock { Text=item.Name, FontWeight=FontWeights.SemiBold });
                line.Children.Add(new TextBlock {
                    Text=item.Result, Foreground=item.Done ? Brushes.SteelBlue : Brushes.Firebrick,
                    TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,4,0,0), FontSize=13
                });
                rows.Children.Add(new Border {Style=(Style)dialog.FindResource("Card"),
                    Padding=new Thickness(14,10,14,10), Margin=new Thickness(0,0,0,6), Child=line});
            }
            if (guide)
            {
                ((StackPanel)panel.FindName("Guide")).Visibility = Visibility.Visible;
                ((TextBox)panel.FindName("Folder")).Text = webDirectory;
                var copy = (Button)panel.FindName("Copy");
                copy.Click += (s,e) => {
                    try { Clipboard.SetText(webDirectory); copy.Content="已复制"; }
                    catch (Exception) { copy.Content="请手动复制"; }
                };
            }
            ((Button)dialog.FindName("Back")).Visibility = Visibility.Collapsed;
            var done = (Button)dialog.FindName("Accept");
            done.Content="完成"; done.Click += (s,e) => FinishDialog(dialog,false);
            dialog.ShowDialog();
        }
    }
}
