using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

[assembly: AssemblyTitle("字选 · Windows 字体切换器")]
[assembly: AssemblyProduct("字选")]
[assembly: AssemblyVersion("3.3.0.2")]
[assembly: AssemblyInformationalVersion("3.3.0-preview.3")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace FontDesk
{
    internal static class Entry
    {
        [STAThread] public static void Main(string[] args)
        {
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
            AppContext.SetSwitch("Switch.System.Windows.DoNotUsePresentationDpiCapabilityTier2OrGreater", false);
            if (args.Length > 0 && (args[0] == "--apply-mappings" || args[0] == "--restore-mappings"))
            {
                try
                {
                    string face = args[0] == "--restore-mappings" ? null : System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(args[1]));
                    Environment.ExitCode = EnhancedFonts.Worker(face, args.Contains("--refresh"), face != null && args.Contains("--registration"));
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "字选 · 全局映射"); Environment.ExitCode = 1; }
                return;
            }
            bool owner;
            using (var mutex = new Mutex(true, @"Local\FontDesk-" + WindowsIdentity.GetCurrent().User.Value, out owner))
            {
                if (!owner) { MessageBox.Show("字选已在运行。更新后请先关闭旧窗口，再打开新版，才能使用新功能。", "字选"); return; }
                try
                {
                    var app = new Application();
                    var desk = new MainView(new FontSettings(new WindowsDesktop(), FontLibrary.DataDir));
                    app.Run(desk.Window);
                }
                catch (Exception e) { MessageBox.Show(e.GetBaseException().Message, "字选启动失败", MessageBoxButton.OK, MessageBoxImage.Error); }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }

    internal sealed partial class MainView
    {
        public readonly Window Window;
        private readonly FontSettings settings;
        private readonly ListBox list;
        private readonly TextBox search, sample;
        private readonly Button action, restore, cancel;
        private readonly TextBlock status;
        private readonly CatalogPreferences preferences;
        private readonly ScrollViewer preview;
        private List<CatalogFont> hosted = new List<CatalogFont>();
        private CancellationTokenSource catalogLoad;
        private bool catalogReady, filtering, switchingPage;
        private string catalogError;
        private object previewSelection;
        private int transition;
        private List<FontItem> local;
        private bool online, busy, closeAfterTask;
        private string currentFace;
        private CancellationTokenSource cancellation;
        private T Element<T>(string name) where T : FrameworkElement { return (T)Window.FindName(name); }
        private void Show(string name, bool show) { Element<FrameworkElement>(name).Visibility = show ? Visibility.Visible : Visibility.Collapsed; }
        public MainView(FontSettings settings, string preferencesDirectory = null)
        {
            this.settings = settings;
            LoadTheme();
            Window = Resource<Window>("Window.xaml");
            var area = SystemParameters.WorkArea;
            Window.MinWidth = Math.Min(Window.MinWidth, area.Width);
            Window.MinHeight = Math.Min(Window.MinHeight, area.Height);
            Window.Width = Math.Min(Window.Width, area.Width);
            Window.Height = Math.Min(Window.Height, area.Height);
            list = Element<ListBox>("FontList");
            search = Element<TextBox>("Search");
            sample = Element<TextBox>("Sample");
            action = Element<Button>("Action");
            restore = Element<Button>("Restore");
            cancel = Element<Button>("CancelDownload");
            status = Element<TextBlock>("Status");
            preferences = new CatalogPreferences(preferencesDirectory ?? FontLibrary.DataDir);
            preview = Element<ScrollViewer>("PreviewArea");
            InitializeGlass();
            InitializePreview(preferencesDirectory ?? FontLibrary.DataDir);
            Element<Button>("RefreshSource").Click += (s,e) => ReloadCatalog();
            Element<Button>("VpsHintAction").Click += (s,e) => {
                if (preferences.Address.Length == 0) SourceDialog(preferences.Selected); else ReloadCatalog();
            };
            local = FontLibrary.All();
            ReadCurrent();
            Element<Button>("LocalTab").Click += (s,e) => Navigate(false);
            Element<Button>("OnlineTab").Click += (s,e) => Navigate(true);
            search.TextChanged += (s,e) => { if (!switchingPage) Filter(null); };
            list.SelectionChanged += (s,e) => { if (!filtering) RenderSelection(); };
            action.Click += async (s,e) => await Run(Act);
            restore.Click += async (s,e) => await Run(async delegate {
                await Task.Run((Action)settings.Restore); ReadCurrent(); SwitchTab(false);
                status.Text = "已恢复首次切换前的字体。重新打开应用即可刷新仍在使用旧字体的窗口。";
            });
            Element<Button>("Import").Click += async (s,e) => {
                var dialog = new OpenFileDialog { Title = "导入本地字体", Filter = "字体文件 (*.ttf;*.otf;*.ttc)|*.ttf;*.otf;*.ttc", Multiselect = true };
                if (dialog.ShowDialog(Window) == true) await Run(() => ImportFiles(dialog.FileNames));
            };
            Element<Button>("License").Click += (s,e) => LicenseDialog();
            webDirectory = Path.Combine(preferencesDirectory ?? FontLibrary.DataDir, "WebFont");
            Element<Button>("BatchApply").Click += (s,e) => OpenBatch();
            Element<Button>("TargetProgram").Click += (s,e) => SelectTargetProgram();
            Element<Button>("Enhance").Click += (s,e) => ConfirmEnhancement(false);
            Element<Button>("RestoreEnhanced").Click += (s,e) => ConfirmEnhancement(true);
            Element<Button>("FromLink").Click += async (s,e) => {
                var uri = LinkDialog(false,null);
                if (uri != null) await Run(() => DownloadLink(uri));
            };
            cancel.Click += (s,e) => { if (cancellation != null) cancellation.Cancel(); };
            Window.AllowDrop = true;
            Window.PreviewDragOver += (s,e) => {
                e.Effects = !busy && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true;
            };
            Window.Drop += async (s,e) => {
                if (!busy && e.Data.GetDataPresent(DataFormats.FileDrop))
                    await Run(() => ImportFiles((string[])e.Data.GetData(DataFormats.FileDrop)));
            };
            Window.Closing += (s,e) => {
                StopCatalogLoad();
                if (!busy) return;
                e.Cancel = true; closeAfterTask = true;
                if (cancellation != null) cancellation.Cancel();
            };
            SwitchTab(false);
            status.Text = "可将 TTF、OTF 或 TTC 字体文件拖入窗口。";
            InitializeWindowMotion();
            UpdateEnhancedState();
        }
        private void ReadCurrent()
        {
            var roles = settings.Current.Roles;
            currentFace = roles[5].Face;
            var selected = local.FirstOrDefault(x => x.Names.Contains(currentFace));
            var display = selected == null ? currentFace : selected.Title;
            var faces = roles.Select(x => x.Face).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            Element<TextBlock>("Current").Text = faces.Length == 1 ? display : "桌面图标使用 " + display + "，其他位置使用不同字体";
            Element<TextBlock>("CurrentSample").FontFamily = selected == null ? new FontFamily(currentFace) : selected.Preview;
            Element<TextBlock>("CurrentName").Text = display;
        }
        private void SwitchTab(bool value)
        {
            bool switched = value != online;
            if (switched && !online && list.SelectedItem is FontItem) lastLocal = ((FontItem)list.SelectedItem).Face;
            online = value;
            Show("FavoritesFilter", !value);
            Show("LocalActions", !value);
            Show("GlobalRow", !value);
            Element<TextBlock>("PageTitle").Text = value ? "在线字体" : "本机字体";
            Show("FromLink", value);
            Show("SourcePicker", value);
            if (!value || !preferences.UseVps) StopCatalogLoad();
            switchingPage = true;
            search.Clear();
            var chosen = Element<Button>(online ? "OnlineTab" : "LocalTab");
            var other = Element<Button>(online ? "LocalTab" : "OnlineTab");
            chosen.FontWeight = FontWeights.SemiBold; other.FontWeight = FontWeights.Normal;
            Show("EditSource",preferences.UseVps);
            try { Filter(online ? null : (switched ? lastLocal ?? currentFace : currentFace)); }
            finally { switchingPage = false; }
            Window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(() => PositionPills(true)));
            if (online)
            {
                if (preferences.UseVps && !catalogReady && catalogLoad == null && preferences.Address.Length > 0) ReloadCatalog();
                else status.Text = preferences.UseVps ? (preferences.Address.Length == 0 ? "点「编辑源」填写地址，或点「＋」添加其他字体源。" : "当前源　" + preferences.Selected.Name) : "内置字体库 · Google Fonts";
            }
            else if (switched) status.Text = "可将 TTF、OTF 或 TTC 字体文件拖入窗口。";
        }
        private void StopCatalogLoad()
        {
            if (catalogLoad == null) return;
            var old = catalogLoad; catalogLoad = null; old.Cancel();
        }
        private async void ReloadCatalog()
        {
            StopCatalogLoad();
            using (var token = new CancellationTokenSource())
            {
                catalogLoad = token; catalogError = null;
                status.Text = "正在连接「" + preferences.Selected.Name + "」…"; Filter(null);
                try
                {
                    var entries = await VpsCatalog.Load(preferences.Address, token.Token);
                    if (catalogLoad != token) return;
                    hosted = entries; catalogReady = true;
                    status.Text = "「" + preferences.Selected.Name + "」已连接，共 " + entries.Count + " 款字体。";
                }
                catch (Exception ex)
                {
                    if (catalogLoad != token) return;
                    catalogError = ex is OperationCanceledException ? "连接超时，请重试。" : ex.Message;
                    status.Text = "读取字体源失败：" + catalogError;
                }
                finally
                {
                    if (catalogLoad == token) { catalogLoad = null; Filter(null); }
                }
            }
        }
        private void Filter(string prefer)
        {
            string query = search.Text.Trim();
            Show("RefreshSource", online && preferences.UseVps && preferences.Address.Length > 0);
            Element<Button>("RefreshSource").IsEnabled = catalogLoad == null;
            filtering = true;
            try
            {
                if (online)
                {
                    IEnumerable<CatalogFont> items = preferences.UseVps ? (IEnumerable<CatalogFont>)hosted : CatalogFont.Entries;
                    list.ItemsSource = items.Where(x => (x.Title + " " + x.Other).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                }
                else list.ItemsSource = local.Where(x => (!onlyFavorites || favorites.Contains(x.Face)) && x.Matches(query)).ToList();
                var row = prefer == null ? null : list.Items.OfType<FontItem>().FirstOrDefault(x => x.Names.Contains(prefer));
                if (row != null) list.SelectedItem = row;
                else if (list.Items.Count > 0) list.SelectedIndex = 0;
                if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
            } finally { filtering = false; }
            Element<TextBlock>("FontCount").Text = list.Items.Count + " 款字体";
            Show("ClearSearch", search.Text.Length > 0);
            Show("SearchShortcut", search.Text.Length == 0);
            Element<TextBlock>("Empty").Text = VpsEmpty ? (catalogLoad != null ? "正在读取…" : "暂无字体") : "没有找到匹配的字体";
            Show("Empty", list.Items.Count == 0);
            RenderSelection();
        }
        private bool VpsEmpty { get { return online && preferences.UseVps && hosted.Count == 0; } }
        private FontItem Installed(CatalogFont font)
        {
            return font == null ? null : local.FirstOrDefault(x => x.Names.Contains(font.Other) || x.Names.Contains(font.Title));
        }
        private void RenderSelection()
        {
            var remote = list.SelectedItem as CatalogFont;
            var font = list.SelectedItem as FontItem ?? Installed(remote);
            UpdateFavorite(font);
            Element<TextBlock>("ScopeTitle").Text = online ? "字体安装" : "当前账户";
            Show("Restore", !online);
            Show("Current", !online);
            Show("OnlineState", online);
            Element<TextBlock>("OnlineState").Text = font == null ? "下载的字体将安装到当前账户" : "已安装到本机";
            if (online && remote == null) Element<TextBlock>("OnlineState").Text = "请先选择一款在线字体";
            Element<TextBlock>("Section").Text = online ? preferences.Selected.Name : "所选字体";
            Element<TextBlock>("FamilyTitle").Text = remote != null ? remote.Title : (font != null ? font.Title : (VpsEmpty ? preferences.Selected.Name : "请选择字体"));
            action.Content = online ? (font == null ? "下载并导入" : "在本机中查看") : "应用字体";
            action.IsEnabled = !busy && list.SelectedItem != null;
            restore.IsEnabled = !busy && settings.CanRestore;
            Element<Button>("BatchApply").IsEnabled = !busy && !online && font != null;
            Element<Button>("TargetProgram").IsEnabled = !busy && !online && font != null;
            Element<Button>("Enhance").IsEnabled = !busy && font != null;
            Element<Button>("RestoreEnhanced").IsEnabled = !busy && canRestoreMappings;
            object selection = list.SelectedItem;
            if (selection != null && Object.ReferenceEquals(previewSelection, selection)) return;
            bool animate = !switchingPage && Window.IsVisible && SystemParameters.ClientAreaAnimation && previewSelection != null && selection != null;
            previewSelection = selection;
            int version = ++transition;
            if (!animate)
            {
                preview.BeginAnimation(UIElement.OpacityProperty, null);
                PaintPreview(remote, font);
                if (!switchingPage && Window.IsVisible && selection != null && SystemParameters.ClientAreaAnimation) Fade(preview, 0.4, 1, 140);
                return;
            }
            var fadeOut = Fade(preview.Opacity, 0.08, 75);
            fadeOut.Completed += (s,e) => {
                if (version != transition) return;
                PaintPreview(remote, font);
                Fade(preview, 0.08, 1, 150);
            };
            preview.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }
        private static DoubleAnimation Fade(double from, double to, int duration)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(duration)) {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop
            };
        }
        private static void Fade(UIElement view, double from, double to, int duration)
        {
            view.BeginAnimation(UIElement.OpacityProperty, Fade(from, to, duration));
        }
        private void PaintPreview(CatalogFont remote, FontItem font)
        {
            Show("PreviewCard", font != null || remote != null);
            Show("PreviewTools", font != null);
            Show("NoResults", list.SelectedItem == null && !VpsEmpty);
            bool starredEmpty = onlyFavorites && !online && search.Text.Length == 0;
            Element<TextBlock>("NoResultsTitle").Text = starredEmpty ? "还没有收藏字体" : "没有找到匹配的字体";
            Element<TextBlock>("NoResultsText").Text = starredEmpty ? "点击字体预览右上角的星标，就能在这里快速找到它。" : "试试其他中文名或英文名，或清除当前筛选。";
            preview.ScrollToTop();
            Show("UseBuiltIn", catalogLoad == null);
            Show("VpsHint", VpsEmpty);
            if (VpsEmpty)
            {
                Element<TextBlock>("VpsHintText").Text = catalogLoad != null ? "正在读取字体清单…" :
                    (preferences.Address.Length == 0 ? "填入字体库地址，即可在这里浏览和下载字体。" :
                    (catalogError ?? "字体库中暂时没有字体。"));
                Element<Button>("VpsHintAction").Content = preferences.Address.Length == 0 ? "设置字体库地址…" : "重新读取";
                Show("VpsHintAction", catalogLoad == null);
            }
            Show("Specimen", font != null); Show("SystemSample", font != null);
            Show("DownloadInfo", remote != null && font == null); Show("SourceInfo", remote != null);
            Show("License", remote != null && remote.DownloadUri == null);
            if (font != null)
            {
                sample.FontFamily = font.Preview;
                Element<TextBlock>("SelectedName").Text = font.Title;
                foreach (string name in new[] {"Latin", "MenuSample", "BodySample"}) Element<TextBlock>(name).FontFamily = font.Preview;
            }
            if (remote != null)
            {
                Element<TextBlock>("Design").Text = remote.Design;
                Element<TextBlock>("SourceText").Text = remote.DownloadUri == null ? String.Format("来源　Google Fonts　·　SIL OFL 1.1　·　{0:0.0} MB", remote.Size / 1000000.0) : preferences.Selected.Name + "　·　" + remote.DownloadUri.Host;
            }
        }
        private async Task Run(Func<Task> operation)
        {
            if (busy) return;
            busy = true; EnableInputs(false);
            try { await operation(); }
            catch (OperationCanceledException) { status.Text = "操作已取消。"; }
            catch (Exception e) { status.Text = "操作未完成：" + e.Message; }
            finally
            {
                busy = false; EnableInputs(true); RenderSelection();
                if (closeAfterTask) Window.Close();
            }
        }
        private void EnableInputs(bool value)
        {
            foreach (var n in new[]{"LocalTab","OnlineTab","Import","License","FromLink","SourcePicker","VpsHintAction","UseBuiltIn","Search","FontList","Action","Restore","Enhance","BatchApply","TargetProgram","Favorite","FavoritesFilter","ClearSearch","NoResultsAction","RestoreEnhanced"}) ((UIElement)Window.FindName(n)).IsEnabled = value;
        }
        private async Task Act()
        {
            var font = list.SelectedItem as FontItem;
            if (font != null)
            {
                status.Text = "正在应用到 Windows…";
                await Task.Run(() => settings.Apply(font.Face));
                ReadCurrent(); status.Text = "已应用「" + font.Title + "」。若旧窗口仍显示原字体，可重新打开该应用。";
                return;
            }
            var remote = (CatalogFont)list.SelectedItem;
            var existing = Installed(remote);
            if (existing != null) { SetFavorites(false); SwitchTab(false); Filter(existing.Face); status.Text = "已选中本机安装的字体。"; return; }
            if (remote.DownloadUri != null) { await DownloadLink(remote.DownloadUri, remote.Hash); return; }
            string stage = Path.Combine(Path.GetTempPath(), "FontDesk-" + Guid.NewGuid().ToString("N") + ".ttf");
            using (var token = new CancellationTokenSource())
            {
                cancellation = token; Show("CancelDownload", true); status.Text = "正在连接在线字体库…";
                try
                {
                    await CatalogDownload.Fetch(remote, stage, new Progress<int>(n => {
                        if (cancellation == token) status.Text = String.Format("正在下载「{0}」　{1}%", remote.Title, n);
                    }), token.Token);
                    token.Token.ThrowIfCancellationRequested();
                    cancellation = null; Show("CancelDownload", false);
                    status.Text = "下载已校验，正在导入字体…";
                    string dir = Path.Combine(FontLibrary.DataDir, "Licenses", remote.Id);
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(Path.Combine(dir, "OFL.txt"), remote.LicenseText());
                    await ImportFiles(new[] {stage});
                }
                finally { cancellation = null; Show("CancelDownload", false); FontLibrary.TryDelete(stage); }
            }
        }
        private async Task ImportFiles(string[] files)
        {
            var errors = new List<string>();
            string first = null; int count = 0;
            foreach (var file in files)
            {
                status.Text = "正在导入字体…";
                try
                {
                    string face = await Task.Run(() => FontLibrary.Install(file, FontLibrary.UserFonts, FontLibrary.FontKey));
                    if (first == null) first = face;
                    count++;
                }
                catch (Exception e) { errors.Add(Path.GetFileName(file) + "　" + e.Message); }
            }
            if (count > 0)
            {
                local = await Task.Run(() => FontLibrary.All()); SetFavorites(false); SwitchTab(false); Filter(first);
                status.Text = "已导入 " + count + " 个字体文件。预览后点击「应用字体」即可切换。";
            }
            if (errors.Count > 0)
            {
                status.Text = String.Format("已导入 {0} 个文件，{1} 个文件导入失败。", count, errors.Count);
                ShowDocument("导入结果",String.Join(Environment.NewLine, errors));
            }
        }
        private async Task DownloadLink(Uri uri, string expectedHash = null)
        {
            string temp = Path.Combine(Path.GetTempPath(), "FontDesk-" + Guid.NewGuid().ToString("N") + ".download");
            string result = null;
            using (var token = new CancellationTokenSource())
            {
                cancellation = token; Show("CancelDownload", true); status.Text = "正在连接 " + uri.Host + "…";
                try
                {
                    result = await CatalogDownload.FetchLink(uri, temp, new Progress<string>(p => {
                        if (cancellation == token) status.Text = "正在下载字体　" + p;
                    }), token.Token);
                    token.Token.ThrowIfCancellationRequested();
                    if (!String.IsNullOrEmpty(expectedHash) && !String.Equals(await Task.Run(() => FontLibrary.Sha256(result)), expectedHash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("字体文件与清单中的校验值不符，请刷新字体库后重试。");
                    token.Token.ThrowIfCancellationRequested();
                    cancellation = null; Show("CancelDownload", false);
                    await ImportFiles(new[] {result});
                }
                finally { cancellation = null; Show("CancelDownload", false); FontLibrary.TryDelete(temp); FontLibrary.TryDelete(result); }
            }
        }
        private void LicenseDialog()
        {
            var f = list.SelectedItem as CatalogFont;
            if (f == null || f.DownloadUri != null) return;
            ShowDocument(f.Title + " · 字体许可",f.LicenseText());
        }
    }
}
