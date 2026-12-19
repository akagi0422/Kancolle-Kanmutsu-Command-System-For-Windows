using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace Kcs
{
    // Used by the sidebar, the destination list, and the badges in the table.
    internal sealed class Area
    {
        public int Id { get; private set; }
        public string Name { get; private set; }
        public int Count { get; private set; }
        public string Glyph { get; private set; }
        public string Title { get { return Prefix + Name; } }
        public string Prefix { get { return Id > 0 ? Id.ToString("D2") + "   " : ""; } }
        public Brush Marker { get; private set; }
        public Brush Foreground { get; private set; }

        public Area(int id, string name, int count, string glyph = null, string color = null)
        {
            Id = id;
            Name = name;
            Count = count;
            Glyph = glyph;
            if (id > 0)
            {
                color = color ?? TagColors.Default(id);
                Marker = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(TagColors.TextFor(color)));
            }
        }

        public override string ToString() { return Title; }
    }

    internal sealed class FleetRow
    {
        public int TypeRank { get; private set; }
        public Ship Ship { get; private set; }
        public Area Tag { get; private set; }
        public Landing Ability { get; private set; }
        public Capabilities Skills { get; private set; }
        public ShipMark Mark { get; private set; }
        public bool Remaining { get { return Ship.Sea == 0; } }
        public bool Available { get { return Remaining && !Mark.Reserved; } }
        public bool CanLand { get { return Skills.Daihatsu || Skills.Special; } }
        public bool CanTransport { get { return Skills.Daihatsu || Skills.Drum; } }
        public string Code { get; private set; }
        public string SpeedName { get { return SpeedText(Ship.Speed); } }
        public string LevelBrush { get { return Ship.Level >= 100 ? "#2C64C9" : "#263D59"; } }
        public string ShipTip
        {
            get
            {
                return Ship.Name + "   " + Ship.Kana + "   #" + Ship.Id +
                    (Mark.Favorite ? "   ★ 关键舰娘" : "") + (Mark.Reserved ? "   保留至后段" : "") +
                    (Mark.HasNote ? "\n" + Mark.Note : "");
            }
        }
        private readonly string noteKey;

        public FleetRow(Ship ship, Area tag, ShipMark mark, AbilityRules rules, FleetRow prior, GameShip confirmed)
        {
            Ship = ship;
            Tag = tag;
            Mark = mark;
            noteKey = PinyinQuery.Fold(mark.Note);
            Skills = prior != null && prior.Ship == ship && prior.Skills.Rules == rules && prior.Skills.Confirmed == confirmed ?
                prior.Skills : new Capabilities(ship, rules, confirmed);
            Ability = Landing.From(Skills.Form.Values[0], Skills.Form.Values[1]);
            TypeRank = ShipCategory.RankKey(Skills.Form.TypeKey);
            Code = ShipCategory.CodeFor(TypeRank);
        }

        public static string SpeedText(int speed)
        {
            switch (speed)
            {
                case 5: return "低速";
                case 10: return "高速";
                case 15: return "高速+";
                case 20: return "最速";
                default: return "速力";
            }
        }

        public bool Matches(PinyinQuery search)
        {
            string query = search.Text;
            if (query.Length == 0) return true;
            if (query.StartsWith("#")) return Ship.Id.ToString() == query.Substring(1);
            // Preserve unambiguous type shortcuts even when the same initials occur in names.
            if (ShipCategory.IsCode(query)) return Code == query;
            return Ship.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   Ship.Kana.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   Ship.Id.ToString().Contains(query) || Code.Equals(query, StringComparison.OrdinalIgnoreCase) ||
                   search.Matches(Skills.Form.NameKey) || search.Matches(Skills.Form.TypeKey, whole: true) ||
                   (Mark.HasNote && (Mark.Note.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     search.Matches(noteKey)));
        }

        public override string ToString() { return ShipTip; }

        internal static List<FleetRow> Order(IEnumerable<FleetRow> visible, string order, bool descending)
        {
            Func<FleetRow, object> key;
            switch (order)
            {
                case "Id": key = r => r.Ship.Id; break;
                case "Name": key = r => r.Ship.Name; break;
                case "Type": key = r => r.TypeRank; break;
                case "Speed": key = r => r.Ship.Speed; break;
                case "Sea": key = r => r.Ship.Sea; break;
                case "Ability": key = r => r.Ability.Rank; break;
                case "Asw": key = r => r.Ship.Asw; break;
                case "Luck": key = r => r.Ship.Luck; break;
                case "Transport": key = r => r.Skills.TransportRank; break;
                case "Air": key = r => r.Skills.AirRank; break;
                default: key = r => r.Ship.Level; break;
            }

            // Keep missing POI values at the end in either direction.
            var knownFirst = visible.OrderBy(r => key(r) == null);
            var ordered = descending ? knownFirst.ThenByDescending(key) : knownFirst.ThenBy(key);
            if (order == "Type") ordered = ordered.ThenBy(r => r.Ship.Type);
            switch (order)
            {
                case "Type": case "Ability": case "Transport": case "Air": case "Asw": case "Luck":
                    return ordered.ThenBy(r => r.Ship.Name).ThenByDescending(r => r.Ship.Level).ToList();
                case "Name": return ordered.ThenByDescending(r => r.Ship.Level).ToList();
                default: return ordered.ToList();
            }
        }
    }
}
