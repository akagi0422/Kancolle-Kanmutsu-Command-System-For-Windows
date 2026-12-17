using System;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

internal static partial class TestUi
{
    private static readonly XNamespace SheetXml = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    static XElement WorkbookPart(Package book, string name)
    {
        using (var stream = book.GetPart(new Uri("/xl/" + name + ".xml", UriKind.Relative)).GetStream())
            return XElement.Load(stream);
    }

    static XElement CellAt(XElement sheet, string address)
    {
        return sheet.Descendants(SheetXml + "c").Single(c => (string)c.Attribute("r") == address);
    }

    static string ExcelValue(XElement sheet, string address)
    {
        var c = CellAt(sheet, address);
        return (string)c.Element(SheetXml + "v") ?? (string)c.Descendants(SheetXml + "t").SingleOrDefault();
    }

    static string ExcelColor(XElement styles, XElement cell, bool text = false)
    {
        var s = SheetXml;
        var format = styles.Element(s + "cellXfs").Elements().ElementAt((int)cell.Attribute("s"));
        var group = styles.Element(s + (text ? "fonts" : "fills"));
        var style = group.Elements().ElementAt((int)format.Attribute(text ? "fontId" : "fillId"));
        return (string)style.Descendants(s + (text ? "color" : "fgColor")).Single().Attribute("rgb");
    }

    static void CheckPicker(string preview)
    {
        var dialog = (Window)Activator.CreateInstance(typeof(Kcs.ColorWindow),
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { 1, "前段作战", "#FAE293" }, null);
        var box = (TextBox)dialog.FindName("HexBox");
        var ok = (Button)dialog.FindName("AcceptButton");
        var swatches = (Panel)dialog.FindName("Swatches");
        var result = dialog.GetType().GetProperty("Result", BindingFlags.Instance | BindingFlags.NonPublic);
        box.Text = "#G23123";
        Check(!ok.IsEnabled && result.GetValue(dialog, null) == null, "Invalid tag color accepted");
        Click((Button)swatches.Children[0]);
        Check(ok.IsEnabled && box.Text == (string)((Button)swatches.Children[0]).Tag, "Swatch did not select");
        box.Text = "fad427";
        Check(ok.IsEnabled && (string)result.GetValue(dialog, null) == "#FAD427" &&
            ((TextBlock)dialog.FindName("Label")).Foreground.ToString() == "#FF000000", "Hex preview or contrast");
        Click(ButtonsAfterLayout(dialog).Single(b => (string)b.Content == "恢复默认"));
        Check(box.Text == "#2367C8", "Palette reset");
        Click((Button)swatches.Children[1]);
        if (!String.IsNullOrEmpty(preview)) Render(dialog, Path.ChangeExtension(preview, ".picker.png"), 366, 340);
        dialog.Close();
    }

    static Button[] ButtonsAfterLayout(Window window)
    {
        Layout(window);
        return Buttons((FrameworkElement)window.Content).ToArray();
    }

    static void CheckWorkbook(string preview)
    {
        CheckPicker(preview);
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "KcsExcel-" + Guid.NewGuid())).FullName;
        string path = Path.Combine(dir, "名单.csv");
        string report = Path.Combine(dir, "冬季计划.xlsx");
        var window = new Kcs.MainWindow();
        try
        {
            File.WriteAllLines(path, new[] {
                "舰 ID,舰名,假名,舰队,出击海域,舰种,速力,等级,对潜,幸运",
                "1,霞改二,かすみ,-1,1,駆逐艦,10,91,101,31",
                "2,霞改二,かすみ,-1,1,駆逐艦,10,99,100,30",
                "3,由良改二,ゆら,-1,2,軽巡洋艦,10,118,82,25",
                "4,松輪改,まつわ,-1,0,海防艦,5,74,61,34",
                "5,大和改二,やまと,-1,0,戦艦,10,139,0,70",
                "6,雪風改,ゆきかぜ,-1,0,駆逐艦,10,93,100,40",
                "7,霞改二,かすみ,-1,0,駆逐艦,10,87,101,19"
            }, Encoding.UTF8);
            byte[] before = File.ReadAllBytes(path);
            Invoke(window, "LoadFile", path);
            var plan = window.GetType().GetField("plan", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(window);
            var edit = (Window)Activator.CreateInstance(typeof(Kcs.EventWindow), BindingFlags.Instance |
                BindingFlags.NonPublic, null, new object[] { plan, 2 }, null);
            ((TextBox)edit.FindName("EventNameBox")).Text = "冬季计划 <&>";
            var count = (TextBox)edit.FindName("CountBox");
            count.Text = "3";
            var labels = ((ListBox)edit.FindName("LabelList")).Items;
            string[] colors = { "#163875", "#FAE293", "#A34569" };
            for (int i = 0; i < 3; i++)
            {
                labels[i].GetType().GetProperty("Name").SetValue(labels[i], new[] { "前段作战", "输送部队", "后段作战" }[i], null);
                labels[i].GetType().GetProperty("Color").SetValue(labels[i], colors[i], null);
            }
            count.Text = "2";
            count.Text = "3";
            Check((string)Property(labels[2], "Color") == colors[2], "Draft lost color");
            Invoke(window, "SaveSettings", Invoke(edit, "CreateResult"));
            edit.Close();
            const string note = "=1+2 & <计划>\n预留二号机，待后段开放后再决定 ⭐";
            Invoke(window, "SaveMarks", new[] { 1, 7 }, true, true, note);
            Invoke(window, "SaveMarks", new[] { 5 }, true, false, "候选");
            Invoke(window, "SaveMarks", new[] { 4 }, false, true, "后段预留");
            Invoke(window, "SaveMarks", new[] { 6 }, false, false, "仅备注");
            Invoke(window, "LoadFile", path);
            var areas = (ListBox)window.FindName("Areas");
            for (int i = 0; i < 3; i++)
                Check(Property(areas.Items[i], "Marker").ToString() == "#FF" + colors[i].Substring(1),
                    "Area marker does not match selected color");
            var fleet = (ListBox)window.FindName("Fleet");
            var first = fleet.Items.Cast<object>().Single(r => Field(r, "Id") == 1);
            Check(Property(Property(first, "Tag"), "Marker").ToString() == "#FF163875", "Badge lost custom color");
            if (!String.IsNullOrEmpty(preview)) Render(window, Path.ChangeExtension(preview, ".colors.png"), 1200, 780);
            ((TextBox)window.FindName("Search")).Text = "#2";
            Check(fleet.Items.Count == 1, "Export test filter");
            byte[] settings = File.ReadAllBytes(path + ".kcs.xml");
            byte[] history = File.ReadAllBytes(path + ".kcs.history");
            Invoke(window, "ExportWorkbook", report);
            Invoke(window, "ExportWorkbook", report);
            Check(File.ReadAllBytes(path).SequenceEqual(before) && File.ReadAllBytes(path + ".kcs.xml").SequenceEqual(settings) &&
                File.ReadAllBytes(path + ".kcs.history").SequenceEqual(history), "Export changed a roster or plan file");

            using (var book = Package.Open(report, FileMode.Open, FileAccess.Read))
            {
                var s = SheetXml;
                var names = WorkbookPart(book, "workbook").Descendants(s + "sheet").Select(v => (string)v.Attribute("name"));
                Check(names.SequenceEqual(new[] { "舰娘分配表", "剩余战力", "后段预留", "未分配舰娘" }), "Sheet names");
                var styles = WorkbookPart(book, "styles");
                var sheets = Enumerable.Range(1, 4).Select(i => WorkbookPart(book, "worksheets/sheet" + i)).ToList();
                var assigned = sheets[0];
                var strength = sheets[1];
                var marked = sheets[2];
                var free = sheets[3];
                for (int i = 0; i < 4; i++)
                {
                    var sheet = sheets[i];
                    var pane = sheet.Descendants(s + "pane").Single();
                    Check((string)pane.Attribute("state") == "frozen" && (int)pane.Attribute("ySplit") == 5 &&
                        (int)pane.Attribute("xSplit") >= 3, "Frozen pane " + i);
                    Check((string)sheet.Element(s + "autoFilter").Attribute("ref") ==
                        new[] { "B5:R9", "B5:J14", "B5:R9", "B5:Q9" }[i], "Filter " + i);
                    Check(ExcelValue(sheet, "B2").Contains("冬季计划 <&>"), "Escaped title");
                    Check(sheet.Descendants(s + "col").All(c => (int)c.Attribute("width") >= 2), "Column widths");
                }
                Check(ExcelValue(assigned, "G6") == "2" && ExcelValue(assigned, "G7") == "1" &&
                    ExcelValue(assigned, "C9") == "后段作战" && ExcelValue(assigned, "D9") == "暂无分配", "Label order, duplicates and empty tags");
                Check(ExcelColor(styles, CellAt(assigned, "C6")) == "FF163875" &&
                    ExcelColor(styles, CellAt(assigned, "B8")) == "FFFAE293" &&
                    ExcelColor(styles, CellAt(assigned, "B9")) == "FFA34569" &&
                    ExcelColor(styles, CellAt(assigned, "C8"), true) == "FF000000" &&
                    ExcelColor(styles, CellAt(assigned, "C7"), true) == "FFFFFFFF", "Export color or contrast");
                Check(ExcelValue(assigned, "H7") == "★ 收藏" && ExcelValue(assigned, "I7") == "保留" &&
                    ExcelValue(assigned, "J7") == note && !assigned.Descendants(s + "f").Any() &&
                    (int)CellAt(assigned, "J7").Parent.Attribute("ht") > 20, "Note, height or formula injection");
                Check(ExcelValue(strength, "D6") == "7" && ExcelValue(strength, "E6") == "3" &&
                    ExcelValue(strength, "F6") == "4" && ExcelValue(strength, "G6") == "2" &&
                    ExcelValue(strength, "H6") == "2" && ExcelValue(strength, "F8") == "2" &&
                    ExcelValue(strength, "F9") == "3", "Strength calculations");
                Check(Enumerable.Range(6, 4).Select(i => ExcelValue(marked, "G" + i)).OrderBy(v => v)
                    .SequenceEqual(new[] { "1", "4", "5", "7" }) && ExcelValue(marked, "J9") == note &&
                    ExcelColor(styles, CellAt(marked, "C9")) == "FF163875", "Reserve union or color");
                Check(Enumerable.Range(6, 4).Select(i => ExcelValue(free, "F" + i)).OrderBy(v => v)
                    .SequenceEqual(new[] { "4", "5", "6", "7" }) &&
                    Enumerable.Range(6, 4).Count(i => ExcelValue(free, "B" + i) == "可用") == 2 &&
                    Enumerable.Range(6, 4).Any(i => ExcelValue(free, "I" + i) == "仅备注"), "All unassigned ships or available subset");
            }
            if (!String.IsNullOrEmpty(preview)) File.Copy(report, Path.ChangeExtension(preview, ".colors.xlsx"), true);
            foreach (string invalid in new[] { path, path + ".kcs.xml", path + ".kcs.history", path + ".bak", path + ".xls" })
            {
                try { Invoke(window, "ExportWorkbook", invalid); throw new Exception("Accepted output " + invalid); }
                catch (TargetInvocationException error) { Check(error.InnerException is IOException, "Expected output error"); }
            }
            var previous = File.ReadAllBytes(report);
            File.AppendAllText(path, "\n");
            try { Invoke(window, "ExportWorkbook", report); throw new Exception("Accepted stale input"); }
            catch (TargetInvocationException error) { Check(error.InnerException is IOException, "Expected stale input error"); }
            Check(File.ReadAllBytes(report).SequenceEqual(previous), "Failed export damaged existing report");
            Console.WriteLine("Color selection, XLSX styles, frozen panes, filters, full roster, statistics, marks and Unicode notes passed.");
        }
        finally
        {
            window.Close();
            foreach (string file in Directory.GetFiles(dir)) File.Delete(file);
            Directory.Delete(dir);
        }
    }
}
