using System;
using System.Windows;

namespace Kcs
{
    internal static class WindowActions
    {
        internal static void FitWorkArea(this Window window, bool heightOnly = false)
        {
            var bounds = SystemParameters.WorkArea;
            if (!heightOnly) window.Width = Math.Min(window.Width, bounds.Width);
            window.Height = Math.Min(window.Height, bounds.Height);
        }

        internal static bool? ShowFor(this Window dialog, Window owner)
        {
            dialog.Owner = owner;
            return dialog.ShowDialog();
        }

        internal static bool Confirm(this Window owner, string title, string text)
        {
            return MessageBox.Show(owner, text, title, MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        internal static void Warn(this Window owner, string title, string message)
        {
            MessageBox.Show(owner, message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
