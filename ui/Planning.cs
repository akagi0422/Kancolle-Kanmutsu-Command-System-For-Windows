using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Kcs
{
    public partial class MainWindow
    {
        private StrengthWindow strength;

        private void ToggleFavorite(object sender, RoutedEventArgs e)
        {
            var row = (FleetRow)((Button)sender).DataContext;
            SaveMarks(new[] { row.Ship.Id }, !row.Mark.Favorite, null, null);
        }

        private void ToggleReserve(object sender, RoutedEventArgs e)
        {
            var row = (FleetRow)((Button)sender).DataContext;
            SaveMarks(new[] { row.Ship.Id }, null, !row.Mark.Reserved, null);
        }

        private void EditMarks(object sender, RoutedEventArgs e)
        {
            var row = ((Button)sender).DataContext as FleetRow;
            var targets = row == null ? Fleet.SelectedItems.Cast<FleetRow>().ToList() : new List<FleetRow> { row };
            ShowMarkEditor(targets);
        }

        private void ShowMarkEditor(IList<FleetRow> targets)
        {
            if (targets.Count == 0) return;
            var editor = CreateMarkEditor(targets);
            editor.Owner = this;
            editor.ShowDialog();
        }

        private MarkWindow CreateMarkEditor(IList<FleetRow> targets)
        {
            var ids = targets.Select(r => r.Ship.Id).ToArray();
            return new MarkWindow(targets, (fav, reserved, note) => SaveMarks(ids, fav, reserved, note));
        }

        private bool SaveMarks(int[] ids, bool? favorite, bool? reserved, string note)
        {
            if (history == null) return false;
            var next = plan.WithMarks(ids, favorite, reserved, note);
            var selected = new HashSet<int>(Fleet.SelectedItems.Cast<FleetRow>().Select(r => r.Ship.Id));
            try
            {
                var changes = new List<string>();
                if (ids.Any(id => next.MarkFor(id).Favorite != plan.MarkFor(id).Favorite))
                    changes.Add(favorite == true ? "收藏关键舰娘" : "取消收藏");
                if (ids.Any(id => next.MarkFor(id).Reserved != plan.MarkFor(id).Reserved))
                    changes.Add(reserved == true ? "保留至后段" : "解除保留");
                if (ids.Any(id => next.MarkFor(id).Note != plan.MarkFor(id).Note))
                    changes.Add(String.IsNullOrWhiteSpace(note) ? "清除备注" : "编辑备注");
                if (changes.Count == 0) return true;
                history.Record(EditKind.Marks, String.Join("、", changes), ShipSummary(ids),
                    new FleetSnapshot(roster.Data, next.Serialize()));
                ApplyHistory(false);
            }
            catch (Exception ex) { Error("未能保存舰娘标记", ex); return false; }

            // A mark or a note can make a ship leave the current search result.
            foreach (FleetRow row in Fleet.Items)
                if (selected.Contains(row.Ship.Id)) Fleet.SelectedItems.Add(row);
            Status.Text = "已保存 " + ids.Length + " 艘舰娘的标记";
            return true;
        }

        private string AssignmentWarning(List<Ship> ships, int id)
        {
            int moving = ships.Count(s => s.Sea > 0);
            var held = ships.Where(s => plan.MarkFor(s.Id).Reserved).ToList();
            if (moving == 0 && held.Count == 0) return null;
            string message = "将 " + ships.Count + " 艘舰娘分配到「" + plan.Labels[id - 1] + "」？";
            if (held.Count > 0)
            {
                message += "\n\n其中 " + held.Count + " 艘已标记为「保留至后段」";
                foreach (var ship in held.Take(6))
                    message += "\n  " + ship.Name + "   Lv." + ship.Level + "   #" + ship.Id;
                if (held.Count > 6) message += "\n  另有 " + (held.Count - 6) + " 艘保留舰娘";
                message += "\n分配后仍保留这些标记。";
            }
            if (moving > 0) message += "\n\n" + moving + " 艘舰娘的原有贴条将被替换。";
            return message;
        }

        private void ShowStrength(object sender, RoutedEventArgs e)
        {
            var window = GetStrengthWindow();
            if (!window.IsVisible)
            {
                window.Owner = this;
                window.Show();
            }
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }

        private StrengthWindow GetStrengthWindow()
        {
            if (strength == null)
            {
                strength = new StrengthWindow();
                strength.Closed += (s, e) => strength = null;
                strength.Inspect += InspectGroup;
                RefreshStrength();
            }
            return strength;
        }

        private void RefreshStrength()
        {
            if (strength != null)
                strength.DataContext = new FleetStrength(rows, plan.Name);
        }

        private void InspectGroup(StrengthLine line, string slice)
        {
            rebuilding = true;
            ResetFilters();
            scope = slice == "Total" ? All : slice == "Assigned" ? Assigned : 0;
            Areas.UnselectAll();
            Scopes.SelectedIndex = scope == All ? 0 : scope == Assigned ? 1 : 2;
            if (slice == "Reserved") MarkFilter.SelectedItem = capabilities.Reserved;
            if (slice == "Available") MarkFilter.SelectedItem = capabilities.Unreserved;
            switch (line.Kind)
            {
                case GroupKind.Landing: LandingFilter.SelectedItem = capabilities.AnyLanding; break;
                case GroupKind.Asw: AswFilter.IsChecked = true; break;
                case GroupKind.Luck: LuckFilter.IsChecked = true; break;
                case GroupKind.Transport: TransportFilter.SelectedItem = capabilities.AnyTransport; break;
                case GroupKind.Type: TypeFilter.SelectedItem = types.First(t => t.Name == line.Name); break;
            }
            rebuilding = false;
            RefreshList();
            if (IsVisible) Activate();
        }
    }
}
