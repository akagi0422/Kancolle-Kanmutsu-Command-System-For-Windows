using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Kcs
{
    public partial class GoalWindow : Window
    {
        private readonly Trainee ship;
        private readonly List<GameShip> options;
        internal TrainingGoal Result;
        internal GoalWindow(Trainee ship, GameShip selected)
        {
            InitializeComponent();
            this.FitWorkArea();
            this.ship = ship;
            Heading.Text = ship.Title;
            var old = ship.Goal;
            options = new List<GameShip> { null };
            if (!ship.Held) options.AddRange(ship.Trail.Skip(1));
            if (old != null && old.Target != 0 && ship.Form != null && old.Target == ship.Form.Id)
                options.Add(ship.Form);
            Priority.ItemsSource = Trainee.Priorities;
            Priority.SelectedIndex = old == null ? 1 : old.Priority;
            Note.Text = old == null ? "" : old.Note;
            Target.ItemsSource = options.Select(f => f == null ? "仅练级" : f.Label + "   ·   " +
                new ShipCategory(f.Form.Type).Label + "  #" + f.Id).ToArray();
            Target.SelectedIndex = Math.Max(0, options.IndexOf(old == null ? selected : ship.Target));
            if (old != null) Level.Text = ship.Required.ToString();
        }

        private void Changed(object sender, RoutedEventArgs e)
        {
            if (Target.SelectedIndex < 0) return;
            var target = options[Target.SelectedIndex];
            var steps = target == null ? new List<GameShip>() : ship.Trail.TakeWhile(s => s != target).ToList();
            int min = Trainee.Minimum(steps);
            Level.Text = (target == null ? Math.Min(999, ship.Ship.Level + 1) : min).ToString();
            Cost.Text = target == null ? "仅跟踪目标等级，不计入改装资源。" +
                (ship.Held ? " 如需改装，请先解除保留当前形态。" : "") :
                "路线最低 Lv." + min + "，可设置更高的练级目标。\n" + Remodel.Resources(Trainee.Costs(steps));
        }

        private void Save(object sender, RoutedEventArgs e)
        {
            int lv;
            var target = options[Target.SelectedIndex];
            int min = target == null ? 1 : Trainee.Minimum(ship.Trail.TakeWhile(s => s != target));
            if (!Int32.TryParse(Level.Text, out lv) || lv < min || lv > 999)
            {
                this.Warn("目标等级", "请输入 " + min + " 至 999 之间的整数。");
                return;
            }
            var goal = new TrainingGoal(ship.Name, target == null ? 0 : target.Id, lv, Priority.SelectedIndex, Note.Text,
                (target == null || target == ship.Form) && lv <= ship.Ship.Level);
            Result = goal;
            DialogResult = true;
        }
    }
}
