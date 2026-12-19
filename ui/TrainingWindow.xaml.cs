using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Kcs
{
    internal sealed class TrainingRow
    {
        internal readonly CollectionLine Entry;
        internal readonly Trainee Ship;
        internal readonly int Material;
        internal int Key { get { return Ship != null ? Ship.Id : Entry != null ? Entry.Id : Material; } }
        public string Name { get; private set; }
        public string Sub { get; private set; }
        public string B { get; private set; }
        public string C { get; private set; }
        public string D { get; private set; }
        public string Status { get; private set; }
        public Brush Tint { get; private set; }
        public Brush Ink { get; private set; }

        internal TrainingRow(Window owner, string name, string sub, string b, string c, string d, string status,
            string color, CollectionLine entry = null, Trainee ship = null, int material = -1)
        {
            Entry = entry; Ship = ship; Material = material;
            Name = name; Sub = sub; B = b; C = c; D = d; Status = status;
            Tint = (Brush)owner.FindResource(color + "Fill");
            Ink = (Brush)owner.FindResource(color == "Blue" ? "BlueInk" : color == "Badge" ? "BadgeText" : color);
        }
    }

    public partial class TrainingWindow : Window
    {
        private readonly AbilityStore store;
        private readonly Func<TrainingFleet> data;
        private readonly Action<TrainingState,string,string> save;
        private readonly Action<string> synced, export;
        private readonly Func<bool> editable;
        private readonly Action<bool> move;
        private TrainingFleet fleet;
        private int tab;
        private bool busy;
        private readonly Dictionary<int, long[]> amounts = new Dictionary<int, long[]>();
        private static readonly string[][] Filters = {
            new[] { "全部（不含忽略）", "已持有", "尚未持有", "重复舰娘", "已忽略", "含忽略的全部" },
            new[] { "全部舰娘", "待改装提醒", "等级达标", "距离 5 级以内", "距离 10 级以内", "等级不足",
                "可逆改装", "舰种变化", "保留当前形态", "最终形态", "形态待确认", "获得双对陆", "获得大发", "获得内火艇",
                "获得运输桶", "获得水战", "获得水爆", "增加装备槽", "失去适性", "需要设计图", "需要弹射器", "需要战斗详报" },
            new[] { "进行中", "培养中", "等级达标", "已完成", "名单中消失", "待确认", "高优先级", "全部计划" },
            new[] { "培养计划累计", "所有待改装舰娘" }
        };
        private static readonly string[][] Headers = {
            new[] { "舰娘", "初始舰种", "持有形态", "数量", "持有状态" },
            new[] { "当前形态", "等级", "下一形态", "要求", "改装状态" },
            new[] { "舰娘", "优先级", "目标", "等级", "培养进度" },
            new[] { "资源", "需求数量", "涉及舰娘", "步骤", "范围" }
        };

        internal TrainingWindow(AbilityStore store, Func<TrainingFleet> data, Action<TrainingState,string,string> save,
            Action<string> synced, Func<bool> editable, Action<string> export, Action<bool> move)
        {
            InitializeComponent();
            this.store = store; this.data = data; this.save = save; this.synced = synced;
            this.editable = editable; this.export = export; this.move = move;
            this.FitWorkArea();
            Refresh();
        }

        private static Visibility VisibleIf(bool show) { return show ? Visibility.Visible : Visibility.Collapsed; }
        private void Refresh()
        {
            busy = true;
            fleet = data();
            Version.Text = store.Current.Caption;
            Version.ToolTip = Version.Text;
            Versions.IsEnabled = store.Previous.Count != 0;
            ExportButton.IsEnabled = fleet != null;
            Welcome.Visibility = VisibleIf(fleet == null);
            Navigation.Visibility = ContentArea.Visibility = VisibleIf(fleet != null);
            Metrics.Visibility = VisibleIf(fleet != null && tab == 0);
            if (fleet == null)
            {
                bool need = store.Current.Game.Training == null;
                Prompt.Text = need ? "首次使用，请先获取完整的 Start2 资料" : "请先在主窗口打开 POI 舰娘名单";
                Help.Text = need ? "点击上方「检查游戏更新」从 KCWiki 获取资料，或选择「导入 Start2.json」。\n核对差异后点击「应用更新」，以后可以离线使用。" :
                    "已安装改装资料。打开名单后即可统计收集进度和制定培养计划。";
                Notice.Text = "只在点击检查游戏更新时联网，名单及培养记录保留在本地。";
                busy = false;
                return;
            }

            var selected = Types.SelectedItems.Cast<ShipCategory>().Select(t => t.Name).ToList();
            Types.ItemsSource = fleet.Rules.Game.Ships.Values.Select(f => f.Form.Type).Distinct()
                .OrderBy(ShipCategory.Rank).Select(s => new ShipCategory(s)).ToList();
            foreach (ShipCategory t in Types.Items) if (selected.Contains(t.Name)) Types.SelectedItems.Add(t);
            Metrics.Children.Clear();
            Metric("舰娘总数", fleet.Collection.Count.ToString(), 5, "Ink");
            Metric("已持有舰娘", fleet.Owned.ToString(), 1, "Green");
            Metric("尚未持有", (fleet.Collection.Count - fleet.Owned).ToString(), 2, "Rose");
            Metric("收集完成率", fleet.Rate, 0, "BlueInk");
            Metric("重复舰娘  ·  额外 " + fleet.Extras + " 艘", fleet.Duplicates + " 种", 3, "Violet");
            busy = false;
            ChangeTab(tab, Math.Max(0, Scope.SelectedIndex), SelectedKey());
        }

        private void Metric(string label, string number, int filter, string color)
        {
            var content = new StackPanel();
            content.Children.Add(new TextBlock { Text = label, Style = (Style)FindResource("Caption"), FontSize = 12 });
            content.Children.Add(new TextBlock { Text = number, Foreground = BrushFor(color), FontSize = 21, FontWeight = FontWeights.Bold });
            var button = new Button { Content = content, Margin = new Thickness(4,0,4,0), Height = 68,
                HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(14,0,5,0),
                ToolTip = "查看" + Filters[0][filter] + "。忽略不改变统计。" };
            button.Click += (s,e) => ChangeTab(0, filter);
            Metrics.Children.Add(button);
        }

        private Brush BrushFor(string key) { return (Brush)FindResource(key); }
        private int SelectedKey() { return Records.SelectedItem == null ? -1 : ((TrainingRow)Records.SelectedItem).Key; }
        private void SwitchTab(object sender, RoutedEventArgs e) { ChangeTab(Int32.Parse((string)((Button)sender).Tag)); }
        private void ChangeTab(int page, int scope = 0, int focus = -1)
        {
            busy = true;
            tab = page;
            if (focus < 0) { Query.Clear(); Types.UnselectAll(); }
            var headers = new[] { H0, H1, H2, H3, H4 };
            for (int i = 0; i < headers.Length; i++) headers[i].Text = Headers[page][i];
            for (int i = 0; i < Tabs.Children.Count; i++)
                ((Button)Tabs.Children[i]).Style = (Style)FindResource(i == tab ? (object)"Primary" : typeof(Button));
            Scope.ItemsSource = Filters[tab];
            Scope.SelectedIndex = scope;
            TypeButton.Visibility = VisibleIf(tab != 3);
            Metrics.Visibility = VisibleIf(tab == 0);
            NewGoal.Visibility = VisibleIf(tab == 2 && editable());
            Hint.Text = tab == 3 ? "搜索资源" : "舰名、假名、拼音或舰 ID";
            int unmatched = fleet.Ships.Count(t => t.Line == null);
            Overview.Text = tab == 0 ? "当前名单 " + fleet.Ships.Count + " 艘  ·  忽略不影响统计" +
                (unmatched > 0 ? "  ·  未匹配 " + unmatched + " 艘" : "") :
                tab == 1 ? "待改装提醒 " + fleet.Alerts + " 艘  ·  形态待确认 " + fleet.Ships.Count(t => t.Form == null) + " 艘" :
                tab == 2 ? "共 " + fleet.Plans.Count + " 项  ·  完成 " + fleet.Plans.Count(t => t.GoalState == "已完成") +
                    " 项  ·  消失 " + fleet.Plans.Count(t => t.Ship == null) + " 艘" :
                    "计划待改装 " + fleet.Plans.Count(t => !t.Complete && t.Steps.Count > 0) + " 艘  ·  选择材料查看明细";
            Notice.Text = !editable() ? "当前名单只读，请先检查活动配置与历史文件。" :
                tab == 0 ? "按改装路线合并同一舰娘。点击统计卡片筛选，选择右侧舰娘可查看改装。" :
                tab == 2 ? "按舰 ID 跟踪培养进度。完成计划自动归入「已完成」，消失的舰娘暂停统计。" :
                TrainingFleet.Disclaimer;
            busy = false;
            ListRows(focus);
        }

        private void Filter(object sender, RoutedEventArgs e)
        {
            if (fleet != null && !busy) ListRows(SelectedKey());
        }
        private void ClearSearch(object sender, RoutedEventArgs e) { Query.Clear(); Query.Focus(); }
        private void ChooseTypes(object sender, RoutedEventArgs e) { TypesPopup.IsOpen = true; }
        private void CloseTypes(object sender, RoutedEventArgs e) { TypesPopup.IsOpen = false; }
        private void ClearTypes(object sender, RoutedEventArgs e) { Types.UnselectAll(); }
        private void Reset(object sender, RoutedEventArgs e) { ChangeTab(tab); }
        private void StartPlan(object sender, RoutedEventArgs e)
        {
            ChangeTab(1);
            Notice.Text = "选择一艘舰娘后点击右侧「添加计划」，或双击列表中的舰娘。";
            Query.Focus();
        }

        private bool FilterForm(Trainee t, int mode)
        {
            int gap = t.Next == null ? -1 : t.Form.Info.Level - t.Ship.Level;
            switch (mode)
            {
                case 0: return true;
                case 1: return t.Remind;
                case 2: return t.Ready;
                case 3: case 4: return gap > 0 && gap <= (mode == 3 ? 5 : 10);
                case 5: return gap > 0;
                case 6: return t.Cycle;
                case 7: return t.Next != null && t.Form.Form.TypeKey != t.Next.Form.TypeKey;
                case 8: return t.Held;
                case 9: return t.Form != null && t.Next == null;
                case 10: return t.Form == null;
            }
            if (t.Next == null) return false;
            if (mode >= 19) return t.Form.Info.Cost[mode - 17] > 0;
            if (mode == 17) return t.Next.Info.Slots.Length > t.Form.Info.Slots.Length;
            var a = fleet.Fit(t.Form).Values;
            var b = fleet.Fit(t.Next).Values;
            if (mode == 11) return (a[0] == false || a[1] == false) && b[0] == true && b[1] == true;
            if (mode == 18) return Enumerable.Range(0,5).Any(i => a[i] == true && b[i] == false);
            return a[mode-12] == false && b[mode-12] == true;
        }

        private void ListRows(int focus)
        {
            var query = new PinyinQuery(Query.Text.Trim());
            Hint.Visibility = VisibleIf(query.Text == "");
            Clear.Visibility = VisibleIf(query.Text != "");
            var types = new HashSet<string>(Types.SelectedItems.Cast<ShipCategory>().Select(t => PinyinQuery.Fold(t.Name)));
            TypeButton.Content = (types.Count == 0 ? "全部舰种" : "已选 " + types.Count + " 种") + " ▾";
            int mode = Scope.SelectedIndex;
            var rows = new List<TrainingRow>();
            if (tab == 0)
            {
                foreach (var c in fleet.Collection)
                {
                    int count = c.Copies.Count;
                    if ((mode == 0 && c.Ignored) || (mode == 1 && count == 0) || (mode == 2 && count > 0) ||
                        (mode == 3 && count < 2) || (mode == 4 && !c.Ignored)) continue;
                    if (types.Count != 0 && !c.Line.Forms.Any(f => types.Contains(f.Form.TypeKey))) continue;
                    if (!c.Line.Forms.Any(f => f.Form.Matches(query)) && !c.Copies.Any(t => Matches(t,query))) continue;
                    rows.Add(new TrainingRow(this,c.Name,"No. " + c.Line.First.Info.Number,
                        new ShipCategory(c.Line.First.Form.Type).Label, count == 0 ? "—" : c.Summary,
                        count + " 艘",c.Status,count > 0 ? "Green" : c.Ignored ? "Badge" : "Rose",entry:c));
                }
            }
            else if (tab == 3)
            {
                amounts.Clear();
                foreach (var t in fleet.Ships) amounts[t.Id] = Trainee.Costs(fleet.Resources(t,mode == 1));
                for (int i = 0; i < Remodel.Materials.Length; i++)
                {
                    string name = Remodel.Materials[i];
                    if (query.Text != "" && !query.Matches(PinyinQuery.Fold(name))) continue;
                    var used = fleet.Ships.Where(t => amounts[t.Id][i] > 0).ToList();
                    int steps = used.Sum(t => fleet.Resources(t,mode == 1).Count(f => f.Info.Cost[i] > 0));
                    rows.Add(new TrainingRow(this,name,"",used.Sum(t => amounts[t.Id][i]).ToString("N0"),
                        used.Count + " 艘",steps + " 步",mode == 0 ? "计划累计" : "下一步",mode == 0 ? "Blue" : "Violet",material:i));
                }
            }
            else
            {
                IEnumerable<Trainee> items = tab == 1 ? fleet.Ships : fleet.Plans;
                if (tab == 1 && mode >= 3 && mode <= 5)
                    items = items.OrderBy(t => t.Next == null ? Int32.MaxValue : t.Form.Info.Level - t.Ship.Level);
                foreach (var t in items)
                {
                    if (types.Count > 0 && (t.Ship == null || !types.Contains(PinyinQuery.Fold(t.Ship.Type)))) continue;
                    if (!Matches(t,query)) continue;
                    if (tab == 1)
                    {
                        if (!FilterForm(t, mode)) continue;
                        rows.Add(new TrainingRow(this,t.Name,t.Type + "  ·  #" + t.Id,"Lv." + t.Ship.Level,
                            t.Next == null ? "—" : t.Next.Label,t.Next == null ? "—" : "Lv." + t.Form.Info.Level,
                            t.Status,t.Form == null ? "Rose" : t.Held || t.Next == null ? "Badge" :
                            t.Remind ? "Green" : t.Cycle ? "Violet" : "Amber",ship:t));
                    }
                    else
                    {
                        if ((mode == 0 && (t.Complete || t.Ship == null)) ||
                            (mode >= 1 && mode <= 5 && t.GoalState != Filters[2][mode]) ||
                            (mode == 6 && t.Goal.Priority != 0)) continue;
                        rows.Add(new TrainingRow(this,t.Name,"#" + t.Id + (t.Ship == null ? "" : "  ·  Lv." + t.Ship.Level),
                            Trainee.Priorities[t.Goal.Priority],t.GoalName,"Lv." + t.Required,t.GoalState,
                            t.Ship == null || t.Blocked ? "Rose" : t.Complete ? "Green" :
                            t.GoalState == "等级达标" ? "Amber" : "Blue",ship:t));
                    }
                }
            }
            Records.ItemsSource = rows;
            Empty.Visibility = VisibleIf(rows.Count == 0);
            Empty.Text = tab == 2 && fleet.Plans.Count == 0 ? "暂无培养计划\n从改装一览中选择舰娘，设置形态或等级目标。" : "没有符合条件的记录";
            Total.Text = "显示 " + rows.Count + (tab == 0 ? " 名" : tab == 1 ? " 艘" : " 项") +
                (tab == 3 ? (mode == 0 ? "  ·  计算到达目标的剩余步骤" : "  ·  仅计算待改装提醒中的下一步") : "");
            if (rows.Count > 0)
            {
                Records.SelectedItem = rows.FirstOrDefault(r => r.Key == focus) ?? rows[0];
                Records.ScrollIntoView(Records.SelectedItem);
            }
            else ShowDetail(null);
        }

        private static bool Matches(Trainee t, PinyinQuery q)
        {
            return q.Text == "" || q.Text.TrimStart('#') == t.Id.ToString() || q.Matches(PinyinQuery.Fold(t.Name)) ||
                (t.Line != null && t.Line.Forms.Any(f => f.Form.Matches(q))) ||
                (t.Goal != null && t.Goal.Note.IndexOf(q.Text, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void Inspect(object sender, SelectionChangedEventArgs e)
        {
            if (!busy) ShowDetail(Records.SelectedItem as TrainingRow);
        }

        private void DoubleClick(object sender, MouseButtonEventArgs e)
        {
            var row = Records.SelectedItem as TrainingRow;
            if (row != null && row.Ship != null && row.Ship.Ship != null && editable())
                EditGoal(row.Ship, row.Ship.Next);
        }

        private void Text(string content, string color = "Ink", int size = 13, bool bold = false)
        {
            if (String.IsNullOrEmpty(content)) return;
            Details.Children.Add(new TextBlock { Text = content, FontSize = size, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0,0,0,6), Foreground = BrushFor(color),
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal });
        }
        private void Section(string title)
        {
            Details.Children.Add(new Border { Margin = new Thickness(0,7,0,10), Height = 1, Background = BrushFor("SoftLine") });
            Text(title,"BlueInk",13,true);
        }
        private Button ActionButton(string name, Action click, bool primary = false)
        {
            var b = new Button { Content = name, Padding = new Thickness(9,0,9,0), Height = 33, FontSize = 13,
                Margin = new Thickness(0,4,6,0) };
            if (primary) b.Style = (Style)FindResource("Primary");
            b.Click += (s,e) => click();
            return b;
        }
        private void ActionLink(string name, Action click, bool primary = false)
        {
            if (editable()) Actions.Children.Add(ActionButton(name, click, primary));
        }
        private void ShipLink(Trainee t, string suffix = "")
        {
            var item = ActionButton(t.Title + suffix, () => ChangeTab(1,0,t.Id));
            item.HorizontalContentAlignment = HorizontalAlignment.Left;
            item.ToolTip = t.Title + "\n" + fleet.Marks(t);
            item.Foreground = BrushFor("BlueInk");
            Details.Children.Add(item);
        }
        private void ShowDetail(TrainingRow row)
        {
            Details.Children.Clear();
            Actions.Children.Clear();
            Scroll.ScrollToTop();
            if (row == null) { Text("选择左侧记录查看详情","Muted"); return; }
            if (row.Entry != null)
            {
                var c = row.Entry;
                Text(c.Name, "Ink", 19, true);
                Text(c.Status + "  ·  " + c.Copies.Count + " 艘  ·  " + c.Line.Forms.Count + " 种形态", "Muted");
                if (c.Copies.Count == 0)
                {
                    ActionLink(c.Ignored ? "取消忽略" : "暂时忽略", () => Commit(c.Ignored ? "取消忽略" : "忽略舰娘", c.Name, s => {
                        if (c.Ignored) foreach (var f in c.Line.Forms) s.Ignored.Remove(f.Id);
                        else s.Ignored.Add(c.Id);
                    }));
                }
                else
                {
                    Section("当前持有");
                    foreach (var copy in c.Copies)
                    {
                        ShipLink(copy);
                        Text(fleet.Marks(copy) + (copy.Form == null ? "   ·  形态待确认" : ""),"Muted",12);
                    }
                }
                Section("完整改装路线");
                Text(c.Line.Route);
                Section("形态与舰种");
                foreach (var f in c.Line.Forms)
                    Text(f.Label + "   ·   " + new ShipCategory(f.Form.Type).Label + "   #" + f.Id +
                        (c.Copies.Any(x => x.Form == f) ? "   已持有" : ""), "Muted");
            }
            else if (row.Material >= 0)
            {
                int i = row.Material;
                Text(row.Name,"Ink",18,true);
                Text("合计  " + row.B, "BlueInk", 22, true);
                Section("需求明细");
                if (row.B == "0") Text("当前范围内没有记录到此项需求。","Muted");
                foreach (var t in fleet.Ships.Where(x => amounts[x.Id][i] != 0).OrderByDescending(x => amounts[x.Id][i]))
                {
                    ShipLink(t);
                    foreach (var step in fleet.Resources(t,Scope.SelectedIndex == 1).Where(s => s.Info.Cost[i] > 0))
                        Text(step.Label + " → " + step.Next.Label + "  × " + step.Info.Cost[i],"Muted",12);
                }
            }
            else
            {
                var t = row.Ship;
                Text(t.Title,"Ink",17,true);
                if (t.Ship != null) Text(fleet.Marks(t), "Muted");
                if (tab == 2) ShowPlan(t);
                else ShowForm(t);
            }
        }

        private void ShowPlan(Trainee t)
        {
            Text(t.GoalName + "   Lv." + t.Required + "   ·   " + t.Progress,"BlueInk",14,true);
            if (t.Ship != null)
            {
                Details.Children.Add(new ProgressBar { Value = Math.Min(t.Ship.Level,t.Required), Maximum = t.Required,
                    Height = 6, Foreground = BrushFor("Accent"), Background = BrushFor("Track"), BorderThickness = new Thickness(0),
                    Margin = new Thickness(0,6,0,7) });
                Text("等级进度   " + t.Ship.Level + " / " + t.Required,"Muted",12);
            }
            Section("培养备注");
            Text(t.Goal.Note == "" ? "暂无备注" : t.Goal.Note);
            if (t.Ship == null) Text("本次 POI 名单没有此舰 ID，已暂停统计。","Rose");
            else
            {
                if (t.Blocked) Text("请核对当前形态及目标路线，未计入改装需求。","Rose");
                if (t.Steps.Count > 0 && !t.Complete)
                {
                    Section("剩余改装需求");
                    Text(Remodel.Resources(Trainee.Costs(t.Steps)));
                    foreach (var f in t.Steps) Text(f.Label + "  →  Lv." + f.Info.Level + "  " + f.Next.Label,"Muted");
                }
                Details.Children.Add(ActionButton("查看改装一览", () => ChangeTab(1,0,t.Id)));
                ActionLink("编辑计划", () => EditGoal(t,t.Target), true);
            }
            ActionLink("删除计划", () => {
                if (this.Confirm("删除培养计划","删除「" + t.Title + "」的培养计划及培养备注？"))
                    Commit("删除培养计划",t.Title,s => s.Goals.Remove(t.Id));
            });
        }

        private void ShowForm(Trainee t)
        {
            if (t.Candidates.Count > 1)
            {
                Section("同名形态确认");
                Text("按 POI 舰 ID 保存。若游戏内已切换同名形态，请重新指定。","Amber",12);
                var forms = new ComboBox { ItemsSource = t.Candidates.Select(f => f.Label + "  #" + f.Id).ToList(),
                    SelectedIndex = t.Candidates.IndexOf(t.Form), IsEnabled = editable() };
                Details.Children.Add(forms);
                if (editable()) Details.Children.Add(ActionButton("确认当前形态", () => {
                    if (forms.SelectedIndex < 0) return;
                    var f = t.Candidates[forms.SelectedIndex];
                    Commit("确认当前形态",t.Title + " → " + f.Label,s => {
                        s.Pinned[t.Id] = f.Id;
                        if (t.Form != f) s.Held.Remove(t.Id);
                    });
                }));
            }
            if (t.Form == null)
            {
                Text(t.Line == null ? "无法匹配这艘舰娘，请核对舰名、舰种与 Start2 版本。" :
                    "已计入持有。请先确认形态，再查看改装资源和适性。","Rose");
            }
            if (t.Goal != null) Text("计划  " + t.GoalName + "  Lv." + t.Required + "   ·   " + t.GoalState, "BlueInk");
            GameShip target = t.Next;
            ActionLink(t.Goal == null ? "添加计划" : "编辑计划", () => EditGoal(t,target),true);
            if (t.Next != null)
                ActionLink(t.Held ? "解除保留" : "保留当前形态", () => {
                    if (!t.Held && t.Goal != null && !t.Complete && t.Goal.Target != 0)
                    {
                        this.Warn("计划冲突","请先将现有改装目标改为仅练级，或删除该计划。");
                        return;
                    }
                    Commit(t.Held ? "解除形态保留" : "保留当前形态", t.Title, s => {
                        if (t.Held) s.Held.Remove(t.Id); else s.Held[t.Id] = t.Form.Id;
                    });
                });
            if (t.Line == null) return;
            if (t.Next != null)
            {
                Section("选择对比目标");
                var targets = t.Trail.Skip(1).ToList();
                var combo = new ComboBox { Margin = new Thickness(0,0,0,7), ItemsSource = targets.Select(f => f.Label + "  ·  " +
                    new ShipCategory(f.Form.Type).Label + "   #" + f.Id).ToList() };
                Details.Children.Add(combo);
                int start = Details.Children.Count;
                combo.SelectionChanged += (s,e) => {
                    if (combo.SelectedIndex < 0) return;
                    target = targets[combo.SelectedIndex];
                    Details.Children.RemoveRange(start, Details.Children.Count - start);
                    Compare(t,target);
                };
                combo.SelectedIndex = Math.Max(0,targets.IndexOf(t.Complete ? null : t.Target));
            }
            else
            {
                Section("完整改装路线");
                Text(t.Line.Route);
                if (t.Form != null)
                {
                    Section("当前形态");
                    var profile = fleet.Profile(t.Form);
                    for (int i = 0; i < profile.Length; i++) Text(TrainingFleet.Properties[i] + "    " + profile[i]);
                }
            }
        }

        private void Compare(Trainee t, GameShip target)
        {
            var steps = t.Trail.TakeWhile(x => x != target).ToList();
            int level = Trainee.Minimum(steps);
            Text("最低 Lv." + level + "   ·   " + (level <= t.Ship.Level ? "等级达标" : "还差 " + (level - t.Ship.Level) + " 级") +
                (t.Cycle ? "   ·   可逆改装" : ""),"BlueInk",14,true);
            Text(Remodel.Resources(Trainee.Costs(steps)));
            Text(fleet.Warning(t,target),"Amber");
            Section("属性与适性   ·   当前 → 目标");
            var a = fleet.Profile(t.Form);
            var b = fleet.Profile(target);
            foreach (int i in Enumerable.Range(0,a.Length).OrderBy(n => a[n] == b[n]))
            {
                bool same = a[i] == b[i];
                string color = same ? "Muted" : i >= 5 && i <= 9 ?
                    (b[i] == "不可带" ? "Rose" : "Green") : "BlueInk";
                var line = new DockPanel { Margin = new Thickness(0,0,0,5) };
                line.Children.Add(new TextBlock { Text = TrainingFleet.Properties[i], Width = 70, Foreground = BrushFor("Muted"), FontSize = 12 });
                line.Children.Add(new TextBlock { Text = same ? a[i] : a[i] + "  →  " + b[i], TextWrapping = TextWrapping.Wrap,
                    FontSize = 13, Foreground = BrushFor(color) });
                Details.Children.Add(line);
            }
            Section("完整改装路线");
            Text(t.Line.Route);
            Section("逐步消耗");
            foreach (var f in steps)
            {
                Text(f.Label + "  →  " + f.Next.Label + "   Lv." + f.Info.Level);
                Text(f.Info.Expense,"Muted",12);
            }
            if (t.Cycle)
            {
                var back = target.Trail().TakeWhile(f => f != t.Form).ToList();
                Section("切回当前形态   ·   不计入计划");
                Text("最低 Lv." + Trainee.Minimum(back) + "   ·   " + Remodel.Resources(Trainee.Costs(back)));
            }
        }

        private void EditGoal(Trainee t, GameShip target)
        {
            var dialog = new GoalWindow(t,target);
            if (dialog.ShowFor(this) != true) return;
            Commit("保存培养计划",t.Title, s => s.Goals[t.Id] = dialog.Result);
        }

        private void Commit(string name, string detail, Action<TrainingState> edit)
        {
            if (!editable()) return;
            try
            {
                var draft = fleet.Plan.Training.Copy();
                edit(draft);
                save(draft,name,detail);
                Refresh();
                Notice.Text = "已保存  ·  " + name + "  ·  " + detail;
            }
            catch (Exception ex) { this.Warn("无法保存培养记录",ex.Message); }
        }

        private void Shortcut(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Control || Keyboard.FocusedElement is TextBox ||
                (e.Key != Key.Z && e.Key != Key.Y) || !editable() || !Body.IsEnabled) return;
            move(e.Key == Key.Y);
            Refresh();
            e.Handled = true;
        }
        private void Export(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog { Title = "导出舰队培养", Filter = "Excel 工作簿 (*.xlsx)|*.xlsx",
                DefaultExt = ".xlsx", FileName = "舰队培养.xlsx", OverwritePrompt = true };
            if (dialog.ShowDialog(this) != true) return;
            try { export(dialog.FileName); Notice.Text = "已导出舰队培养  ·  4 张工作表"; }
            catch (Exception ex) { this.Warn("舰队培养导出失败",ex.Message); }
        }
        private void Synced(string message)
        {
            synced(message);
            Refresh();
            Notice.Text = message;
        }
        private void ReviewVersions(object sender, RoutedEventArgs e)
        {
            new AbilityReviewWindow(store,null,null,Synced).ShowFor(this);
        }
        private void CheckOnline(object sender, RoutedEventArgs e) { CheckGame(null); }
        private void ImportStart2(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Title = "选择完整的 Start2.json", Filter = "Start2 数据 (*.json)|*.json|所有文件 (*.*)|*.*" };
            if (dialog.ShowDialog(this) == true) CheckGame(dialog.FileName);
        }
        private void CheckGame(string path)
        {
            GameCheck.Run(this,Body,Notice,null,path, file => {
                var incoming = Start2Reader.Load(file);
                if (incoming.Training == null)
                    throw new System.IO.InvalidDataException("文件缺少改装资料，请选择完整的 Start2.json。");
                return new GameUpdate(store.Current,incoming);
            }, (update,file) => new AbilityReviewWindow(store,null,System.IO.Path.GetFileName(file),Synced,update));
        }
    }
}
