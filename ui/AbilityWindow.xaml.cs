using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace Kcs
{
    public partial class AbilityWindow : Window
    {
        private readonly AbilityStore store;
        private readonly Action<string> changed;
        private readonly ILookup<string, Ship> ships;
        private List<FormRow> records;
        private bool loading;

        internal AbilityWindow(AbilityStore store, IList<Ship> roster, bool pendingOnly, Action<string> changed)
        {
            InitializeComponent();
            this.store = store;
            this.changed = changed;
            ships = roster.ToLookup(FormRule.KeyOf);
            Width = Math.Min(Width, SystemParameters.WorkArea.Width);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            Refresh(pendingOnly ? 3 : 0);
            Notice.Text = "相同舰种和改装名共享适性。灰色未知项可在编辑时逐项确认。";
        }

        private void Refresh(int scope)
        {
            loading = true;
            var rules = store.Current;
            Version.Text = rules.Caption;
            Version.ToolTip = rules.Caption + "\n" + (rules.Game.Ships.Count == 0 ? "内置资料" :
                "Start2 · " + rules.Game.Ships.Count + " 条舰娘记录") + "\n" + store.FilePath;
            Versions.IsEnabled = store.Previous.Count > 0;
            var all = rules.Catalog();
            foreach (var item in rules.Custom.Values)
                if (!all.ContainsKey(item.Key)) all.Add(item.Key, item);
            foreach (var group in ships)
            {
                var s = group.First();
                if (!all.ContainsKey(group.Key)) all.Add(group.Key, new FormRule(s.Name, s.Type, kana: s.Kana));
            }
            records = all.Values.Select(f => new FormRow(f, ships[f.Key].Count(), rules))
                .OrderBy(r => ShipCategory.Rank(r.Form.Type)).ThenBy(r => r.Form.Name).ToList();
            Scope.ItemsSource = new[] { "全部形态  " + records.Count, "当前名单  " + records.Count(r => r.Count > 0),
                "仅自定义  " + rules.Custom.Count, "名单待确认  " + records.Count(r => r.Form.Incomplete && r.Count > 0) };
            Scope.SelectedIndex = scope;
            SetFields(rules);
            loading = false;
            UpdateList();
        }

        private void SetFields(AbilityRules rules)
        {
            Escort.Text = rules.Escort.ToString();
            Other.Text = rules.Other.ToString();
            Luck.Text = rules.Luck.ToString();
            ThresholdChanged(null, null);
        }

        private void ThresholdChanged(object sender, TextChangedEventArgs e)
        {
            if (store == null) return;
            var r = store.Current;
            ApplyThresholds.IsEnabled = Escort.Text != r.Escort.ToString() || Other.Text != r.Other.ToString() ||
                Luck.Text != r.Luck.ToString();
        }

        private void DefaultThresholds(object sender, RoutedEventArgs e) { SetFields(new AbilityRules()); }

        private void SaveThresholds(object sender, RoutedEventArgs e)
        {
            int escort, other, luck;
            try
            {
                if (!Int32.TryParse(Escort.Text, out escort) || !Int32.TryParse(Other.Text, out other) ||
                    !Int32.TryParse(Luck.Text, out luck)) throw new InvalidDataException("请填写三个 0 到 999 之间的整数。");
                var next = store.Current.Copy();
                next.SetThresholds(escort, other, luck);
                if (store.Save(next, "修改全局阈值")) OnSaved("全局阈值已更新");
                else SetFields(store.Current);
            }
            catch (Exception ex) { Error(ex); }
        }

        private void Filter(object sender, RoutedEventArgs e)
        {
            if (records != null && !loading) UpdateList();
        }

        private void UpdateList()
        {
            var query = new PinyinQuery(Query.Text.Trim());
            Hint.Visibility = query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Clear.Visibility = query.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            int index = Scope.SelectedIndex;
            var rows = records.Where(r => (index == 0 || (index == 1 && r.Count > 0) || (index == 2 && r.Custom) ||
                (index == 3 && r.Count > 0 && r.Form.Incomplete)) && r.Form.Matches(query)).ToList();
            Forms.ItemsSource = rows;
            Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Total.Text = query.Text.Length == 0 ? "" : "匹配 " + rows.Count + " 种";
            if (rows.Count > 0) Forms.ScrollIntoView(rows[0]);
        }

        private void ClearQuery(object sender, RoutedEventArgs e) { Query.Clear(); Query.Focus(); }

        private void OnSaved(string message)
        {
            string key = Forms.SelectedItem == null ? null : ((FormRow)Forms.SelectedItem).Form.Key;
            Refresh(Scope.SelectedIndex);
            FocusForm(key);
            changed(message);
            Notice.Text = message + "。已同步筛选、剩余战力和 Excel 导出。";
        }

        private void FocusForm(string key)
        {
            var item = Forms.Items.Cast<FormRow>().FirstOrDefault(r => r.Form.Key == key);
            if (item == null) return;
            Forms.SelectedItem = item;
            Forms.ScrollIntoView(item);
        }

        private bool LeaveThresholds()
        {
            if (!ApplyThresholds.IsEnabled) return true;
            if (MessageBox.Show(this, "全局阈值尚未应用。要放弃此处未保存的数字吗？", "适性管理",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
            SetFields(store.Current);
            return true;
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (store != null && !LeaveThresholds()) e.Cancel = true;
            base.OnClosing(e);
        }

        private AbilityEditWindow CreateEditor(FormRule form)
        {
            return new AbilityEditWindow(store, form, OnSaved);
        }

        private void OpenEditor(FormRow row)
        {
            if (!LeaveThresholds()) return;
            if (row != null) Forms.SelectedItem = row;
            var editor = CreateEditor(row == null ? null : row.Form);
            editor.Owner = this;
            editor.ShowDialog();
            if (editor.SavedKey != null && row == null)
            {
                Scope.SelectedIndex = 2;
                Query.Clear();
                FocusForm(editor.SavedKey);
            }
        }

        private void Edit(object sender, RoutedEventArgs e) { OpenEditor((FormRow)((Button)sender).DataContext); }
        private void CreateForm(object sender, RoutedEventArgs e) { OpenEditor(null); }
        private void ListKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Forms.SelectedItem != null)
            {
                e.Handled = true;
                OpenEditor((FormRow)Forms.SelectedItem);
            }
        }

        private void DoubleClick(object sender, MouseButtonEventArgs e)
        {
            var element = e.OriginalSource as FrameworkElement;
            var row = element == null ? null : element.DataContext as FormRow;
            if (row != null) OpenEditor(row);
        }

        private AbilityReviewWindow CreateReview(string file)
        {
            return new AbilityReviewWindow(store, file == null ? null : store.ReadImport(file),
                Path.GetFileName(file), OnSaved);
        }

        private void CheckOnline(object sender, RoutedEventArgs e)
        {
            if (LeaveThresholds()) CheckGame(null);
        }

        private void ImportStart2(object sender, RoutedEventArgs e)
        {
            if (!LeaveThresholds()) return;
            var dialog = new OpenFileDialog { Title = "选择完整的 Start2.json 并预览差异",
                Filter = "Start2 数据 (*.json)|*.json|所有文件 (*.*)|*.*" };
            if (dialog.ShowDialog(this) == true) CheckGame(dialog.FileName);
        }

        private GameUpdate PrepareGame(string file)
        {
            return new GameUpdate(store.Current, Start2Reader.Load(file));
        }

        private AbilityReviewWindow ReviewGame(GameUpdate update, string file)
        {
            return new AbilityReviewWindow(store, null, Path.GetFileName(file), OnSaved, update);
        }

        private void CheckGame(string file)
        {
            if (!Body.IsEnabled) return;
            Body.IsEnabled = false;
            Busy.Visibility = Visibility.Visible;
            Notice.Text = file == null ? "正在从 KCWiki 获取 Start2 数据，请稍候…" : "正在读取本地 Start2 数据…";
            var worker = new BackgroundWorker();
            worker.DoWork += (s, e) => e.Result = PrepareGame(file);
            worker.RunWorkerCompleted += (s, e) => {
                worker.Dispose();
                if (!IsLoaded) return;
                Body.IsEnabled = true;
                Busy.Visibility = Visibility.Collapsed;
                if (e.Error != null)
                {
                    Notice.Text = "检查失败，适性库保持不变。";
                    string help = file == null ? "无法完成在线检查。可稍后重试或导入本地 Start2.json。" : "无法导入 Start2 文件。";
                    MessageBox.Show(this, help + "\n\n" + e.Error.Message, "游戏资料未更新",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                var update = (GameUpdate)e.Result;
                Notice.Text = DateTime.Now.ToString("HH:mm") + (file == null ? "  已检查 KCWiki" : "  已读取本地 Start2") +
                    (update.Changes.Count == 0 ? "，游戏资料没有变化。" : "，尚未应用变更。");
                var review = ReviewGame(update, file);
                review.Owner = this;
                review.ShowDialog();
            };
            worker.RunWorkerAsync();
        }

        private void ReviewVersions(object sender, RoutedEventArgs e)
        {
            if (!LeaveThresholds()) return;
            var review = CreateReview(null);
            review.Owner = this;
            review.ShowDialog();
        }

        private void ImportFile(object sender, RoutedEventArgs e)
        {
            if (!LeaveThresholds()) return;
            var dialog = new OpenFileDialog { Title = "导入适性数据库并预览差异", Filter = "KCS 适性库 (*.xml)|*.xml" };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var review = CreateReview(dialog.FileName);
                review.Owner = this;
                review.ShowDialog();
            }
            catch (Exception ex) { Error(ex); }
        }

        private void ExportFile(object sender, RoutedEventArgs e)
        {
            if (!LeaveThresholds()) return;
            var dialog = new SaveFileDialog { Title = "导出适性库（可在保存类型中选择范围）",
                Filter = "自定义规则和全局阈值 (*.xml)|*.xml|完整适性库和全局阈值 (*.xml)|*.xml",
                FileName = "KCS-适性库-v" + store.Current.Version + ".xml", DefaultExt = ".xml", OverwritePrompt = true };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                store.Export(dialog.FileName, dialog.FilterIndex == 2);
                Notice.Text = "已导出 " + Path.GetFileName(dialog.FileName) + "，不含名单、备注和版本记录。";
            }
            catch (Exception ex) { Error(ex); }
        }

        private void Error(Exception ex)
        {
            MessageBox.Show(this, ex.Message, "适性管理", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
