using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace Kcs
{
    // Keyed by POI instance ID. Target zero means levelling alone.
    internal sealed class TrainingGoal
    {
        internal readonly int Target, Level, Priority;
        internal readonly string Name, Note;
        internal readonly bool Done;
        internal TrainingGoal(string name, int target, int level, int priority, string note, bool done = false)
        {
            if (String.IsNullOrWhiteSpace(name) || level < 1 || level > 999 || priority < 0 || priority > 2 ||
                target < 0 || (note != null && note.Length > 2000))
                throw new InvalidDataException("培养目标的舰名、等级、优先级或备注无效。");
            Name = name;
            Target = target;
            Level = level;
            Priority = priority;
            Note = (note ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            Done = done;
        }

        internal TrainingGoal Completed()
        {
            return new TrainingGoal(Name, Target, Level, Priority, Note, true);
        }

        internal XElement Write(int id)
        {
            return new XElement("goal", new XAttribute("id", id), new XAttribute("name", Name),
                new XAttribute("target", Target), new XAttribute("level", Level),
                new XAttribute("priority", Priority), new XAttribute("done", Done), Note);
        }
    }

    internal sealed class TrainingState
    {
        internal readonly HashSet<int> Ignored = new HashSet<int>(); // first master ID of the line
        internal readonly Dictionary<int, int> Pinned = new Dictionary<int, int>(); // instance → form
        internal readonly Dictionary<int, int> Held = new Dictionary<int, int>();
        internal readonly Dictionary<int, TrainingGoal> Goals = new Dictionary<int, TrainingGoal>();

        internal bool Empty { get { return Ignored.Count + Pinned.Count + Held.Count + Goals.Count == 0; } }

        internal TrainingState Copy()
        {
            var result = new TrainingState();
            result.Ignored.UnionWith(Ignored);
            foreach (var kv in Pinned) result.Pinned.Add(kv.Key, kv.Value);
            foreach (var kv in Held) result.Held.Add(kv.Key, kv.Value);
            foreach (var kv in Goals) result.Goals.Add(kv.Key, kv.Value);
            return result;
        }

        private static IEnumerable<XElement> Pairs(string name, Dictionary<int, int> values)
        {
            return values.OrderBy(k => k.Key).Select(k => new XElement(name, new XAttribute("id", k.Key),
                new XAttribute("form", k.Value)));
        }

        internal XElement Write()
        {
            return new XElement("training", Ignored.OrderBy(id => id).Select(id => new XElement("ignore", new XAttribute("id", id))),
                Pairs("pin", Pinned), Pairs("hold", Held), Goals.OrderBy(k => k.Key).Select(k => k.Value.Write(k.Key)));
        }

        internal void Read(XElement root)
        {
            if (root == null) return;
            foreach (var item in root.Elements())
            {
                int id = (int?)item.Attribute("id") ?? 0;
                if (id > 0)
                {
                    if (item.Name == "ignore" && Ignored.Add(id)) continue;
                    if (item.Name == "pin" || item.Name == "hold")
                    {
                        int form = (int?)item.Attribute("form") ?? 0;
                        var map = item.Name == "pin" ? Pinned : Held;
                        if (form > 0 && !map.ContainsKey(id)) { map.Add(id, form); continue; }
                    }
                    if (item.Name == "goal" && !Goals.ContainsKey(id))
                    {
                        Goals.Add(id, new TrainingGoal((string)item.Attribute("name"), (int)item.Attribute("target"),
                            (int)item.Attribute("level"), (int)item.Attribute("priority"), item.Value,
                            (bool?)item.Attribute("done") ?? false));
                        continue;
                    }
                }
                throw new InvalidDataException("舰队培养记录无效或重复。");
            }
        }

        private static void ReplayMap(Dictionary<int,int> map, Dictionary<int,int> old, Dictionary<int,int> next)
        {
            foreach (int id in old.Keys.Except(next.Keys)) map.Remove(id);
            foreach (var p in next)
                if (!old.ContainsKey(p.Key) || old[p.Key] != p.Value) map[p.Key] = p.Value;
        }

        internal void Replay(TrainingState old, TrainingState next)
        {
            Ignored.ExceptWith(old.Ignored.Except(next.Ignored));
            Ignored.UnionWith(next.Ignored.Except(old.Ignored));
            ReplayMap(Pinned, old.Pinned, next.Pinned);
            ReplayMap(Held, old.Held, next.Held);
            foreach (int id in old.Goals.Keys.Except(next.Goals.Keys)) Goals.Remove(id);
            foreach (var p in next.Goals)
            {
                TrainingGoal before;
                if (!old.Goals.TryGetValue(p.Key, out before)) Goals[p.Key] = p.Value;
                else if (!XNode.DeepEquals(before.Write(p.Key), p.Value.Write(p.Key)))
                {
                    // Completing a goal on import must not resurrect a deleted plan.
                    if (XNode.DeepEquals(before.Completed().Write(p.Key), p.Value.Write(p.Key)))
                    {
                        if (Goals.ContainsKey(p.Key) && Goals[p.Key].Target == p.Value.Target &&
                            Goals[p.Key].Level == p.Value.Level) Goals[p.Key] = Goals[p.Key].Completed();
                    }
                    else Goals[p.Key] = p.Value;
                }
            }
        }
    }
}
