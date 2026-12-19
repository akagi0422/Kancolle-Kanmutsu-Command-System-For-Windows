using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Kcs
{
    public partial class MainWindow : Window
    {
        private const string RosterFilter = "POI 名单（UTF-8 或 GBK） (*.csv)|*.csv";
        private const int All = -1;
        private const int Assigned = -2;
        private Roster roster;
        private EventPlan plan;
        private List<FleetRow> rows;
        private List<ShipCategory> types;
        private List<int> speeds;
        private readonly CapabilityFilters capabilities = new CapabilityFilters();
        private int scope = All;
        private bool rebuilding;
        private string order = "Name";
        private bool descending;

        public MainWindow()
        {
            InitializeComponent();
            LoadTheme();
            SetColumnLayout(Width);
            Columns.Margin = new Thickness(0, 0, SystemParameters.VerticalScrollBarWidth, 0);
            LandingFilter.ItemsSource = capabilities.LandingOptions;
            MarkFilter.ItemsSource = capabilities.MarkOptions;
            TransportFilter.ItemsSource = capabilities.TransportOptions;
            AirFilter.ItemsSource = capabilities.AirOptions;
            AswFilter.DataContext = capabilities.Asw;
            LuckFilter.DataContext = capabilities.Luck;
            LandingFilter.SelectedIndex = TransportFilter.SelectedIndex = AirFilter.SelectedIndex = MarkFilter.SelectedIndex = 0;
            this.FitWorkArea();
            string directory = AppDomain.CurrentDomain.BaseDirectory;
            database = new AbilityStore(Path.Combine(directory, "KCS.Abilities.xml"));
            ReadAbilities();
            string path = Roster.FindDefault(directory);
            if (path != null) LoadFile(path);
        }

        private void ResizeLayout(object sender, SizeChangedEventArgs e)
        {
            if (e.WidthChanged) SetColumnLayout(e.NewSize.Width);
        }

        // Keep the four capability columns and assignments visible in compact windows.
        private void SetColumnLayout(double width)
        {
            bool narrow = width < 1160;
            bool compact = width < 1010;
            bool stacked = width < 1060;
            var classWidth = new GridLength(compact ? 42 : narrow ? 84 : 120);
            var dock = stacked ? Dock.Bottom : Dock.Right;
            if (classWidth.Equals(Resources["ClassWidth"]) && dock.Equals(Resources["MarkDock"])) return;
            Sidebar.Width = new GridLength(narrow ? 200 : 224);
            double side = narrow ? 12 : 24;
            Workspace.Margin = new Thickness(side, narrow ? 12 : 21, side, narrow ? 12 : 22);
            Resources["ClassWidth"] = classWidth;
            Resources["TypeVisibility"] = compact ? Visibility.Collapsed : Visibility.Visible;
            Resources["CodeVisibility"] = narrow && !compact ? Visibility.Collapsed : Visibility.Visible;
            Resources["SpeedVisibility"] = narrow ? Visibility.Collapsed : Visibility.Visible;
            Resources["MarkDock"] = dock;
            Resources["WideMarks"] = stacked ? Visibility.Collapsed : Visibility.Visible;
            Resources["NameWidth"] = new GridLength(stacked ? 1.8 : 2.85, GridUnitType.Star);
            Resources["NameMinimum"] = stacked ? 85.0 : 165.0;
            Resources["ToolIcons"] = narrow ? Visibility.Collapsed : Visibility.Visible;
            foreach (var button in Toolbar.Children.OfType<Button>())
                button.Padding = new Thickness(narrow ? 10 : 12, 0, narrow ? 10 : 12, 0);
            FileName.MaxWidth = compact ? 100 : narrow ? 150 : 176;
            TypeButton.Width = compact ? 121 : 155;
            SpeedFilter.Width = compact ? 100 : 116;
            Destination.Width = narrow ? 148 : 174;
        }

        // Let the header distribute the available space once. A long name in a recycled
        // row must not move the rest of that row's cells in a narrow window.
        private void AlignColumns(object sender, SizeChangedEventArgs e)
        {
            for (int i = 0; i < Columns.ColumnDefinitions.Count; i++)
            {
                string key = "FleetWidth" + i;
                var width = new GridLength(Columns.ColumnDefinitions[i].ActualWidth);
                if (!width.Equals(Fleet.Resources[key])) Fleet.Resources[key] = width;
            }
        }

        private void LoadFile(string path)
        {
            Roster next;
            try { next = Roster.Load(path); }
            catch (Exception ex) { this.Warn("无法打开舰娘名单", ex.Message); return; }

            int max = next.Ships.Max(s => s.Sea);
            roster = next;
            plan = EventPlan.Default(max);
            history = null;
            try
            {
                plan = EventPlan.Load(roster.FilePath, max);
                history = FleetHistory.Open(roster, plan);
            }
            catch (Exception ex)
            {
                this.Warn("无法读取活动配置或历史，当前名单只读", ex.Message);
            }
            BindRoster();
            if (history == null) Status.Text = "只读，请检查配置与历史";
            else if (history.Previous != null && history.Previous.Kind == EditKind.External)
                Status.Text = "检测到外部更改，请查看历史";
        }

        private void BindRoster()
        {
            scope = All;
            FileName.Text = Path.GetFileName(roster.FilePath);
            FileName.ToolTip = roster.FilePath + "\n" + roster.EncodingLabel;
            RosterEncoding.Text = roster.EncodingName;
            EncodingBadge.ToolTip = roster.EncodingLabel + "\n编辑贴条时保留原编码和 BOM 状态。";
            EncodingBadge.Visibility = Visibility.Visible;
            Status.Text = "自动保存已开启";
            SaveState.Visibility = Visibility.Visible;
            StrengthButton.IsEnabled = ExportButton.IsEnabled = ReloadButton.IsEnabled = true;
            HistoryButton.IsEnabled = UpdateButton.IsEnabled = EditButton.IsEnabled = history != null;
            Resources["EditingEnabled"] = history != null;
            Filters.IsEnabled = Destination.IsEnabled = true;
            rebuilding = true;
            types = roster.Ships.Select(s => s.Type).Distinct().OrderBy(ShipCategory.Rank).ThenBy(t => t)
                .Select(t => new ShipCategory(t)).ToList();
            TypeFilter.ItemsSource = types;
            speeds = roster.Ships.Select(s => s.Speed).Distinct().OrderBy(n => n).ToList();
            SpeedFilter.ItemsSource = new[] { "全部速力" }.Concat(speeds.Select(s => FleetRow.SpeedText(s) + "  " + s)).ToArray();
            LuckFilter.IsEnabled = roster.Ships.Any(s => s.Luck.HasValue);
            ResetFilters();
            UpdateSortHeaders();
            Rebuild(0);
        }

        // Rebuild the summaries and view from the same snapshot, including empty tags.
        private void Rebuild(int destination, bool keepPosition = false)
        {
            rebuilding = true;
            var counts = roster.Ships.ToLookup(s => s.Sea);
            int total = roster.Ships.Count;
            int free = counts[0].Count();
            var unassigned = new Area(0, "未分配", free, "\uECCA");
            var groups = new[] {
                new Area(All, "全部舰娘", total, "\uE80A"),
                new Area(Assigned, "已分配", total - free, "\uE73E"),
                unassigned
            };
            var areas = plan.Labels.Select((name, i) =>
                new Area(i + 1, name, counts[i + 1].Count(), color: plan.ColorFor(i + 1))).ToArray();
            // Reuse computed equipment and combat values across note, label and mark edits.
            var previous = rows;
            training = database.Current.Game.Training == null ? null : new TrainingFleet(roster, plan, database.Current);
            var confirmed = training == null ? new Dictionary<int,GameShip>() : training.Ships
                .Where(t => t.Form != null && (t.Candidates.Count > 1 || t.Form.Label != t.Form.Form.Name))
                .ToDictionary(t => t.Id, t => t.Form);
            rows = roster.Ships.Select((s, i) => new FleetRow(s, s.Sea == 0 ? unassigned : areas[s.Sea - 1],
                plan.MarkFor(s.Id), database.Current, previous != null && i < previous.Count ? previous[i] : null,
                confirmed.ContainsKey(s.Id) ? confirmed[s.Id] : null)).ToList();
            capabilities.Describe(database.Current);
            AswThresholds.Text = database.Current.AswHint;
            AswFilter.IsEnabled = rows.Any(r => r.Skills.AswKnown);
            if (!AswFilter.IsEnabled) AswFilter.IsChecked = false;
            ShowPending();

            ResetButton.IsEnabled = history != null && (total > free || plan.Absent.Count != 0);
            EventTitle.Text = plan.Name;
            EventTitle.ToolTip = plan.Name + "  ·  " + areas.Length + " 个贴条";
            Scopes.ItemsSource = groups;
            Areas.ItemsSource = areas;
            if (scope > areas.Length) scope = All;
            if (scope > 0)
            {
                Areas.SelectedIndex = scope - 1;
                Areas.ScrollIntoView(Areas.SelectedItem);
            }
            else Scopes.SelectedItem = groups.First(g => g.Id == scope);
            Destination.ItemsSource = new[] { new Area(0, "选择目标贴条", 0) }.Concat(areas).ToArray();
            Destination.SelectedIndex = destination >= 0 && destination <= areas.Length ? destination : 0;
            rebuilding = false;
            RefreshList(keepPosition);
            RefreshStrength();
        }

        private void Navigate(object sender, SelectionChangedEventArgs e)
        {
            if (rebuilding) return;
            var selected = ((ListBox)sender).SelectedItem as Area;
            if (selected == null) return;
            scope = selected.Id;
            if (sender == Scopes) Areas.UnselectAll();
            else Scopes.UnselectAll();
            RefreshList();
        }

        private void FilterChanged(object sender, RoutedEventArgs e)
        {
            if (roster == null || rebuilding) return;
            if (sender == AswFilter && AswFilter.IsChecked != true && AswBonus.Text != "0")
            {
                AswBonus.Text = "0"; // TextChanged refreshes the list.
                return;
            }
            RefreshList();
        }

        private HashSet<string> SelectedTypes()
        {
            var selectedTypes = new HashSet<string>(TypeFilter.SelectedItems.Cast<ShipCategory>().Select(t => t.Name));
            var selected = types.Where(t => selectedTypes.Contains(t.Name)).ToList();
            MultiHint.Visibility = selected.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            TypeSummary.Text = selected.Count == 0 ? "全部舰种" : selected.Count == 1 ? selected[0].Label :
                selected.Count == 2 && selected.All(t => t.Code != "—") ? String.Join(" + ", selected.Select(t => t.Code)) :
                "已选 " + selected.Count + " 种";
            TypeButton.ToolTip = selected.Count == 0 ? "可同时勾选多个舰种" : String.Join("、", selected.Select(t => t.Label));
            TypeSelection.Text = selected.Count == 0 ? "不限舰种" : "已选 " + selected.Count + " 种";
            return selectedTypes;
        }

        private List<FleetRow> FilterRows()
        {
            var selectedTypes = SelectedTypes();
            int speed = SpeedFilter.SelectedIndex - 1;
            var search = new PinyinQuery(Search.Text.Trim());
            ClearSearch.Visibility = Search.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            var selected = new[] {
                LandingFilter.SelectedItem as FilterChoice, TransportFilter.SelectedItem as FilterChoice,
                AirFilter.SelectedItem as FilterChoice, MarkFilter.SelectedItem as FilterChoice,
                AswFilter.IsChecked == true ? capabilities.Asw : null,
                LuckFilter.IsChecked == true ? capabilities.Luck : null
            }.Where(c => c != null && !c.Unrestricted).ToArray();
            ClearFiltersButton.IsEnabled = selectedTypes.Count > 0 || speed >= 0 || search.Text.Length > 0 || selected.Length > 0;
            int bonus;
            bool validBonus = int.TryParse(AswBonus.Text, out bonus) && bonus >= 0;
            capabilities.AswBonus = validBonus && AswFilter.IsChecked == true ? bonus : 0;
            var candidates = rows.Where(r =>
                (scope == All || (scope == Assigned ? r.Ship.Sea > 0 : r.Ship.Sea == scope)) &&
                (speed < 0 || r.Ship.Speed == speeds[speed]) && r.Matches(search));
            var visible = capabilities.Apply(candidates, types, selectedTypes, selected);
            if (AswFilter.IsChecked == true)
            {
                int ready = visible.Count(r => r.Skills.OpeningAsw);
                AswSummary.Text = !validBonus && AswBonus.Text.Length > 0 ? "请填非负整数，当前按 0 点计算" :
                    capabilities.AswBonus == 0 ? "名单已含当前装备，只填换装净增值" :
                    "当前达标 " + ready + " 艘  ·  预计新增 " + (visible.Count - ready) + " 艘";
            }
            return visible;
        }

        private void UpdateSortHeaders()
        {
            foreach (var header in Columns.Children.OfType<Button>())
            {
                var title = header.Content.ToString().TrimEnd(' ', '↑', '↓');
                bool current = header.Tag.ToString() == order;
                bool secondary = order == "Name" && header.Tag.ToString() == "Level";
                header.Content = title + (current ? (descending ? "  ↓" : "  ↑") : secondary ? "  ↓" : "");
                header.ToolTip = secondary ? "同名舰娘按等级降序排列，点击改为优先按等级排序" : "点击排序";
                header.SetResourceReference(Control.ForegroundProperty, current ? "Accent" : "Muted");
            }
        }

        private void RefreshList(bool keepPosition = false)
        {
            CancelDrag();
            Heading.Text = scope == All ? "舰队名单" : scope == Assigned ? "已分配" :
                scope == 0 ? "未分配" : plan.Labels[scope - 1];
            Heading.ToolTip = Heading.Text;
            var sorted = FleetRow.Order(FilterRows(), order, descending);
            bool filtered = ClearFiltersButton.IsEnabled;
            // Filtering clears selection so there are never hidden assignment targets.
            var scroll = Fleet.Template.FindName("RosterScroll", Fleet) as ScrollViewer;
            double offset = keepPosition && scroll != null ? scroll.VerticalOffset : 0;
            Fleet.UnselectAll();
            Fleet.ItemsSource = sorted;
            if (scroll != null) scroll.ScrollToVerticalOffset(offset);
            CountText.Text = "共 " + sorted.Count + " 艘";
            Empty.Visibility = sorted.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyTitle.Text = filtered ? "没有符合筛选条件的舰娘" :
                (scope > 0 ? "该贴条尚未分配舰娘" : "当前列表为空");
            EmptyAction.Content = filtered ? "清空筛选" : "查看全部舰娘";
            AllVisible.IsEnabled = sorted.Count > 0;
            UpdateSelection();
        }

        private void Sort(object sender, RoutedEventArgs e)
        {
            if (roster == null) return;
            var field = (string)((Button)sender).Tag;
            descending = order == field ? !descending :
                field == "Level" || field == "Asw" || field == "Luck" || field == "Transport" || field == "Air";
            order = field;
            UpdateSortHeaders();
            var selected = SelectionIds();
            RefreshList();
            RestoreSelection(selected);
        }

        private void ResetFilters()
        {
            Search.Clear();
            TypeFilter.UnselectAll();
            SpeedFilter.SelectedIndex = LandingFilter.SelectedIndex = 0;
            TransportFilter.SelectedIndex = AirFilter.SelectedIndex = MarkFilter.SelectedIndex = 0;
            AswFilter.IsChecked = LuckFilter.IsChecked = false;
            AswBonus.Text = "0";
        }

        private void SelectTypes(object sender, RoutedEventArgs e)
        {
            if (sender == SelectAllTypes) TypeFilter.SelectAll();
            else TypeFilter.UnselectAll();
        }

        private void TypeOpened(object sender, EventArgs e)
        {
            TypeFilter.MaxHeight = Math.Min(365, Math.Max(160, ActualHeight - 185));
            TypeFilter.Focus();
        }

        private void CloseTypes(object sender, RoutedEventArgs e)
        {
            TypeButton.IsChecked = false;
            TypeButton.Focus();
        }

        private void TypeKeys(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape && e.Key != Key.Enter) return;
            CloseTypes(sender, e);
            e.Handled = true;
        }

        private void ClearFilters(object sender, RoutedEventArgs e)
        {
            rebuilding = true;
            ResetFilters();
            rebuilding = false;
            RefreshList();
        }

        private void ClearQuery(object sender, RoutedEventArgs e)
        {
            Search.Clear();
            Search.Focus();
        }

        private void EmptyClick(object sender, RoutedEventArgs e)
        {
            if (roster == null) Open(sender, e);
            else if (ClearFiltersButton.IsEnabled) ClearFilters(sender, e);
            else Scopes.SelectedIndex = 0;
        }

        private HashSet<int> SelectionIds()
        {
            return new HashSet<int>(Fleet.SelectedItems.Cast<FleetRow>().Select(r => r.Ship.Id));
        }

        private void RestoreSelection(HashSet<int> ids)
        {
            // A mark or ability change may have removed rows from the filtered list.
            if (ids.Count == 0) return;
            foreach (FleetRow row in Fleet.Items)
                if (ids.Contains(row.Ship.Id)) Fleet.SelectedItems.Add(row);
        }

        private void SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!rebuilding && roster != null) UpdateSelection();
        }

        private void UpdateSelection()
        {
            int n = Fleet.SelectedItems.Count;
            SelectionCount.Text = n.ToString();
            EditMarksButton.IsEnabled = history != null && n > 0;
            ClearSelection.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            SelectionHint.Visibility = n == 0 ? Visibility.Visible : Visibility.Collapsed;
            AllVisible.IsChecked = n == 0 ? false : n == Fleet.Items.Count ? true : (bool?)null;
            var selected = Fleet.SelectedItems.Cast<FleetRow>();
            ReleaseButton.IsEnabled = history != null && selected.Any(r => r.Ship.Sea > 0);
            AssignButton.IsEnabled = history != null && Destination.SelectedIndex > 0 && selected.Any(r => r.Ship.Sea != Destination.SelectedIndex);
        }

        private void SelectVisible(object sender, RoutedEventArgs e)
        {
            if (Fleet.SelectedItems.Count == Fleet.Items.Count) Fleet.UnselectAll();
            else Fleet.SelectAll();
            UpdateSelection();
        }

        private void Deselect(object sender, RoutedEventArgs e) { Fleet.UnselectAll(); }

        private void Open(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Title = "打开 POI 舰娘名单", Filter = RosterFilter };
            if (roster != null) dialog.InitialDirectory = Path.GetDirectoryName(roster.FilePath);
            if (dialog.ShowDialog(this) == true) LoadFile(dialog.FileName);
        }

        private void Reload(object sender, RoutedEventArgs e)
        {
            ReadAbilities();
            if (roster != null) LoadFile(roster.FilePath);
        }

        private void EditEvent(object sender, RoutedEventArgs e)
        {
            var dialog = new EventWindow(plan, roster.Ships.Max(s => s.Sea));
            if (dialog.ShowFor(this) != true) return;
            try { SaveSettings(dialog.Result); }
            catch (Exception ex) { this.Warn("未能保存活动设置", ex.Message); return; }
            Status.Text = "活动设置已保存";
        }

        private void Export(object sender, RoutedEventArgs e)
        {
            if (roster == null) return;
            string name = String.Join("_", plan.Name.Split(Path.GetInvalidFileNameChars()));
            var dialog = new SaveFileDialog {
                Title = "导出 Excel 锁船表", FileName = name + " 锁船表.xlsx",
                InitialDirectory = Path.GetDirectoryName(roster.FilePath),
                Filter = "Excel 工作簿 (*.xlsx)|*.xlsx", DefaultExt = ".xlsx", OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                ExportWorkbook(dialog.FileName);
                Status.Text = "已导出 Excel 锁船表（4 张工作表）";
            }
            catch (Exception ex) { this.Warn("Excel 锁船表导出失败", ex.Message); }
        }

        private void ExportWorkbook(string path)
        {
            // The grid may be filtered. Always report the same full snapshot as the dashboard.
            roster.VerifyCurrent();
            plan.VerifyCurrent(roster.FilePath);
            database.Verify();
            roster.SaveWorkbook(path, FleetWorkbook.Create(plan, rows));
        }

        private void Assign(object sender, RoutedEventArgs e)
        {
            AssignSelected(this.Confirm);
        }

        private void AssignSelected(Func<string, string, bool> confirm)
        {
            if (Destination.SelectedIndex > 0)
                AssignRows(Fleet.SelectedItems.Cast<FleetRow>(), Destination.SelectedIndex, confirm);
        }

        private void Release(object sender, RoutedEventArgs e)
        {
            AssignRows(Fleet.SelectedItems.Cast<FleetRow>(), 0, this.Confirm);
        }

        private void AssignRows(IEnumerable<FleetRow> targets, int id, Func<string, string, bool> confirm)
        {
            if (history == null || id < 0 || id > plan.Labels.Count) return;
            var ships = targets.Where(r => Fleet.Items.Contains(r)).Select(r => r.Ship).Where(s => s.Sea != id).ToList();
            if (ships.Count == 0) return;
            string warning = id == 0 ? "将选中的 " + ships.Count + " 艘已分配舰娘恢复为未分配状态？" : AssignmentWarning(ships, id);
            if (warning == null || confirm(id == 0 ? "取消派遣" : "确认分配贴条", warning))
                CommitAssignment(ships, id, false);
        }

        private void Reset(object sender, RoutedEventArgs e)
        {
            var ships = roster.Ships.Where(s => s.Sea > 0).ToList();
            string missing = plan.Absent.Count > 0 ? "\n同时清除 " + plan.Absent.Count + " 艘消失舰娘的预分配。" : "";
            if (this.Confirm("重置全部分配", "清除全部 " + ships.Count + " 艘已分配舰娘的贴条？" + missing + "\n\n" +
                "这会同时清除当前列表之外的分配并写回名单。活动设置、舰娘标记和备注将保留。"))
                CommitAssignment(ships, 0, true);
        }

        private void CommitAssignment(List<Ship> ships, int sea, bool reset)
        {
            if (history == null || (ships.Count == 0 && !reset)) return;
            try
            {
                var ids = new HashSet<int>(ships.Select(s => s.Id));
                var state = FleetSnapshot.Assign(roster, plan, reset, s => ids.Contains(s.Id) ? sea : s.Sea);
                string title = reset ? "重置全部分配" : sea == 0 ? "取消派遣" : "分配至「" + plan.Labels[sea - 1] + "」";
                if (history.Record(reset ? EditKind.Reset : EditKind.Assign, title, ShipSummary(ids), state))
                    ApplyHistory(false);
            }
            catch (Exception ex) { this.Warn("未能保存，分配保持不变", ex.Message); return; }
            Status.Text = "已保存 " + ships.Count + " 艘舰娘的变更";
        }


        private void Shortcuts(object sender, KeyEventArgs e)
        {
            if (pressedRow != null)
            {
                if (e.Key == Key.Escape) CancelDrag();
                e.Handled = true;
                return;
            }
            if (TypeButton.IsChecked == true && e.Key == Key.Escape)
            {
                CloseTypes(sender, e);
                e.Handled = true;
                return;
            }
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                switch (e.Key)
                {
                    case Key.Z:
                    case Key.Y:
                        if (history == null || Keyboard.FocusedElement is TextBox) return;
                        MoveHistory(e.Key == Key.Y);
                        break;
                    case Key.O: Open(sender, e); break;
                    case Key.E: Export(sender, e); break;
                    case Key.F: Search.Focus(); Search.SelectAll(); break;
                    case Key.A:
                        if (!Fleet.IsKeyboardFocusWithin) return;
                        Fleet.SelectAll();
                        break;
                    default: return;
                }
            }
            else if (e.Key == Key.F5) Reload(sender, e);
            else if (e.Key == Key.Escape && Search.IsKeyboardFocused) Search.Clear();
            else if (e.Key == Key.Enter && Search.IsKeyboardFocused && Search.Text == "1120")
                MessageBox.Show(this, "Transgender Day of Remembrance\nNovember 20\n\nRemember the fallen.\nProtect the living.\nHope for a gentler world.", "KCS  ·  1120");
            else return;
            e.Handled = true;
        }
    }
}
