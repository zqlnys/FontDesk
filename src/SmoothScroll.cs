using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace FontDesk
{
    internal static class SmoothScroll
    {
        private static readonly DependencyProperty OffsetProperty = DependencyProperty.RegisterAttached(
            "Offset", typeof(double), typeof(SmoothScroll), new PropertyMetadata(0.0, (sender,args) =>
                ((ScrollViewer)sender).ScrollToVerticalOffset((double)args.NewValue)));

        private static ScrollViewer FindScroll(DependencyObject parent)
        {
            var scroll = parent as ScrollViewer;
            if (scroll != null) return scroll;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var found = FindScroll(VisualTreeHelper.GetChild(parent,i));
                if (found != null) return found;
            }
            return null;
        }
        internal static void Attach(FrameworkElement view)
        {
            var scroll = FindScroll(view);
            if (scroll == null) return;
            double target = scroll.VerticalOffset;
            DateTime lastWheel = DateTime.MinValue;
            view.PreviewMouseWheel += (sender,args) => {
                if (!SystemParameters.ClientAreaAnimation || scroll.ScrollableHeight <= 0) return;
                double from = scroll.VerticalOffset;
                if ((DateTime.UtcNow-lastWheel).TotalMilliseconds > 220) target = from;
                lastWheel = DateTime.UtcNow;
                target = Math.Max(0,Math.Min(scroll.ScrollableHeight,target-args.Delta*.65));
                scroll.BeginAnimation(OffsetProperty,null);
                scroll.SetValue(OffsetProperty,target);
                scroll.BeginAnimation(OffsetProperty,new DoubleAnimation(from,target,TimeSpan.FromMilliseconds(150)) {
                    EasingFunction = new CubicEase { EasingMode=EasingMode.EaseOut }, FillBehavior=FillBehavior.Stop
                });
                args.Handled = true;
            };
        }
    }
}
