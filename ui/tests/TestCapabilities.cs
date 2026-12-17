using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

internal static partial class TestUi
{
    static void CheckCapabilities(Window window, string preview)
    {
        var fleet = (ListBox)window.FindName("Fleet");
        var scopes = (ListBox)window.FindName("Scopes");
        var landing = (ListBox)window.FindName("LandingFilter");
        var asw = (CheckBox)window.FindName("AswFilter");
        var bonus = (TextBox)window.FindName("AswBonus");
        var luck = (CheckBox)window.FindName("LuckFilter");
        var transport = (ComboBox)window.FindName("TransportFilter");
        var air = (ComboBox)window.FindName("AirFilter");
        var clear = (Button)window.FindName("ClearFiltersButton");
        var columns = (Grid)window.FindName("Columns");
        Action<string> sort = name => columns.Children.OfType<Button>().Single(b => (string)b.Tag == name)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Action reset = () => clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Func<object, int> count = choice => (int)Property(choice, "Count");
        Func<ComboBox, string, object> find = (menu, title) =>
            menu.Items.Cast<object>().Single(c => (string)Property(c, "Title") == title);
        Action<ComboBox, string> select = (menu, title) => {
            object choice = find(menu, title);
            int expected = count(choice);
            menu.SelectedItem = choice;
            Check(fleet.Items.Count == expected && count(choice) == expected, "Changing own count: " + title);
        };
        Func<int[]> ids = () => fleet.Items.Cast<object>().Select(r => Field(r, "Id")).ToArray();
        Action<string, int[]> expect = (label, expected) => {
            var actual = ids().OrderBy(n => n);
            Check(actual.SequenceEqual(expected), label + " returned [" + String.Join(",", actual) + "]");
        };

        // Exercise every option on the actual roster copy, including inclusive counts.
        int total = fleet.Items.Count;
        Console.WriteLine("POI stats: ASW {0}, high luck {1}.", count(asw.DataContext), count(luck.DataContext));
        foreach (var menu in new[] { transport, air })
        {
            var opts = menu.Items.Cast<object>().ToArray();
            Check(count(opts[1]) + count(opts[5]) + count(opts[6]) == total, menu.Name + " coverage");
            Check(count(opts[2]) + count(opts[3]) - count(opts[4]) == count(opts[1]), menu.Name + " overlap");
            Console.WriteLine(menu.Name + " " + String.Join(", ", opts.Select(c => c + " " + count(c))));
            foreach (var opt in opts)
            {
                select(menu, (string)Property(opt, "Title"));
                CheckNameOrder(fleet);
            }
            menu.SelectedIndex = 0;
        }

        if (!String.IsNullOrEmpty(preview))
        {
            asw.IsChecked = luck.IsChecked = true;
            Console.WriteLine("Both opening ASW and high luck: " + fleet.Items.Count);
            Render(window, Path.ChangeExtension(preview, ".stats.png"), 1200, 780);
            bonus.Text = "12";
            Render(window, Path.ChangeExtension(preview, ".trial.png"), 1200, 780);
            Render(window, Path.ChangeExtension(preview, ".trial-small.png"), 916, 491);
            reset();
            scopes.SelectedIndex = 2;
            select(transport, "有输送适性");
            select(air, "水战＋水爆");
            Console.WriteLine("Unassigned, transport and both seaplane categories: " + fleet.Items.Count);
            Render(window, Path.ChangeExtension(preview, ".capabilities.png"), 1200, 780);
            select(transport, "大发＋运输桶");
            Render(window, Path.ChangeExtension(preview, ".compact.png"), 916, 491);
            Render(window, Path.ChangeExtension(preview, ".medium.png"), 1040, 595);
            reset();
            scopes.SelectedIndex = 0;
        }
        // Each choice's preview must agree with switching to it while every other
        // filter stays fixed. Include a type union and rows failing multiple groups.
        var types = (ListBox)window.FindName("TypeFilter");
        foreach (var type in types.Items.Cast<object>().Where(t => new[] { "DD", "CL" }.Contains(Property(t, "Code"))))
            types.SelectedItems.Add(type);
        var mark = (ComboBox)window.FindName("MarkFilter");
        landing.SelectedIndex = transport.SelectedIndex = 1;
        mark.SelectedIndex = 4;
        foreach (var toggle in new[] { asw, luck })
        {
            if (!toggle.IsEnabled) continue;
            int estimate = count(toggle.DataContext);
            toggle.IsChecked = true;
            Check(fleet.Items.Count == estimate, "Stat preview changed: " + toggle.Name);
            foreach (var menu in new System.Windows.Controls.Primitives.Selector[] { landing, transport, air, mark })
            {
                int start = menu.SelectedIndex;
                var previewCounts = menu.Items.Cast<object>().Select(count).ToArray();
                for (int i = 0; i < menu.Items.Count; i++)
                {
                    menu.SelectedIndex = i;
                    Check(fleet.Items.Count == previewCounts[i], menu.Name + " combined preview #" + i);
                }
                menu.SelectedIndex = start;
            }
        }
        reset();
        Check(fleet.Items.Count == total && !clear.IsEnabled, "Clear did not restore all abilities");
        Console.WriteLine("Multi-type and combined filter preview counts passed.");

        string file = Path.GetTempFileName();
        var load = window.GetType().GetMethod("LoadFile", BindingFlags.NonPublic | BindingFlags.Instance);
        string original = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "KanmutsuListGBK.csv");
        try
        {
            // Input column order deliberately differs from the full roster.
            string[] records = {
                "1,松輪改,NA,-1,0,海防艦,5,83,60,30",
                "2,対馬改,NA,-1,0,海防舰,5,83,61,31",
                "3,霞改二,NA,-1,1,駆逐艦,10,75,100,31",
                "4,霞改二,NA,-1,0,駆逐艦,10,80,101,30",
                "5,由良改二,NA,-1,0,軽巡洋艦,10,90,101,31",
                "6,矢矧改二,NA,-1,0,軽巡洋艦,10,95,0,29",
                "7,矢矧改二乙,NA,-1,0,軽巡洋艦,10,92,100,31",
                "8,比叡改二丙,NA,-1,0,戦艦,10,88,NA,",
                "9,最上改,NA,-1,0,航空巡洋艦,10,80,0,12",
                "10,山汐丸改,NA,-1,0,補給艦,5,90,0,0",
                "11,神州丸,NA,-1,0,揚陸艦,5,90,0,0",
                "12,神州丸改,NA,-1,0,揚陸艦,5,90,0,0",
                "13,伊503,NA,-1,0,潜水艦,5,90,0,0",
                "14,北上改二,NA,-1,0,重雷装巡洋艦,10,90,109,40",
                "15,武藏改二,NA,-1,0,戦艦,5,90,0,0",
                "16,Valiant改,NA,-1,0,戦艦,5,90,0,0",
                "17,神威,NA,-1,0,補給艦,5,90,0,0",
                "18,長門改二,NA,-1,0,戦艦,5,90,0,0",
                "19,伊13改,NA,-1,0,潜水空母,5,90,0,0",
                "20,しまね丸改,NA,-1,0,補給艦,5,90,0,0"
            };
            string header = "舰 ID,舰名,假名,舰队,出击海域,舰种,速力,等级";
            File.WriteAllLines(file, new[] { header + ",对潜,幸运" }.Concat(records), System.Text.Encoding.UTF8);
            load.Invoke(window, new object[] { file });
            Check(asw.IsEnabled && luck.IsEnabled, "Stats disabled with valid data");
            fleet.SelectAll();
            asw.IsChecked = true;
            Check(fleet.SelectedItems.Count == 0, "ASW filter left hidden selections");
            expect("ASW > 60 or > 100", new[] { 2, 4, 5, 14 });
            Check(count(asw.DataContext) == 4 && count(luck.DataContext) == 3, "ASW/Luck counts");
            bonus.Text = "1";
            expect("Net +1 crosses both strict thresholds", new[] { 1, 2, 3, 4, 5, 7, 14 });
            Check(Field(fleet.Items.Cast<object>().Single(row => Field(row, "Id") == 1), "Asw") == 60,
                "A trial must never replace the current total");
            bonus.Text = "999";
            Check(fleet.Items.Count == records.Length - 1 && !ids().Contains(8), "Unknown ASW in trial");
            bonus.Text = "-1";
            expect("Negative bonus ignored", new[] { 2, 4, 5, 14 });
            bonus.Text = "abc";
            expect("Invalid bonus ignored", new[] { 2, 4, 5, 14 });
            bonus.Text = "10";
            asw.IsChecked = false;
            Check(bonus.Text == "0" && count(asw.DataContext) == 4, "Clearing ASW also clears the net change");
            asw.IsChecked = true;
            luck.IsChecked = true;
            expect("ASW and luck", new[] { 2, 5, 14 });
            asw.IsChecked = false;
            expect("Luck > 30", new[] { 2, 3, 5, 7, 14 });
            reset();
            select(transport, "可带运输桶");
            expect("Drums", new[] { 3, 4, 5, 6, 7, 9, 11, 12, 13, 17 });
            select(transport, "可带大发");
            expect("Daihatsu", new[] { 3, 4, 5, 11, 12, 18 });
            select(transport, "大发＋运输桶");
            expect("Both transport", new[] { 3, 4, 5, 11, 12 });
            reset();
            select(air, "可带水战");
            expect("Fighter", new[] { 5, 7, 8, 9, 11, 12, 15, 18, 19 });
            select(air, "可带水爆");
            expect("Bomber", new[] { 5, 6, 7, 9, 12, 16, 19 });
            select(air, "水战＋水爆");
            expect("Both planes", new[] { 5, 7, 9, 12, 19 });
            select(air, "无制空适性");
            expect("No planes", new[] { 1, 2, 3, 4, 10, 13, 14, 17, 20 });
            reset();
            foreach (string field in new[] { "Asw", "Luck" })
            {
                sort(field);
                Check(ids().First() == 14 && ids().Last() == 8, "Highest first: " + field);
                sort(field);
                Check(ids().Last() == 8, "Missing stats must sort last: " + field);
            }
            sort("Air");
            Check(ids().Take(5).OrderBy(i => i).SequenceEqual(new[] { 5, 7, 9, 12, 19 }), "Air sorting");
            sort("Transport");
            Check(ids().Take(5).OrderBy(i => i).SequenceEqual(new[] { 3, 4, 5, 11, 12 }), "Transport sorting");
            sort("Name");
            CheckNameOrder(fleet);

            scopes.SelectedIndex = 2;
            select(transport, "可带运输桶");
            select(air, "水战＋水爆");
            landing.SelectedIndex = 2;
            expect("Combined landing, transport, air", new[] { 5, 12 });
            fleet.SelectAll();
            luck.IsChecked = asw.IsChecked = true;
            expect("All five abilities", new[] { 5 });
            Check(fleet.SelectedItems.Count == 0 && count(landing.Items[0]) == 1, "Ability intersection");
            ((TextBox)window.FindName("Search")).Text = "youliang";
            expect("Pinyin plus abilities", new[] { 5 });
            fleet.SelectAll();
            ((ComboBox)window.FindName("Destination")).SelectedIndex = 1;
            ((Button)window.FindName("AssignButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(fleet.Items.Count == 0 && count(asw.DataContext) == 0 && count(find(air, "水战＋水爆")) == 0,
                "Counts after moving the only matching ship");
            var updated = File.ReadAllLines(file).Skip(1);
            Check(updated.SequenceEqual(records.Select(r => r.StartsWith("5,") ? r.Replace("-1,0,", "-1,1,") : r)),
                "Ability filters must never change hidden rows or stats");
            ((Button)window.FindName("EmptyAction")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(fleet.Items.Count == records.Length - 2 && !clear.IsEnabled && scopes.SelectedIndex == 2,
                "Empty result action must restore current scope");
            asw.IsChecked = luck.IsChecked = true;
            air.SelectedIndex = transport.SelectedIndex = 1;
            File.WriteAllText(file, header + "\r\n1,松輪改,NA,-1,0,海防艦,5,83", System.Text.Encoding.UTF8);
            load.Invoke(window, new object[] { file });
            Check(!asw.IsEnabled && !luck.IsEnabled && !clear.IsEnabled && fleet.Items.Count == 1,
                "Opening older data should clear filters and indicate unavailable stats");
            load.Invoke(window, new object[] { original });
            Console.WriteLine("Ability thresholds, exceptions, sorting, combined counts and assignment passed.");
        }
        finally { File.Delete(file); File.Delete(file + ".bak"); File.Delete(file + ".kcs.xml"); File.Delete(file + ".kcs.history"); }
    }
}
