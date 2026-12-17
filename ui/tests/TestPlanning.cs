using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

internal static partial class TestUi
{
    static object Invoke(object target, string name, params object[] args)
    {
        return target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(target, args);
    }

    static IEnumerable<Button> Buttons(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var node = VisualTreeHelper.GetChild(root, i);
            if (node is Button) yield return (Button)node;
            foreach (var child in Buttons(node)) yield return child;
        }
    }

    static void Layout(Window window)
    {
        var root = (FrameworkElement)window.Content;
        var bounds = new Rect(0, 0, 1200, 780);
        root.Measure(bounds.Size);
        root.Arrange(bounds);
        root.UpdateLayout();
    }

    static void Click(Button button)
    {
        Check(button.IsEnabled, "Disabled button: " + button.Name);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    static void CheckDashboard(Window window, Window dashboard)
    {
        var data = dashboard.DataContext;
        var summary = Property(data, "Fleet");
        var cards = ((IEnumerable)Property(data, "Abilities")).Cast<object>().ToList();
        var types = ((IEnumerable)Property(data, "Types")).Cast<object>().ToList();
        var fleet = (ListBox)window.FindName("Fleet");
        var fields = new[] { "Total", "Assigned", "Remaining", "Reserved", "Available" };
        foreach (var field in fields)
            Check(types.Sum(t => (int)Property(t, field)) == (int)Property(summary, field), "Type total " + field);
        Check(cards.Count == 4, "Missing strength category");
        foreach (var line in new[] { summary }.Concat(cards).Concat(types))
        {
            string title = (string)Property(line, "Name");
            var metrics = fields.Select(s => (int)Property(line, s)).ToArray();
            if (cards.Contains(line) || line == summary || title == "駆逐艦")
                Console.WriteLine("{0} total, assigned, remaining, reserved, available: {1}", title, String.Join("/", metrics));
            Check(metrics[0] == metrics[1] + metrics[2] && metrics[2] == metrics[3] + metrics[4], title);
            if (!(bool)Property(line, "HasData")) continue;
            foreach (string field in fields)
            {
                Invoke(window, "InspectGroup", line, field);
                Check(fleet.Items.Count == (int)Property(line, field),
                    "Drill-down count " + title + " " + field + " got " + fleet.Items.Count);
                if (field == "Available" || field == "Reserved")
                    Check(fleet.Items.Cast<object>().All(r => Field(r, "Sea") == 0 &&
                        (bool)Property(Property(r, "Mark"), "Reserved") == (field == "Reserved")),
                        "Reserved subset: " + title);
            }
        }
        Invoke(window, "InspectGroup", summary, "Total");
    }

    static void CheckPlanning(string preview)
    {
        var window = new Kcs.MainWindow();
        var fleet = (ListBox)window.FindName("Fleet");
        var marks = (ComboBox)window.FindName("MarkFilter");
        var search = (TextBox)window.FindName("Search");
        var asw = (CheckBox)window.FindName("AswFilter");
        var clear = (Button)window.FindName("ClearFiltersButton");
        var dashboard = (Window)Invoke(window, "GetStrengthWindow");
        Layout(dashboard);
        if (!String.IsNullOrEmpty(preview))
        {
            Render(dashboard, Path.ChangeExtension(preview, ".strength.png"), 866, 755);
            Render(dashboard, Path.ChangeExtension(preview, ".strength-small.png"), 731, 467);
        }
        CheckDashboard(window, dashboard);
        var summary = Property(dashboard.DataContext, "Fleet");
        asw.IsChecked = true;
        ((TextBox)window.FindName("AswBonus")).Text = "30";
        Click((Button)dashboard.FindName("AllAvailable"));
        Check(!asw.IsChecked.Value && fleet.Items.Count == (int)Property(summary, "Available"), "Summary link");
        string dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "KcsMarks-" + Guid.NewGuid())).FullName;
        string file = Path.Combine(dir, "示例名单.csv");
        try
        {
            const string header = "舰 ID,舰名,假名,舰队,出击海域,舰种,速力,等级";
            string[] records = {
                header + ",对潜,幸运",
                "1,霞改二,かすみ,-1,0,駆逐艦,10,99,101,31",
                "2,霞改二,かすみ,-1,0,駆逐艦,10,80,100,30",
                "3,朝潮改二丁,あさしお,-1,1,駆逐艦,10,97,109,22",
                "4,松輪改,まつわ,-1,0,海防艦,5,74,61,32",
                "5,由良改二,ゆら,-1,0,軽巡洋艦,10,113,95,40",
                "6,大和改二,やまと,-1,1,戦艦,10,139,0,33",
                "7,比叡改二丙,ひえい,-1,0,戦艦,10,127,0,21"
            };
            File.WriteAllLines(file, records, System.Text.Encoding.UTF8);
            byte[] before = File.ReadAllBytes(file);
            Invoke(window, "LoadFile", file);
            dashboard = (Window)Invoke(window, "GetStrengthWindow");
            Func<int, object> row = id => fleet.Items.Cast<object>().Single(r => Field(r, "Id") == id);
            Func<int, object> mark = id => Property(row(id), "Mark");
            Func<int, string, bool> flag = (id, name) => (bool)Property(mark(id), name);
            Func<int, string> note = id => (string)Property(mark(id), "Note");
            Func<int[], Window> edit = ids => {
                var selected = (IList)Activator.CreateInstance(fleet.ItemsSource.GetType());
                foreach (int id in ids) selected.Add(row(id));
                return (Window)Invoke(window, "CreateMarkEditor", selected);
            };
            Action<int, string> toggle = (id, name) => {
                Layout(window);
                var item = fleet.ItemContainerGenerator.ContainerFromItem(row(id));
                Click(Buttons(item).Single(b => b.Name == name));
            };
            Func<int[], string> message = ids => {
                var type = Property(row(ids[0]), "Ship").GetType();
                var selected = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(type));
                foreach (int id in ids) selected.Add(Property(row(id), "Ship"));
                return (string)Invoke(window, "AssignmentWarning", selected, 1);
            };
            fleet.SelectedItems.Add(row(2));
            toggle(1, "StarButton");
            Check(flag(1, "Favorite") && !flag(2, "Favorite") && fleet.SelectedItems.Count == 1 &&
                Field(fleet.SelectedItems[0], "Id") == 2 && message(new[] { 1 }) == null,
                "Star must follow ID, keep visible selection and not reserve a ship");
            toggle(1, "LockButton");
            Check(flag(1, "Reserved") && !flag(2, "Reserved"), "Reserved wrong duplicate");
            string prompt = message(new[] { 2, 1 });
            Check(prompt.Contains("保留至后段") && prompt.Contains("霞改二") && prompt.Contains("#1") &&
                !prompt.Contains("#2"), "Reserved batch warning");
            var editor = edit(new[] { 1 });
            ((TextBox)editor.FindName("NoteBox")).Text = "后段主力，先留给 E5\n一号机";
            if (!String.IsNullOrEmpty(preview))
                Render(editor, Path.ChangeExtension(preview, ".mark-editor.png"), 476, 423);
            Click((Button)editor.FindName("SaveButton"));
            Check(note(1).Contains("后段主力") && note(2) == "", "Note on wrong instance");
            editor = edit(new[] { 1, 2 });
            Check(((CheckBox)editor.FindName("FavoriteBox")).IsChecked == null &&
                ((CheckBox)editor.FindName("ReserveBox")).IsChecked == null &&
                ((CheckBox)editor.FindName("ReplaceNote")).IsChecked == false, "Mixed batch defaults");
            ((CheckBox)editor.FindName("ReserveBox")).IsChecked = true;
            if (!String.IsNullOrEmpty(preview))
                Render(editor, Path.ChangeExtension(preview, ".batch.png"), 476, 423);
            Click((Button)editor.FindName("SaveButton"));
            Check(note(1).Contains("一号机") && note(2) == "" && !flag(2, "Favorite") && flag(2, "Reserved"),
                "Batch reserve must keep other fields");
            toggle(3, "LockButton");
            toggle(5, "StarButton");
            editor = edit(new[] { 2, 5 });
            ((CheckBox)editor.FindName("ReplaceNote")).IsChecked = true;
            ((TextBox)editor.FindName("NoteBox")).Text = "候补";
            Click((Button)editor.FindName("SaveButton"));
            Check(note(2) == note(5) && note(2) == "候补", "Apply batch note");
            Check(File.ReadAllBytes(file).SequenceEqual(before) && !File.Exists(file + ".bak"), "Marks edited roster");
            Invoke(window, "LoadFile", file);
            Check(flag(1, "Reserved") && flag(1, "Favorite") && !flag(2, "Favorite") && note(1).Contains("一号机"),
                "Reopen lost marks");
            var current = Property(dashboard.DataContext, "Fleet");
            Check((int)Property(current, "Reserved") == 2 && (int)Property(current, "Available") == 3,
                "Already assigned holds must not be counted twice");
            if (!String.IsNullOrEmpty(preview))
            {
                Render(window, Path.ChangeExtension(preview, ".marks.png"), 1200, 730);
                Render(window, Path.ChangeExtension(preview, ".marks-small.png"), 916, 649);
                Render(dashboard, Path.ChangeExtension(preview, ".held.png"), 866, 567);
            }
            CheckDashboard(window, dashboard);
            foreach (string q in new[] { "後段主力", "houduanzhuli" })
            {
                search.Text = q;
                Check(fleet.Items.Count == 1 && Field(fleet.Items[0], "Id") == 1, "Note search " + q);
            }
            search.Clear();
            int[] counts = { 7, 2, 3, 3, 4, 4 };
            for (int i = 0; i < marks.Items.Count; i++)
            {
                marks.SelectedIndex = i;
                Check(fleet.Items.Count == counts[i] && (int)Property(marks.Items[i], "Count") == counts[i],
                    "Incorrect mark filter " + marks.Items[i]);
            }
            marks.SelectedIndex = 1;
            fleet.SelectAll();
            toggle(1, "StarButton");
            Check(fleet.Items.Count == 1 && fleet.SelectedItems.Count == 1 && Field(fleet.SelectedItems[0], "Id") == 5,
                "Hidden favorite remained selected");
            Click(clear);
            toggle(2, "LockButton");
            Check(message(new[] { 2 }) == null, "Unreserve did not remove the warning");
            asw.IsChecked = true;
            ((TextBox)window.FindName("AswBonus")).Text = "20";
            Check((int)Property(((IList)Property(dashboard.DataContext, "Abilities"))[1], "Remaining") == 2,
                "Simulation affected real ASW totals");
            Layout(dashboard);
            var cards = (ItemsControl)dashboard.FindName("SkillCards");
            Click(Buttons(cards).First(b => (string)b.Tag == "Available" &&
                (string)Property(b.DataContext, "Name") == "对陆舰"));
            Check(fleet.Items.Count == 2 && fleet.Items.Contains(row(2)) && fleet.Items.Contains(row(5)),
                "Ability card link did not select available ships");
            dashboard = (Window)Invoke(window, "GetStrengthWindow");
            fleet.SelectedItems.Add(row(2));
            ((ComboBox)window.FindName("Destination")).SelectedIndex = 1;
            Click((Button)window.FindName("AssignButton"));
            Check(fleet.Items.Count == 1 && (int)Property(Property(dashboard.DataContext, "Fleet"), "Remaining") == 4,
                "Open dashboard not updated after assignment");
            CheckDashboard(window, dashboard);
            Check(note(1).Contains("一号机") && flag(1, "Reserved") && flag(3, "Reserved"), "Assignment changed marks");
            fleet.SelectedItems.Add(row(1));
            fleet.SelectedItems.Add(row(5));
            ((ComboBox)window.FindName("Destination")).SelectedIndex = 1;
            byte[] proposed = File.ReadAllBytes(file);
            int prompts = 0;
            Func<string, string, bool> confirm = (title, text) => {
                Check(text.Contains("保留至后段") && text.Contains("#1") && !text.Contains("#5"),
                    "Prompt contains wrong reservation");
                return ++prompts == 2;
            };
            Invoke(window, "AssignSelected", confirm);
            Check(prompts == 1 && proposed.SequenceEqual(File.ReadAllBytes(file)) && fleet.SelectedItems.Count == 2,
                "Declining the warning must cancel the entire batch and leave selection intact");
            Invoke(window, "AssignSelected", confirm);
            Check(prompts == 2 && Field(row(1), "Sea") == 1 && Field(row(5), "Sea") == 1 &&
                flag(1, "Reserved") && note(1).Contains("一号机") && proposed.SequenceEqual(File.ReadAllBytes(file + ".bak")),
                "Confirmed assignment must preserve marks and save a backup");
            Check((int)Property(Property(dashboard.DataContext, "Fleet"), "Reserved") == 0,
                "Confirmed reserves counted as remaining");
            var assigned = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(Property(row(1), "Ship").GetType()));
            assigned.Add(Property(row(1), "Ship"));
            Invoke(window, "CommitAssignment", assigned, 0, false);
            Check((int)Property(Property(dashboard.DataContext, "Fleet"), "Reserved") == 1 && flag(1, "Reserved"),
                "Release must restore the held ship in the dashboard");
            File.WriteAllText(file, header + ",对潜,幸运\r\n1,霞改二,かすみ,-1,0,駆逐艦,10,99,NA,31\r\n" +
                "2,霞改二,かすみ,-1,0,駆逐艦,10,80,100,30", System.Text.Encoding.UTF8);
            Invoke(window, "LoadFile", file);
            var aswCard = ((IList)Property(dashboard.DataContext, "Abilities"))[1];
            Check((bool)Property(aswCard, "HasData") && (int)Property(aswCard, "Remaining") == 0,
                "A known zero must be distinct from completely absent stats");
            File.WriteAllText(file, header + "\r\n1,霞改二,かすみ,-1,0,駆逐艦,10,99", System.Text.Encoding.UTF8);
            Invoke(window, "LoadFile", file);
            Check(!(bool)Property(((IList)Property(dashboard.DataContext, "Abilities"))[1], "HasData"),
                "Missing ASW should be unavailable");
            dashboard.Close();
            Console.WriteLine("Mark controls, note editing, filters, reserve warnings and live strength drill-downs passed.");
        }
        finally
        {
            window.Close();
            File.Delete(file);
            File.Delete(file + ".bak");
            File.Delete(file + ".kcs.xml");
            File.Delete(file + ".kcs.history");
            Directory.Delete(dir);
        }
    }
}
