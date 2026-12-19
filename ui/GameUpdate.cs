using System;
using System.Collections.Generic;
using System.Linq;

namespace Kcs
{
    // Prepare a separate draft. Neither checking for updates nor selecting a strategy writes files.
    internal sealed class GameUpdate
    {
        internal readonly AbilityRules Original, Keep, Replace;
        internal readonly int Received, Retained, Conflicts, Migrated;
        internal readonly List<AbilityChange> Protected = new List<AbilityChange>();
        internal readonly List<AbilityChange> Missing = new List<AbilityChange>();
        internal readonly List<AbilityChange> Changes;

        internal GameUpdate(AbilityRules current, GameCatalog incoming)
        {
            if (current.Game.Training != null && incoming.Training == null)
                throw new System.IO.InvalidDataException("文件缺少改装资料。请导入完整的 Start2.json。");
            Original = current;
            Received = incoming.Ships.Count;
            var missing = current.Game.Ships.Values.Where(s => !incoming.Ships.ContainsKey(s.Id)).ToList();
            Retained = missing.Count;
            foreach (var ship in missing.OrderBy(s => s.Id))
                Missing.Add(new AbilityChange(ship.Form.Name + "  /  " + ship.Form.Type, "Start2 #" + ship.Id,
                    "本次未提供，沿用原资料", "沿用"));
            Keep = current.Copy();
            // Build new nodes so a preview can never relink the installed version's routes.
            Keep.Game = Retained == 0 ? incoming : new GameCatalog(incoming.Ships.Values.Concat(missing)
                .Select(f => new GameShip(f.Id, f.Form, f.Notes, f.Info)));

            // Follow an unambiguous rename by master ID without deleting any rule for old POI names.
            foreach (var ship in incoming.Ships.Values)
            {
                GameShip old;
                string key = ship.Form.Key;
                if (!current.Game.Ships.TryGetValue(ship.Id, out old) || old.Form.Key == key ||
                    current.Game.Forms.ContainsKey(key) || Keep.Game.Forms.ContainsKey(old.Form.Key) ||
                    current.Game.Ids(old.Form.Key) != ship.Id.ToString() || Keep.Game.Ids(key) != ship.Id.ToString()) continue;
                var patch = current.Patch(old.Form.Key);
                if (patch == null || current.Patch(key) != null) continue;
                Keep.Set(new FormRule(ship.Form.Name, ship.Form.Type, patch.Values));
                Migrated++;
            }

            Replace = Keep.Copy();
            foreach (var form in incoming.Forms.Values.OrderBy(f => f.Name))
            {
                var patch = Keep.Patch(form.Key);
                if (patch == null) continue;
                var values = (bool?[])patch.Values.Clone();
                var local = new List<string>();
                var game = new List<string>();
                for (int i = 0; i < 5; i++)
                {
                    var value = Keep.Game.Forms[form.Key].Values[i];
                    if (!values[i].HasValue || !value.HasValue || values[i] == value) continue;
                    local.Add(Label(i, values[i], ""));
                    game.Add(Label(i, value, Keep.Game.Note(form.Key, i)));
                    // Inherit future game updates again. Never unpin a matching explicit override.
                    values[i] = null;
                    Conflicts++;
                }
                if (local.Count == 0) continue;
                Protected.Add(new AbilityChange(form.Name + "  /  " + form.Type,
                    String.Join("，", local), String.Join("，", game), "冲突"));
                Replace.Set(new FormRule(patch.Name, patch.Type, values));
            }
            Changes = current.ChangesTo(Keep).ToList();
        }

        private static string Label(int i, bool? value, string note)
        {
            return FormRule.Labels[i] + " " + FormRule.Text(i, value) + (note == "" ? "" : "（" + note + "）");
        }

        private static string Summary(FormRule form, GameCatalog data)
        {
            if (form == null) return "未收录";
            return form.Kana + "　" + String.Join("，", Enumerable.Range(0, 5)
                .Select(i => Label(i, form.Values[i], data.Note(form.Key, i))));
        }

        internal static IEnumerable<AbilityChange> Compare(GameCatalog before, GameCatalog after)
        {
            foreach (var item in CompareTraining(before, after)) yield return item;
            // Adding the master-ID index itself is meaningful even if all built-in flags match.
            bool install = before.Ships.Count == 0 || after.Ships.Count == 0;
            if (install && before.Ships.Count != after.Ships.Count)
                yield return new AbilityChange("游戏资料来源", Description(before), Description(after), "资料");
            foreach (string key in before.Forms.Keys.Union(after.Forms.Keys).OrderBy(k => k, StringComparer.Ordinal))
            {
                FormRule a, b;
                if (!before.Forms.TryGetValue(key, out a)) FormCatalog.All.TryGetValue(key, out a);
                if (!after.Forms.TryGetValue(key, out b)) FormCatalog.All.TryGetValue(key, out b);
                var form = a ?? b;
                string title = form.Name + "  /  " + form.Type;
                if (a == null || b == null)
                {
                    // Full catalogs report additions once, by master ID and ship line.
                    if (a == null && before.Training != null && after.Training != null &&
                        after.Ships.Values.Any(s => s.Form.Key == key && !before.Ships.ContainsKey(s.Id))) continue;
                    yield return new AbilityChange(title, Summary(a, before), Summary(b, after),
                        a == null ? "新增" : "移除");
                    continue;
                }
                var left = new List<string>();
                var right = new List<string>();
                if (a.Name != b.Name || a.Type != b.Type)
                {
                    left.Add(a.Name + " / " + a.Type);
                    right.Add(b.Name + " / " + b.Type);
                }
                if (a.Kana != b.Kana) { left.Add(a.Kana); right.Add(b.Kana); }
                if (!install && before.Ids(key) != after.Ids(key))
                {
                    left.Add(before.Ids(key) == "" ? "内置" : "#" + before.Ids(key));
                    right.Add(after.Ids(key) == "" ? "内置" : "#" + after.Ids(key));
                }
                int metadata = left.Count;
                for (int i = 0; i < 5; i++)
                {
                    string prior = before.Forms.ContainsKey(key) ? before.Note(key, i) : Capabilities.BuiltInLimit(a, i);
                    string next = after.Forms.ContainsKey(key) ? after.Note(key, i) : Capabilities.BuiltInLimit(b, i);
                    if (a.Values[i] == b.Values[i] && prior == next) continue;
                    left.Add(Label(i, a.Values[i], prior));
                    right.Add(Label(i, b.Values[i], next));
                }
                if (left.Count > 0)
                    yield return new AbilityChange(title, String.Join("，", left), String.Join("，", right),
                        left.Count == metadata ? "资料" : "适性");
            }
        }

        private static string Route(GameShip f)
        {
            return f.Next == null ? "最终形态" : "Lv." + f.Info.Level + " → " + f.Next.Label + " #" + f.Next.Id;
        }

        private static IEnumerable<AbilityChange> CompareTraining(GameCatalog before, GameCatalog after)
        {
            if (before.Training == null || after.Training == null)
            {
                if (before.Training != after.Training)
                    yield return new AbilityChange("舰队培养资料",
                        before.Training == null ? "未安装" : before.Training.Lines.Count + " 名舰娘",
                        after.Training == null ? "未安装" : after.Training.Lines.Count + " 名舰娘", "改装");
                yield break;
            }
            foreach (var f in after.Ships.Values)
            {
                if (f.Info == null) continue;
                GameShip old;
                string title = f.Label + "  #" + f.Id;
                if (!before.Ships.TryGetValue(f.Id, out old) || old.Info == null)
                {
                    bool isNew = !f.Line.Forms.Any(x => before.Ships.ContainsKey(x.Id)) && f.Line.First == f;
                    yield return new AbilityChange(title, "未收录", f.Form.Type + "  " + Route(f) + "  " + f.Info.Expense,
                        isNew ? "新舰" : "新形态");
                    continue;
                }
                if (old.Form.Type != f.Form.Type)
                    yield return new AbilityChange(title, old.Form.Type, f.Form.Type, "舰种");
                if (old.Info.Profile != f.Info.Profile)
                    yield return new AbilityChange(title, old.Info.Profile, f.Info.Profile, "属性");
                if (Route(old) != Route(f))
                    yield return new AbilityChange(title, Route(old), Route(f), "改装");
                if (!old.Info.Cost.SequenceEqual(f.Info.Cost))
                    yield return new AbilityChange(title, old.Info.Expense, f.Info.Expense, "资源");
            }
        }

        private static string Description(GameCatalog game)
        {
            return game.Ships.Count == 0 ? "内置资料" : "Start2 · " + game.Ships.Count + " 条舰娘记录";
        }
    }
}
