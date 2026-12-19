using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using Microsoft.Win32;

namespace Kcs
{
    public partial class MainWindow
    {
        private FleetHistory history;

        private string ShipSummary(IEnumerable<int> ids)
        {
            var selected = new HashSet<int>(ids);
            var ships = roster.Ships.Where(s => selected.Contains(s.Id)).Select(s => s.Name + " #" + s.Id);
            return selected.Count + " 艘  ·  " + String.Join("、", ships.Take(12)) + (selected.Count > 12 ? " 等" : "");
        }

        private void SaveSettings(EventPlan next)
        {
            var state = new FleetSnapshot(roster.Data, next.SerializeUnlessUnchanged(plan));
            int colors = Enumerable.Range(1, next.Labels.Count).Count(i => next.ColorFor(i) != plan.ColorFor(i));
            string detail = next.Name + "  ·  " + next.Labels.Count + " 个贴条" +
                (colors == 0 ? "" : "  ·  修改 " + colors + " 个颜色");
            if (history.Record(EditKind.Settings, "修改活动设置", detail, state))
                ApplyHistory(false);
        }

        private void ApplyHistory(bool full)
        {
            roster = history.LiveRoster;
            plan = history.LivePlan;
            if (full) BindRoster();
            else Rebuild(Destination.SelectedIndex, true);
        }

        private void MoveHistory(bool redo)
        {
            try
            {
                var entry = redo ? history.Next : history.Previous;
                if (entry == null) { Status.Text = redo ? "没有可重做的操作" : "没有可撤销的操作"; return; }
                if (HistoryWindow.TryMove(this, history, redo))
                {
                    ApplyHistory(HistoryWindow.ReplacesRoster(entry));
                    Status.Text = (redo ? "已重做 " : "已撤销 ") + entry.Name;
                }
            }
            catch (Exception ex) { this.Warn(redo ? "无法重做" : "无法撤销", ex.Message); }
        }

        private HistoryWindow CreateHistoryWindow(Func<string, string, bool> confirm)
        {
            return new HistoryWindow(history, (full, message) => {
                ApplyHistory(full);
                Status.Text = message;
            }, confirm);
        }

        private void ShowHistory(object sender, RoutedEventArgs e)
        {
            CreateHistoryWindow(null).ShowFor(this);
        }

        private UpdateWindow CreateUpdateWindow(string path)
        {
            var update = new RosterUpdate(roster, plan, Roster.Load(path));
            var pending = update.Incoming.Ships.GroupBy(FormRule.KeyOf).Select(g => g.First())
                .Where(s => database.Current.Effective(new FormRule(s.Name, s.Type)).Incomplete)
                .Select(s => s.Name + "（" + s.Type + "）").ToList();
            return new UpdateWindow(update, roster, pending, () => {
                Dictionary<int, int> follow;
                var result = update.Result(out follow);
                result = TrainingFleet.Reconcile(result, update.Incoming, plan, database.Current);
                int usePoi = update.Rows.Count(r => r.Conflict && r.Choice == 1);
                string detail = update.Summary + (update.Conflicts == 0 ? "" : "，其中采用 POI " + usePoi + " 艘");
                if (history.Record(EditKind.Import, "POI 增量更新", detail, result, follow))
                {
                    ApplyHistory(true);
                    Status.Text = "更新完成  ·  新增 " + update.Added + " 艘，消失 " + update.Missing + " 艘";
                }
                else Status.Text = "当前名单已是最新";
            });
        }

        private void ChooseUpdate(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Title = "选择另存的 POI 导出名单，预览增量更新",
                Filter = RosterFilter, InitialDirectory = Path.GetDirectoryName(roster.FilePath) };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var preview = CreateUpdateWindow(dialog.FileName);
                preview.ShowFor(this);
                if (preview.Maintain) OpenAbilities(true);
            }
            catch (Exception ex) { this.Warn("无法预览 POI 更新", ex.Message); }
        }
    }
}
