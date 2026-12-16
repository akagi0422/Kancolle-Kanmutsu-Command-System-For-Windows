using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Kcs
{
    public partial class HistoryWindow : Window
    {
        private sealed class Row
        {
            public HistoryEntry Entry { get; set; }
            public bool Current { get; set; }
            public bool Pending { get; set; }
            public string Status { get { return Pending ? "待重做" : Current ? "当前" : "已应用"; } }
        }

        private readonly FleetHistory history;
        private readonly Action<bool, string> refresh;
        private readonly Func<string, string, bool> confirm;

        internal HistoryWindow(FleetHistory history, Action<bool, string> refresh, Func<string, string, bool> confirm = null)
        {
            InitializeComponent();
            this.history = history;
            this.refresh = refresh;
            this.confirm = confirm ?? ((title, text) => Ask(this, title, text));
            Width = Math.Min(Width, SystemParameters.WorkArea.Width);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            SourceFile.Text = Path.GetFileName(history.Path) + "  ·  按操作时间倒序排列";
            SourceFile.ToolTip = history.Path + HistoryStore.Suffix;
            CreateButton.IsEnabled = false;
            Display("历史与存档随名单保存在本机。点击垃圾桶可删除指定操作或存档。");
        }

        private void Display(string message)
        {
            UndoButton.IsEnabled = history.Previous != null;
            RedoButton.IsEnabled = history.Next != null;
            UndoButton.ToolTip = history.Previous == null ? null : history.Previous.Name;
            RedoButton.ToolTip = history.Next == null ? null : history.Next.Name;
            Count.Text = "已应用 " + history.Cursor + "  ·  待重做 " + (history.Steps.Count - history.Cursor);
            ArchiveCount.Text = history.Archives.Count + " 份";
            var rows = history.Steps.Select((entry, i) => new Row {
                Entry = entry, Current = i == history.Cursor - 1, Pending = i >= history.Cursor
            }).Reverse().ToList();
            Operations.ItemsSource = rows;
            Archives.ItemsSource = history.Archives.AsEnumerable().Reverse().ToList();
            if (rows.Count > 0) Operations.ScrollIntoView(rows.FirstOrDefault(r => r.Current) ?? rows.Last());
            NoHistory.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            NoArchives.Visibility = history.Archives.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Feedback.Text = message;
        }

        private static bool Ask(Window owner, string title, string text)
        {
            return MessageBox.Show(owner, text, title, MessageBoxButton.YesNo, MessageBoxImage.Warning,
                MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        internal static bool ReplacesRoster(HistoryEntry entry)
        {
            return entry.Kind == EditKind.Import || entry.Kind == EditKind.Restore || entry.Kind == EditKind.External;
        }

        internal static bool TryMove(Window owner, FleetHistory history, bool redo)
        {
            var entry = redo ? history.Next : history.Previous;
            if (entry == null) return false;
            if (entry.Kind == EditKind.External && !Ask(owner, redo ? "重做外部更改" : "撤销外部更改",
                "该操作会替换完整名单和活动配置，包含在其他程序中修改的内容。确定继续？")) return false;
            return history.Move(redo);
        }

        private void Run(Action action)
        {
            try { action(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "无法更改历史记录", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void Move(bool redo)
        {
            Run(() => {
                var entry = redo ? history.Next : history.Previous;
                if (!TryMove(this, history, redo)) return;
                string message = (redo ? "已重做 " : "已撤销 ") + entry.Name;
                refresh(ReplacesRoster(entry), message);
                Display(message);
            });
        }

        private void Undo(object sender, RoutedEventArgs e) { Move(false); }
        private void Redo(object sender, RoutedEventArgs e) { Move(true); }
        private void Back(object sender, RoutedEventArgs e) { Close(); }

        private void NameChanged(object sender, TextChangedEventArgs e)
        {
            if (Placeholder == null) return;
            Placeholder.Visibility = ArchiveName.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            CreateButton.IsEnabled = !String.IsNullOrWhiteSpace(ArchiveName.Text);
        }

        private void Create(object sender, RoutedEventArgs e)
        {
            Run(() => {
                history.CreateArchive(ArchiveName.Text);
                ArchiveName.Clear();
                Display("活动存档已创建，可随时恢复。");
                Archives.ScrollIntoView(Archives.Items[0]);
                CreateButton.Focus();
            });
        }

        private void Restore(object sender, RoutedEventArgs e)
        {
            var archive = (HistoryEntry)((Button)sender).DataContext;
            if (!confirm("恢复活动存档", "恢复「" + archive.Name + "」？\n" + archive.When + "\n\n" +
                "将替换当前名单、贴条、活动设置、收藏和备注。本次恢复可以撤销。" +
                (history.Next == null ? "" : "\n现有待重做记录会被清除。"))) return;
            Run(() => {
                bool changed = history.Restore(archive);
                string message = changed ? "已恢复「" + archive.Name + "」" : "当前名单与此存档一致。";
                if (changed) refresh(true, message);
                Display(message);
            });
        }

        private void Delete(object sender, RoutedEventArgs e)
        {
            object item = ((Button)sender).DataContext;
            var row = item as Row;
            var entry = row == null ? (HistoryEntry)item : row.Entry;
            string warning = row == null ? "只删除该存档，当前名单与其他存档保持不变。" :
                row.Pending ? "从待重做记录里移除这一步。当前名单保持不变。" :
                "移除这一步对当前名单的影响，并按原顺序重新应用后续操作。后来的完整存档恢复或外部更改仍会覆盖之前的状态。";
            if (!confirm(row == null ? "删除活动存档" : "删除指定操作", "删除「" + entry.Name + "」？\n" +
                entry.When + "\n" + entry.Detail + "\n\n" + warning + "\n\n删除本身无法撤销。")) return;
            Run(() => {
                history.Delete(entry);
                string message = (row == null ? "已删除存档 " : "已删除操作 ") + entry.Name;
                if (row != null && !row.Pending) refresh(true, message);
                Display(message);
            });
        }

        private void Keys(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) Close();
            else if (ArchiveName.IsKeyboardFocused)
            {
                if (e.Key == Key.Enter && CreateButton.IsEnabled) Create(sender, e);
                else return;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Control && (e.Key == Key.Z || e.Key == Key.Y)) Move(e.Key == Key.Y);
            else return;
            e.Handled = true;
        }
    }
}
