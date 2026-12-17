using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace Kcs
{
    internal sealed class FilterChoice : INotifyPropertyChanged
    {
        public string Title { get; private set; }
        public string Color { get; private set; }
        public string Hint { get; private set; }
        public int Count { get; private set; }
        public bool Unrestricted { get; private set; }
        public Func<FleetRow, bool> Includes { get; private set; }
        public event PropertyChangedEventHandler PropertyChanged;

        public FilterChoice(string title, string color, string hint, Func<FleetRow, bool> includes)
        {
            Title = title;
            Color = color;
            Hint = hint;
            Unrestricted = includes == null;
            Includes = includes ?? (r => true);
        }

        public void UpdateCount(int value)
        {
            if (value == Count) return;
            Count = value;
            if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("Count"));
        }

        public override string ToString() { return Title; }

        internal void Describe(string title, string hint)
        {
            if (Title == title && Hint == hint) return;
            Title = title;
            Hint = hint;
            if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(""));
        }
    }

    internal sealed class CapabilityFilters
    {
        public FilterChoice AnyLanding { get { return LandingOptions[1]; } }
        public FilterChoice AnyTransport { get { return TransportOptions[1]; } }
        public FilterChoice Reserved { get { return MarkOptions[2]; } }
        public FilterChoice Unreserved { get { return MarkOptions[4]; } }

        public readonly FilterChoice[] LandingOptions = {
            new FilterChoice("全部", "#2F64DB", "不限制舟艇适性", null),
            new FilterChoice("有适性", "#17649A", "可携带至少一类舟艇", r => r.CanLand),
            new FilterChoice("双对陆", Landing.Both.Foreground, Landing.Both.Description, r => r.Ability == Landing.Both),
            new FilterChoice("可带大发", Landing.Daihatsu.Foreground, "包含双对陆和仅大发", r => r.Skills.Daihatsu),
            new FilterChoice("可带内火艇", Landing.Special.Foreground, "包含双对陆和仅内火艇",
                r => r.Skills.Special),
            new FilterChoice("无舟艇适性", Landing.None.Foreground, Landing.None.Description, r => r.Ability == Landing.None),
            new FilterChoice("未知", Landing.Unknown.Foreground, "尚未确认能否携带舟艇", r => r.Ability == Landing.Unknown)
        };

        public int AswBonus { get; set; }
        public readonly FilterChoice Asw;
        private readonly FilterChoice[][] groups;
        public CapabilityFilters()
        {
            Asw = new FilterChoice("先制对潜", "#087475", "", r => r.Skills.AswGap <= AswBonus);
            groups = new[] { LandingOptions, TransportOptions, AirOptions, MarkOptions, new[] { Asw }, new[] { Luck } };
            Describe(new AbilityRules());
        }

        public readonly FilterChoice Luck = new FilterChoice("高运", "#9B5A06", "", r => r.Skills.HighLuck);

        internal void Describe(AbilityRules rules)
        {
            Asw.Describe("先制对潜", rules.AswHint + "。特殊形态优先使用自定义设置，可试算换装净增值。");
            Luck.Describe("高运 > " + rules.Luck, "按 POI 的幸运值筛选，等于 " + rules.Luck + " 点不计入高运。");
        }

        private const string Neutral = "#526882";
        public readonly FilterChoice[] MarkOptions = {
            new FilterChoice("舰娘标记", Neutral, "显示所有舰娘", null),
            new FilterChoice("关键舰娘", "#A36305", "仅查看星标收藏", r => r.Mark.Favorite),
            new FilterChoice("保留至后段", "#7D47AD", "仅查看已保留的舰娘", r => r.Mark.Reserved),
            new FilterChoice("有备注", "#225FC1", "仅查看填写过备注的舰娘", r => r.Mark.HasNote),
            new FilterChoice("未保留", "#137259", "排除已保留至后段的舰娘", r => !r.Mark.Reserved),
            new FilterChoice("有标记", Neutral, "有星标、保留标记或备注", r => !r.Mark.IsEmpty)
        };

        private const string Transport = "#137259";
        private const string Air = "#265CBA";
        public readonly FilterChoice[] TransportOptions = {
            new FilterChoice("输送能力", Neutral, "不限输送装备。按大发系和运输桶的搭载适性判断。", null),
            new FilterChoice("有输送适性", Transport, "可带大发系或运输桶", r => r.CanTransport),
            new FilterChoice("可带大发", Transport, "包括也能带运输桶的舰娘", r => r.Skills.Daihatsu),
            new FilterChoice("可带运输桶", Transport, "包括也能带大发系的舰娘", r => r.Skills.Drum),
            new FilterChoice("大发＋运输桶", Transport, "两类输送装备都能带", r => r.Skills.Daihatsu && r.Skills.Drum),
            new FilterChoice("无输送适性", Neutral, "两类均不可带", r => !r.CanTransport && !r.Skills.TransportIncomplete),
            new FilterChoice("未知", Neutral, "尚未确认输送适性", r => !r.CanTransport && r.Skills.TransportIncomplete)
        };
        public readonly FilterChoice[] AirOptions = {
            new FilterChoice("制空能力", Neutral, "不限水战、水爆搭载适性。", null),
            new FilterChoice("有制空适性", Air, "可搭载水战或水爆", r => r.Skills.Fighter || r.Skills.Bomber),
            new FilterChoice("可带水战", Air, "包括两类都可搭载的舰娘", r => r.Skills.Fighter),
            new FilterChoice("可带水爆", Air, "包括两类都可搭载的舰娘及限定机型", r => r.Skills.Bomber),
            new FilterChoice("水战＋水爆", Air, "水战和水爆都可搭载", r => r.Skills.Fighter && r.Skills.Bomber),
            new FilterChoice("无制空适性", Neutral, "无可用的水战、水爆搭载位", r => r.Skills.AirRank == 0 && !r.Skills.AirIncomplete),
            new FilterChoice("未知", Neutral, "尚未确认制空适性", r => r.Skills.AirRank == 0 && r.Skills.AirIncomplete)
        };

        // A preview ignores only its own group. Two failed groups exclude a ship
        // from every preview. Type counts ignore the type selection itself.
        public List<FleetRow> Apply(IEnumerable<FleetRow> candidates, List<ShipCategory> types,
            HashSet<string> selectedTypes, FilterChoice[] active)
        {
            var selected = groups.Select(g => g.FirstOrDefault(active.Contains)).ToArray();
            var visible = new List<FleetRow>();
            var byType = types.ToDictionary(t => t.Name, t => 0);
            var counts = groups.Select(g => new int[g.Length]).ToArray();
            foreach (var row in candidates)
            {
                int missed = -1, failures = 0;
                for (int i = 0; i < selected.Length; i++)
                {
                    if (selected[i] == null || selected[i].Includes(row)) continue;
                    missed = i;
                    if (++failures == 2) break;
                }
                if (failures == 2) continue;
                if (failures == 0) byType[row.Ship.Type]++;
                if (selectedTypes.Count != 0 && !selectedTypes.Contains(row.Ship.Type)) continue;
                if (failures == 0) visible.Add(row);
                for (int i = 0; i < groups.Length; i++)
                {
                    if (failures != 0 && i != missed) continue;
                    for (int j = 0; j < groups[i].Length; j++)
                    {
                        var choice = groups[i][j];
                        if (choice == selected[i] ? i != missed : choice.Includes(row)) counts[i][j]++;
                    }
                }
            }
            foreach (var type in types) type.ShowCount(byType[type.Name]);
            for (int i = 0; i < groups.Length; i++)
                for (int j = 0; j < groups[i].Length; j++) groups[i][j].UpdateCount(counts[i][j]);
            return visible;
        }
    }
}
