using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Kcs
{
    internal enum CellKind
    {
        Text, Number, Center, Muted, Tag, Star, Hold, Positive, Available, Emphasis, Remaining,
        FreeCount, Percent, Title, Subtitle, Header
    }

    internal sealed class ReportCell
    {
        internal readonly object Value;
        internal readonly CellKind Kind;
        internal readonly string Formula, Color;

        internal ReportCell(object value, CellKind kind, string formula = null, string color = null)
        {
            Value = value;
            Kind = kind;
            Formula = formula;
            Color = color;
        }

        internal static ReportCell Tag(string text, string color)
        {
            return new ReportCell(text, CellKind.Tag, color: color);
        }

        internal static ReportCell From(object value)
        {
            return value as ReportCell ?? new ReportCell(value, value is int ? CellKind.Number : CellKind.Text);
        }

        internal string Display
        {
            get
            {
                return Kind == CellKind.Percent ? ((double)Value).ToString("0%", CultureInfo.InvariantCulture)
                    : Convert.ToString(Value, CultureInfo.InvariantCulture);
            }
        }
    }

    internal sealed class ReportSheet
    {
        internal const int HeaderRow = 5;
        internal readonly string Name, TabColor, Summary;
        internal readonly int FrozenColumns;
        internal readonly string[] Headers;
        internal readonly List<ReportCell[]> Rows = new List<ReportCell[]>();
        internal int NextRow { get { return HeaderRow + Rows.Count + 1; } }

        internal ReportSheet(string name, string tabColor, int frozenColumns, string summary, params string[] headers)
        {
            Name = name;
            TabColor = tabColor;
            FrozenColumns = frozenColumns;
            Summary = summary;
            Headers = headers;
        }

        internal void Add(params object[] values)
        {
            if (values.Length > Headers.Length || NextRow > 1048576)
                throw new InvalidDataException("工作表超出 Excel 可用范围。");
            Rows.Add(values.Select(ReportCell.From).ToArray());
        }

        // Excel widths are digit-based. Allow two units for full-width CJK characters
        // and additional space for filter buttons. Wrap notes and long tag names.
        private static int Measure(string line)
        {
            int units = 0;
            foreach (char c in line)
                units += c == '\t' ? 4 : c > 255 || "MW@%".IndexOf(c) >= 0 ? 2 : 1;
            return units;
        }

        internal int[] Widths()
        {
            var widths = Headers.Select(h => Math.Max(10, Measure(h) + 5)).ToArray();
            for (int i = 0; i < Headers.Length; i++)
            {
                int cap = Headers[i] == "备注" ? 44 : Headers[i] == "统计说明" ? 55 : 29;
                if (Headers[i] == "备注") widths[i] = 24;
                if (Headers[i] == "舰名" || Headers[i] == "贴条名称") widths[i] = 16;
                foreach (var row in Rows)
                {
                    if (row.Length <= i) continue;
                    int needed = row[i].Display.Split('\n').Max(s => Measure(s));
                    widths[i] = Math.Min(cap, Math.Max(widths[i], (int)Math.Ceiling(needed * 1.07) + 3));
                }
            }
            return widths;
        }

        internal static int Height(ReportCell[] cells, int[] widths)
        {
            int lines = 1;
            for (int i = 0; i < cells.Length; i++)
            {
                int fit = Math.Max(1, (int)((widths[i] - 2) / 1.07));
                int count = cells[i].Display.Split('\n').Sum(s => Math.Max(1, (Measure(s) + fit - 1) / fit));
                lines = Math.Max(lines, count);
            }
            return Math.Min(409, 5 + 15 * lines);
        }
    }

    // SpreadsheetML in an OPC package. WindowsBase ships with the desktop runtime.
    // Only trusted numeric cells can have formulas. All roster and user text is inlineStr.
    internal sealed class WorkbookWriter
    {
        private static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private const string Mime = "application/vnd.openxmlformats-officedocument.spreadsheetml.";
        private const string FontName = "Microsoft YaHei";
        private static readonly Regex EncodedChar = new Regex(@"_(?=[xX][\da-fA-F]{4}_)");
        private readonly XElement fills = new XElement(S + "fills");
        private readonly XElement formats = new XElement(S + "cellXfs");
        private readonly Dictionary<string, int> fillIds = new Dictionary<string, int>();
        private readonly Dictionary<string, int> formatIds = new Dictionary<string, int>();

        internal WorkbookWriter()
        {
            foreach (var type in new[] { "none", "gray125" })
                fills.Add(new XElement(S + "fill", new XElement(S + "patternFill", new XAttribute("patternType", type))));
            Style(new ReportCell(null, CellKind.Text), false);
        }

        private static string Rgb(string hex) { return "FF" + hex.Substring(1); }
        private static XElement Color(string hex) { return new XElement(S + "color", new XAttribute("rgb", Rgb(hex))); }
        private static XElement Val(string name, object value) { return new XElement(S + name, new XAttribute("val", value)); }

        private int Fill(string hex)
        {
            if (hex == null) return 0;
            int id;
            if (fillIds.TryGetValue(hex, out id)) return id;
            id = fillIds.Count + 2;
            fillIds.Add(hex, id);
            fills.Add(new XElement(S + "fill", new XElement(S + "patternFill",
                new XAttribute("patternType", "solid"),
                new XElement(S + "fgColor", new XAttribute("rgb", Rgb(hex))),
                new XElement(S + "bgColor", new XAttribute("indexed", 64)))));
            return id;
        }

        private int Style(ReportCell cell, bool stripe)
        {
            string key = cell.Kind + (stripe && cell.Kind != CellKind.Tag ? "-" : "") + cell.Color;
            int id;
            if (formatIds.TryGetValue(key, out id)) return id;
            string bg = stripe ? "#F4F7FB" : null, align = "center";
            int font = 0, border = 0, format = 0;
            bool wrap = true;
            switch (cell.Kind)
            {
                case CellKind.Title: font = 1; border = 1; align = "left"; wrap = false; break;
                case CellKind.Subtitle: font = 2; align = "left"; wrap = false; break;
                case CellKind.Header: font = 3; bg = "#E7EDF5"; break;
                case CellKind.Tag: bg = cell.Color; font = TagColors.TextFor(bg) == "#FFFFFF" ? 4 : 5; break;
                case CellKind.Text: align = "left"; break;
                case CellKind.Number: align = "right"; format = 1; break;
                case CellKind.Emphasis: align = "left"; font = 3; break;
                case CellKind.Muted: font = 2; break;
                case CellKind.Star: bg = "#FFF1CC"; font = 6; break;
                case CellKind.Hold: bg = "#F1EBFF"; font = 7; break;
                case CellKind.Positive: font = 8; break;
                case CellKind.Available: bg = "#E7F6F1"; font = 8; break;
                case CellKind.Remaining: bg = "#E8F0FE"; font = 9; align = "right"; format = 1; break;
                case CellKind.FreeCount: bg = "#E7F6F1"; font = 8; align = "right"; format = 1; break;
                case CellKind.Percent: format = 9; break;
            }
            id = formatIds.Count;
            formatIds.Add(key, id);
            formats.Add(new XElement(S + "xf", new XAttribute("numFmtId", format), new XAttribute("fontId", font),
                new XAttribute("fillId", Fill(bg)), new XAttribute("borderId", border), new XAttribute("xfId", 0),
                new XAttribute("applyNumberFormat", 1), new XAttribute("applyFont", 1), new XAttribute("applyFill", 1),
                new XAttribute("applyBorder", 1), new XAttribute("applyAlignment", 1),
                new XElement(S + "alignment", new XAttribute("horizontal", align), new XAttribute("vertical", "center"),
                    new XAttribute("wrapText", wrap ? 1 : 0))));
            return id;
        }

        private static XElement Font(string color, bool bold = false, int size = 10)
        {
            return new XElement(S + "font", bold ? new XElement(S + "b") : null, Val("sz", size),
                Color(color), Val("name", FontName), Val("family", 2));
        }

        private static XElement Border(bool rule)
        {
            return new XElement(S + "border", new XElement(S + "left"), new XElement(S + "right"),
                new XElement(S + "top"), rule ? new XElement(S + "bottom", new XAttribute("style", "thin"),
                    Color("#87A3C7")) : new XElement(S + "bottom"), new XElement(S + "diagonal"));
        }

        private XElement Styles()
        {
            formats.SetAttributeValue("count", formatIds.Count);
            fills.SetAttributeValue("count", fillIds.Count + 2);
            return new XElement(S + "styleSheet",
                new XElement(S + "fonts", new XAttribute("count", 10),
                    Font("#253954"), Font("#162F51", true, 14), Font("#526680"), Font("#1D3859", true),
                    Font("#FFFFFF", true), Font("#000000", true), Font("#8A5505", true), Font("#69409A", true),
                    Font("#116957", true), Font("#2058AA", true)),
                fills, new XElement(S + "borders", new XAttribute("count", 2), Border(false), Border(true)),
                new XElement(S + "cellStyleXfs", new XAttribute("count", 1), new XElement(S + "xf",
                    new XAttribute("numFmtId", 0), new XAttribute("fontId", 0), new XAttribute("fillId", 0),
                    new XAttribute("borderId", 0))),
                formats, new XElement(S + "cellStyles", new XAttribute("count", 1), new XElement(S + "cellStyle",
                    new XAttribute("name", "Normal"), new XAttribute("xfId", 0), new XAttribute("builtinId", 0))));
        }

        private static string Column(int index)
        {
            string result = "";
            while (index > 0)
            {
                index--;
                result = (char)('A' + index % 26) + result;
                index /= 26;
            }
            return result;
        }

        private XElement Cell(string address, ReportCell item, bool stripe)
        {
            var c = new XElement(S + "c", new XAttribute("r", address), new XAttribute("s", Style(item, stripe)));
            if (item.Value == null) return c;
            if (item.Value is int || item.Value is long || item.Value is double)
            {
                if (item.Formula != null) c.Add(new XElement(S + "f", item.Formula));
                c.Add(new XElement(S + "v", item.Value));
            }
            else
            {
                string text = item.Display;
                if (text.Length == 0) return c;
                if (text.Length > 32767)
                    throw new InvalidDataException("单元格 " + address + " 超过 Excel 的 32767 字符限制，请缩短内容。");
                // Escape literal strings like "_x000A_" before Excel interprets them as control characters.
                text = EncodedChar.Replace(text, "_x005F_");
                c.SetAttributeValue("t", "inlineStr");
                c.Add(new XElement(S + "is", new XElement(S + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)));
            }
            return c;
        }

        private XElement Row(int index, int height, ReportCell[] cells, bool stripe = false)
        {
            return new XElement(S + "row", new XAttribute("r", index), new XAttribute("ht", height),
                new XAttribute("customHeight", 1), cells.Select((c, i) => Cell(Column(i + 2) + index, c, stripe)));
        }

        private static XElement SheetView(int frozen)
        {
            string next = Column(frozen + 1);
            string first = next + (ReportSheet.HeaderRow + 1);
            return new XElement(S + "sheetViews", new XElement(S + "sheetView",
                new XAttribute("showGridLines", 0), new XAttribute("workbookViewId", 0),
                new XElement(S + "pane", new XAttribute("xSplit", frozen), new XAttribute("ySplit", ReportSheet.HeaderRow),
                    new XAttribute("topLeftCell", first), new XAttribute("activePane", "bottomRight"),
                    new XAttribute("state", "frozen")),
                new XElement(S + "selection", new XAttribute("pane", "topRight")),
                new XElement(S + "selection", new XAttribute("pane", "bottomLeft")),
                new XElement(S + "selection", new XAttribute("pane", "bottomRight"),
                    new XAttribute("activeCell", first), new XAttribute("sqref", first))));
        }

        private static XElement Col(int index, int width)
        {
            return new XElement(S + "col", new XAttribute("min", index), new XAttribute("max", index),
                new XAttribute("width", width), new XAttribute("customWidth", 1));
        }

        private XElement Worksheet(string eventName, ReportSheet sheet)
        {
            int[] widths = sheet.Widths();
            string end = Column(widths.Length + 1) + Math.Max(ReportSheet.HeaderRow + 1, sheet.NextRow - 1);
            var data = new XElement(S + "sheetData",
                Row(1, 7, new ReportCell[0]),
                Row(2, 27, sheet.Headers.Select((h, i) =>
                    new ReportCell(i == 0 ? eventName + "　" + sheet.Name : null, CellKind.Title)).ToArray()),
                Row(3, 21, new[] { new ReportCell(sheet.Summary, CellKind.Subtitle) }),
                Row(4, 6, new ReportCell[0]),
                Row(ReportSheet.HeaderRow, 24, sheet.Headers.Select(h => new ReportCell(h, CellKind.Header)).ToArray()));
            for (int i = 0; i < sheet.Rows.Count; i++)
            {
                var row = sheet.Rows[i];
                data.Add(Row(i + ReportSheet.HeaderRow + 1, ReportSheet.Height(row, widths), row, i % 2 == 1));
            }
            return new XElement(S + "worksheet",
                new XElement(S + "sheetPr", new XElement(S + "tabColor", new XAttribute("rgb", Rgb(sheet.TabColor))),
                    new XElement(S + "pageSetUpPr", new XAttribute("fitToPage", 1))),
                new XElement(S + "dimension", new XAttribute("ref", "B2:" + end)),
                SheetView(sheet.FrozenColumns),
                new XElement(S + "sheetFormatPr", new XAttribute("defaultRowHeight", 15)),
                new XElement(S + "cols", Col(1, 2), widths.Select((w, i) => Col(i + 2, w))),
                data, new XElement(S + "autoFilter", new XAttribute("ref", "B" + ReportSheet.HeaderRow + ":" + end)),
                new XElement(S + "pageMargins", new XAttribute("left", 0.25), new XAttribute("right", 0.25),
                    new XAttribute("top", 0.25), new XAttribute("bottom", 0.25),
                    new XAttribute("header", 0.1), new XAttribute("footer", 0.1)),
                new XElement(S + "pageSetup", new XAttribute("orientation", "landscape"),
                    new XAttribute("paperSize", widths.Length > 10 ? 8 : 9),
                    new XAttribute("fitToWidth", 1), new XAttribute("fitToHeight", 0)));
        }

        // Match the desktop CJK font when the user adds cells or applies theme styles in Excel.
        private static XElement Theme()
        {
            XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
            string[] names = { "dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4",
                "accent5", "accent6", "hlink", "folHlink" };
            string[] colors = { "000000", "FFFFFF", "192B46", "F2F5FA", "2367C8", "08816B", "8752B6",
                "BB542C", "A43F73", "137890", "245FB6", "69409A" };
            Func<XElement> solid = () => new XElement(a + "solidFill",
                new XElement(a + "schemeClr", new XAttribute("val", "phClr")));
            var levels = Enumerable.Range(1, 3);
            return new XElement(a + "theme", new XAttribute("name", "KCS"),
                new XElement(a + "themeElements",
                    new XElement(a + "clrScheme", new XAttribute("name", "KCS"),
                        names.Select((n, i) => new XElement(a + n, new XElement(a + "srgbClr", new XAttribute("val", colors[i]))))),
                    new XElement(a + "fontScheme", new XAttribute("name", FontName),
                        new[] { "majorFont", "minorFont" }.Select(f => new XElement(a + f,
                            new[] { "latin", "ea", "cs" }.Select(s => new XElement(a + s, new XAttribute("typeface", FontName)))))),
                    new XElement(a + "fmtScheme", new XAttribute("name", "KCS"),
                        new XElement(a + "fillStyleLst", levels.Select(i => solid())),
                        new XElement(a + "lnStyleLst", levels.Select(i =>
                            new XElement(a + "ln", new XAttribute("w", i * 12700), solid()))),
                        new XElement(a + "effectStyleLst", levels.Select(i =>
                            new XElement(a + "effectStyle", new XElement(a + "effectLst")))),
                        new XElement(a + "bgFillStyleLst", levels.Select(i => solid())))));
        }

        private static Uri Relative(string path) { return new Uri(path, UriKind.Relative); }

        private static PackagePart Part(Package package, string path, string type, XElement root)
        {
            string contentType = type == "theme" ? "application/vnd.openxmlformats-officedocument.theme+xml" : Mime + type + "+xml";
            var part = package.CreatePart(Relative("/xl/" + path), contentType, CompressionOption.Normal);
            using (var stream = part.GetStream(FileMode.Create, FileAccess.Write))
            using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { CheckCharacters = true }))
                root.Save(writer);
            return part;
        }

        internal byte[] Write(string eventName, params ReportSheet[] reports)
        {
            using (var buffer = new MemoryStream())
            {
                using (var package = Package.Open(buffer, FileMode.Create, FileAccess.ReadWrite))
                {
                    var sheets = new XElement(S + "sheets");
                    var titles = new XElement(S + "definedNames");
                    for (int i = 0; i < reports.Length; i++)
                    {
                        sheets.Add(new XElement(S + "sheet", new XAttribute("name", reports[i].Name),
                            new XAttribute("sheetId", i + 1), new XAttribute(R + "id", "rId" + (i + 1))));
                        titles.Add(new XElement(S + "definedName", new XAttribute("name", "_xlnm.Print_Titles"),
                            new XAttribute("localSheetId", i), "'" + reports[i].Name + "'!$1:$" + ReportSheet.HeaderRow));
                    }
                    var book = Part(package, "workbook.xml", "sheet.main", new XElement(S + "workbook",
                        new XAttribute(XNamespace.Xmlns + "r", R.NamespaceName),
                        new XElement(S + "bookViews", new XElement(S + "workbookView", new XAttribute("activeTab", 0))),
                        sheets, titles, new XElement(S + "calcPr", new XAttribute("calcId", 191029),
                            new XAttribute("calcMode", "autoNoTable"), new XAttribute("iterate", 1),
                            new XAttribute("iterateCount", 100), new XAttribute("iterateDelta", 0.001))));
                    package.CreateRelationship(Relative("xl/workbook.xml"), TargetMode.Internal,
                        R.NamespaceName + "/officeDocument", "rId1");
                    for (int i = 0; i < reports.Length; i++)
                    {
                        string path = "worksheets/sheet" + (i + 1) + ".xml";
                        Part(package, path, "worksheet", Worksheet(eventName, reports[i]));
                        book.CreateRelationship(Relative(path), TargetMode.Internal, R.NamespaceName + "/worksheet",
                            "rId" + (i + 1));
                    }
                    Part(package, "styles.xml", "styles", Styles());
                    book.CreateRelationship(Relative("styles.xml"), TargetMode.Internal,
                        R.NamespaceName + "/styles", "rId" + (reports.Length + 1));
                    Part(package, "theme/theme1.xml", "theme", Theme());
                    book.CreateRelationship(Relative("theme/theme1.xml"), TargetMode.Internal,
                        R.NamespaceName + "/theme", "rId" + (reports.Length + 2));
                }
                return buffer.ToArray();
            }
        }
    }
}
