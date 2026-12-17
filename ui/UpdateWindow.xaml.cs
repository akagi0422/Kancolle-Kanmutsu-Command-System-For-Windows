using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace Kcs
{
    public partial class UpdateWindow : Window
    {
        private readonly RosterUpdate update;
        private readonly Action commit;

        internal bool Maintain { get; private set; }

        internal UpdateWindow(RosterUpdate update, Roster current, System.Collections.Generic.List<string> pending, Action commit)
        {
            InitializeComponent();
            this.update = update;
            this.commit = commit;
            PendingBar.Visibility = pending.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            PendingText.Text = "有 " + pending.Count + " 种形态适性待确认　" + String.Join("、", pending.Take(3));
            PendingText.ToolTip = String.Join("、", pending.Take(20)) + (pending.Count > 20 ? " 等" : "");
            AfterUpdate.ItemsSource = new[] { "稍后处理", "更新后立即维护" };
            AfterUpdate.SelectedIndex = 0;
            Width = Math.Min(Width, SystemParameters.WorkArea.Width);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            var source = update.Incoming;
            Files.Text = "导入  " + Path.GetFileName(source.FilePath) + "   →   更新  " + Path.GetFileName(current.FilePath);
            Files.ToolTip = source.FilePath + "\n→ " + current.FilePath;
            Totals.Text = "当前 " + current.Ships.Count + " 艘   →   更新后 " + source.Ships.Count + " 艘";
            var planned = current.Ships.Where(s => s.Sea != 0).ToDictionary(s => s.Id, s => s.Sea);
            int inherited = source.Ships.Count(s => s.Sea == 0 && planned.ContainsKey(s.Id));
            string encoding = current.EncodingLabel == source.EncodingLabel ? "编码保持 " + source.EncodingLabel :
                "编码 " + current.EncodingLabel + " → " + source.EncodingLabel;
            Guide.Text = (update.Matched == 0 ? "没有相同的舰 ID。请核对是否导出了同一个账号的完整名单。" :
                "匹配 " + update.Matched + " 艘  ·  自动沿用 " + inherited + " 艘预分配") + "  ·  " + encoding;
            AllChanges.Content = "全部变更  " + update.Rows.Count;
            Conflicts.Content = "贴条冲突  " + update.Conflicts;
            Changed.Content = "更新  " + update.Changed;
            Added.Content = "新增  " + update.Added;
            Missing.Content = "消失  " + update.Missing;
            Bulk.Visibility = update.Conflicts == 0 ? Visibility.Collapsed : Visibility.Visible;
            AllChanges.IsChecked = true;
            bool missing = update.Missing != 0;
            Acknowledge.Visibility = missing ? Visibility.Visible : Visibility.Collapsed;
            Acknowledge.Content = "已核对，允许从当前名单移出消失的 " + update.Missing + " 艘舰娘";
            ApplyButton.IsEnabled = !missing;
            Footnote.Text = missing ? "消失舰娘的预分配与标记按 ID 保留。可在历史记录中撤销本次更新。" :
                "只更新当前名单，原始导出文件保持不变。本次更新可撤销。";
        }

        private void Filter(object sender, RoutedEventArgs e)
        {
            if (update == null) return;
            var visible = update.Rows.Where(r => sender == AllChanges || (sender == Conflicts && r.Conflict) ||
                (sender == Changed && r.Changed) || (sender == Added && r.New) || (sender == Missing && r.Missing)).ToList();
            Changes.ItemsSource = visible;
            Empty.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Empty.Text = sender == AllChanges ? "舰娘属性和贴条均无变化。确认后将同步 POI 的文件格式和顺序。" : "此类没有变更";
            if (visible.Count > 0) Changes.ScrollIntoView(visible[0]);
        }

        private void ChooseAll(object sender, RoutedEventArgs e)
        {
            foreach (var row in update.Rows.Where(r => r.Conflict)) row.Choice = sender == AllPoi ? 1 : 0;
        }

        private void Consent(object sender, RoutedEventArgs e)
        {
            ApplyButton.IsEnabled = Acknowledge.IsChecked == true;
        }

        private void Apply(object sender, RoutedEventArgs e)
        {
            if (update.Missing != 0 && Acknowledge.IsChecked != true) return;
            try { commit(); Maintain = AfterUpdate.SelectedIndex == 1; Close(); }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "未能更新名单", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void Cancel(object sender, RoutedEventArgs e) { Close(); }
        private void Keys(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); }
    }
}
