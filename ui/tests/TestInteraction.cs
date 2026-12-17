using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static partial class TestUi
{
    static void RenderPart(FrameworkElement root, string preview, string suffix, int width)
    {
        if (String.IsNullOrEmpty(preview)) return;
        root.Measure(new Size(width, Double.PositiveInfinity));
        int height = (int)Math.Ceiling(root.DesiredSize.Height);
        root.Arrange(new Rect(0, 0, width, height));
        root.UpdateLayout();
        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        image.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using (var stream = File.Create(Path.ChangeExtension(preview, suffix))) png.Save(stream);
    }

    static void Night(Window window, bool dark)
    {
        var button = (ToggleButton)window.FindName("ThemeButton");
        button.IsChecked = dark;
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Layout(window);
        Check((((SolidColorBrush)window.Background).Color.R < 80) == dark, "Window palette");
    }

    static void CheckTypes(Window window, ListBox fleet, string preview)
    {
        var categories = (ListBox)window.FindName("TypeFilter");
        var types = categories.Items.Cast<object>().ToList();
        string[] order = "BB BBV CV CVB CVL CAV CA CL CLT CT DD DE SSV SS AV AS LHA AO AR".Split(' ');
        Func<object, string> code = t => (string)Property(t, "Code");
        Func<object, string> label = t => (string)Property(t, "Label");
        string[] names = "战舰 航空战舰 正规空母 装甲空母 轻空母 航空巡洋舰 重巡洋舰 轻巡洋舰 重雷装巡洋舰 练习巡洋舰 驱逐舰 海防舰 潜水空母 潜水舰 水上机母舰 潜水母舰 扬陆舰 补给舰 工作舰".Split(' ');
        var known = types.Where(t => code(t) != "—").ToList();
        Check(known.Select(code).SequenceEqual(order.Where(s => known.Any(t => code(t) == s))) &&
            known.All(t => label(t) == names[Array.IndexOf(order, code(t))]), "Ship class order/code mismatch");
        var dashboard = (Window)Invoke(window, "GetStrengthWindow");
        Check(((IEnumerable)Property(dashboard.DataContext, "Types")).Cast<object>().Select(code)
            .SequenceEqual(types.Select(code)), "Strength and filter order");
        int all = fleet.Items.Count;
        var chosen = types.Where(t => code(t) == "DD" || code(t) == "CL").ToList();
        if (chosen.Count != 2) chosen = types.Take(2).ToList();
        var expected = new HashSet<string>(chosen.Select(t => (string)Property(t, "Name")));
        int count = chosen.Sum(t => (int)Property(t, "Count"));
        categories.SelectedItems.Add(chosen[0]);
        Check(fleet.Items.Count == (int)Property(chosen[0], "Count") && fleet.Items.Count < all, "Single class");
        categories.SelectedItems.Add(chosen[1]);
        Check(fleet.Items.Count == count && fleet.Items.Cast<object>().All(r =>
            expected.Contains((string)Property(Property(r, "Ship"), "Type"))), "Multiple classes should form a union");
        CheckNameOrder(fleet);
        Layout(window);
        var popover = (FrameworkElement)window.FindName("TypeMenu");
        RenderPart(popover, preview, ".types.png", 450);
        var unassigned = (ListBox)window.FindName("Scopes");
        unassigned.SelectedIndex = 2;
        var landing = (ListBox)window.FindName("LandingFilter");
        landing.SelectedIndex = 1;
        Check(chosen.Sum(t => (int)Property(t, "Count")) == fleet.Items.Count &&
            fleet.Items.Cast<object>().All(r => Field(r, "Sea") == 0 && (bool)Property(r, "CanLand")),
            "Class counts after scope and eligibility");
        landing.SelectedIndex = 0;
        unassigned.SelectedIndex = 0;
        fleet.SelectedItems.Add(fleet.Items[0]);
        Night(window, true);
        Check(categories.SelectedItems.Count == 2 && fleet.Items.Count == count && fleet.SelectedItems.Count == 1,
            "Theme switch reset filters or selection");
        if (!String.IsNullOrEmpty(preview))
        {
            Render(window, Path.ChangeExtension(preview, ".dark.png"), 1200, 780);
            Render(dashboard, Path.ChangeExtension(preview, ".strength-dark.png"), 866, 755);
            RenderPart(popover, preview, ".types-dark.png", 450);
            var log = (Window)Invoke(window, "CreateHistoryWindow", new object[] { null });
            Render(log, Path.ChangeExtension(preview, ".history-dark.png"), 948, 639);
            log.Close();
        }
        var second = new Kcs.MainWindow();
        Check(((ToggleButton)second.FindName("ThemeButton")).IsChecked == true, "Theme not remembered");
        second.Close();
        Night(window, false);
        Click((Button)window.FindName("SelectAllTypes"));
        Check(categories.SelectedItems.Count == types.Count && fleet.Items.Count == all, "All classes");
        Click((Button)window.FindName("ClearTypes"));
        Check(categories.SelectedItems.Count == 0 && fleet.Items.Count == all, "Clear class restrictions");
        var columns = (Grid)window.FindName("Columns");
        var byType = columns.Children.OfType<Button>().First(b => (string)b.Tag == "Type");
        Click(byType);
        var sorted = fleet.Items.Cast<object>().Select(r => (int)Property(r, "TypeRank")).ToList();
        Check(sorted.SequenceEqual(sorted.OrderBy(i => i)), "Column class order");
        Click(columns.Children.OfType<Button>().First(b => (string)b.Tag == "Name"));
        categories.SelectedItems.Add(chosen[0]);
        categories.SelectedItems.Add(chosen[1]);
        Click((Button)window.FindName("ClearFiltersButton"));
        Check(categories.SelectedItems.Count == 0 && fleet.Items.Count == all, "Global clear retains classes");
        dashboard.Close();
        Console.WriteLine("Ship class union, sort order, dashboard, filter counts and theme persistence passed.");
    }

    static Point CenterOf(ListBox list, object item, UIElement board)
    {
        var host = (FrameworkElement)list.ItemContainerGenerator.ContainerFromItem(item);
        return host.TranslatePoint(new Point(host.ActualWidth * .32, host.ActualHeight / 2), board);
    }

    static void CheckActions(string preview)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "KcsGestures-" + Guid.NewGuid())).FullName;
        var local = Path.Combine(dir, "操作示例.csv");
        var window = new Kcs.MainWindow();
        try
        {
            File.WriteAllLines(local, new[] {
                "舰 ID,舰名,假名,舰队,出击海域,舰种,速力,等级,对潜,幸运",
                "1,霞改二,かすみ,-1,0,駆逐艦,10,99,101,31",
                "2,霞改二,かすみ,-1,0,駆逐艦,10,80,100,30",
                "3,朝潮改二丁,あさしお,-1,1,駆逐艦,10,97,109,22",
                "4,松輪改,まつわ,-1,0,海防艦,5,74,61,32",
                "5,由良改二,ゆら,-1,2,軽巡洋艦,10,113,95,40",
                "6,大和改二,やまと,-1,0,戦艦,10,139,0,33",
                "7,雪風改,ゆきかぜ,-1,0,駆逐艦,10,50,55,60"
            }, Encoding.UTF8);
            Invoke(window, "LoadFile", local);
            var fleet = (ListBox)window.FindName("Fleet");
            var areas = (ListBox)window.FindName("Areas");
            var board = (FrameworkElement)window.Content;
            Func<int, object> row = id => fleet.Items.Cast<object>().Single(r => Field(r, "Id") == id);
            Func<int, int> sea = id => Field(row(id), "Sea");
            Func<int, string, bool> mark = (id, name) => (bool)Property(Property(row(id), "Mark"), name);
            Func<int, Point> point = id => CenterOf(fleet, row(id), board);
            Func<int, Point> tag = id => CenterOf(areas, areas.Items[id - 1], board);
            bool approve = false;
            int prompts = 0;
            string warning = "";
            Func<string, string, bool> confirm = (title, message) => {
                warning = message;
                prompts++;
                return approve;
            };
            Action<int> start = id => {
                Layout(window);
                Invoke(window, "StartGesture", row(id), point(id));
            };
            Action<Point> move = p => Invoke(window, "MoveGesture", p);
            Action<Point> finish = p => Invoke(window, "FinishGesture", p, confirm);
            var badge = (FrameworkElement)window.FindName("DragBadge");
            byte[] original = File.ReadAllBytes(local);
            start(1);
            move(new Point(point(1).X + 1, point(1).Y + 1));
            Check(badge.Visibility == Visibility.Collapsed, "Normal click started a drag");
            finish(point(1));
            Check(fleet.SelectedItems.Count == 1 && fleet.SelectedItems.Contains(row(1)), "Click selection");
            start(2);
            finish(point(2));
            Check(fleet.SelectedItems.Count == 2, "Multiple row click selection");
            start(1);
            move(tag(2));
            var second = (ListBoxItem)areas.ItemContainerGenerator.ContainerFromIndex(1);
            Check((string)second.Tag == "Drop" && badge.Visibility == Visibility.Visible, "No drop target highlight");
            if (!String.IsNullOrEmpty(preview))
                Render(window, Path.ChangeExtension(preview, ".drag.png"), 1200, 780);
            Invoke(window, "CancelDrag");
            Check(second.Tag == null && badge.Visibility == Visibility.Collapsed && fleet.SelectedItems.Count == 2,
                "Cancel changed selection or left a drag highlight");
            start(1);
            move(point(3));
            finish(point(3));
            Check(original.SequenceEqual(File.ReadAllBytes(local)), "Drop outside sidebar changed assignments");
            start(4);
            move(tag(2));
            finish(tag(2));
            Check(sea(1) == 0 && sea(2) == 0 && sea(4) == 2, "Unselected drag assigned wrong batch");
            Invoke(window, "MoveHistory", false);
            Check(sea(4) == 0, "Single drag undo");
            Invoke(window, "SaveMarks", new[] { 2 }, null, true, null);
            fleet.SelectedItems.Add(row(1));
            fleet.SelectedItems.Add(row(2));
            start(1);
            move(tag(2));
            finish(tag(2));
            Check(prompts == 1 && warning.Contains("#2") && sea(1) == 0 && fleet.SelectedItems.Count == 2,
                "Drag skipped hold warning or ignored decline");
            approve = true;
            start(2);
            move(tag(2));
            finish(tag(2));
            Check(sea(1) == 2 && sea(2) == 2 && sea(4) == 0 && prompts == 2, "Batch drop by ID");
            Invoke(window, "MoveHistory", false);
            Check(sea(1) == 0 && sea(2) == 0 && mark(2, "Reserved"), "Drag must be one undo");
            CheckMenu(window, preview, local, row, mark, sea);
            Console.WriteLine("Click, drag cancellation, hit testing, batch drops, reserve warnings and row menu passed.");
        }
        finally
        {
            window.Close();
            foreach (string file in Directory.GetFiles(dir)) File.Delete(file);
            Directory.Delete(dir);
        }
    }

    static void Pick(MenuItem item)
    {
        Check(item.IsEnabled, "Disabled command " + item.Header);
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));
    }

    static void CheckMenu(Window window, string preview, string local, Func<int, object> row,
        Func<int, string, bool> mark, Func<int, int> sea)
    {
        var fleet = (ListBox)window.FindName("Fleet");
        var menu = fleet.ContextMenu;
        var confirmCount = 0;
        var approve = false;
        Func<string, string, bool> confirm = (title, message) => { confirmCount++; return approve; };
        Window editor = null;
        Action<object> edit = targets => { editor = (Window)Invoke(window, "CreateMarkEditor", targets); };
        Action<int> open = id => {
            Invoke(window, "SelectForMenu", row(id));
            Invoke(window, "BuildShipMenu", confirm, edit);
        };
        Func<int, MenuItem> cmd = i => (MenuItem)menu.Items[i];
        fleet.SelectedItems.Add(row(1));
        fleet.SelectedItems.Add(row(2));
        open(2);
        Check(fleet.SelectedItems.Count == 2 && !cmd(5).IsEnabled && cmd(1).Items.Count == 2, "Multi-row menu");
        Pick(cmd(2));
        Check(mark(1, "Favorite") && mark(2, "Favorite") && !mark(3, "Favorite"), "Batch star");
        open(2);
        Check((string)cmd(2).Header == "取消收藏", "Wrong favorite state");
        Pick(cmd(2));
        open(3);
        Check(fleet.SelectedItems.Count == 1 && fleet.SelectedItems.Contains(row(3)), "Right-click on unselected row");
        Check(!((MenuItem)cmd(1).Items[0]).IsEnabled && cmd(5).IsEnabled, "Same-area menu item");
        Check(cmd(6).IsEnabled && (string)cmd(6).Header == "编辑舰娘适性", "Ability menu item");
        RenderPart(menu, preview, ".menu.png", 210);
        Pick((MenuItem)cmd(1).Items[1]);
        Check(confirmCount == 1 && sea(3) == 1, "Declined menu reassignment");
        approve = true;
        Pick((MenuItem)cmd(1).Items[1]);
        Check(confirmCount == 2 && sea(3) == 2, "Menu reassignment");
        open(3);
        Pick(cmd(5));
        Check(confirmCount == 3 && sea(3) == 0, "Menu release");
        open(3);
        Pick(cmd(3));
        Check(mark(3, "Reserved"), "Menu reserve");
        Night(window, true);
        open(3);
        RenderPart(menu, preview, ".menu-dark.png", 210);
        Pick(cmd(4));
        Check(editor != null, "Menu editor did not open");
        ((TextBox)editor.FindName("NoteBox")).Text = "E5 预备";
        if (!String.IsNullOrEmpty(preview))
            Render(editor, Path.ChangeExtension(preview, ".note-dark.png"), 476, 423);
        Click((Button)editor.FindName("SaveButton"));
        Check((string)Property(Property(row(3), "Mark"), "Note") == "E5 预备" && mark(3, "Reserved"),
            "Menu note did not preserve other flags");
        var log = (Window)Invoke(window, "CreateHistoryWindow", new object[] { null });
        if (!String.IsNullOrEmpty(preview))
            Render(log, Path.ChangeExtension(preview, ".history-dark.png"), 948, 639);
        log.Close();
        string incoming = local + ".new.csv";
        File.WriteAllLines(incoming, File.ReadAllLines(local).Take(6).Select(s => s.Replace("-1,2,", "-1,1,")), Encoding.UTF8);
        var update = (Window)Invoke(window, "CreateUpdateWindow", incoming);
        if (!String.IsNullOrEmpty(preview))
            Render(update, Path.ChangeExtension(preview, ".update-dark.png"), 958, 653);
        update.Close();
        Night(window, false);
    }
}
