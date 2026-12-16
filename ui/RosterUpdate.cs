using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;

namespace Kcs
{
    // One row per POI instance. A conflict and a remodel may refer to the same ship.
    internal sealed class UpdateRow : INotifyPropertyChanged
    {
        public int Id { get; internal set; }
        public string Name { get; internal set; }
        public string Detail { get; internal set; }
        public string Local { get; internal set; }
        public string Incoming { get; internal set; }
        public bool New { get; internal set; }
        public bool Missing { get; internal set; }
        public bool Conflict { get; internal set; }
        public bool Changed { get; internal set; }
        public string Kind { get { return Conflict ? "贴条冲突" : Missing ? "已消失" : New ? "新增" : "更新"; } }
        public string Advice { get; internal set; }
        private int choice;
        public int Choice
        {
            get { return choice; }
            set
            {
                if (choice == value || (value != 0 && value != 1)) return;
                choice = value;
                if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("Choice"));
            }
        }
        public event PropertyChangedEventHandler PropertyChanged;
    }

    internal sealed class RosterUpdate
    {
        private readonly Roster current;
        private readonly EventPlan plan;
        internal readonly Roster Incoming;
        internal readonly List<UpdateRow> Rows = new List<UpdateRow>();
        internal int Matched { get; private set; }
        internal int Added { get { return Rows.Count(r => r.New); } }
        internal int Changed { get { return Rows.Count(r => r.Changed); } }
        internal int Missing { get { return Rows.Count(r => r.Missing); } }
        internal int Conflicts { get { return Rows.Count(r => r.Conflict); } }
        internal string Summary
        {
            get { return "更新 " + Changed + " 艘，新增 " + Added + " 艘，消失 " + Missing + " 艘，贴条冲突 " + Conflicts + " 艘"; }
        }

        internal RosterUpdate(Roster current, EventPlan plan, Roster incoming)
        {
            this.current = current;
            this.plan = plan;
            Incoming = incoming;
            if (new[] { current.FilePath, current.FilePath + ".bak", current.FilePath + ".kcs.xml",
                current.FilePath + ".kcs.history" }.Contains(incoming.FilePath, StringComparer.OrdinalIgnoreCase))
                throw new IOException("请将 POI 名单另存为新的 CSV，再选择该文件。不要覆盖当前名单或备份。");

            var local = current.Ships.ToDictionary(s => s.Id);
            var present = new HashSet<int>();
            bool schemaChanged = !current.Columns.SequenceEqual(incoming.Columns);
            foreach (var ship in incoming.Ships)
            {
                present.Add(ship.Id);
                Ship old;
                local.TryGetValue(ship.Id, out old);
                if (old != null) Matched++;
                int sea = PreviousTag(old, plan, ship.Id);
                bool conflict = sea > 0 && ship.Sea > 0 && sea != ship.Sea;
                var changes = new List<string>();
                if (old == null)
                    changes.Add((plan.Absent.ContainsKey(ship.Id) || !plan.MarkFor(ship.Id).IsEmpty ? "重新出现" : ship.Type)
                        + "   Lv." + ship.Level);
                else
                {
                    if (old.Name != ship.Name) changes.Add(old.Name + " → " + ship.Name);
                    if (old.Type != ship.Type) changes.Add(old.Type + " → " + ship.Type);
                    if (old.Level != ship.Level) changes.Add("Lv." + old.Level + " → " + ship.Level);
                    if (schemaChanged) changes.Add("导出列变化");
                    else
                    {
                        var fields = Enumerable.Range(0, ship.Fields.Length)
                            .Where(i => i != 1 && i != 4 && i != 5 && i != 7 && old.Fields[i] != ship.Fields[i])
                            .Select(i => incoming.Columns[i]).ToList();
                        if (fields.Count > 0) changes.Add(String.Join("、", fields) + "变化");
                    }
                    if (sea == 0 && ship.Sea != 0) changes.Add("POI 已贴条");
                }
                if (changes.Count == 0 && !conflict) continue;
                Rows.Add(new UpdateRow {
                    Id = ship.Id, Name = ship.Name, Local = old == null && sea == 0 ? "—" : Tag(sea), Incoming = Tag(ship.Sea),
                    Detail = changes.Count == 0 ? "双方贴条不同" : String.Join("  ·  ", changes),
                    Conflict = conflict, New = old == null, Changed = old != null && changes.Count > 0,
                    Advice = ship.Sea != 0 ? (sea == ship.Sea ? "贴条一致" : "采用 POI") :
                        sea > 0 ? "保留预分配" : "未分配"
                });
            }
            foreach (var ship in current.Ships.Where(s => !present.Contains(s.Id)))
                Rows.Add(new UpdateRow { Id = ship.Id, Name = ship.Name, Local = Tag(ship.Sea), Incoming = "—",
                    Missing = true, Detail = ship.Type + "   Lv." + ship.Level + "  ·  本次未导出", Advice = "移出名单" });
            Rows.Sort((a, b) => Rank(a) != Rank(b) ? Rank(a).CompareTo(Rank(b)) : a.Id.CompareTo(b.Id));
        }

        private static int Rank(UpdateRow r) { return r.Conflict ? 0 : r.Missing ? 1 : r.New ? 2 : 3; }

        private static int PreviousTag(Ship old, EventPlan plan, int id)
        {
            int sea;
            return old != null ? old.Sea : plan.Absent.TryGetValue(id, out sea) ? sea : 0;
        }

        private string Tag(int sea)
        {
            if (sea == 0) return "未分配";
            return "#" + sea + "  " + (sea <= plan.Labels.Count ? plan.Labels[sea - 1] : EventPlan.DefaultLabel(sea));
        }

        // Keep the original POI tag as a fallback. Deleting an earlier local
        // assignment can turn a conflict into an unambiguous POI assignment.
        internal Dictionary<int, int> FollowLocal()
        {
            var keep = new HashSet<int>(Rows.Where(r => r.Conflict && r.Choice == 0).Select(r => r.Id));
            return Incoming.Ships.Where(s => s.Sea == 0 || keep.Contains(s.Id)).ToDictionary(s => s.Id, s => s.Sea);
        }

        internal FleetSnapshot Result()
        {
            Incoming.VerifyCurrent();
            return Merge(current, plan, Incoming, FollowLocal());
        }

        // Reused when an earlier operation is deleted. Only tags inherited from
        // the local roster should follow a change in the preceding assignments.
        internal static FleetSnapshot Merge(Roster current, EventPlan plan, Roster incoming, Dictionary<int, int> follow)
        {
            var local = current.Ships.ToDictionary(s => s.Id);
            var next = plan.WithSettings(plan.Name, plan.Labels);
            foreach (var old in current.Ships)
                if (old.Sea > 0) next.Absent[old.Id] = old.Sea;
                else next.Absent.Remove(old.Id);
            int highest = 0;
            byte[] csv = incoming.Render(s => {
                Ship old;
                local.TryGetValue(s.Id, out old);
                int original;
                int tag = s.Sea;
                if (follow.TryGetValue(s.Id, out original))
                {
                    int inherited = PreviousTag(old, plan, s.Id);
                    tag = inherited == 0 ? original : inherited;
                }
                highest = Math.Max(highest, tag);
                next.Absent.Remove(s.Id);
                return tag;
            });
            while (next.Labels.Count < highest) next.Labels.Add(EventPlan.DefaultLabel(next.Labels.Count + 1));
            return new FleetSnapshot(csv, next.ForRoster(plan, highest));
        }
    }
}
