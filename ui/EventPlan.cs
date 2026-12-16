using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Kcs
{
    // Keep opaque sRGB values independent of WPF so the UI and Excel use identical colors.
    internal static class TagColors
    {
        internal static readonly string[] Palette = {
            "#2367C8", "#08816B", "#8752B6", "#BB542C", "#A43F73", "#137890",
            "#6D60C4", "#AE6708", "#427A3A", "#4766B8", "#B04055", "#007B7C", "#805499"
        };

        internal static string Default(int id) { return Palette[(id - 1) % Palette.Length]; }

        internal static string Normalize(string value)
        {
            string hex = (value ?? "").Trim();
            if (hex.StartsWith("#")) hex = hex.Substring(1);
            return hex.Length == 6 && hex.All(Uri.IsHexDigit) ? "#" + hex.ToUpperInvariant() : null;
        }

        private static double Linear(string color, int offset)
        {
            double v = Convert.ToInt32(color.Substring(offset, 2), 16) / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        internal static string TextFor(string color)
        {
            double luminance = 0.2126 * Linear(color, 1) + 0.7152 * Linear(color, 3) + 0.0722 * Linear(color, 5);
            return luminance > 0.179 ? "#000000" : "#FFFFFF";
        }
    }

    // Identity is the POI instance ID, even across sorting, levelling and remodels.
    internal sealed class ShipMark
    {
        public static readonly ShipMark Empty = new ShipMark(false, false, "");
        public bool Favorite { get; private set; }
        public bool Reserved { get; private set; }
        public string Note { get; private set; }
        public bool HasNote { get { return Note.Length > 0; } }
        public bool IsEmpty { get { return !Favorite && !Reserved && !HasNote; } }
        public string Preview { get { return Note.Replace('\n', ' '); } }

        public ShipMark(bool favorite, bool reserved, string note)
        {
            Favorite = favorite;
            Reserved = reserved;
            Note = string.IsNullOrWhiteSpace(note) ? "" : note.Replace("\r\n", "\n").Replace('\r', '\n');
        }
    }

    // The console stores numeric assignments only. Keep names, colors and marks in the GUI sidecar.
    internal sealed class EventPlan
    {
        internal const int Limit = 998;
        internal const string DefaultName = "活动海域";
        private const int MaxXmlBytes = 16 * 1024 * 1024;
        private readonly Dictionary<int, ShipMark> marks = new Dictionary<int, ShipMark>();
        private readonly Dictionary<int, string> colors = new Dictionary<int, string>();
        // Retain the planned tag for an ID missing from a later POI export.
        internal readonly Dictionary<int, int> Absent = new Dictionary<int, int>();
        private byte[] snapshot;
        private int savedLabels = 1;
        internal byte[] Data { get { return snapshot; } }
        internal IEnumerable<int> MarkIds { get { return marks.Keys; } }

        public string Name { get; private set; }
        public List<string> Labels { get; private set; }

        public EventPlan(string name, IEnumerable<string> labels)
        {
            Name = string.IsNullOrWhiteSpace(name) ? DefaultName : name.Trim();
            Labels = labels.Select((s, index) => string.IsNullOrWhiteSpace(s)
                ? DefaultLabel(index + 1) : s.Trim()).ToList();
            if (Labels.Count < 1 || Labels.Count > Limit)
                throw new InvalidDataException("贴条数量应在 1 到 998 之间。");
        }

        public static string DefaultLabel(int id) { return "贴条 " + id; }

        public string ColorFor(int id)
        {
            string color;
            return colors.TryGetValue(id, out color) ? color : TagColors.Default(id);
        }

        internal void SetColor(int id, string value)
        {
            if (id < 1 || id > Labels.Count) throw new ArgumentOutOfRangeException("id");
            string color = TagColors.Normalize(value);
            if (color == null) throw new InvalidDataException("贴条 " + id + " 的颜色应为 #RRGGBB 格式。");
            if (color == TagColors.Default(id)) colors.Remove(id);
            else colors[id] = color;
        }

        public ShipMark MarkFor(int id)
        {
            ShipMark mark;
            return marks.TryGetValue(id, out mark) ? mark : ShipMark.Empty;
        }

        public EventPlan WithSettings(string name, IEnumerable<string> labels)
        {
            var next = new EventPlan(name, labels);
            foreach (var pair in colors)
                if (pair.Key <= next.Labels.Count) next.colors.Add(pair.Key, pair.Value);
            foreach (var pair in marks) next.marks.Add(pair.Key, pair.Value);
            foreach (var pair in Absent) next.Absent.Add(pair.Key, pair.Value);
            return next;
        }

        // A null field keeps each ship's original value when editing a mixed selection.
        public EventPlan WithMarks(IEnumerable<int> ids, bool? favorite, bool? reserved, string note)
        {
            var next = WithSettings(Name, Labels);
            foreach (int id in ids)
            {
                if (id < 1) throw new ArgumentOutOfRangeException("ids");
                var old = MarkFor(id);
                var mark = new ShipMark(favorite ?? old.Favorite, reserved ?? old.Reserved, note ?? old.Note);
                if (mark.IsEmpty) next.marks.Remove(id);
                else next.marks[id] = mark;
            }
            return next;
        }

        public static EventPlan Default(int count)
        {
            return new EventPlan(DefaultName, Enumerable.Range(1, Math.Max(1, count)).Select(DefaultLabel));
        }

        public static EventPlan Load(string csv, int highestSea)
        {
            string path = csv + ".kcs.xml";
            if (!File.Exists(path)) return Default(highestSea);

            if (new FileInfo(path).Length > MaxXmlBytes)
                throw new InvalidDataException("活动配置文件过大。");
            return FromBytes(File.ReadAllBytes(path), highestSea);
        }

        internal static EventPlan FromBytes(byte[] data, int highestSea)
        {
            if (data == null) return Default(highestSea);
            if (data.Length > MaxXmlBytes) throw new InvalidDataException("活动配置文件过大。");
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null, MaxCharactersInDocument = MaxXmlBytes };
            using (var stream = new MemoryStream(data))
            using (var reader = XmlReader.Create(stream, settings))
            {
                XElement root = XElement.Load(reader);
                if (root.Name != "event")
                    throw new InvalidDataException("活动设置文件格式有误。");
                var plan = new EventPlan((string)root.Attribute("name"),
                    root.Elements("label").Select(x => x.Value));
                plan.snapshot = data;
                plan.savedLabels = plan.Labels.Count;
                int index = 0;
                foreach (var label in root.Elements("label"))
                {
                    index++;
                    var color = (string)label.Attribute("color");
                    if (color != null) plan.SetColor(index, color);
                }
                foreach (var element in root.Elements("ship"))
                {
                    int id = (int?)element.Attribute("id") ?? 0;
                    if (id < 1 || plan.marks.ContainsKey(id))
                        throw new InvalidDataException("活动配置中的舰 ID 无效或重复。");
                    plan.marks.Add(id, new ShipMark((bool?)element.Attribute("favorite") ?? false,
                        (bool?)element.Attribute("reserved") ?? false, (string)element.Element("note")));
                }
                foreach (var element in root.Elements("absent"))
                {
                    int id = (int?)element.Attribute("id") ?? 0;
                    int sea = (int?)element.Attribute("sea") ?? 0;
                    if (id < 1 || sea < 1 || sea > Limit || plan.Absent.ContainsKey(id))
                        throw new InvalidDataException("缺失舰娘的舰 ID 或贴条无效。");
                    plan.Absent.Add(id, sea);
                }
                while (plan.Labels.Count < highestSea)
                    plan.Labels.Add(DefaultLabel(plan.Labels.Count + 1));
                return plan;
            }
        }

        public void VerifyCurrent(string csv)
        {
            string path = csv + ".kcs.xml";
            if (snapshot == null ? File.Exists(path) :
                !File.Exists(path) || new FileInfo(path).Length != snapshot.Length ||
                !File.ReadAllBytes(path).SequenceEqual(snapshot))
                throw new IOException("活动设置或舰娘标记已在其他程序中更改。请按 F5 重新加载。");
        }

        // Labels inferred from a CSV would otherwise vanish when its highest tag is released.
        internal byte[] ForRoster(EventPlan previous, int highest)
        {
            if (highest < Labels.Count && previous.savedLabels < Labels.Count) return Serialize();
            return SerializeUnlessUnchanged(previous);
        }

        internal byte[] SerializeUnlessUnchanged(EventPlan previous)
        {
            var bytes = Serialize();
            return bytes.SequenceEqual(previous.Serialize()) ? previous.Data : bytes;
        }

        internal byte[] Serialize()
        {
            var root = new XElement("event", new XAttribute("name", Name),
                Labels.Select((s, i) => new XElement("label",
                    colors.ContainsKey(i + 1) ? new XAttribute("color", colors[i + 1]) : null, s)));
            foreach (var entry in marks.OrderBy(p => p.Key))
            {
                var mark = entry.Value;
                if (mark.IsEmpty) continue;
                var element = new XElement("ship", new XAttribute("id", entry.Key));
                if (mark.Favorite) element.Add(new XAttribute("favorite", true));
                if (mark.Reserved) element.Add(new XAttribute("reserved", true));
                if (mark.HasNote) element.Add(new XElement("note", mark.Note));
                root.Add(element);
            }
            foreach (var pair in Absent.OrderBy(p => p.Key))
                root.Add(new XElement("absent", new XAttribute("id", pair.Key), new XAttribute("sea", pair.Value)));
            using (var stream = new MemoryStream())
            {
                root.Save(stream);
                if (stream.Length > MaxXmlBytes)
                    throw new InvalidDataException("活动配置文件过大，请缩短备注。");
                return stream.ToArray();
            }
        }

        public void Save(string csv, EventPlan previous = null)
        {
            string path = csv + ".kcs.xml";
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                byte[] data = Serialize();
                File.WriteAllBytes(temp, data);
                if (previous != null) previous.VerifyCurrent(csv);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                snapshot = data;
                savedLabels = Labels.Count;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
