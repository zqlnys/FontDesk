using System;
using System.Windows;
using System.Windows.Controls;

namespace FontDesk
{
    internal sealed partial class MainView
    {
        private bool canRestoreMappings;
        private void UpdateEnhancedState()
        {
            canRestoreMappings = EnhancedFonts.HasChanges;
            string active = EnhancedFonts.Active;
            Element<TextBlock>("EnhancedState").Text = active == null ?
                (canRestoreMappings ? "有可恢复的映射记录" : "未设置全局字体映射") : active + "  ·  已设置映射";
            Element<Button>("RestoreEnhanced").IsEnabled = !busy && canRestoreMappings;
        }

        private async void ConfirmEnhancement(bool restoreMappings)
        {
            var font = list.SelectedItem as FontItem;
            if (busy || (!restoreMappings && font == null)) return;
            var dialog = Dialog(restoreMappings ? "恢复全局映射" : "全局应用");
            dialog.Width = Math.Min(512, SystemParameters.WorkArea.Width);
            var form = (StackPanel)dialog.FindName("Form");
            form.Children.Clear();
            var options = Resource<Grid>("AdvancedFontOptions.xaml");
            form.Children.Add(new ScrollViewer {
                Content = options, MaxHeight = Math.Max(160, SystemParameters.WorkArea.Height - 180),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            });
            ((TextBlock)options.FindName("ChosenFont")).Text = restoreMappings ? "恢复原有的字体映射与登记" : font.Title;
            ((TextBlock)options.FindName("Details")).Text = restoreMappings ?
                "将根据首次切换前保存的备份恢复所有账户的映射。已安装的字体会保留，当前账户的界面字体可单独恢复。" :
                "将常用 Windows 字体映射到这个字族。如果字体仅安装在当前账户，将先为所有账户安装。当前账户的界面设置保持独立。";
            if (restoreMappings) ((StackPanel)options.FindName("RegistrationSection")).Visibility = Visibility.Collapsed;
            var accept = (Button)dialog.FindName("Accept");
            accept.Content = restoreMappings ? "恢复映射" : "应用到所有账户";
            accept.IsDefault = false;
            accept.Click += (s,e) => FinishDialog(dialog,true);
            if (dialog.ShowDialog() != true) return;
            bool refresh = ((CheckBox)options.FindName("RefreshFont")).IsChecked == true;
            bool registration = !restoreMappings && ((CheckBox)options.FindName("ForceRegistration")).IsChecked == true;
            await Run(async () => {
                status.Text = "正在等待 Windows 管理员授权…";
                try
                {
                    await EnhancedFonts.Run(restoreMappings ? null : font.Face, refresh, registration);
                    status.Text = (restoreMappings ? "已恢复全局映射。" : "已设置全局映射。") +
                        (refresh ? "部分应用可能需要重启。" : "未发送刷新通知，重启应用后查看效果。");
                }
                finally { UpdateEnhancedState(); }
            });
        }
    }
}
