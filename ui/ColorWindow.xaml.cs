using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Kcs
{
    public partial class ColorWindow : Window
    {
        private readonly int id;
        internal string Result { get; private set; }

        internal ColorWindow(int id, string name, string current)
        {
            InitializeComponent();
            this.id = id;
            Label.Text = id.ToString("D2") + "   " + (string.IsNullOrWhiteSpace(name) ? EventPlan.DefaultLabel(id) : name.Trim());
            string[] colors = {
                "#CB3341", "#E64D7A", "#C14F9E", "#8B52BD", "#5252B8", "#2B75CE", "#139AB3", "#159C7C",
                "#EE7252", "#EF963F", "#F1CD45", "#ACCF46", "#5FB765", "#64D8BE", "#78C9F4", "#9A92EB",
                "#FFB1B7", "#FFD097", "#FFF0A6", "#B5E8A9", "#FFFFFF", "#A6B2C1", "#526580", "#202834"
            };
            foreach (string color in colors)
            {
                var button = new Button {
                    Tag = color, ToolTip = color, Background = BrushFor(color),
                    Foreground = BrushFor(TagColors.TextFor(color)), BorderBrush = BrushFor("#668090A8"),
                    Height = 32, Margin = new Thickness(3), Padding = new Thickness(0), FontWeight = FontWeights.Bold
                };
                AutomationProperties.SetName(button, color);
                button.Click += Choose;
                Swatches.Children.Add(button);
            }
            HexBox.Text = current;
            HexBox.SelectAll();
        }

        private static Brush BrushFor(string color)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        }

        private void Choose(object sender, RoutedEventArgs e) { HexBox.Text = (string)((Button)sender).Tag; }
        private void ResetColor(object sender, RoutedEventArgs e) { HexBox.Text = TagColors.Default(id); }

        private void PreviewColor(object sender, TextChangedEventArgs e)
        {
            Result = TagColors.Normalize(HexBox.Text);
            AcceptButton.IsEnabled = Result != null;
            Hint.SetResourceReference(TextBlock.ForegroundProperty, Result == null ? "Rose" : "Muted");
            foreach (var button in Swatches.Children.Cast<Button>())
                button.Content = Result == (string)button.Tag ? "✓" : "";
            if (Result == null) return;
            Sample.Background = BrushFor(Result);
            Label.Foreground = BrushFor(TagColors.TextFor(Result));
        }

        private void Accept(object sender, RoutedEventArgs e) { DialogResult = true; }
    }
}
