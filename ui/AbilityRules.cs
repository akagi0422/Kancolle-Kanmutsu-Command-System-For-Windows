using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Kcs
{
    // The order here is shared by the XML format, change preview and the two editors.
    internal sealed class FormRule
    {
        internal static readonly string[] Fields = { "daihatsu", "special", "drum", "fighter", "bomber", "asw" };
        internal static readonly string[] Labels = { "大发", "内火艇", "运输桶", "水战", "水爆", "先制对潜" };
        internal readonly string Name, Type, Kana, NameKey, TypeKey, Key;
        internal readonly bool?[] Values;

        internal FormRule(string name, string type, bool?[] values = null, string kana = "")
        {
            Name = (name ?? "").Trim();
            Type = (type ?? "").Trim();
            Kana = kana;
            NameKey = PinyinQuery.Fold(Name);
            TypeKey = PinyinQuery.Fold(Type);
            Key = TypeKey + "\t" + NameKey;
            Values = values ?? new bool?[Fields.Length];
        }

        internal static string KeyOf(Ship ship)
        {
            return PinyinQuery.Fold(ship.Type) + "\t" + PinyinQuery.Fold(ship.Name);
        }

        internal void Validate()
        {
            if (NameKey.Length == 0 || TypeKey.Length == 0 || Name.Length > 100 || Type.Length > 40 ||
                Name.Any(Char.IsControl) || Type.Any(Char.IsControl))
                throw new InvalidDataException("请填写完整舰名和舰种。舰名最多 100 个字符，舰种最多 40 个字符。");
            if (Values.Length != Fields.Length) throw new InvalidDataException("适性项目数量错误。");
        }

        internal static string Text(int field, bool? value)
        {
            if (field == 5) return !value.HasValue ? "按阈值" : value.Value ? "必定" : "禁用";
            return !value.HasValue ? "未知" : value.Value ? "可带" : "不可带";
        }

        internal FormRule Overlay(FormRule patch)
        {
            if (patch == null) return this;
            return new FormRule(Name, Type, Values.Select((v, i) => patch.Values[i] ?? v).ToArray(), Kana);
        }

        internal bool Incomplete { get { return Values.Take(5).Any(v => !v.HasValue); } }
        internal bool Matches(PinyinQuery query)
        {
            return query.Text.Length == 0 || query.Matches(NameKey) || query.Matches(TypeKey) ||
                Name.IndexOf(query.Text, StringComparison.OrdinalIgnoreCase) >= 0 ||
                Kana.IndexOf(query.Text, StringComparison.OrdinalIgnoreCase) >= 0 ||
                ShipCategory.CodeFor(ShipCategory.RankKey(TypeKey)).Equals(query.Text, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static class FormCatalog
    {
        internal static readonly Dictionary<string, FormRule> All = Read();

        private static Dictionary<string, FormRule> Read()
        {
            var forms = new Dictionary<string, FormRule>();
            using (var input = new StreamReader(typeof(FormCatalog).Assembly.GetManifestResourceStream("Kcs.ShipForms.txt")))
            {
                string line;
                while ((line = input.ReadLine()) != null)
                {
                    string[] f = line.Split('\t');
                    var entry = new FormRule(f[1], f[0], Capabilities.BuiltIn(PinyinQuery.Fold(f[1]),
                        PinyinQuery.Fold(f[0])), f[2]);
                    forms.Add(entry.Key, entry);
                }
            }
            return forms;
        }

        internal static FormRule Baseline(FormRule form)
        {
            FormRule entry;
            return All.TryGetValue(form.Key, out entry) ? entry : new FormRule(form.Name, form.Type, kana: form.Kana);
        }
    }

    // Never mutate a published version. Edits and imports build a separate candidate.
    internal sealed class AbilityRules
    {
        internal readonly Dictionary<string, FormRule> Custom = new Dictionary<string, FormRule>();
        internal GameCatalog Game = GameCatalog.Empty;
        internal int Luck = 30, Escort = 60, Other = 100;
        internal int Version;
        internal DateTime Updated = DateTime.MinValue;
        internal string Source = "内置规则（2026-12-15）";
        public string Caption
        {
            get { return "v" + Version + "    " + (Version == 0 ? "" : Updated.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + "    ") + Source; }
        }
        internal string Thresholds { get { return "高运 > " + Luck + "，海防舰对潜 > " + Escort + "，其他对潜 > " + Other; } }
        internal string AswHint { get { return "海防舰 > " + Escort + "，其他 > " + Other; } }
        internal bool HasAswRules { get { return Custom.Values.Any(c => c.Values[5].HasValue); } }

        internal void SetThresholds(int escort, int other, int luck)
        {
            if (new[] { escort, other, luck }.Any(i => i < 0 || i > 999))
                throw new InvalidDataException("阈值应为 0 到 999 之间的整数。");
            Escort = escort;
            Other = other;
            Luck = luck;
        }

        internal AbilityRules Copy()
        {
            var result = new AbilityRules { Luck = Luck, Escort = Escort, Other = Other,
                Version = Version, Updated = Updated, Source = Source, Game = Game };
            foreach (var entry in Custom) result.Custom.Add(entry.Key, entry.Value);
            return result;
        }

        internal FormRule Patch(string key)
        {
            FormRule row;
            return Custom.TryGetValue(key, out row) ? row : null;
        }

        internal Dictionary<string, FormRule> Catalog()
        {
            var result = new Dictionary<string, FormRule>(FormCatalog.All);
            foreach (var pair in Game.Forms) result[pair.Key] = pair.Value;
            return result;
        }

        internal FormRule Baseline(FormRule form)
        {
            FormRule game;
            return Game.Forms.TryGetValue(form.Key, out game) ? game : FormCatalog.Baseline(form);
        }

        internal FormRule Effective(FormRule form)
        {
            return Baseline(form).Overlay(Patch(form.Key));
        }

        // A confirmed individual form can refine a shared name (e.g. 宗谷).
        internal FormRule EffectiveFor(GameShip ship)
        {
            var rule = ship.Form.Overlay(Patch(ship.Form.Key));
            if (ship.Label == ship.Form.Name) return rule;
            var alias = new FormRule(ship.Label, rule.Type, rule.Values, rule.Kana);
            return alias.Overlay(Patch(alias.Key));
        }

        internal int OverwrittenBy(AbilityRules next)
        {
            return Custom.Values.Sum(rule => {
                var after = next.Patch(rule.Key);
                return rule.Values.Where((v,i) => v.HasValue && (after == null || v != after.Values[i])).Count();
            });
        }

        internal void Set(FormRule rule)
        {
            rule.Validate();
            if (rule.Values.All(v => v == null)) Custom.Remove(rule.Key);
            else Custom[rule.Key] = rule;
        }

        internal AbilityRules Merge(AbilityRules incoming, bool preferLocal, bool thresholds)
        {
            var next = Copy();
            foreach (var rule in incoming.Custom.Values)
            {
                var existing = Patch(rule.Key);
                next.Set(existing == null ? rule : preferLocal ? rule.Overlay(existing) : existing.Overlay(rule));
            }
            if (thresholds) next.SetThresholds(incoming.Escort, incoming.Other, incoming.Luck);
            return next;
        }

        internal IEnumerable<AbilityChange> ChangesTo(AbilityRules next)
        {
            if (Game != next.Game)
                foreach (var change in GameUpdate.Compare(Game, next.Game)) yield return change;
            if (Thresholds != next.Thresholds)
                yield return new AbilityChange("全局阈值", Thresholds, next.Thresholds);
            foreach (var key in Custom.Keys.Union(next.Custom.Keys).OrderBy(k => k))
            {
                var a = Patch(key);
                var b = next.Patch(key);
                var form = a ?? b;
                var baseline = Baseline(form);
                var updated = next.Baseline(form);
                var left = new List<string>();
                var right = new List<string>();
                for (int i = 0; i < FormRule.Fields.Length; i++)
                {
                    bool? av = a == null ? null : a.Values[i];
                    bool? bv = b == null ? null : b.Values[i];
                    if (av == bv) continue;
                    left.Add(Describe(i, av, baseline));
                    right.Add(Describe(i, bv, updated));
                }
                if (left.Count > 0) yield return new AbilityChange(form.Name + "  /  " + form.Type,
                    String.Join("，", left), String.Join("，", right), "自定义");
            }
        }

        private static string Describe(int i, bool? value, FormRule baseline)
        {
            return FormRule.Labels[i] + " " + FormRule.Text(i, value ?? baseline.Values[i]) +
                (value.HasValue ? "" : "（默认）");
        }
    }

    internal sealed class AbilityChange
    {
        public string Name { get; private set; }
        public string Before { get; private set; }
        public string After { get; private set; }
        public string Kind { get; private set; }
        internal AbilityChange(string name, string before, string after, string kind = "全局")
        {
            Kind = kind;
            Name = name;
            Before = before;
            After = after;
        }
    }
}
