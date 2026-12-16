using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Kcs
{
    public partial class StrengthWindow : Window
    {
        internal event Action<StrengthLine, string> Inspect;

        internal StrengthWindow()
        {
            InitializeComponent();
            Width = Math.Min(Width, SystemParameters.WorkArea.Width);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            TypeHeading.Margin = new Thickness(0, 0, SystemParameters.VerticalScrollBarWidth, 0);
        }

        private void ViewShips(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            var line = (StrengthLine)button.DataContext;
            if (Inspect != null) Inspect(line, (string)button.Tag);
            Close();
        }

        private void Back(object sender, RoutedEventArgs e) { Close(); }

        private void Escape(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) Close();
        }
    }
}
