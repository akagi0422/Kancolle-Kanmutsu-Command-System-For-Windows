using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

internal static partial class TestUi
{
    static IEnumerable<ComboBox> Choices(DependencyObject root)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is ComboBox) yield return (ComboBox)child;
            else foreach (var choice in Choices(child)) yield return choice;
        }
    }

    static void CheckActivity(string preview)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "KcsLog-" + Guid.NewGuid())).FullName;
        string local = Path.Combine(dir, "活动计划.csv");
        string incoming = Path.Combine(dir, "POI 新名单.csv");
        var window = new Kcs.MainWindow();
        try
        {
            string header = "舰 ID,舰名,假名,舰队,出击海域,舰种,速力,等级,对潜,幸运";
            File.WriteAllLines(local, new[] { header,
                "1,霞改二,かすみ,-1,1,駆逐艦,10,99,101,31",
                "2,霞改二,かすみ,-1,2,駆逐艦,10,80,100,30",
                "3,朝潮改二丁,あさしお,-1,2,駆逐艦,10,97,109,22",
                "4,松輪改,まつわ,-1,0,海防艦,5,74,61,32",
                "5,由良改二,ゆら,-1,2,軽巡洋艦,10,113,95,40",
                "6,大和改二,やまと,-1,0,戦艦,10,139,0,33"
            }, Encoding.GetEncoding(936));
            File.WriteAllLines(incoming, new[] { header,
                "2,霞改二,かすみ,-1,0,駆逐艦,10,83,101,30",
                "1,霞改二乙,かすみ,-1,2,駆逐艦,10,101,101,31",
                "3,朝潮改二丁,あさしお,-1,1,駆逐艦,10,97,109,22",
                "4,松輪改,まつわ,-1,3,海防艦,5,74,61,32",
                "6,大和改二,やまと,-1,0,戦艦,10,139,0,33",
                "7,雪風改,ゆきかぜ,-1,0,駆逐艦,10,50,55,60"
            }, Encoding.UTF8);
            Invoke(window, "LoadFile", local);
            var fleet = (ListBox)window.FindName("Fleet");
            var encoding = (TextBlock)window.FindName("RosterEncoding");
            Check(encoding.Text == "GBK" && ((FrameworkElement)window.FindName("EncodingBadge")).Visibility == Visibility.Visible,
                "Missing GBK encoding indicator");
            var dashboard = (Window)Invoke(window, "GetStrengthWindow");
            Func<int, object> row = id => fleet.Items.Cast<object>().Single(r => Field(r, "Id") == id);
            Func<int, object> mark = id => Property(row(id), "Mark");
            Func<int, int> sea = id => Field(row(id), "Sea");
            Func<int, string> note = id => (string)Property(mark(id), "Note");
            Func<int> remaining = () => (int)Property(Property(dashboard.DataContext, "Fleet"), "Remaining");
            bool allow = false;
            int prompts = 0;
            Func<string, string, bool> confirm = (title, text) => { prompts++; return allow; };
            Func<Window> history = () => (Window)Invoke(window, "CreateHistoryWindow", confirm);
            Action<Window, string> save = (w, name) => {
                ((TextBox)w.FindName("ArchiveName")).Text = name;
                Click((Button)w.FindName("CreateButton"));
            };
            Func<Window, string, int, Button> item = (w, name, index) => {
                Layout(w);
                return Buttons((FrameworkElement)w.Content).Where(b => b.Name == name).ElementAt(index);
            };
            Func<Window> update = () => (Window)Invoke(window, "CreateUpdateWindow", incoming);
            byte[] exported = File.ReadAllBytes(incoming);
            Check(((Button)window.FindName("HistoryButton")).IsEnabled &&
                ((Button)window.FindName("UpdateButton")).IsEnabled && remaining() == 2, "Activity commands");
            var log = history();
            Check(!((Button)log.FindName("CreateButton")).IsEnabled &&
                !((Button)log.FindName("UndoButton")).IsEnabled, "Empty history actions");
            save(log, "初始名单");
            log.Close();
            Invoke(window, "SaveMarks", new[] { 1 }, true, null, null);
            Invoke(window, "SaveMarks", new[] { 1 }, null, null, "留给后段");
            Invoke(window, "SaveMarks", new[] { 5 }, null, true, null);
            var before = File.ReadAllBytes(local);
            log = history();
            save(log, "前段分配完成");
            log.Close();
            var page = update();
            var apply = (Button)page.FindName("ApplyButton");
            Check(((TextBlock)page.FindName("Guide")).Text.Contains("GBK → UTF-8（带 BOM）") && encoding.Text == "GBK",
                "Missing encoding change in POI preview or changed the active file prematurely");
            Check(!apply.IsEnabled, "Disappeared ships require explicit consent");
            ((RadioButton)page.FindName("Missing")).IsChecked = true;
            var changes = (ListBox)page.FindName("Changes");
            Check(changes.Items.Count == 1 && (int)Property(changes.Items[0], "Id") == 5, "Missing ship list");
            ((RadioButton)page.FindName("Conflicts")).IsChecked = true;
            Check(changes.Items.Count == 2, "Wrong conflicts");
            Click((Button)page.FindName("AllPoi"));
            Check(changes.Items.Cast<object>().All(r => (int)Property(r, "Choice") == 1), "Resolve all with POI");
            Click((Button)page.FindName("AllLocal"));
            Check(changes.Items.Cast<object>().All(r => (int)Property(r, "Choice") == 0), "Resolve all locally");
            page.Close();
            Check(before.SequenceEqual(File.ReadAllBytes(local)) && !File.Exists(local + ".bak"), "Preview changed roster");
            page = update();
            Layout(page);
            var choices = Choices((ListBox)page.FindName("Changes")).Where(c => c.Visibility == Visibility.Visible).ToArray();
            Check(choices.Length == 2 && choices.All(c => c.SelectedIndex == 0), "Default choices");
            var choice = choices.Single(c => (int)Property(c.DataContext, "Id") == 3);
            choice.SelectedIndex = 1;
            ((RadioButton)page.FindName("Added")).IsChecked = true;
            ((RadioButton)page.FindName("AllChanges")).IsChecked = true;
            ((CheckBox)page.FindName("Acknowledge")).IsChecked = true;
            if (!String.IsNullOrEmpty(preview))
            {
                Render(page, Path.ChangeExtension(preview, ".update.png"), 958, 653);
                Render(page, Path.ChangeExtension(preview, ".update-small.png"), 808, 465);
            }
            Click((Button)page.FindName("ApplyButton"));
            Check(encoding.Text == "UTF-8" && ((string)((TextBlock)window.FindName("FileName")).ToolTip).Contains("带 BOM"),
                "Status should reflect the imported encoding");
            if (!String.IsNullOrEmpty(preview)) Render(window, Path.ChangeExtension(preview, ".utf8.png"), 980, 620);
            Check(sea(1) == 1 && sea(2) == 2 && sea(3) == 1 && sea(4) == 3 && sea(7) == 0, "Merge choices not applied");
            Check(Field(row(1), "Level") == 101 && note(1) == "留给后段" && (bool)Property(mark(1), "Favorite")
                && note(2) == "" && remaining() == 2 && ((ListBox)window.FindName("Areas")).Items.Count == 3,
                "Stale level, markers, dashboard or tag count");
            Check(before.SequenceEqual(File.ReadAllBytes(local + ".bak")) &&
                exported.SequenceEqual(File.ReadAllBytes(incoming)), "CSV backup or POI original changed");
            Invoke(window, "LoadFile", local);
            Invoke(window, "MoveHistory", false);
            Check(encoding.Text == "GBK", "Undo retained the imported encoding indicator");
            Check(Field(row(1), "Level") == 99 && (bool)Property(mark(5), "Reserved") && sea(3) == 2, "Main undo");
            Invoke(window, "MoveHistory", true);
            Check(encoding.Text == "UTF-8", "Redo did not refresh the encoding indicator");
            Check(sea(3) == 1 && Field(row(1), "Level") == 101, "Main redo");
            fleet.SelectedItems.Add(row(7));
            ((ComboBox)window.FindName("Destination")).SelectedIndex = 1;
            Click((Button)window.FindName("AssignButton"));
            Check(remaining() == 1, "Assignment after POI import");
            log = history();
            Click((Button)log.FindName("UndoButton"));
            Check(sea(7) == 0 && remaining() == 2, "Undo from history page");
            if (!String.IsNullOrEmpty(preview))
            {
                Render(log, Path.ChangeExtension(preview, ".history.png"), 948, 639);
                Render(log, Path.ChangeExtension(preview, ".history-small.png"), 806, 446);
            }
            Click((Button)log.FindName("RedoButton"));
            Check(sea(7) == 1 && remaining() == 1, "Redo from history page");
            var steps = (ListBox)log.FindName("Operations");
            Check(steps.Items.Count == 5, "Missing history entries");
            Click(item(log, "DeleteStep", 4));
            Check(prompts == 1 && steps.Items.Count == 5, "Declined delete");
            allow = true;
            Click(item(log, "DeleteStep", 4));
            Check(!(bool)Property(mark(1), "Favorite") && note(1) == "留给后段" && sea(7) == 1 &&
                Field(row(1), "Level") == 101 && steps.Items.Count == 4, "Delete earlier favorite and replay later edits");
            Click(item(log, "RestoreButton", 0));
            Check(Field(row(1), "Level") == 99 && (bool)Property(mark(1), "Favorite") && note(1) == "留给后段",
                "Restored archive");
            Click((Button)log.FindName("UndoButton"));
            Check(Field(row(1), "Level") == 101 && sea(7) == 1 && !(bool)Property(mark(1), "Favorite"),
                "Undo archive restore");
            Click(item(log, "DeleteArchive", 1));
            Check(((ListBox)log.FindName("Archives")).Items.Count == 1 && remaining() == 1, "Delete archived data");
            log.Close();
            var areas = (ListBox)window.FindName("Areas");
            var currentPlan = window.GetType().GetField("plan", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).GetValue(window);
            var settings = currentPlan.GetType().GetMethod("WithSettings").Invoke(currentPlan,
                new object[] { "测试活动", new[] { "第一", "第二", "第三", "后段" } });
            Invoke(window, "SaveSettings", settings);
            Check(areas.Items.Count == 4 && note(1) == "留给后段", "Settings change");
            Invoke(window, "MoveHistory", false);
            Check(areas.Items.Count == 3 && note(1) == "留给后段", "Undo settings");
            Invoke(window, "MoveHistory", true);
            Check(areas.Items.Count == 4 && note(1) == "留给后段", "Redo settings");
            string bare = Path.Combine(dir, "无配置.csv");
            File.WriteAllLines(bare, new[] { header, "1,霞改二,かすみ,-1,9,駆逐艦,10,99,101,31" }, Encoding.UTF8);
            Invoke(window, "LoadFile", bare);
            var batch = (System.Collections.IList)Activator.CreateInstance(
                typeof(List<>).MakeGenericType(Property(row(1), "Ship").GetType()));
            batch.Add(Property(row(1), "Ship"));
            Invoke(window, "CommitAssignment", batch, 0, true);
            Invoke(window, "LoadFile", bare);
            Check(areas.Items.Count == 9 && remaining() == 1, "Reset lost inferred labels after reload");
            Invoke(window, "MoveHistory", false);
            Check(areas.Items.Count == 9 && sea(1) == 9 && !File.Exists(bare + ".kcs.xml"),
                "Undo reset must restore raw roster and absent metadata");
            dashboard.Close();
            Console.WriteLine("POI preview, conflict controls, history actions, consent and live dashboard passed.");
        }
        finally
        {
            window.Close();
            foreach (string file in Directory.GetFiles(dir)) File.Delete(file);
            Directory.Delete(dir);
        }
    }
}
