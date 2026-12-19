using System;
using System.Collections.Generic;
using System.Linq;

namespace Kcs
{
    internal sealed class CollectionLine
    {
        internal readonly ShipLine Line;
        internal readonly List<Trainee> Copies = new List<Trainee>();
        internal readonly bool Hidden;
        internal CollectionLine(ShipLine line, TrainingState state)
        {
            Line = line;
            Hidden = line.Forms.Any(f => state.Ignored.Contains(f.Id));
        }
        internal int Id { get { return Line.First.Id; } }
        internal bool Ignored { get { return Copies.Count == 0 && Hidden; } }
        internal string Status { get { return Copies.Count > 0 ? "已持有" : Ignored ? "已忽略" : "未持有"; } }
        internal string Name { get { return Line.First.Form.Name; } }
        internal string Summary
        {
            get { return String.Join("、", Copies.GroupBy(t => t.Name).Select(g => g.Key + (g.Count() > 1 ? " ×" + g.Count() : ""))); }
        }
    }

    internal sealed class Trainee
    {
        internal static readonly string[] Priorities = { "高", "中", "低" };
        internal readonly int Id;
        internal readonly Ship Ship;
        internal readonly TrainingGoal Goal;
        internal readonly List<GameShip> Candidates, Trail;
        internal readonly GameShip Form, Target;
        internal readonly ShipLine Line;
        internal readonly bool Held, Cycle;
        internal readonly List<GameShip> Steps = new List<GameShip>();

        internal Trainee(int id, Ship ship, List<GameShip> candidates, AbilityRules rules, TrainingState state)
        {
            Id = id;
            Ship = ship;
            Candidates = candidates;
            state.Goals.TryGetValue(id, out Goal);
            int pin;
            if (candidates.Count == 1) Form = candidates[0];
            else if (state.Pinned.TryGetValue(id, out pin)) Form = candidates.Find(f => f.Id == pin);
            if (Form != null) Line = Form.Line;
            else if (candidates.Count > 0 && candidates.All(f => f.Line == candidates[0].Line)) Line = candidates[0].Line;
            Trail = Form == null ? new List<GameShip>() : Form.Trail();
            Held = Form != null && state.Held.TryGetValue(id, out pin) && pin == Form.Id;
            Cycle = Next != null && Trail.Last().Next == Form;
            if (Goal == null || Goal.Target == 0) return;
            rules.Game.Ships.TryGetValue(Goal.Target, out Target);
            if (Target == null || Target.Info == null || Form == null || Line != Target.Line) return;
            int index = Trail.IndexOf(Target);
            if (index > 0) Steps.AddRange(Trail.Take(index));
            // A POI export may skip intermediate remodels. Never assume a previous visit to another cycle form.
            Reached = index == 0 || (index < 0 && Target.Trail().Contains(Form));
        }

        internal readonly bool Reached;
        internal GameShip Next { get { return Form == null ? null : Form.Next; } }
        internal string Name { get { return Form != null ? Form.Label : Ship != null ? Ship.Name : Goal.Name; } }
        internal string Type { get { return Ship == null ? "—" : new ShipCategory(Ship.Type).Label; } }
        internal string Title { get { return Name + "  #" + Id + (Ship == null ? "" : "   Lv." + Ship.Level); } }
        internal bool Ready { get { return Next != null && Ship.Level >= Form.Info.Level; } }
        internal bool Remind { get { return Ready && !Held && (!Cycle || (Steps.Count > 0 && !Complete)); } }
        internal bool Blocked { get { return Goal != null && Goal.Target != 0 && Steps.Count == 0 && !Reached && !Goal.Done; } }
        internal int Required { get { return Goal == null ? 0 : Math.Max(Goal.Level, Minimum(Steps)); } }
        internal bool Complete
        {
            get { return Goal != null && (Goal.Done || (Ship != null && Ship.Level >= Required && (Goal.Target == 0 || Reached))); }
        }
        internal string GoalState
        {
            get
            {
                if (Ship == null) return "名单中消失";
                if (Complete) return "已完成";
                if (Blocked) return "待确认";
                return Ship.Level >= Required && Steps.Count > 0 ? "等级达标" : "培养中";
            }
        }
        internal string GoalName
        {
            get { return Goal.Target == 0 ? "仅练级" : Target == null ? "形态 #" + Goal.Target : Target.Label; }
        }
        internal string Progress
        {
            get
            {
                if (Ship == null || Complete || Blocked) return GoalState;
                return Ship.Level < Required ? "还差 " + (Required - Ship.Level) + " 级" : "待改装";
            }
        }
        internal string Status
        {
            get
            {
                if (Form == null) return Candidates.Count == 0 ? "未匹配" : "形态待确认";
                if (Held) return "保留形态";
                if (Next == null) return "最终形态";
                if (Cycle && !Remind) return "可逆改装";
                return Ready ? "等级达标" : "还差 " + (Form.Info.Level - Ship.Level) + " 级";
            }
        }
        internal static int Minimum(IEnumerable<GameShip> steps)
        {
            return steps.Select(f => f.Info.Level).DefaultIfEmpty(1).Max();
        }
        internal static long[] Costs(IEnumerable<GameShip> steps)
        {
            var totals = new long[Remodel.Materials.Length];
            foreach (var step in steps)
                for (int i = 0; i < totals.Length; i++) totals[i] += step.Info.Cost[i];
            return totals;
        }
    }

    internal sealed class TrainingFleet
    {
        internal const string Disclaimer = "仅统计 Start2 提供的改装需求，实际改装可能还需要其他材料。";
        internal readonly List<CollectionLine> Collection;
        internal readonly List<Trainee> Ships, Plans;
        internal readonly AbilityRules Rules;
        internal readonly EventPlan Plan;
        internal int Owned { get { return Collection.Count(c => c.Copies.Count > 0); } }
        internal int Duplicates { get { return Collection.Count(c => c.Copies.Count > 1); } }
        internal int Extras { get { return Collection.Sum(c => Math.Max(0, c.Copies.Count - 1)); } }
        internal int Alerts { get { return Ships.Count(s => s.Remind); } }
        internal string Rate { get { return (100.0 * Owned / Collection.Count).ToString("0.##") + "%"; } }

        internal TrainingFleet(Roster roster, EventPlan plan, AbilityRules rules)
        {
            Plan = plan;
            Rules = rules;
            var index = rules.Game.Training;
            int after = Array.FindIndex(roster.Columns, c => new[] { "后续改造", "後續改造", "後続改造", "後続改装" }.Contains(c.Trim()));
            var lines = index.Lines.ToDictionary(l => l, l => new CollectionLine(l, plan.Training));
            Ships = new List<Trainee>();
            foreach (var ship in roster.Ships)
            {
                var item = new Trainee(ship.Id, ship, Match(ship, after, index), rules, plan.Training);
                Ships.Add(item);
                if (item.Line != null) lines[item.Line].Copies.Add(item);
            }
            Collection = lines.Values.OrderBy(c => c.Name).ToList();
            Ships = Ships.OrderBy(s => s.Name).ThenByDescending(s => s.Ship.Level).ThenBy(s => s.Id).ToList();
            Plans = Ships.Where(t => t.Goal != null).ToList();
            foreach (int id in plan.Training.Goals.Keys.Except(Ships.Select(s => s.Id)))
                Plans.Add(new Trainee(id, null, new List<GameShip>(), rules, plan.Training));
            Plans = Plans.OrderBy(s => s.Goal.Priority).ThenBy(s => s.Name).ToList();
        }

        private static List<GameShip> Match(Ship ship, int after, RemodelIndex index)
        {
            List<GameShip> found;
            if (!index.Names.TryGetValue(PinyinQuery.Fold(ship.Name), out found)) return new List<GameShip>();
            string type = PinyinQuery.Fold(ship.Type);
            var matches = found.Where(f => f.Form.TypeKey == type).ToList();
            if (matches.Count <= 1) return matches;
            var kana = matches.Where(f => f.Form.Kana == ship.Kana).ToList();
            if (kana.Count > 0) matches = kana;
            if (after >= 0 && matches.Count > 1)
            {
                string hint = PinyinQuery.Fold(ship.Fields[after]);
                var next = matches.Where(f => f.Next == null ? hint == "na" :
                    f.Next.Form.NameKey == hint || PinyinQuery.Fold(f.Next.Label) == hint).ToList();
                if (next.Count != 0) matches = next;
            }
            return matches;
        }

        // Persist auto-unignore and completion together with the POI import, in the same undo step.
        internal static FleetSnapshot Reconcile(FleetSnapshot result, Roster incoming, EventPlan plan, AbilityRules rules)
        {
            if (plan.Training.Empty || rules.Game.Training == null) return result;
            var fleet = new TrainingFleet(incoming, plan, rules);
            var state = plan.Training.Copy();
            foreach (var t in fleet.Ships)
            {
                if (t.Line != null) foreach (var f in t.Line.Forms) state.Ignored.Remove(f.Id);
                if (t.Form != null)
                {
                    if (!t.Held) state.Held.Remove(t.Id);
                    if (t.Candidates.Count == 1) state.Pinned.Remove(t.Id);
                }
                if (t.Complete && !t.Goal.Done) state.Goals[t.Id] = t.Goal.Completed();
            }
            return result.WithTraining(state);
        }

        internal IEnumerable<GameShip> Resources(Trainee ship, bool all)
        {
            if (all) return ship.Remind ? new[] { ship.Form } : new GameShip[0];
            return ship.Ship != null && !ship.Complete && !ship.Blocked ? ship.Steps : Enumerable.Empty<GameShip>();
        }

        internal FormRule Fit(GameShip ship)
        {
            return Rules.EffectiveFor(ship);
        }

        internal static readonly string[] Properties = { "舰种", "速力", "装备槽", "各槽搭载", "总搭载",
            "大发", "内火艇", "运输桶", "水战", "水爆", "对陆能力", "初始幸运", "幸运上限" };

        internal string[] Profile(GameShip ship)
        {
            var r = ship.Info;
            var fit = Fit(ship);
            var values = new List<string> { new ShipCategory(ship.Form.Type).Label, FleetRow.SpeedText(r.Speed) + " " + r.Speed,
                r.Slots.Length.ToString(), r.Load, r.Slots.Sum().ToString() };
            for (int i = 0; i < 5; i++)
                values.Add(FormRule.Text(i,fit.Values[i]) +
                    (fit.Values[i] == true && ship.Notes[i] != "" && !Custom(ship, i) ? "（" + ship.Notes[i] + "）" : ""));
            values.Add(Landing.From(fit.Values[0], fit.Values[1]).Label);
            values.Add(r.Luck.ToString());
            values.Add(r.MaxLuck.ToString());
            return values.ToArray();
        }

        private bool Custom(GameShip ship, int field)
        {
            var a = Rules.Patch(ship.Form.Key);
            var b = Rules.Patch(new FormRule(ship.Label, ship.Form.Type).Key);
            return (a != null && a.Values[field].HasValue) || (b != null && b.Values[field].HasValue);
        }

        internal string Marks(Trainee t)
        {
            var m = Plan.MarkFor(t.Id);
            return (t.Ship.Sea == 0 ? "未分配" : "贴条 · " + Plan.Labels[t.Ship.Sea-1]) +
                (m.Favorite ? "   ★ 关键舰娘" : "") + (m.Reserved ? "   后段保留" : "") + (t.Held ? "   保留当前形态" : "");
        }

        internal string Warning(Trainee t, GameShip target)
        {
            var parts = new List<string>();
            var from = t.Form;
            if (from.Form.TypeKey != target.Form.TypeKey)
            {
                parts.Add("舰种变化   " + t.Type + " → " + new ShipCategory(target.Form.Type).Label);
                if (t.Ship.Sea == 0 && !Plan.MarkFor(t.Id).Reserved)
                {
                    int count = Ships.Count(x => x.Ship.Sea == 0 && !Plan.MarkFor(x.Id).Reserved &&
                        PinyinQuery.Fold(x.Ship.Type) == from.Form.TypeKey);
                    string nextType = new ShipCategory(target.Form.Type).Label;
                    int other = Ships.Count(x => x.Ship.Sea == 0 && !Plan.MarkFor(x.Id).Reserved &&
                        PinyinQuery.Fold(x.Ship.Type) == target.Form.TypeKey);
                    parts.Add("可用" + t.Type + " " + count + " → " + (count - 1) +
                        "，" + nextType + " " + other + " → " + (other + 1));
                }
            }
            if (Ships.Count(s => s.Form == from) == 1) parts.Add("仅有这一艘当前形态");
            if (Ships.Any(s => s.Form == target)) parts.Add("另有舰娘已达到此形态");
            var before = Fit(from);
            var after = Fit(target);
            var lost = Enumerable.Range(0,5).Where(i => before.Values[i] == true && after.Values[i] == false)
                .Select(i => FormRule.Labels[i]).ToArray();
            if (lost.Length > 0) parts.Add("将失去适性 · " + String.Join("、", lost));
            return String.Join("\n", parts);
        }
    }
}
