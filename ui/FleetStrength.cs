using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Kcs
{
    internal enum GroupKind { Fleet, Landing, Asw, Luck, Transport, Type }

    internal sealed class StrengthLine
    {
        public GroupKind Kind { get; private set; }
        public string Name { get; private set; }
        public string Code { get; private set; }
        public string Color { get; private set; }
        public string Hint { get; private set; }
        public int Total { get; private set; }
        public int Assigned { get { return Total - Remaining; } }
        public int Remaining { get; private set; }
        public int Reserved { get { return Remaining - Available; } }
        public int Available { get; private set; }
        public bool HasData { get; private set; }
        public string Percent { get { return Total == 0 ? "—" : (100.0 * Remaining / Total).ToString("0") + "%"; } }
        public GridLength FreeWidth { get { return new GridLength(Available, GridUnitType.Star); } }
        public GridLength HoldWidth { get { return new GridLength(Reserved, GridUnitType.Star); } }
        public GridLength UsedWidth { get { return new GridLength(Total == 0 ? 1 : Assigned, GridUnitType.Star); } }

        internal StrengthLine(GroupKind kind, string name, IEnumerable<FleetRow> members,
            string color = "#248979", string hint = "", bool hasData = true)
        {
            Kind = kind;
            Name = name;
            Color = color;
            Hint = hint;
            var list = members.ToList();
            if (kind == GroupKind.Type) Code = list[0].Code;
            Total = list.Count;
            Remaining = list.Count(r => r.Remaining);
            Available = list.Count(r => r.Available);
            HasData = hasData;
            if (!hasData) Hint = "名单中缺少该属性的有效数值";
        }
    }

    // The dashboard always uses the entire roster and the current equipment snapshot.
    internal sealed class FleetStrength
    {
        public string EventName { get; private set; }
        public StrengthLine Fleet { get; private set; }
        public StrengthLine[] Abilities { get; private set; }
        public StrengthLine[] Types { get; private set; }
        public string Coverage { get; private set; }

        public FleetStrength(IList<FleetRow> rows, string eventName)
        {
            EventName = eventName;
            Fleet = new StrengthLine(GroupKind.Fleet, "全舰队", rows);
            var rules = rows.Count > 0 ? rows[0].Skills.Rules : new AbilityRules();
            int aswMissing = rows.Count(r => !r.Skills.AswKnown);
            int luckMissing = rows.Count(r => !r.Ship.Luck.HasValue);
            Abilities = new[] {
                new StrengthLine(GroupKind.Landing, "对陆舰", rows.Where(r => r.CanLand),
                    "#7441BD", "可带大发系或特型内火艇系"),
                new StrengthLine(GroupKind.Asw, "先制对潜舰", rows.Where(r => r.Skills.OpeningAsw),
                    "#087C7A", rules.AswHint + (rules.HasAswRules ? "，特殊设置优先" : ""), aswMissing < rows.Count),
                new StrengthLine(GroupKind.Luck, "高运舰", rows.Where(r => r.Skills.HighLuck),
                    "#AE640B", "当前幸运值大于 " + rules.Luck, luckMissing < rows.Count),
                new StrengthLine(GroupKind.Transport, "运输舰", rows.Where(r => r.CanTransport),
                    "#3268C9", "可带大发系或运输桶")
            };
            Types = rows.GroupBy(r => r.Ship.Type).Select(g => new StrengthLine(GroupKind.Type, g.Key, g))
                .OrderBy(t => ShipCategory.Rank(t.Name)).ThenBy(t => t.Name).ToArray();
            Coverage = aswMissing + luckMissing == 0 ? "同一艘可计入多项能力　·　对潜按当前装备统计" :
                "缺少对潜 " + aswMissing + " 艘、幸运 " + luckMissing + " 艘，缺失值不计入对应能力";
            int unknown = rows.Count(r => r.Skills.Form.Incomplete);
            if (unknown > 0) Coverage = unknown + " 艘适性待确认，仅统计已确认项。" + Coverage;
        }
    }
}
