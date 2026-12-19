using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace Kcs
{
    // One outgoing edge per master form. Costs belong to the direction, never the target alone.
    internal sealed class Remodel
    {
        internal static readonly string[] Materials = { "弹药", "钢材", "改装设计图", "试制甲板弹射器",
            "战斗详报", "新型航空兵装资材", "新型兵装资材", "海外舰最新技术", "新型高温高压缶" };
        internal static readonly string[] Extra = { "api_drawing_count", "api_catapult_count",
            "api_report_count", "api_aviation_mat_count", "api_arms_mat_count", "api_tech_count", "api_boiler_count" };
        internal readonly int Number, Next, Level, Speed, Luck, MaxLuck;
        internal readonly int[] Slots, Cost;

        internal Remodel(int number, int next, int level, int speed, int[] luck, int[] slots, int[] cost)
        {
            if (number <= 0 || next < 0 || level < 0 || (next == 0) != (level == 0) ||
                speed < 0 || luck.Length != 2 || luck[0] < 0 || luck[1] < luck[0] ||
                slots.Length > 32 || slots.Any(n => n < 0 || n > 10000) ||
                cost.Length != Materials.Length || cost.Any(n => n < 0 || n > 1000000))
                throw new InvalidDataException("改装资料无效，图鉴编号 " + number);
            Number = number;
            Next = next;
            Level = level;
            Speed = speed;
            Slots = slots;
            Luck = luck[0];
            MaxLuck = luck[1];
            Cost = cost;
        }

        internal static string Resources(IEnumerable<long> costs)
        {
            var parts = costs.Select((n, i) => n == 0 ? null : Materials[i] + " × " + n).Where(v => v != null);
            string text = String.Join("，", parts);
            return text == "" ? "—" : text;
        }

        internal string Expense { get { return Resources(Cost.Select(i => (long)i)); } }
        internal string Load { get { return Slots.Length == 0 ? "—" : String.Join(" / ", Slots); } }
        internal string Profile
        {
            get { return "图鉴 " + Number + "，速力 " + Speed + "，搭载 " + Load + "，基础运 " + Luck + "–" + MaxLuck; }
        }

        internal void Write(XElement item)
        {
            item.Add(new XAttribute("no", Number), new XAttribute("next", Next), new XAttribute("level", Level),
                new XAttribute("speed", Speed), new XAttribute("luck", Luck + "," + MaxLuck),
                new XAttribute("slots", String.Join(",", Slots)), new XAttribute("cost", String.Join(",", Cost)));
        }

        private static int[] List(XElement item, string key)
        {
            string value = (string)item.Attribute(key);
            if (value == null) throw new InvalidDataException("缺少改装资料 " + key);
            return value.Length == 0 ? new int[0] : value.Split(',').Select(Int32.Parse).ToArray();
        }

        internal static Remodel Read(XElement item)
        {
            if (item.Attribute("no") == null) return null;
            return new Remodel((int)item.Attribute("no"), (int)item.Attribute("next"), (int)item.Attribute("level"),
                (int)item.Attribute("speed"), List(item, "luck"), List(item, "slots"), List(item, "cost"));
        }
    }

    internal sealed class ShipLine
    {
        internal readonly List<GameShip> Forms = new List<GameShip>();
        internal GameShip First { get { return Forms[0]; } }
        internal readonly List<GameShip> Roots = new List<GameShip>();
        internal string Route
        {
            get
            {
                return String.Join("\n", Roots.Select(root => {
                    var trail = root.Trail();
                    var last = trail.Last();
                    return String.Join("", trail.Select(f => f.Label + (f.Next == null ? "" : "  → Lv." + f.Info.Level + "  "))) +
                        (last.Next == null ? "" : last.Next.Label + "（循环）");
                }));
            }
        }
    }

    // Group connected forms, including renamed ships and cycles with no unmodified starting node.
    internal sealed class RemodelIndex
    {
        internal readonly List<ShipLine> Lines = new List<ShipLine>();
        internal readonly Dictionary<string, List<GameShip>> Names = new Dictionary<string, List<GameShip>>();

        internal RemodelIndex(Dictionary<int, GameShip> ships)
        {
            var incoming = ships.Values.ToLookup(f => f.Info.Next);
            foreach (var form in ships.Values)
            {
                if (form.Info.Next != 0 && (!ships.TryGetValue(form.Info.Next, out form.Next) || form.Next == form))
                    throw new InvalidDataException("改装目标缺失或无效，Start2 #" + form.Id);
                Add(form.Form.NameKey, form);
                if (form.Label != form.Form.Name) Add(PinyinQuery.Fold(form.Label), form);
            }
            var visited = new HashSet<int>();
            foreach (var first in ships.Values.OrderBy(f => incoming.Contains(f.Id)).ThenBy(f => f.Info.Number).ThenBy(f => f.Id))
            {
                if (!visited.Add(first.Id)) continue;
                var line = new ShipLine();
                Lines.Add(line);
                line.Forms.Add(first);
                for (int i = 0; i < line.Forms.Count; i++)
                {
                    var f = line.Forms[i];
                    f.Line = line;
                    if (!incoming.Contains(f.Id)) line.Roots.Add(f);
                    if (f.Next != null && visited.Add(f.Next.Id)) line.Forms.Add(f.Next);
                    foreach (var prior in incoming[f.Id])
                        if (visited.Add(prior.Id)) line.Forms.Add(prior);
                }
                if (line.Roots.Count == 0) line.Roots.Add(first);
            }
        }

        private void Add(string key, GameShip form)
        {
            List<GameShip> list;
            if (!Names.TryGetValue(key, out list)) Names[key] = list = new List<GameShip>();
            if (!list.Contains(form)) list.Add(form);
        }
    }
}
