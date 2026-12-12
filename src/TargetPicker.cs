using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FontDesk
{
    internal sealed class AppChoice
    {
        public string Name { get; private set; }
        public string Id { get; private set; }
        public string Glyph { get; private set; }
        public string ActionLabel { get { return Supported ? "可应用" : IsBrowser ? "网页样式" : "手动设置"; } }
        public bool IsBrowser { get { return Id == "manual-chrome" || Id == "manual-msedge"; } }
        public bool Supported { get { return Settings != null; } }
        internal AppFontSettings Settings { get; private set; }
        internal string Hint { get; private set; }
        internal string Alias { get; private set; }

        internal AppChoice(string id, string name, string alias, string glyph, string hint, AppFontSettings settings)
        {
            Id = id; Name = name; Alias = alias; Glyph = glyph; Hint = hint; Settings = settings;
        }

        private delegate bool VisitWindow(IntPtr window, IntPtr state);
        [DllImport("user32.dll")] private static extern bool EnumWindows(VisitWindow visit, IntPtr state);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern int GetWindowTextLengthW(IntPtr window);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int id);

        private static HashSet<string> OpenApps()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<int>();
            using (var self = Process.GetCurrentProcess()) seen.Add(self.Id);
            EnumWindows((window,state) => {
                if (!IsWindowVisible(window) || GetWindowTextLengthW(window) < 1) return true;
                int id;
                GetWindowThreadProcessId(window, out id);
                if (!seen.Add(id)) return true;
                try
                {
                    using (var app = Process.GetProcessById(id)) names.Add(app.ProcessName);
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
                return true;
            }, IntPtr.Zero);
            return names;
        }

        internal static AppChoice[] Discover()
        {
            var opened = OpenApps();
            var result = new List<AppChoice>();
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            // Only documented, per-user font preferences are writable. Open windows
            // supply display names only and never determine a configuration path.
            Action<string,string,string,string,bool> add = (key,name,process,relative,terminal) => {
                string file = Path.Combine(terminal ? local : roaming, relative, "settings.json");
                if (!File.Exists(file)) return;
                string state = Path.Combine(FontLibrary.DataDir, "Applications", key + ".json");
                var settings = new AppFontSettings(file,state,terminal);
                string hint = terminal ? "修改默认配置的终端文字。单独指定过字体的配置优先，建议选择等宽字体。" :
                    "修改默认用户配置的编辑器字体。工作区、语言和其他配置文件可能使用自己的字体。";
                result.Add(new AppChoice(key,name,process + ".exe" + (terminal ? " 终端" : " VS Code"),terminal ? "\uE756" : "\uE943",hint,settings));
                opened.Remove(process);
            };
            add("wt", "Windows Terminal", "WindowsTerminal", @"Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState", true);
            add("wt-preview", "Windows Terminal Preview", "WindowsTerminal", @"Packages\Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe\LocalState", true);
            add("wt-unpackaged", "Windows Terminal（非商店版）", "WindowsTerminal", @"Microsoft\Windows Terminal", true);
            add("code", "Visual Studio Code", "Code", @"Code\User", false);
            add("code-insiders", "Visual Studio Code Insiders", "Code - Insiders", @"Code - Insiders\User", false);
            foreach (var exe in opened.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase))
            {
                string label = exe;
                switch (exe.ToLowerInvariant())
                {
                    case "wechat": case "weixin": label = "微信"; break;
                    case "openfrp": case "openfrp.launcher": label = "OpenFrp"; break;
                    case "notepad": label = "记事本"; break;
                    case "chrome": label = "Google Chrome"; break;
                    case "msedge": label = "Microsoft Edge"; break;
                    case "firefox": label = "Mozilla Firefox"; break;
                    case "explorer": label = "文件资源管理器"; break;
                }
                string hint = "字选暂不支持直接更改此程序。可复制字体名，再到程序自己的字体设置中选择。";
                if (label=="微信" || label=="OpenFrp")
                    hint = "暂未适配" + (label=="微信" ? "微信聊天文字" : " OpenFrp 界面") +
                        "的字体设置。全局映射只能影响跟随系统的文字，点击下方按钮只会复制字体名。";
                if (exe.Equals("explorer",StringComparison.OrdinalIgnoreCase))
                    hint = "文件资源管理器没有独立的字体选项。可在主界面调整当前账户的传统界面字体。";
                if (exe.Equals("chrome",StringComparison.OrdinalIgnoreCase) || exe.Equals("msedge",StringComparison.OrdinalIgnoreCase))
                    hint = "可生成网页样式扩展，手动加载后用于普通网页正文。不会更改标签栏和浏览器菜单。";
                result.Add(new AppChoice("manual-" + exe.ToLowerInvariant(),label,exe + ".exe","\uE737",hint,null));
            }
            return result.OrderByDescending(x=>x.Supported).ThenByDescending(x=>x.IsBrowser).ToArray();
        }
    }

    internal sealed partial class MainView
    {
        internal Func<AppChoice[]> GetApplications = AppChoice.Discover;

        private void SelectTargetProgram()
        {
            var font = list.SelectedItem as FontItem;
            if (busy || online || font == null) return;
            var dialog = Dialog("选择目标程序");
            dialog.Width = Math.Min(556, SystemParameters.WorkArea.Width);
            var form = (StackPanel)dialog.FindName("Form");
            form.Children.Clear();
            var panel = Resource<Grid>("TargetPicker.xaml");
            form.Children.Add(new ScrollViewer { Content=panel, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                MaxHeight=Math.Max(160, SystemParameters.WorkArea.Height-168) });
            ((TextBlock)panel.FindName("ChosenFont")).Text = font.Title;
            ((TextBlock)panel.FindName("Specimen")).FontFamily = font.Preview;
            var apps = (ListBox)panel.FindName("Applications");
            var query = (TextBox)panel.FindName("SearchApps");
            var reload = (Button)panel.FindName("Reload");
            var reset = (Button)panel.FindName("RestoreApp");
            var overrides = (CheckBox)panel.FindName("Overrides");
            var scope = (TextBlock)panel.FindName("Scope");
            var help = (TextBlock)panel.FindName("HelpText");
            var empty = (TextBlock)panel.FindName("Empty");
            var ok = (Button)dialog.FindName("Accept");
            ok.IsDefault = false;
            AppChoice[] choices = new AppChoice[0];
            bool loading = false, web = false;
            Action showSelection = () => {
                var app = apps.SelectedItem as AppChoice;
                ok.IsEnabled = !loading && app != null;
                ok.Content = app == null || app.Supported ? "应用到程序" : app.IsBrowser ? "网页样式…" : "复制字体名";
                overrides.Visibility = app != null && app.Supported ? Visibility.Visible : Visibility.Collapsed;
                reset.Visibility = app != null && app.Supported && app.Settings.CanRestore ? Visibility.Visible : Visibility.Collapsed;
                reset.IsEnabled = !loading;
                scope.Text = app == null ? "请选择一个程序" : app.Name;
                help.Text = app == null ? "列表包括已识别配置的应用和当前桌面打开的程序。只更改所选应用的字体设置。" : app.Hint;
                help.ToolTip = app != null && app.Supported ? app.Settings.FileName : null;
            };
            Action filter = () => {
                var previous = apps.SelectedItem as AppChoice;
                string term = query.Text.Trim();
                var filtered = choices.Where(a => (a.Name + " " + a.Alias).IndexOf(term,StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
                apps.ItemsSource = filtered;
                if (previous != null) apps.SelectedItem = filtered.FirstOrDefault(a=>a.Id == previous.Id);
                if (apps.SelectedItem != null) apps.ScrollIntoView(apps.SelectedItem);
                empty.Visibility = filtered.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                empty.Text = loading ? "正在读取程序列表…" : (term.Length > 0 ? "没有匹配的程序" : "打开一个程序后点击刷新");
                showSelection();
            };
            Func<Task> refresh = async () => {
                if (loading) return;
                loading = true; reload.IsEnabled = false; showSelection();
                try
                {
                    choices = await Task.Run(GetApplications);
                    if (!dialog.IsVisible) return;
                    loading = false; filter();
                }
                catch (Exception)
                {
                    choices = new AppChoice[0]; loading = false; filter();
                    empty.Text = "暂时无法读取程序列表，请重试。";
                }
                finally { loading = false; reload.IsEnabled = true; }
            };
            Action<bool> change = restore => {
                var app = apps.SelectedItem as AppChoice;
                if (app == null || loading || (restore && !app.Supported)) return;
                try
                {
                    if (app.IsBrowser) { web=true; FinishDialog(dialog,true); return; }
                    if (!app.Supported)
                    {
                        Clipboard.SetText(font.Face);
                        status.Text = "已复制「" + font.Face + "」。若 " + app.Name + " 支持自选字体，可在程序中设置。";
                    }
                    else
                    {
                        int scopes = app.Settings.Apply(restore ? null : font.Face,!restore && overrides.IsChecked==true);
                        status.Text = (restore ? "已恢复 " + app.Name + " 的原字体设置。" :
                            "已将 " + app.Name + " 的字体设置为「" + font.Title + "」。") + (scopes > 0 ? "涉及 " + scopes + " 项独立配置。" : "") + "若未刷新，请重新打开应用。";
                    }
                    FinishDialog(dialog,true);
                }
                catch (Exception error)
                {
                    showSelection();
                    help.Text = "未完成。" + error.Message;
                }
            };
            query.TextChanged += (s,e) => filter();
            query.PreviewKeyDown += (s,e) => {
                if (e.Key == Key.Down && apps.Items.Count > 0)
                {
                    apps.SelectedIndex = 0; apps.Focus(); e.Handled = true;
                }
            };
            apps.SelectionChanged += (s,e) => { overrides.IsChecked=false; showSelection(); };
            reload.Click += async (s,e) => await refresh();
            reset.Click += (s,e) => change(true);
            ok.Click += (s,e) => change(false);
            showSelection();
            dialog.Loaded += async (s,e) => { query.Focus(); await refresh(); };
            if (dialog.ShowDialog()==true && web) OpenBatch(true);
        }
    }
}
