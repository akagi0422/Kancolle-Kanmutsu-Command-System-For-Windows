using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace Kcs
{
    // Only the subset used by KCS is persisted. Master IDs identify forms, never owned ships.
    internal sealed class GameShip
    {
        internal readonly int Id;
        internal readonly FormRule Form;
        internal readonly string[] Notes;
        internal readonly Remodel Info;
        internal GameShip Next;
        internal ShipLine Line;
        internal string Label
        {
            get
            {
                if (Form.Name != "宗谷") return Form.Name;
                return Id == 699 ? "宗谷(特務艦)" : Id == 645 ? "宗谷(灯台補給船)" :
                    Id == 650 ? "宗谷(南極観測船)" : Form.Name;
            }
        }

        internal List<GameShip> Trail()
        {
            var seen = new HashSet<int>();
            var result = new List<GameShip>();
            for (var f = this; f != null && seen.Add(f.Id); f = f.Next) result.Add(f);
            return result;
        }

        internal GameShip(int id, FormRule form, string[] notes, Remodel info = null)
        {
            form.Validate();
            if (id <= 0 || form.Incomplete || form.Values[5].HasValue ||
                String.IsNullOrWhiteSpace(form.Kana) || form.Kana.Length > 120 || form.Kana.Any(Char.IsControl) ||
                notes.Length != 5 || notes.Any(n => n.Length > 1200 || n.Any(Char.IsControl)))
                throw new InvalidDataException("Start2 形态数据无效 " + form.Name);
            Id = id;
            Form = form;
            Notes = notes;
            Info = info;
        }

        internal XElement Write()
        {
            var item = new XElement("ship", new XAttribute("id", Id), new XAttribute("type", Form.Type),
                new XAttribute("name", Form.Name), new XAttribute("kana", Form.Kana),
                new XAttribute("fit", String.Concat(Form.Values.Take(5).Select(v => v == true ? "1" : "0"))));
            for (int i = 0; i < 5; i++)
                if (Notes[i] != "") item.Add(new XAttribute(FormRule.Fields[i], Notes[i]));
            if (Info != null) Info.Write(item);
            return item;
        }

        internal static GameShip Read(XElement item)
        {
            string flags = (string)item.Attribute("fit") ?? "";
            if (item.Name != "ship" || item.HasElements || !String.IsNullOrWhiteSpace(item.Value) ||
                flags.Length != 5 || flags.Any(c => c != '0' && c != '1'))
                throw new InvalidDataException("Start2 记录格式错误。");
            var values = new bool?[FormRule.Fields.Length];
            for (int i = 0; i < 5; i++) values[i] = flags[i] == '1';
            var form = new FormRule((string)item.Attribute("name"), (string)item.Attribute("type"),
                values, (string)item.Attribute("kana"));
            return new GameShip((int?)item.Attribute("id") ?? 0, form,
                FormRule.Fields.Take(5).Select(f => (string)item.Attribute(f) ?? "").ToArray(), Remodel.Read(item));
        }
    }

    internal sealed class GameCatalog
    {
        internal static readonly GameCatalog Empty = new GameCatalog(new GameShip[0]);
        internal readonly RemodelIndex Training;
        internal readonly Dictionary<int, GameShip> Ships = new Dictionary<int, GameShip>();
        internal readonly Dictionary<string, FormRule> Forms = new Dictionary<string, FormRule>();
        private readonly Dictionary<string, string[]> notes = new Dictionary<string, string[]>();
        private readonly Dictionary<string, string> ids = new Dictionary<string, string>();

        internal GameCatalog(IEnumerable<GameShip> entries)
        {
            foreach (var ship in entries)
            {
                if (Ships.ContainsKey(ship.Id)) throw new InvalidDataException("Start2 舰娘编号重复 #" + ship.Id);
                Ships.Add(ship.Id, ship);
            }
            // A retained, ability-only legacy record must not prevent installation of the new catalog.
            var known = Ships.Values.Where(s => s.Info != null).ToDictionary(s => s.Id);
            if (known.Count > 0) Training = new RemodelIndex(known);
            foreach (var group in Ships.Values.OrderBy(s => s.Id).GroupBy(s => s.Form.Key))
            {
                var first = group.First();
                var form = first.Form;
                var detail = first.Notes;
                if (group.Count() > 1)
                {
                    // POI may supply only a shared name. Only infer values agreed by every variant.
                    var values = (bool?[])form.Values.Clone();
                    detail = (string[])detail.Clone();
                    for (int i = 0; i < 5; i++)
                    {
                        if (group.Any(s => s.Form.Values[i] != values[i])) values[i] = null;
                        if (!values[i].HasValue || group.Any(s => s.Notes[i] != detail[i]))
                            detail[i] = "同名形态存在差异，请核对";
                    }
                    form = new FormRule(form.Name, form.Type, values, form.Kana);
                }
                Add(form, detail, String.Join(" / ", group.Select(s => s.Id)));
            }
            // Some POI exports disambiguate the three 宗谷 forms with these suffixes.
            Alias(699, "特務艦");
            Alias(645, "灯台補給船");
            Alias(650, "南極観測船");
        }

        private void Alias(int id, string suffix)
        {
            GameShip s;
            if (!Ships.TryGetValue(id, out s) || s.Form.Name != "宗谷") return;
            var alias = new FormRule("宗谷(" + suffix + ")", s.Form.Type, s.Form.Values, s.Form.Kana);
            if (!Forms.ContainsKey(alias.Key)) Add(alias, s.Notes, id.ToString());
        }

        private void Add(FormRule form, string[] detail, string numbers)
        {
            Forms.Add(form.Key, form);
            notes.Add(form.Key, detail);
            ids.Add(form.Key, numbers);
        }

        internal string Ids(string key)
        {
            string value;
            return ids.TryGetValue(key, out value) ? value : "";
        }

        internal string Note(string key, int i)
        {
            string[] value;
            return notes.TryGetValue(key, out value) ? value[i] : "";
        }

        internal string Detail(string key, params int[] fields)
        {
            return String.Join("，", fields.Where(i => Note(key, i) != "")
                .Select(i => FormRule.Labels[i] + " " + Note(key, i)));
        }

        internal XElement Write()
        {
            return new XElement("start2", Ships.Values.OrderBy(s => s.Id).Select(s => s.Write()));
        }

        internal static GameCatalog Read(XElement item)
        {
            if (!item.HasElements) throw new InvalidDataException("Start2 数据库为空。");
            return new GameCatalog(item.Elements().Select(GameShip.Read));
        }
    }
}
