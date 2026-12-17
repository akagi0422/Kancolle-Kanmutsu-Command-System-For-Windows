using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Kcs
{
    internal sealed class Ship
    {
        public int Id { get; internal set; }
        public string Name { get; internal set; }
        public string Kana { get; internal set; }
        public string Type { get; internal set; }
        public int Speed { get; internal set; }
        public int Level { get; internal set; }
        public int Sea { get; internal set; }
        public int? Asw { get; internal set; }
        public int? Luck { get; internal set; }
        internal string[] Fields { get; set; }
    }

    internal sealed class Roster
    {
        // Filenames are startup hints only. A POI update can change a file's encoding in place.
        private static readonly string[] DefaultFiles = {
            "KanmutsuListGBK.csv", "KanmutsuListUTF8.csv", "KanmutsuListUTF-8.csv", "KanmutsuList.csv"
        };
        private static readonly byte[] Utf8Bom = Encoding.UTF8.GetPreamble();

        // Keep immutable source coordinates in file order, independent of display sorting.
        private sealed class Row
        {
            public Ship Ship;
            public int Start, End, OriginalSea;
        }

        private readonly List<Row> rows = new List<Row>();
        private string source;
        private byte[] saved;
        private Encoding encoding;

        public string FilePath { get; private set; }
        public string EncodingName { get { return encoding.CodePage == 936 ? "GBK" : "UTF-8"; } }
        internal string EncodingLabel
        {
            get { return encoding.CodePage == 936 ? EncodingName :
                EncodingName + (HasUtf8Bom ? "（带 BOM）" : "（无 BOM）"); }
        }
        private bool HasUtf8Bom { get; set; }
        public List<Ship> Ships { get; private set; }
        internal byte[] Data { get { return saved; } }
        internal string[] Columns { get; private set; }

        private Roster() { }

        internal static string FindDefault(string directory)
        {
            foreach (string folder in new[] { directory, Path.Combine(directory, "..") })
            {
                foreach (string name in DefaultFiles)
                {
                    string path = Path.Combine(folder, name);
                    if (File.Exists(path)) return Path.GetFullPath(path);
                }
            }
            return null;
        }

        public static Roster Load(string path)
        {
            return FromBytes(path, File.ReadAllBytes(path));
        }

        internal static Roster FromBytes(string path, byte[] data)
        {
            var roster = new Roster { FilePath = Path.GetFullPath(path), saved = data };
            roster.Decode();
            roster.Parse();
            // Match CSVUsefulDataPick.c's strcmp on GBK bytes, even on non-Chinese Windows.
            roster.Ships = roster.rows.Select(r => r.Ship)
                .OrderBy(s => SortKey(s.Type), StringComparer.Ordinal)
                .ThenBy(s => SortKey(s.Name), StringComparer.Ordinal)
                .ThenByDescending(s => s.Level).ToList();
            return roster;
        }

        private static string SortKey(string value)
        {
            return BitConverter.ToString(Encoding.GetEncoding(936).GetBytes(value));
        }

        private void Decode()
        {
            // Keep the UTF-8 BOM, if present, as the first character of the template.
            HasUtf8Bom = saved.Take(Utf8Bom.Length).SequenceEqual(Utf8Bom);
            encoding = new UTF8Encoding(false, true);
            try { source = encoding.GetString(saved); }
            catch (DecoderFallbackException utf8Error)
            {
                if (HasUtf8Bom)
                    throw new InvalidDataException("名单带有 UTF-8 BOM，但内容含有无效的 UTF-8 字节。请从 POI 重新导出 CSV。", utf8Error);
                encoding = Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback,
                    DecoderFallback.ExceptionFallback);
                try { source = encoding.GetString(saved); }
                catch (DecoderFallbackException error)
                {
                    throw new InvalidDataException("无法读取名单，请使用 GBK 或 UTF-8 编码的 CSV。", error);
                }
            }
            if (!encoding.GetBytes(source).SequenceEqual(saved))
                throw new InvalidDataException("当前编码无法无损保存名单，请转换为 UTF-8 后重试。");
        }

        // Only accept known POI labels at the expected positions. Preserve the original
        // header text and delimiters in the source template when writing assignments.
        private static bool IsRosterHeader(List<string> cells)
        {
            if (cells.Count < 8) return false;
            string id = cells[0].Normalize(NormalizationForm.FormKC).Replace(" ", "");
            return (id == "舰ID" || id == "艦ID") &&
                (cells[1] == "舰名" || cells[1] == "艦名") &&
                (cells[4] == "出击海域" || cells[4] == "出擊海域" || cells[4] == "出撃海域") &&
                (cells[5] == "舰种" || cells[5] == "艦種") && cells[6] == "速力" &&
                (cells[7] == "等级" || cells[7] == "等級" || cells[7] == "レベル");
        }

        private void Parse()
        {
            int pos = HasUtf8Bom ? 1 : 0;
            int width = 0;
            int aswColumn = -1, luckColumn = -1;
            var ids = new HashSet<int>();
            while (pos < source.Length)
            {
                if (source[pos] == '\r' || source[pos] == '\n') { pos++; continue; }
                var row = new Row();
                var cells = ReadRecord(ref pos, row);
                if (width == 0)
                {
                    width = cells.Count;
                    Columns = cells.ToArray();
                    if (!IsRosterHeader(cells))
                        throw new InvalidDataException("已识别编码为 " + EncodingLabel +
                            "，但表头与 POI 名单不符。前八列应依次为舰 ID、舰名、假名、舰队、出击海域、舰种、速力、等级。");
                    // POI exports the current totals. Never add the equipment columns a second time.
                    aswColumn = cells.FindIndex(s => s == "对潜" || s == "對潛" || s == "対潜");
                    luckColumn = cells.FindIndex(s => s == "幸运" || s == "幸運" || s == "運");
                    continue;
                }

                string at = "第 " + (rows.Count + 2) + " 条记录";
                if (cells.Count != width) throw new InvalidDataException(at + "的列数与表头不同。");
                if (cells[1].Length == 0 || cells[5].Length == 0)
                    throw new InvalidDataException(at + "缺少舰名或舰种。");
                int id = Number(cells[0], 1, int.MaxValue, at + "的舰 ID");
                if (!ids.Add(id)) throw new InvalidDataException(at + "的舰 ID 重复：" + id);
                row.OriginalSea = cells[4] == "" || cells[4] == "NA" ? 0 :
                    Number(cells[4], 0, 998, at + "的出击海域（0–998）");
                row.Ship = new Ship {
                    Id = id, Name = cells[1], Kana = cells[2], Type = cells[5], Sea = row.OriginalSea,
                    Speed = Number(cells[6], 0, int.MaxValue, at + "的速力"),
                    Level = Number(cells[7], 1, int.MaxValue, at + "的等级"),
                    Asw = OptionalStat(cells, aswColumn),
                    Luck = OptionalStat(cells, luckColumn), Fields = cells.ToArray()
                };
                rows.Add(row);
            }
            if (rows.Count == 0) throw new InvalidDataException("名单中没有舰娘数据。");
        }

        // Older exports can omit these columns. Unknown values must remain distinct from zero.
        private static int? OptionalStat(List<string> cells, int column)
        {
            int value;
            if (column < 0 || !int.TryParse(cells[column], NumberStyles.None, CultureInfo.InvariantCulture, out value))
                return null;
            return value;
        }

        private static int Number(string text, int min, int max, string field)
        {
            int value;
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) ||
                value < min || value > max)
                throw new InvalidDataException(field + "无效。");
            return value;
        }

        // Quoted fields may contain commas, doubled quotes and line breaks. Keep the
        // boundaries inside the sea field's quotes so changing it preserves CSV style.
        private List<string> ReadRecord(ref int pos, Row row)
        {
            var cells = new List<string>();
            int n = source.Length;
            while (true)
            {
                bool quoted = pos < n && source[pos] == '"';
                if (quoted) pos++;
                int start = pos;
                while (pos < n)
                {
                    char c = source[pos];
                    if (!quoted && (c == ',' || c == '\r' || c == '\n')) break;
                    if (c == '"')
                    {
                        if (!quoted) throw new InvalidDataException("名单中有未转义的引号。");
                        if (pos + 1 == n || source[pos + 1] != '"') break;
                        pos++;
                    }
                    pos++;
                }
                if (cells.Count == 4) { row.Start = start; row.End = pos; }
                cells.Add(source.Substring(start, pos - start).Replace("\"\"", "\"").Trim());
                if (quoted)
                {
                    if (pos == n) throw new InvalidDataException("名单中有未闭合的引号。");
                    pos++;
                }
                if (pos == n || source[pos] == '\r' || source[pos] == '\n') return cells;
                if (source[pos++] != ',') throw new InvalidDataException("引号后缺少列分隔符。");
            }
        }

        public void VerifyCurrent()
        {
            if (!File.ReadAllBytes(FilePath).SequenceEqual(saved))
                throw new IOException("名单已在其他程序中更改。请按 F5 重新加载。");
        }

        public void Assign(IEnumerable<Ship> selection, int sea)
        {
            if (sea < 0 || sea > 998)
                throw new ArgumentOutOfRangeException("sea", "海域编号应在 0 到 998 之间。");
            var targets = new HashSet<Ship>(selection);
            if (!targets.IsSubsetOf(Ships)) throw new ArgumentException("选择的舰娘不属于当前名单。");
            if (targets.All(s => s.Sea == sea)) return;

            byte[] bytes = Render(s => targets.Contains(s) ? sea : s.Sea);
            WriteFile(FilePath, bytes, saved);
            saved = bytes;
            foreach (var ship in targets) ship.Sea = sea;
        }

        // Reuse the original CSV as a template, including unknown columns, BOM and quoting.
        internal byte[] Render(Func<Ship, int> getSea)
        {
            var text = new StringBuilder(source.Length);
            int pos = 0;
            foreach (var row in rows)
            {
                int value = getSea(row.Ship);
                if (value < 0 || value > EventPlan.Limit) throw new ArgumentOutOfRangeException("getSea");
                if (value == row.OriginalSea) continue;
                text.Append(source, pos, row.Start - pos);
                text.Append(value.ToString(CultureInfo.InvariantCulture));
                pos = row.End;
            }
            text.Append(source, pos, source.Length - pos);
            return encoding.GetBytes(text.ToString());
        }

        private string ReportPath(string path)
        {
            path = Path.GetFullPath(path);
            if (new[] { FilePath, FilePath + ".bak", FilePath + ".kcs.xml", FilePath + ".kcs.history", FilePath + ".kcs.lock" }
                .Contains(path, StringComparer.OrdinalIgnoreCase))
                throw new IOException("不能覆盖当前名单、备份或活动设置，请另选文件名。");
            return path;
        }

        internal void SaveWorkbook(string path, byte[] content)
        {
            path = ReportPath(path);
            if (!String.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase))
                throw new IOException("请使用 .xlsx 扩展名保存 Excel 工作簿。");
            WriteFile(path, content, null);
        }

        // Kept for parity checks against the original console's GBK report.
        public void Export(string path, string eventName, IList<string> labels)
        {
            path = ReportPath(path);
            if (labels.Count < Ships.Max(s => s.Sea) || labels.Count > 998)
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
            try { WriteFile(path, encoding.GetBytes(text.ToString()), null); }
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

        private static void WriteFile(string path, byte[] bytes, byte[] expected)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, bytes);
                if (expected != null)
                {
                    if (!File.ReadAllBytes(path).SequenceEqual(expected))
                        throw new IOException("名单已在其他程序中更改，请重新加载后再操作。");
                    File.Replace(temp, path, path + ".bak");
                }
                else if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
