using System;
using System.Windows;
using System.Windows.Controls;

namespace FontDesk
{
    internal sealed partial class MainView
    {
        private void UpdateEnhancedState()
        {
            string active = EnhancedFonts.Active;
            Element<TextBlock>("EnhancedState").Text = active == null ? "兼容系统字体映射的第三方应用" : "映射字体　" + active + " · 重开应用或注销后生效";
            Element<Button>("RestoreEnhanced").IsEnabled = !busy && active != null;
        }
        private async void ConfirmEnhancement(bool restoreMappings)
        {
            var remote = list.SelectedItem as CatalogFont;
            var font = list.SelectedItem as FontItem ?? Installed(remote);
            if (busy || (!restoreMappings && font == null)) return;
            var dialog = Dialog(restoreMappings ? "恢复桌面应用字体" : "扩展至桌面应用");
            ((StackPanel)dialog.FindName("Form")).Visibility = Visibility.Collapsed;
            var document = (TextBox)dialog.FindName("Document");
            document.Visibility = Visibility.Visible;
            document.Text = restoreMappings ?
                "恢复增强模式启用前的系统字体映射。需要管理员权限，建议在操作后重新打开应用或注销。\n\n已安装到所有用户的字体文件将保留。" :
                "将「" + font.Title + "」应用到 Windows 的常见字体映射，包括雅黑、Segoe UI、宋体、黑体和传统对话框字体。\n\n" +
                "覆盖兼容这些映射的第三方桌面应用。浏览器、Electron、游戏及使用内置字体的界面可能需要单独配置。\n\n" +
                "需要管理员权限，影响此电脑所有账户。首次启用会备份原映射，支持恢复。当前账户导入的字体会安装为所有用户可用。\n\n" +
                "请在启用后重开应用或注销。字体映射覆盖范围取决于应用的文字渲染方式。";
            var ok = (Button)dialog.FindName("Accept");
            ok.Content = restoreMappings ? "恢复映射" : "启用增强映射";
            ok.Click += (s,e) => FinishDialog(dialog, true);
            if (dialog.ShowDialog() != true) return;
            await Run(async delegate {
                status.Text = "等待管理员授权…";
                await EnhancedFonts.Run(restoreMappings ? null : font.Face);
                UpdateEnhancedState();
                status.Text = restoreMappings ? "原始字体映射已恢复。重新打开应用或注销后生效。" :
                    "增强字体映射已写入。重新打开应用或注销后生效。";
            });
        }
    }
}
