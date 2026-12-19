using System.Collections.Generic;
using System.Linq;

namespace Kcs
{
    // Snapshot of a ship's POI totals and its current remodel's equipment options.
    // The latter are independent of what the player has equipped. See README.md for sources.
    internal sealed class Capabilities
    {
        private static HashSet<string> Keys(params string[] values)
        {
            return new HashSet<string>(values.Select(PinyinQuery.Fold));
        }

        private static readonly HashSet<string> DrumClasses = Keys(
            "駆逐艦", "軽巡洋艦", "航空巡洋艦", "揚陸艦", "水上機母艦", "補給艦");
        private static readonly HashSet<string> NoDrums = Keys(
            "山汐丸", "山汐丸改", "しまね丸", "しまね丸改");
        private static readonly HashSet<string> ExtraDrums = Keys(
            "C.Cappellini改", "UIT-24", "伊503", "Luigi Torelli改", "UIT-25", "伊504",
            "Gambier Bay Mk.II", "鳳翔改二戦", "日枝丸改");

        private static readonly HashSet<string> BothClasses = Keys(
            "航空戦艦", "航空巡洋艦", "水上機母艦", "潜水空母");
        private static readonly HashSet<string> BothPlanes = Keys(
            "Italia", "Roma改", "Conte di Cavour nuovo", "Zara改", "Zara due", "Pola改",
            "大和改二", "大和改二重", "榛名改二乙", "青葉改偵", "北上改三", "由良改二", "由良改二偵",
            "球磨改二", "多摩改二", "矢矧改二乙", "速吸", "速吸改", "神威改母", "神州丸改", "迅鯨改", "長鯨改");
        private static readonly HashSet<string> Fighters = Keys(
            "大和改", "武蔵改", "武蔵改二", "長門改", "長門改二", "陸奥改", "陸奥改二",
            "比叡改二丙", "霧島改二丙", "神州丸");
        private static readonly HashSet<string> Bombers = Keys(
            "阿賀野改", "能代改", "能代改二", "矢矧改", "矢矧改二", "酒匂改", "Gotland", "Gotland改",
            "Gotland andra", "金剛改二丙", "榛名改二丙", "Richelieu Deux");
        private static readonly HashSet<string> FrenchBombers = Keys("Richelieu改", "Jean Bart改");
        private static readonly HashSet<string> BritishBombers = Keys("Valiant", "Valiant改");
        private static readonly HashSet<string> ZeroCapacity = Keys("神威", "平安丸");

        internal readonly AbilityRules Rules;
        internal readonly FormRule Form;
        public bool AswKnown { get; private set; }
        public int? AswGap { get; private set; }
        public bool OpeningAsw { get { return AswGap == 0; } }
        public bool HighLuck { get; private set; }
        public string AswTip { get; private set; }
        public string LuckTip { get; private set; }
        public bool Daihatsu { get; private set; }
        public bool Special { get { return Form.Values[1] == true; } }
        public bool TransportIncomplete { get { return Form.Values[0] == null || Form.Values[2] == null; } }
        public bool AirIncomplete { get { return Form.Values[3] == null || Form.Values[4] == null; } }
        public bool Drum { get; private set; }
        public bool Fighter { get; private set; }
        public bool Bomber { get; private set; }
        public string AirTip { get; private set; }
        public string TransportTip { get; private set; }
        public int TransportRank { get { return (Daihatsu ? 2 : 0) + (Drum ? 1 : 0); } }
        public int AirRank { get { return (Fighter ? 2 : 0) + (Bomber ? 1 : 0); } }
        public string TransportLabel { get { return TransportIncomplete ? (Daihatsu ? "大发＋?" : Drum ? "桶＋?" : "未知") :
            Daihatsu ? (Drum ? "大发＋桶" : "大发") : Drum ? "运输桶" : "—"; } }
        public string AirLabel { get { return AirIncomplete ? (Fighter ? "水战＋?" : Bomber ? "水爆＋?" : "未知") :
            Fighter ? (Bomber ? "水战＋水爆" : "水战") : Bomber ? "水爆" : "—"; } }

        internal static bool?[] BuiltIn(string name, string type)
        {
            var landing = Landing.Lookup(name, type);
            bool drum = (DrumClasses.Contains(type) && !NoDrums.Contains(name)) || ExtraDrums.Contains(name);
            bool both = BothClasses.Contains(type) || BothPlanes.Contains(name);
            bool capacity = !ZeroCapacity.Contains(name);
            bool fighter = both || Fighters.Contains(name) || (type == "潜水母舰" && name != "日枝丸");
            bool bomber = both || Bombers.Contains(name) || FrenchBombers.Contains(name) || BritishBombers.Contains(name);
            return new bool?[] { landing.CanDaihatsu, landing.CanSpecial, drum, capacity && fighter, capacity && bomber, null };
        }

        internal static string BuiltInLimit(FormRule form, int field)
        {
            if (field == 4 && FrenchBombers.Contains(form.NameKey)) return "仅限 Laté 298B";
            if (field == 4 && BritishBombers.Contains(form.NameKey)) return "仅限 Swordfish(水上機型)";
            if ((field == 3 || (field == 4 && form.NameKey == "神威")) && ZeroCapacity.Contains(form.NameKey))
                return "搭载数为 0";
            return "";
        }

        internal readonly GameShip Confirmed;

        public Capabilities(Ship ship, AbilityRules rules, GameShip confirmed)
        {
            Rules = rules;
            Confirmed = confirmed;
            Form = confirmed == null ? rules.Effective(new FormRule(ship.Name, ship.Type)) : rules.EffectiveFor(confirmed);
            int threshold = Form.TypeKey == "海防舰" ? rules.Escort : rules.Other;
            bool? specialAsw = Form.Values[5];
            AswKnown = specialAsw.HasValue || ship.Asw.HasValue;
            if (specialAsw.HasValue)
            {
                AswGap = specialAsw.Value ? 0 : (int?)null;
                AswTip = specialAsw.Value ? "自定义先制对潜，始终计入" : "自定义先制对潜，始终排除";
            }
            else
            {
                if (ship.Asw.HasValue) AswGap = System.Math.Max(0, threshold + 1 - ship.Asw.Value);
                AswTip = !ship.Asw.HasValue ? "名单中缺少有效的对潜值" :
                    "当前对潜 " + ship.Asw + "，需大于 " + threshold +
                    (OpeningAsw ? "，已达标" : "，还差 " + AswGap + " 点");
            }
            HighLuck = ship.Luck > rules.Luck;
            LuckTip = !ship.Luck.HasValue ? "名单中缺少有效的幸运值" :
                "当前幸运 " + ship.Luck + "，大于 " + rules.Luck + " 为高运";

            Daihatsu = Form.Values[0] == true;
            Drum = Form.Values[2] == true;
            Fighter = Form.Values[3] == true;
            Bomber = Form.Values[4] == true;
            TransportTip = PairTip(0, 2);
            AirTip = PairTip(3, 4);
            var patch = rules.Patch(Form.Key);
            if (rules.Game.Forms.ContainsKey(Form.Key))
            {
                AirTip += Restrictions(patch, 3, 4);
                TransportTip += Restrictions(patch, 0, 2);
                return;
            }
            if (patch == null || !patch.Values[4].HasValue)
            {
                string limit = BuiltInLimit(Form, 4);
                if (limit.StartsWith("仅限")) AirTip += "（水爆" + limit + "）";
            }
            if (ZeroCapacity.Contains(Form.NameKey) && !Fighter && !Bomber)
                AirTip += "（该形态的搭载数为 0）";
        }

        private string Restrictions(FormRule patch, params int[] fields)
        {
            string limits = Rules.Game.Detail(Form.Key, fields.Where(i => patch == null || !patch.Values[i].HasValue).ToArray());
            return limits == "" ? "" : "（" + limits + "）";
        }

        private string PairTip(int a, int b)
        {
            return FormRule.Labels[a] + " " + FormRule.Text(a, Form.Values[a]) + "，" +
                   FormRule.Labels[b] + " " + FormRule.Text(b, Form.Values[b]);
        }
    }
}
