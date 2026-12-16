using System.Collections.Generic;

namespace Kcs
{
    // Eligibility in the game, independent of the current equipment and event assignments.
    // See the linked compatibility table in README.md. Match the complete remodel name.
    internal sealed class Landing
    {
        public static readonly Landing Both = new Landing(0, "双对陆", "#6A39B6", "#F0E8FF",
            "可携带大发系和特型内火艇系");
        public static readonly Landing Daihatsu = new Landing(1, "仅大发", "#00755F", "#DEF6EE",
            "两类舟艇中仅可携带大发系");
        public static readonly Landing Special = new Landing(2, "仅内火艇", "#A75606", "#FFF1D9",
            "两类舟艇中仅可携带特型内火艇系");
        public static readonly Landing None = new Landing(3, "无舟艇适性", "#637388", "#F1F4F8",
            "大发系和特型内火艇系均不可带。其他对陆装备另计。");
        public static readonly Landing Unknown = new Landing(4, "未知", "#68798F", "#F1F4F8",
            "舟艇适性尚未确认。可右键编辑舰娘适性。");
        private static readonly Landing PartialDaihatsu = new Landing(1, "大发＋?", "#00755F", "#DEF6EE", "可带大发，内火艇未知");
        private static readonly Landing PartialSpecial = new Landing(2, "内火＋?", "#A75606", "#FFF1D9", "可带内火艇，大发未知");

        public static Landing From(bool? daihatsu, bool? special)
        {
            if (daihatsu == null || special == null)
                return daihatsu == true ? PartialDaihatsu : special == true ? PartialSpecial : Unknown;
            return daihatsu.Value ? (special.Value ? Both : Daihatsu) : special.Value ? Special : None;
        }

        public int Rank { get; private set; }
        public bool CanDaihatsu { get { return this == Both || this == Daihatsu || this == PartialDaihatsu; } }
        public bool CanSpecial { get { return this == Both || this == Special || this == PartialSpecial; } }
        public string Label { get; private set; }
        public string Foreground { get; private set; }
        public string Background { get; private set; }
        public string Description { get; private set; }

        private Landing(int rank, string label, string foreground, string background, string description)
        {
            Rank = rank;
            Label = label;
            Foreground = foreground;
            Background = background;
            Description = description;
        }

        private static readonly Dictionary<string, Landing> Remodels = new Dictionary<string, Landing>();

        static Landing()
        {
            // Destroyers
            Add(Both,
                "皐月改二", "文月改二", "吹雪改三護(六式)", "磯波改二", "浦波改二", "天霧改二丁",
                "Верный", "海風改二", "山風改二丁", "朝潮改二丁", "大潮改二", "満潮改二",
                "荒潮改二", "霰改二", "霞改二", "霞改二乙", "早潮改二", "清霜改二丁");
            Add(Daihatsu,
                "睦月改二", "如月改二", "三日月改", "吹雪改三", "白雪改二", "初雪改二",
                "深雪改二", "狭霧改二", "初霜改二", "有明改", "夕暮改", "村雨改二",
                "春雨改二", "江風改二", "早潮改", "天津風改二", "谷風丁改", "巻雲改二",
                "玉波改", "玉波改二", "涼波改二", "涼波改二補", "早霜改二", "梅改");
            Add(Special,
                "白露改二", "時雨改三", "山風改二", "黒潮改二", "親潮改二", "雪風改二",
                "浦風丁改", "風雲改二", "長波改二補", "藤波改二", "早波改二", "浜波改二",
                "沖波改二", "朝霜改二", "朝霜改二補");

            // Other classes
            Add(Both,
                "長門改二", "大和改二重", "扶桑改二補", "山城改二補", "鳳翔改二戦", "最上改二特",
                "龍田改二", "球磨改二丁", "多摩改二", "由良改二", "鬼怒改二", "阿武隈改二",
                "夕張改二特", "北上改三", "神威改", "千歳", "千歳改", "千歳甲", "千代田",
                "千代田改", "千代田甲", "瑞穂", "瑞穂改", "日進改", "日進甲", "秋津洲改",
                "三隈改二特", "Commandant Teste改", "神威改母", "速吸改", "神州丸",
                "神州丸改", "あきつ丸", "あきつ丸改", "熊野丸改");
            Add(Daihatsu,
                "Gambier Bay Mk.II", "雲鷹改", "雲鷹改二", "Gotland andra", "日進",
                "宗谷", "宗谷(特務艦)", "宗谷(灯台補給船)", "宗谷(南極観測船)", "大泊", "大泊改", "熊野丸");
            Add(Special,
                "陸奥改二", "榛名改二丙", "霧島改二丙", "扶桑改二", "山城改二", "能代改二",
                "矢矧改二", "矢矧改二乙", "第百一号輸送艦", "第百一号輸送艦改");
        }

        private static void Add(Landing fit, params string[] names)
        {
            foreach (string name in names) Remodels.Add(PinyinQuery.Fold(name), fit);
        }

        public static Landing Lookup(string nameKey, string typeKey)
        {
            if (typeKey == "潜水舰" || typeKey == "潜水空母")
                return nameKey == "まるゆ" ? None : Special;

            Landing fit;
            return Remodels.TryGetValue(nameKey, out fit) ? fit : None;
        }
    }
}
