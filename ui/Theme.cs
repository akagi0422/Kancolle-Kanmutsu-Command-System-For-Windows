using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace Kcs
{
    // Data-driven tags and ability badges have many more colours than the static palette.
    // Share each brush across cells, so a switch also updates already realised rows.
    public sealed class AdaptiveBrush : IValueConverter
    {
        private readonly Dictionary<Color, SolidColorBrush> brushes = new Dictionary<Color, SolidColorBrush>();
        private bool dark;
        public bool IsFill { get; set; }

        internal void Apply(bool night)
        {
            dark = night;
            foreach (var brush in brushes)
                brush.Value.Color = Shade(brush.Key);
        }

        private Color Shade(Color c)
        {
            if (!dark) return c;
            if (IsFill)
            {
                if (c.A < 255) return Color.FromArgb(53, c.R, c.G, c.B);
                if (c.B > 250) return Color.FromRgb(57, 47, 87);
                if (c.R < 230) return Color.FromRgb(23, 66, 62);
                if (c.R > 250) return Color.FromRgb(76, 54, 34);
                return Color.FromRgb(43, 59, 80);
            }
            return Color.FromRgb(Brighten(c.R), Brighten(c.G), Brighten(c.B));
        }

        private static byte Brighten(byte channel) { return (byte)(channel + (255 - channel) * .59); }

        public object Convert(object value, Type type, object parameter, CultureInfo culture)
        {
            if (value == null || value == DependencyProperty.UnsetValue) return null;
            var original = value as SolidColorBrush;
            var c = original == null ? (Color)ColorConverter.ConvertFromString(value.ToString()) : original.Color;
            SolidColorBrush result;
            if (!brushes.TryGetValue(c, out result))
            {
                result = new SolidColorBrush(Shade(c));
                brushes.Add(c, result);
            }
            return result;
        }

        public object ConvertBack(object value, Type type, object parameter, CultureInfo culture)
        {
            return Binding.DoNothing;
        }
    }

    public partial class MainWindow
    {
        private static readonly string ThemeFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "KCS.UI.theme");

        private static void ApplyTheme(bool dark)
        {
            var resources = Application.Current.Resources;
            string name = dark ? "Dark.xaml" : "Light.xaml";
            var palettes = resources.MergedDictionaries;
            if (!palettes[0].Source.OriginalString.EndsWith(name, StringComparison.OrdinalIgnoreCase))
                palettes[0] = new ResourceDictionary {
                    Source = new Uri("/KCS.UI;component/" + name, UriKind.Relative)
                };
            ((AdaptiveBrush)resources["AdaptiveText"]).Apply(dark);
            ((AdaptiveBrush)resources["AdaptiveFill"]).Apply(dark);
        }

        private void LoadTheme()
        {
            bool dark = false;
            try { dark = File.Exists(ThemeFile) && File.ReadAllText(ThemeFile).Trim() == "Dark"; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            ApplyTheme(dark);
            ThemeButton.IsChecked = dark;
        }

        private void ToggleTheme(object sender, RoutedEventArgs e)
        {
            bool dark = ThemeButton.IsChecked == true;
            ApplyTheme(dark);
            try { File.WriteAllText(ThemeFile, dark ? "Dark" : "Light"); }
            catch (IOException) { ThemeButton.ToolTip = "无法保存偏好，主题仅在本次运行中有效"; }
            catch (UnauthorizedAccessException) { ThemeButton.ToolTip = "目录不可写，主题仅在本次运行中有效"; }
        }
    }
}
