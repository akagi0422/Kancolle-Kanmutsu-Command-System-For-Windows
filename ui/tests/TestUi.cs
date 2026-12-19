using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Exercise the built application without showing a window or running the startup dispatcher.
internal static partial class TestUi
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    static object Property(object obj, string name)
    {
        return obj.GetType().GetProperty(name).GetValue(obj, null);
    }

    static int Field(object row, string name)
    {
        return (int)Property(Property(row, "Ship"), name);
    }

    static void Render(Window window, string path, int width, int height)
    {
        var root = (FrameworkElement)window.Content;
        var bounds = new Rect(0, 0, width, height);
        root.Measure(bounds.Size);
        root.Arrange(bounds);
        root.UpdateLayout();
        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var backdrop = new DrawingVisual();
        using (var dc = backdrop.RenderOpen()) dc.DrawRectangle(window.Background, null, bounds);
        image.Render(backdrop);
        image.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using (var stream = File.Create(path)) png.Save(stream);
        Console.WriteLine("Rendered " + path);
    }

    static void CheckNameOrder(ListBox fleet)
    {
        var ships = fleet.Items.Cast<object>().Select(row => Property(row, "Ship")).ToArray();
        for (int i = 1; i < ships.Length; i++)
        {
            var previous = ships[i - 1];
            var current = ships[i];
            int comparison = StringComparer.CurrentCulture.Compare(
                (string)Property(previous, "Name"), (string)Property(current, "Name"));
            Check(comparison <= 0, "Ship names out of order at row " + i);
            if (comparison == 0)
                Check((int)Property(previous, "Level") >= (int)Property(current, "Level"),
                    "Identical names must be sorted by descending level at row " + i);
        }
    }

    static void CheckFilter(ComboBox filter, ListBox fleet)
    {
        int all = fleet.Items.Count;
        Check(filter.Items.Count > 1, "Missing filter choices: " + filter.Name);
        filter.SelectedIndex = 1;
        Check(fleet.Items.Count < all, "Filter had no effect: " + filter.Name);
        CheckNameOrder(fleet);
        filter.SelectedIndex = 0;
        Check(fleet.Items.Count == all, "Unable to clear filter: " + filter.Name);
    }

    static void CheckLanding(Window window, string preview)
    {
        var fleet = (ListBox)window.FindName("Fleet");
        var choices = (ListBox)window.FindName("LandingFilter");
        var types = (ListBox)window.FindName("TypeFilter");
        var scopes = (ListBox)window.FindName("Scopes");
        var search = (TextBox)window.FindName("Search");
        var clear = (Button)window.FindName("ClearFiltersButton");
        var options = choices.Items.Cast<object>().ToDictionary(item => (string)Property(item, "Title"));
        Func<string, int> count = key => (int)Property(options[key], "Count");
        int total = fleet.Items.Count;

        Action checkCounts = () => {
            Check(count("可带大发") + count("可带内火艇") - count("双对陆") == count("有适性"), "Inclusive filters disagree");
            Check(count("有适性") + count("无舟艇适性") + count("未知") == count("全部"), "Missing eligibility categories");
            foreach (var option in options)
            {
                choices.SelectedItem = option.Value;
                Check(fleet.Items.Count == count(option.Key), "Incorrect count: " + option.Key);
                CheckNameOrder(fleet);
            }
            Console.WriteLine("Scope {0}: any {1}, both {2}, Daihatsu {3}, special {4}, neither {5}.",
                count("全部"), count("有适性"), count("双对陆"), count("可带大发"), count("可带内火艇"), count("无舟艇适性"));
            choices.SelectedItem = options["全部"];
        };
        checkCounts();
        var dd = types.Items.Cast<object>().FirstOrDefault(t => (string)Property(t, "Code") == "DD");
        if (dd != null)
        {
            types.SelectedItem = dd;
            checkCounts();
            scopes.SelectedIndex = 2;
            checkCounts();
            choices.SelectedItem = options["有适性"];
            if (!string.IsNullOrEmpty(preview))
                Render(window, Path.ChangeExtension(preview, ".landing.png"), 1200, 780);
            scopes.SelectedIndex = 0;
            clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Check(fleet.Items.Count == total && choices.SelectedIndex == 0, "Landing filter did not clear");

        // Exercise remodel distinctions, inclusive categories, exact names and non-DD exceptions.
        string file = Path.GetTempFileName();
        try
        {
            string[] names = { "清霜改二", "清霜改二丁", "山風改二", "山風改二丁", "早潮改", "早潮改二",
                "霞", "霞改二乙", "雪风改二", "长波改二", "長波改二補", "睦月改二", "まるゆ", "まるゆ改" };
            File.WriteAllLines(file, new[] { "舰 ID,舰名,假名,舰队,出击海域,舰种,速力,等级" }.Concat(
                names.Select((name, i) => (i+1) + "," + name + ",NA,-1," + (i == 1 ? 1 : 0) + "," +
                    (i >= 12 ? "潜水艦,5" : "駆逐艦,10") + ",90")), System.Text.Encoding.UTF8);
            window.GetType().GetMethod("LoadFile", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(window, new object[] { file });
            Action<string, int[]> expect = (label, ids) => {
                choices.SelectedItem = options[label];
                var actual = fleet.Items.Cast<object>().Select(row => Field(row, "Id")).OrderBy(id => id);
                Check(actual.SequenceEqual(ids) && count(label) == ids.Length, "Landing filter: " + label);
            };
            expect("双对陆", new[] { 2, 4, 6, 8 });
            expect("可带大发", new[] { 2, 4, 5, 6, 8, 12 });
            expect("可带内火艇", new[] { 2, 3, 4, 6, 8, 9, 11, 14 });
            expect("无舟艇适性", new[] { 1, 7, 10, 13 });
            fleet.SelectAll();
            search.Text = "qingshuang";
            Check(fleet.SelectedItems.Count == 0, "Search did not clear the selection");
            expect("双对陆", new[] { 2 });
            scopes.SelectedIndex = 2;
            Check(fleet.Items.Count == 0, "Combined search and area filter");
            clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(fleet.Items.Count == 13 && choices.SelectedIndex == 0, "Clear must retain the unassigned scope");
            expect("可带大发", new[] { 4, 5, 6, 8, 12 });
            fleet.SelectAll();
            ((ComboBox)window.FindName("Destination")).SelectedIndex = 1;
            ((Button)window.FindName("AssignButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(fleet.Items.Count == 0 && count("全部") == 8, "Assignment should refresh counts");
            var moved = File.ReadAllLines(file).Skip(1).Where(row => row.Split(',')[4] == "1")
                .Select(row => int.Parse(row.Split(',')[0]));
            Check(moved.SequenceEqual(new[] { 2, 4, 5, 6, 8, 12 }), "Assignment included hidden rows");
            Console.WriteLine("Landing filters, remodels, counts and filtered batch assignment passed.");
        }
        finally { File.Delete(file); File.Delete(file + ".bak"); File.Delete(file + ".kcs.xml"); File.Delete(file + ".kcs.history"); }
    }

    static void CheckPinyin(Window window, ListBox fleet, TextBox search)
    {
        // Include simplified, traditional, Japanese, Latin and mixed names independently
        // of the user's current roster. Load through the normal UI file handler.
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file,
                "舰 ID,舰名,假名,舰队,出击海域,舰种,速力,等级\r\n" +
                "1,雪風改二,ゆきかぜ,-1,1,駆逐艦,10,95\r\n" +
                "2,雪風改二,ゆきかぜ,-1,2,駆逐艦,10,99\r\n" +
                "3,长门改二,ながと,-1,1,戦艦,5,95\r\n" +
                "4,武蔵改二,むさし,-1,2,戦艦,5,89\r\n" +
                "5,浜風乙改,はまかぜ,-1,0,駆逐艦,10,91\r\n" +
                "6,時雨改三,しぐれ,-1,0,駆逐艦,10,99\r\n" +
                "7,呂500,ろー,-1,1,潜水艦,5,62\r\n" +
                "8,Ark Royal改,アーク,-1,0,正規空母,10,99\r\n" +
                "9,寧海改,にんはい,-1,0,軽巡洋艦,10,97\r\n" +
                "10,大鳳改,たいほう,-1,0,装甲空母,10,91\r\n" +
                "11,大淀改,おおよど,-1,0,軽巡洋艦,10,98\r\n",
                System.Text.Encoding.UTF8);
            window.GetType().GetMethod("LoadFile", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(window, new object[] { file });

            Action<string, int[]> expect = (text, expected) => {
                search.Text = text;
                var actual = fleet.Items.Cast<object>().Select(row => Field(row, "Id")).ToArray();
                Check(actual.SequenceEqual(expected), "Query " + text + " returned [" + string.Join(",", actual) + "]");
                CheckNameOrder(fleet);
            };
            foreach (var q in new[] { "雪风", "雪風", "xuefeng", "Xuě Fēng", "XF", "ｘｆ", "xfge",
                                      "xuef", "雪feng", "xue風", "x-feng", "xuefen", "ゆきかぜ" })
                expect(q, new[] { 2, 1 });
            ((ListBox)window.FindName("Areas")).SelectedIndex = 0;
            expect("雪风", new[] { 1 });
            ((ListBox)window.FindName("Scopes")).SelectedIndex = 0;
            foreach (var q in new[] { "長門", "长門", "changmen", "zhangmen", "cm", "chang门" })
                expect(q, new[] { 3 });
            foreach (var q in new[] { "武藏", "wucang", "wuzang" }) expect(q, new[] { 4 });
            foreach (var q in new[] { "滨风", "濱風", "binfeng" }) expect(q, new[] { 5 });
            foreach (var q in new[] { "时雨", "十羽", "shiyu", "siyu", "sygs" }) expect(q, new[] { 6 });
            foreach (var q in new[] { "lv500", "lǚ500", "吕500" }) expect(q, new[] { 7 });
            foreach (var q in new[] { "ark royal", "arkroyalgai", "CV" }) expect(q, new[] { 8 });
            expect("宁海", new[] { 9 });
            expect("凤", new[] { 10 });
            expect("鳳", new[] { 10 });
            expect("ddg", new[] { 11 });
            foreach (var q in new[] { "轻巡洋舰", "輕巡洋艦", "qingxunyangjian", "CL" })
            {
                search.Text = q;
                Check(fleet.Items.Cast<object>().Select(row => Field(row, "Id")).OrderBy(n => n)
                    .SequenceEqual(new[] { 9, 11 }), "Class search " + q);
            }
            search.Text = "DD";
            Check(fleet.Items.Count == 4 && !fleet.Items.Cast<object>().Any(row => Field(row, "Id") == 11),
                "Class code included unrelated ship name initials");
            expect("#1", new[] { 1 });
            expect("#xf", new int[0]);
            expect("雪门", new int[0]);
            Console.WriteLine("Pinyin, simplified/traditional text, mixed input, filters and name order passed.");
        }
        finally { File.Delete(file); }
    }

    static void CheckEditor(Window window, int highest, string preview)
    {
        var plan = window.GetType().GetField("plan", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(window);
        var editor = (Window)Activator.CreateInstance(typeof(Kcs.EventWindow),
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { plan, highest }, null);
        var count = (TextBox)editor.FindName("CountBox");
        var save = (Button)editor.FindName("SaveButton");
        var labels = (ListBox)editor.FindName("LabelList");
        Check(labels.Items.Count == Math.Max(1, highest), "Missing areas in the editor");
        if (!String.IsNullOrEmpty(preview)) Render(editor, Path.ChangeExtension(preview, ".event.png"), 470, 555);
        count.Text = Math.Max(0, highest - 1).ToString();
        Check(!save.IsEnabled, "Editor allows dropping occupied areas");
        count.Text = "999";
        Check(!save.IsEnabled, "Editor accepts 999");
        count.Text = "998";
        Check(save.IsEnabled && labels.Items.Count == 998, "Valid area count rejected");
        editor.Close();
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "KanmutsuListGBK.csv");
            byte[] original = File.ReadAllBytes(file);
            var app = new Kcs.App();
            app.InitializeComponent();
            var window = new Kcs.MainWindow();
            if (args.Length >= 2 && args[0] == "--training")
            {
                CheckTraining(window, Path.GetFullPath(args[1]), args.Length < 3 ? "" : args[2]);
                return 0;
            }
            if (args.Length > 0 && args[0] == "--benchmark")
            {
                Benchmark(window, original);
                return 0;
            }
            if (args.Length > 0 && !string.IsNullOrEmpty(args[0]))
            {
                string path = Path.GetFullPath(args[0]);
                Check(Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase),
                    "Pass an optional PNG destination, e.g. test-ui.cmd preview.png");
                Render(window, path, 1200, 780);
                Render(window, Path.ChangeExtension(path, ".small.png"), 980, 620);
                Invoke(window, "ExportWorkbook", Path.ChangeExtension(path, ".xlsx"));
            }

            var fleet = (ListBox)window.FindName("Fleet");
            var search = (TextBox)window.FindName("Search");
            var areas = (ListBox)window.FindName("Areas");
            var destination = (ComboBox)window.FindName("Destination");
            var assign = (Button)window.FindName("AssignButton");
            Check(!assign.IsEnabled, "Assignment should require a selection");
            var rows = fleet.Items.Cast<object>().ToList();
            Check(rows.Count > 0 && areas.Items.Count > 0, "Missing roster or areas");
            CheckNameOrder(fleet);
            CheckEditor(window, rows.Max(row => Field(row, "Sea")), args.FirstOrDefault());
            CheckAbilities(args.FirstOrDefault());
            CheckStart2(args.FirstOrDefault());
            CheckWorkbook(args.FirstOrDefault());
            int count = rows.Count(row => Field(row, "Sea") == 1);
            int id = Field(rows.First(row => Field(row, "Sea") == 0), "Id");
            Console.WriteLine("Loaded {0} ships and {1} areas.", rows.Count, areas.Items.Count);
            var eligibilityWindow = new Kcs.MainWindow();
            CheckPlanning(args.FirstOrDefault());
            CheckActivity(args.FirstOrDefault());
            CheckCapabilities(eligibilityWindow, args.FirstOrDefault());
            CheckLanding(eligibilityWindow, args.FirstOrDefault());
            eligibilityWindow.Close();
            Check(File.ReadAllBytes(file).SequenceEqual(original), "Eligibility changed the source roster");
            CheckTypes(window, fleet, args.FirstOrDefault());
            CheckActions(args.FirstOrDefault());
            CheckFilter((ComboBox)window.FindName("SpeedFilter"), fleet);
            search.Text = "no-such-ship-123456789";
            Check(fleet.Items.Count == 0, "Search did not filter the list");
            search.Text = "#" + id;
            Check(fleet.Items.Count == 1, "Exact ID search failed");
            fleet.SelectedItem = fleet.Items.Cast<object>().Single(row => Field(row, "Id") == id);
            destination.SelectedIndex = 1;
            Check(assign.IsEnabled, "Assignment is still disabled");
            if (args.Length > 0 && !String.IsNullOrEmpty(args[0]))
                Render(window, Path.ChangeExtension(args[0], ".selected.png"), 920, 500);
            assign.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(File.ReadAllBytes(file + ".bak").SequenceEqual(original), "Backup differs from the original");
            Check(!File.ReadAllBytes(file).SequenceEqual(original), "Assignment was not saved");
            search.Clear();
            areas.SelectedIndex = 0;
            CheckNameOrder(fleet);
            Check(fleet.Items.Count == count + 1 && fleet.Items.Cast<object>().All(row => Field(row, "Sea") == 1),
                "Area filter or count did not update");
            var all = (CheckBox)window.FindName("AllVisible");
            all.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Check(fleet.SelectedItems.Count == count + 1 && !assign.IsEnabled, "Select visible or same-area check");
            var columns = (Grid)window.FindName("Columns");
            var byId = columns.Children.OfType<Button>().First(b => (string)b.Tag == "Id");
            byId.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var ids = fleet.Items.Cast<object>().Select(row => Field(row, "Id")).ToArray();
            Check(ids.SequenceEqual(ids.OrderBy(n => n)) && fleet.SelectedItems.Count == count + 1, "Sorting with selections");
            ((ListBox)window.FindName("Scopes")).SelectedIndex = 2;
            Check(fleet.SelectedItems.Count == 0 && fleet.Items.Cast<object>().All(row => Field(row, "Sea") == 0),
                "Hidden selection or wrong unassigned filter");
            var byName = columns.Children.OfType<Button>().First(b => (string)b.Tag == "Name");
            byName.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckNameOrder(fleet);
            var reopened = (ListBox)new Kcs.MainWindow().FindName("Fleet");
            var saved = reopened.Items.Cast<object>().Single(row => Field(row, "Id") == id);
            Check(Field(saved, "Sea") == 1, "Assignment missing after reopening the window");
            CheckPinyin(window, fleet, search);
            Console.WriteLine("UI smoke test passed. Ship {0} assigned to area 1 on a temporary copy.", id);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
