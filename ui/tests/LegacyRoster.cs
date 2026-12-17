using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Kcs
{
    // Only the console parity and direct file round-trip tests need these operations.
    // The desktop app writes roster data through FleetHistory and exports Excel.
    internal sealed partial class Roster
    {
        public void Assign(IEnumerable<Ship> selection, int sea)
        {
            if (sea < 0 || sea > EventPlan.Limit)
                throw new ArgumentOutOfRangeException("sea", "海域编号应在 0 到 998 之间。");
            var targets = new HashSet<Ship>(selection);
            if (!targets.IsSubsetOf(Ships)) throw new ArgumentException("选择的舰娘不属于当前名单。");
            if (targets.All(s => s.Sea == sea)) return;

            byte[] bytes = Render(s => targets.Contains(s) ? sea : s.Sea);
            AtomicFile.Write(FilePath, bytes, VerifyCurrent, true);
            saved = bytes;
            foreach (var ship in targets) ship.Sea = sea;
        }

        // Kept for parity checks against the original console's GBK report.
        public void Export(string path, string eventName, IList<string> labels)
        {
            path = ReportPath(path);
            if (labels.Count < Ships.Max(s => s.Sea) || labels.Count > EventPlan.Limit)
                throw new InvalidDataException("请检查贴条数量，确保所有已分配海域都包含在内。");

            var text = new StringBuilder();
            if (encoding.CodePage == 65001) text.Append('\uFEFF');
            text.AppendLine(Quote(eventName + " 锁船表"));
            var areas = Ships.ToLookup(s => s.Sea);
            for (int i = 0; i < labels.Count; i++)
            {
                text.AppendLine(Quote(labels[i]));
                text.AppendLine("艦种,艦名,等级");
                if (!areas.Contains(i + 1)) text.AppendLine("未分配");
                foreach (var ship in areas[i + 1])
                    text.AppendLine(Quote(ship.Type) + "," + Quote(ship.Name) + "," +
                        ship.Level.ToString(CultureInfo.InvariantCulture));
            }
            try { AtomicFile.Write(path, encoding.GetBytes(text.ToString())); }
            catch (EncoderFallbackException error)
            {
                throw new InvalidDataException("活动或贴条名称中含有无法用 " + EncodingName + " 保存的字符。", error);
            }
        }

        private static string Quote(string text)
        {
            if (text.IndexOfAny(new[] { '"', ',', '\r', '\n' }) < 0) return text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }
    }

    internal sealed partial class EventPlan
    {
        public void Save(string csv, EventPlan previous = null)
        {
            var data = Serialize();
            AtomicFile.Write(csv + Suffix, data, () => { if (previous != null) previous.VerifyCurrent(csv); });
            snapshot = data;
            savedLabels = Labels.Count;
        }
    }
}
