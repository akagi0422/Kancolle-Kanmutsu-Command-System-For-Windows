using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Kcs
{
    public partial class AbilityReviewWindow : Window
    {
        private readonly AbilityStore store;
        private readonly AbilityRules incoming;
        private readonly GameUpdate game;
        private readonly string file;
        private readonly Action<string> changed;
        private readonly int conflicts;
        private AbilityRules candidate;
        private AbilityRules selectedVersion;
        private bool hasChanges, needsConfirmation;

        internal AbilityReviewWindow(AbilityStore store, AbilityRules incoming, string file, Action<string> changed,
            GameUpdate game = null)
        {
            InitializeComponent();
            this.store = store;
            this.incoming = incoming;
            this.game = game;
            this.file = file;
            this.changed = changed;
            this.FitWorkArea();
            bool import = incoming != null;
            Heading.Text = Title = game != null ? "游戏资料更新预览" : import ? "导入适性库" : "适性库版本记录";
            ApplyButton.Content = game != null ? "应用更新" : import ? "确认导入" : "恢复此版本";
            ImportPanel.Visibility = import ? Visibility.Visible : Visibility.Collapsed;
            HistoryPanel.Visibility = import || game != null ? Visibility.Collapsed : Visibility.Visible;
            if (game != null)
            {
                GamePanel.Visibility = Visibility.Visible;
                Source.Text = (file == null ? "KCWiki  ·  " + Start2Reader.Endpoint : "本地文件  ·  " + file) +
                    "    /    " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "    /    当前 v" + store.Current.Version;
                BeforeHeader.Text = "当前值";
                AfterHeader.Text = "Start2 值";
                conflicts = game.Conflicts;
                Policy.ItemsSource = new[] { "保留全部自定义（推荐）", "覆盖冲突项并跟随游戏" };
                Policy.IsEnabled = conflicts > 0;
                ShowOnly.ItemsSource = new[] { "全部差异", "仅自定义冲突", "仅新增形态", "仅适性变化", "仅本次缺失",
                    "新舰娘", "改装路线及等级", "改装资源", "舰种与属性" };
                ShowOnly.SelectedIndex = 0;
                Policy.SelectedIndex = 0;
            }
            else if (import)
            {
                Source.Text = file + "    " + incoming.Caption;
                conflicts = incoming.Custom.Values.Sum(rule => {
                    var prior = store.Current.Patch(rule.Key);
                    return prior == null ? 0 : rule.Values.Where((v, i) =>
                        v.HasValue && prior.Values[i].HasValue && v != prior.Values[i]).Count();
                });
                Strategy.ItemsSource = new[] { "保留本地自定义", "采用导入值" };
                Strategy.SelectedIndex = 0;
            }
            else
            {
                Source.Text = "当前版本    " + store.Current.Caption;
                Versions.ItemsSource = store.Previous;
                Versions.SelectedIndex = 0;
            }
            Source.ToolTip = Source.Text;
        }

        private void Preview(object sender, RoutedEventArgs e)
        {
            if (store == null) return;
            if (game != null)
            {
                bool replace = Policy.SelectedIndex == 1;
                candidate = replace ? game.Replace : game.Keep;
                hasChanges = game.Changes.Count != 0 || (replace && conflicts != 0);
                Guide.Text = "读取 " + game.Received + " 条舰娘记录，新增形态 " + game.Changes.Count(c => c.Kind == "新增" || c.Kind == "新形态") +
                    " 种，适性变化 " + game.Changes.Count(c => c.Kind == "适性") + " 种，自定义冲突 " + conflicts + " 项。" +
                    (game.Retained == 0 ? "" : "缺少的 " + game.Retained + " 条记录沿用上次资料。") +
                    (game.Migrated == 0 ? "" : "按编号保留 " + game.Migrated + " 种更名形态的规则。") +
                    "\n" + (candidate.Game.Training == null ? "缺少培养资料，请导入完整 Start2。" :
                    game.Original.Game.Training == null ? "首次安装舰队培养资料。" :
                    "新舰娘 " + game.Changes.Count(c => c.Kind == "新舰") + " 名，改装与资源变化 " +
                    game.Changes.Count(c => c.Kind == "改装" || c.Kind == "资源") + " 项。") + "POI 名单保持不变。";
                Summary.Text = replace ? "将清除冲突项的自定义设置，后续随游戏更新。" :
                    (game.Changes.Count == 0 ? "游戏资料没有变化。" : "更新前自动保留当前版本。") + "全部自定义规则继续生效。";
                ApplyButton.Content = replace ? "更新并覆盖" : "应用更新";
                FilterChanges(null, null);
            }
            else
            {
                if (incoming != null)
                {
                    candidate = store.Current.Merge(incoming, Strategy.SelectedIndex == 0, IncludeThresholds.IsChecked == true);
                    Guide.Text = "文件含 " + incoming.Custom.Count + " 种形态，" + conflicts +
                        " 项自定义值冲突。未提供的项目沿用本地值。\n文件阈值　" + incoming.Thresholds;
                }
                else PreviewVersion();
                if (candidate == null) { ApplyButton.IsEnabled = false; return; }
                var changes = store.Current.ChangesTo(candidate).ToList();
                Display(changes);
                hasChanges = changes.Count != 0;
                Summary.Text = "共 " + changes.Count + " 条变更。自动保留最近 10 个历史版本。";
            }

            int overwritten = game != null && Policy.SelectedIndex == 1 ? conflicts : store.Current.OverwrittenBy(candidate);
            needsConfirmation = overwritten != 0;
            Warning.Text = "警告　即将覆盖或清除 " + overwritten + " 项已有自定义规则。";
            Danger.Visibility = needsConfirmation ? Visibility.Visible : Visibility.Collapsed;
            Confirmation.Clear();
            ConfirmChanged(null, null);
        }

        private void PreviewVersion()
        {
            var prior = Versions.SelectedItem as AbilityRules;
            candidate = prior;
            if (prior == null) return;
            var current = store.Current;
            if (selectedVersion != prior)
            {
                selectedVersion = prior;
                RestoreRules.IsChecked = false;
                bool gameChanged = current.Game != prior.Game && GameUpdate.Compare(current.Game, prior.Game).Any();
                bool customChanged = current.Thresholds != prior.Thresholds ||
                    current.OverwrittenBy(prior) != 0 || prior.OverwrittenBy(current) != 0;
                RestoreRules.Visibility = gameChanged && customChanged ? Visibility.Visible : Visibility.Collapsed;
            }
            if (RestoreRules.Visibility == Visibility.Visible && RestoreRules.IsChecked != true)
            {
                candidate = current.Copy();
                candidate.Game = prior.Game;
                Guide.Text = "仅回滚游戏资料，保留当前自定义适性和阈值。勾选上方选项可恢复完整版本。";
                ApplyButton.Content = "仅回滚资料";
            }
            else
            {
                Guide.Text = "恢复该版本的游戏资料、自定义适性和阈值，并生成新版本。贴条、星标、保留和备注保持不变。";
                ApplyButton.Content = "恢复此版本";
            }
        }

        private void FilterChanges(object sender, RoutedEventArgs e)
        {
            if (game == null) return;
            int index = ShowOnly.SelectedIndex;
            IEnumerable<AbilityChange> rows = game.Protected.Concat(game.Changes).Concat(game.Missing);
            if (index > 0)
            {
                string kind = new[] { "", "冲突", "新增", "适性", "沿用", "新舰", "改装", "资源", "舰种" }[index];
                rows = rows.Where(c => c.Kind == kind || (index == 8 && c.Kind == "属性") ||
                    (index == 2 && c.Kind == "新形态"));
            }
            Empty.Text = index > 0 ? "此类别没有差异" : "游戏资料已一致，无需更新";
            Display(rows.ToList());
        }

        private void Display(List<AbilityChange> rows)
        {
            Differences.ItemsSource = rows;
            Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (rows.Count != 0) Differences.ScrollIntoView(rows[0]);
        }

        private void ConfirmChanged(object sender, RoutedEventArgs e)
        {
            if (ApplyButton != null)
                ApplyButton.IsEnabled = hasChanges && (!needsConfirmation || Confirmation.Text == "确认覆盖");
        }

        private void Apply(object sender, RoutedEventArgs e)
        {
            if (!hasChanges || (needsConfirmation && Confirmation.Text != "确认覆盖")) return;
            try
            {
                if (game != null && game.Original != store.Current)
                    throw new InvalidOperationException("预览后适性库已发生变化，请重新检查。");
                string source = game != null ? (file == null ? "KCWiki 在线更新" : "本地导入 Start2") +
                        " · " + game.Received + " 条" + (needsConfirmation ? " · 覆盖冲突项" : "") :
                    incoming == null ? (candidate == selectedVersion ? "恢复 v" : "仅回滚游戏资料至 v") +
                        selectedVersion.Version : "导入 v" + incoming.Version + "  " + file;
                if (store.Save(candidate, source))
                    changed(game != null ? "已更新舰娘资料和装备适性" :
                        incoming == null ? "已恢复适性库版本" : "已导入适性规则");
                Close();
            }
            catch (Exception ex) { this.Warn("适性库未更新", ex.Message); }
        }
    }
}
