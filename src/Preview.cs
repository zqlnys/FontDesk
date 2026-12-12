using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FontDesk
{
    internal sealed partial class MainView
    {
        private readonly HashSet<string> favorites = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string favoritesPath, lastLocal;
        private bool onlyFavorites;

        private void InitializePreview(string directory)
        {
            Window.SizeChanged += (s,e) => FitPreview(e.NewSize.Height);
            favoritesPath = Path.Combine(directory, "favorites.txt");
            try
            {
                if (File.Exists(favoritesPath)) favorites.UnionWith(File.ReadAllLines(favoritesPath));
            }
            catch (IOException) { favoritesPath = null; }
            catch (UnauthorizedAccessException) { favoritesPath = null; }

            var size = Element<Slider>("SizeSlider");
            var label = Element<TextBlock>("SizeLabel");
            string initial = sample.Text;
            double defaultSize = size.Value;
            Action updateSize = () => {
                sample.FontSize = size.Value;
                label.Text = size.Value.ToString("0") + " px";
            };
            updateSize();
            size.ValueChanged += (s,e) => updateSize();
            Element<Button>("EditSample").Click += (s,e) => { sample.Focus(); sample.SelectAll(); };
            Element<Button>("ResetSample").Click += (s,e) => { sample.Text = initial; size.Value = defaultSize; };
            Element<Button>("ClearSearch").Click += (s,e) => { search.Clear(); search.Focus(); };
            Element<Button>("FavoritesFilter").Click += (s,e) => {
                var previous = list.SelectedItem as FontItem;
                SetFavorites(!onlyFavorites);
                Filter(previous == null ? null : previous.Face);
            };
            Element<Button>("NoResultsAction").Click += (s,e) => {
                SetFavorites(false);
                search.Clear(); Filter(online ? null : currentFace);
            };
            Element<Button>("Favorite").Click += (s,e) => ToggleFavorite();
            Element<Button>("UseBuiltIn").Click += (s,e) => {
                try { preferences.Select("builtin"); RebuildSourceButtons(); SourceChanged(); }
                catch (Exception error) { status.Text = "无法切换字体源，" + error.Message; }
            };
            Element<Button>("Notices").Click += (s,e) => ShowNotices();
            Window.PreviewKeyDown += (s,e) => {
                if (busy || sourceMenuOpen) return;
                if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
                {
                    search.Focus(); search.SelectAll(); e.Handled = true;
                }
                if (search.IsKeyboardFocusWithin && e.Key == Key.Escape)
                {
                    search.Clear(); e.Handled = true;
                }
            };
        }

        private void FitPreview(double height)
        {
            // Leave the comparison and both application rows in view at laptop sizes.
            bool compact = height < 733;
            double scene = compact ? Math.Max(161, Math.Min(202, height - 488)) : Math.Min(294, height - 527);
            Element<Grid>("Scene").MinHeight = scene;
            Element<Viewbox>("Landscape").MaxHeight = scene;
            Element<Grid>("SceneContent").Margin = compact ? new Thickness(21,12,18,12) : new Thickness(26,20,22,22);
            Element<Grid>("PageHeading").Margin = new Thickness(1,0,0,compact ? 12 : 18);
            Element<DockPanel>("PreviewTools").Margin = compact ? new Thickness(19,7,13,7) : new Thickness(22,12,17,12);
            Element<Grid>("SystemSample").Margin = new Thickness(0,compact ? 11 : 19,0,0);
            Element<Border>("Comparison").Padding = compact ? new Thickness(16,10,16,10) : new Thickness(19,16,19,16);
            var spacing = new Thickness(0,compact ? 10 : 14,0,compact ? 10 : 14);
            Element<DockPanel>("UserRow").Margin = spacing;
            Element<Border>("GlobalRow").Padding = spacing;
        }

        private void SetFavorites(bool enabled)
        {
            onlyFavorites = enabled;
            Element<TextBlock>("FilterIcon").Text = enabled ? "\uE735" : "\uE734";
            var filter = Element<Button>("FavoritesFilter");
            filter.Background = enabled ? Brushes.White : Brushes.Transparent;
            filter.ToolTip = enabled ? "显示全部字体" : "只显示收藏的字体";
        }

        private void UpdateFavorite(FontItem font)
        {
            Show("Favorite", !online && font != null);
            bool saved = font != null && favorites.Contains(font.Face);
            Element<TextBlock>("Star").Text = saved ? "\uE735" : "\uE734";
            Element<TextBlock>("FavoriteText").Text = saved ? "已收藏" : "收藏";
            Element<Button>("Favorite").ToolTip = saved ? "取消收藏" : "收藏这款字体";
        }

        private void ToggleFavorite()
        {
            var font = list.SelectedItem as FontItem;
            if (font == null || busy) return;
            if (favoritesPath == null) { status.Text = "无法读取收藏文件，请检查本地文件权限。"; return; }
            var next = new HashSet<string>(favorites, favorites.Comparer);
            bool added = next.Add(font.Face);
            if (!added) next.Remove(font.Face);
            string temporary = favoritesPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(favoritesPath));
                File.WriteAllLines(temporary, next.OrderBy(x => x));
                if (File.Exists(favoritesPath)) File.Replace(temporary, favoritesPath, null);
                else File.Move(temporary, favoritesPath);
            }
            catch (Exception error) { status.Text = "无法保存收藏，" + error.Message; return; }
            finally { FontLibrary.TryDelete(temporary); }
            favorites.Clear(); favorites.UnionWith(next);
            status.Text = (added ? "已收藏「" : "已取消收藏「") + font.Title + "」。";
            if (onlyFavorites) Filter(null); else UpdateFavorite(font);
        }
    }
}
