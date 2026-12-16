using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Kcs
{
    // Immutable copies of the two on-disk files. Null XML means the file was absent.
    internal sealed class FleetSnapshot
    {
        internal readonly byte[] Csv, Xml;

        internal FleetSnapshot(byte[] csv, byte[] xml) { Csv = csv; Xml = xml; }
        internal FleetSnapshot(Roster roster, EventPlan plan) : this(roster.Data, plan.Data) { }

        internal static bool Same(byte[] a, byte[] b)
        {
            return ReferenceEquals(a, b) || (a != null && b != null && a.Length == b.Length && a.SequenceEqual(b));
        }

        internal bool SameAs(FleetSnapshot other) { return Same(Csv, other.Csv) && Same(Xml, other.Xml); }

        internal void Read(string path, out Roster roster, out EventPlan plan)
        {
            roster = Roster.FromBytes(path, Csv);
            plan = EventPlan.FromBytes(Xml, roster.Ships.Max(s => s.Sea));
        }
    }

    internal enum EditKind { Assign, Reset, Marks, Settings, Import, Restore, External, Archive }

    internal sealed class HistoryEntry
    {
        internal readonly EditKind Kind;
        internal readonly DateTime Time;
        internal readonly FleetSnapshot State;
        internal readonly Dictionary<int, int> Follow;
        public string Name { get; private set; }
        public string Detail { get; private set; }
        public string When { get { return Time.ToLocalTime().ToString("yyyy-MM-dd  HH:mm:ss"); } }

        internal HistoryEntry(EditKind kind, string name, string detail, FleetSnapshot state,
            Dictionary<int, int> follow = null, DateTime? time = null)
        {
            Kind = kind;
            Name = name;
            Detail = detail;
            State = state;
            Follow = follow;
            Time = time ?? DateTime.UtcNow;
        }

        // Removing a row must not roll back later unrelated changes. Replay each later
        // edit's original ID/field differences against its new predecessor.
        internal HistoryEntry Replay(string path, FleetSnapshot before, FleetSnapshot prior)
        {
            if (prior.SameAs(before) || Kind == EditKind.Restore || Kind == EditKind.External) return this;
            Roster oldRoster, edited, current;
            EventPlan oldPlan, after, plan;
            before.Read(path, out oldRoster, out oldPlan);
            State.Read(path, out edited, out after);
            prior.Read(path, out current, out plan);
            FleetSnapshot next;
            switch (Kind)
            {
                case EditKind.Import:
                    next = RosterUpdate.Merge(current, plan, edited, Follow);
                    break;
                case EditKind.Assign:
                case EditKind.Reset:
                    var oldTags = oldRoster.Ships.ToDictionary(s => s.Id, s => s.Sea);
                    var targets = edited.Ships.Where(s => oldTags[s.Id] != s.Sea).ToDictionary(s => s.Id, s => s.Sea);
                    int highest = 0;
                    var csv = current.Render(s => {
                        int tag = Kind == EditKind.Reset ? 0 : targets.ContainsKey(s.Id) ? targets[s.Id] : s.Sea;
                        highest = Math.Max(highest, tag);
                        return tag;
                    });
                    var tags = plan.WithSettings(plan.Name, plan.Labels);
                    if (Kind == EditKind.Reset) tags.Absent.Clear();
                    next = new FleetSnapshot(csv, tags.ForRoster(plan, highest));
                    break;
                case EditKind.Marks:
                    var marks = plan;
                    foreach (int id in oldPlan.MarkIds.Union(after.MarkIds))
                    {
                        var a = oldPlan.MarkFor(id);
                        var b = after.MarkFor(id);
                        if (a.Favorite == b.Favorite && a.Reserved == b.Reserved && a.Note == b.Note) continue;
                        marks = marks.WithMarks(new[] { id }, a.Favorite == b.Favorite ? (bool?)null : b.Favorite,
                            a.Reserved == b.Reserved ? (bool?)null : b.Reserved, a.Note == b.Note ? null : b.Note);
                    }
                    next = new FleetSnapshot(prior.Csv, marks.SerializeUnlessUnchanged(plan));
                    break;
                case EditKind.Settings:
                    var names = plan.Labels.ToList();
                    if (after.Labels.Count != oldPlan.Labels.Count)
                    {
                        names = names.Take(after.Labels.Count).ToList();
                        while (names.Count < after.Labels.Count) names.Add(EventPlan.DefaultLabel(names.Count + 1));
                    }
                    var changedColors = new List<int>();
                    for (int i = 0; i < after.Labels.Count; i++)
                    {
                        bool added = i >= oldPlan.Labels.Count;
                        bool rename = added || after.Labels[i] != oldPlan.Labels[i];
                        bool recolor = added || after.ColorFor(i + 1) != oldPlan.ColorFor(i + 1);
                        if (!rename && !recolor) continue;
                        while (names.Count <= i) names.Add(EventPlan.DefaultLabel(names.Count + 1));
                        if (rename) names[i] = after.Labels[i];
                        if (recolor) changedColors.Add(i + 1);
                    }
                    var settings = plan.WithSettings(oldPlan.Name == after.Name ? plan.Name : after.Name, names);
                    foreach (int id in changedColors) settings.SetColor(id, after.ColorFor(id));
                    next = new FleetSnapshot(prior.Csv, settings.SerializeUnlessUnchanged(plan));
                    break;
                default: throw new InvalidDataException("无法重放此操作。");
            }
            return new HistoryEntry(Kind, Name, Detail, next, Follow, Time);
        }
    }

    internal sealed class FleetHistory
    {
        internal readonly string Path;
        internal readonly List<HistoryEntry> Steps;
        internal readonly List<HistoryEntry> Archives;
        internal FleetSnapshot Baseline;
        internal int Cursor;
        private byte[] saved;
        internal FleetSnapshot Current { get { return At(Cursor); } }
        internal HistoryEntry Previous { get { return Cursor == 0 ? null : Steps[Cursor - 1]; } }
        internal HistoryEntry Next { get { return Cursor == Steps.Count ? null : Steps[Cursor]; } }

        private FleetSnapshot At(int cursor) { return cursor == 0 ? Baseline : Steps[cursor - 1].State; }

        private FleetHistory(string path, FleetSnapshot initial)
        {
            Path = path;
            Baseline = initial;
            Steps = new List<HistoryEntry>();
            Archives = new List<HistoryEntry>();
        }

        private FleetHistory(FleetHistory source) : this(source.Path, source.Baseline)
        {
            saved = source.saved;
            Steps.AddRange(source.Steps);
            Archives.AddRange(source.Archives);
            Cursor = source.Cursor;
        }

        internal static FleetHistory Open(Roster roster, EventPlan plan)
        {
            var actual = new FleetSnapshot(roster, plan);
            var log = new FleetHistory(roster.FilePath, actual);
            log.saved = HistoryStore.Load(log);
            if (!log.Current.SameAs(actual))
            {
                // Loading is read-only. A console edit or external export becomes a distinct
                // boundary, never a reason to silently write an older version back.
                log.Append(new HistoryEntry(EditKind.External, "外部更改", "名单或活动配置在程序外发生变化", actual));
            }
            return log;
        }

        private void Append(HistoryEntry entry)
        {
            Steps.RemoveRange(Cursor, Steps.Count - Cursor);
            Steps.Add(entry);
            Cursor++;
        }

        private void Publish(FleetHistory draft)
        {
            if (!draft.Current.SameAs(Current))
            {
                Roster check;
                EventPlan settings;
                draft.Current.Read(Path, out check, out settings);
            }
            byte[] bytes = HistoryStore.Commit(draft, Current, saved);
            saved = bytes;
            Cursor = draft.Cursor;
            Steps.Clear();
            Steps.AddRange(draft.Steps);
            Archives.Clear();
            Archives.AddRange(draft.Archives);
        }

        internal bool Record(EditKind kind, string name, string detail, FleetSnapshot next, Dictionary<int, int> follow = null)
        {
            if (next.SameAs(Current)) return false;
            var draft = new FleetHistory(this);
            draft.Append(new HistoryEntry(kind, name, detail, next, follow));
            Publish(draft);
            return true;
        }

        internal bool Move(bool redo)
        {
            if ((redo ? Next : Previous) == null) return false;
            var draft = new FleetHistory(this);
            draft.Cursor += redo ? 1 : -1;
            Publish(draft);
            return true;
        }

        internal void CreateArchive(string name)
        {
            if (String.IsNullOrWhiteSpace(name)) throw new ArgumentException("请填写存档名称。");
            var draft = new FleetHistory(this);
            Roster roster;
            EventPlan plan;
            Current.Read(Path, out roster, out plan);
            draft.Archives.Add(new HistoryEntry(EditKind.Archive, name.Trim(),
                plan.Name + "  ·  " + roster.Ships.Count + " 艘  ·  已分配 " + roster.Ships.Count(s => s.Sea > 0)
                + " 艘  ·  " + plan.Labels.Count + " 个贴条", Current));
            Publish(draft);
        }

        internal bool Restore(HistoryEntry archive)
        {
            if (!Archives.Contains(archive)) throw new InvalidOperationException("找不到此存档。");
            return Record(EditKind.Restore, "恢复活动存档", archive.Name + "  ·  " + archive.When, archive.State);
        }

        internal void Delete(HistoryEntry entry)
        {
            var draft = new FleetHistory(this);
            if (!draft.Archives.Remove(entry))
            {
                int index = Steps.IndexOf(entry);
                if (index < 0) throw new InvalidOperationException("找不到此记录。");
                draft.Steps.RemoveAt(index);
                if (index < Cursor) draft.Cursor--;
                for (int i = index; i < draft.Steps.Count; i++)
                    draft.Steps[i] = Steps[i + 1].Replay(Path, At(i + 1), draft.At(i));
            }
            Publish(draft);
        }
    }
}
