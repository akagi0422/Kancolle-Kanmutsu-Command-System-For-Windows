using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace Kcs
{
    // A single order for the selector, class sorting and the strength window.
    internal sealed class ShipCategory : INotifyPropertyChanged
    {
        private static readonly string[][] Classes = {
            new[] { "戦艦", "战舰", "BB" }, new[] { "航空戦艦", "航空战舰", "BBV" },
            new[] { "正規空母", "正规空母", "CV" }, new[] { "装甲空母", "装甲空母", "CVB" },
            new[] { "軽空母", "轻空母", "CVL" }, new[] { "航空巡洋艦", "航空巡洋舰", "CAV" },
            new[] { "重巡洋艦", "重巡洋舰", "CA" }, new[] { "軽巡洋艦", "轻巡洋舰", "CL" },
            new[] { "重雷装巡洋艦", "重雷装巡洋舰", "CLT" }, new[] { "練習巡洋艦", "练习巡洋舰", "CT" },
            new[] { "駆逐艦", "驱逐舰", "DD" }, new[] { "海防艦", "海防舰", "DE" },
            new[] { "潜水空母", "潜水空母", "SSV" }, new[] { "潜水艦", "潜水舰", "SS" },
            new[] { "水上機母艦", "水上机母舰", "AV" }, new[] { "潜水母艦", "潜水母舰", "AS" },
            new[] { "揚陸艦", "扬陆舰", "LHA" }, new[] { "補給艦", "补给舰", "AO" },
            new[] { "工作艦", "工作舰", "AR" }
        };

        private static readonly Dictionary<string, int> Ranks = new Dictionary<string, int>();
        private static readonly HashSet<string> Codes = new HashSet<string>(Classes.Select(c => c[2]));

        static ShipCategory()
        {
            for (int i = 0; i < Classes.Length; i++)
                foreach (var label in Classes[i].Take(2))
                    Ranks[PinyinQuery.Fold(label)] = i;
        }

        internal static int Rank(string name) { return RankKey(PinyinQuery.Fold(name)); }

        internal static int RankKey(string key)
        {
            int rank;
            return Ranks.TryGetValue(key, out rank) ? rank : Classes.Length;
        }

        internal static string CodeFor(int rank) { return rank == Classes.Length ? "—" : Classes[rank][2]; }
        internal static bool IsCode(string query) { return Codes.Contains(query); }

        public string Name { get; private set; }
        public string Label { get; private set; }
        public string Code { get; private set; }
        public int Count { get; private set; }
        public event PropertyChangedEventHandler PropertyChanged;

        internal ShipCategory(string name)
        {
            int rank = Rank(name);
            Name = name;
            Label = rank == Classes.Length ? name : Classes[rank][1];
            Code = CodeFor(rank);
        }

        internal void ShowCount(int count)
        {
            if (Count == count) return;
            Count = count;
            if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("Count"));
        }
    }
}
