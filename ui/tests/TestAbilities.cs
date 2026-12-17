using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;

internal static partial class TestUi
{
    static object Hidden(object target, string field)
    {
        return target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    }

    static IEnumerable<ListBox> OptionLists(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ListBox) yield return (ListBox)child;
            else foreach (var inner in OptionLists(child)) yield return inner;
        }
    }

    static void CheckAbilities(string preview)
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        string db = Path.Combine(dir, "KCS.Abilities.xml");
        Check(!File.Exists(db) && Path.GetFileName(dir.TrimEnd('\\')).StartsWith("KcsUi-"), "Only run on an isolated test copy");
        var work = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "KcsForms-" + Guid.NewGuid())).FullName;
        string path = Path.Combine(work, "名单.csv"), shared = Path.Combine(work, "分享.xml");
        string poi = Path.Combine(work, "更新.csv"), output = Path.Combine(work, "适性.xlsx");
        var w = new Kcs.MainWindow();
        try
        {
            string[] sample = {
                "舰 ID,舰名,假名,舰队,出击海域,舰种,速力,等级,对潜,幸运",
                "1,霞改二,かすみ,-1,1,駆逐艦,10,90,80,32",
                "2,霞改二,かすみ,-1,0,駆逐艦,10,75,NA,35",
                "3,霞改二乙,かすみ,-1,0,駆逐艦,10,85,101,30",
                "4,松輪改,まつわ,-1,0,海防艦,5,55,61,40",
                "5,Glorious,ぐろ,-1,0,戦艦,10,30,0,10",
                "6,Glorious,ぐろ,-1,0,正規空母,10,30,0,10"
            };
            File.WriteAllLines(path, sample, Encoding.UTF8);
            File.WriteAllLines(poi, sample.Concat(new[] {
                "7,测试舰改二,NA,-1,0,駆逐艦,10,35,0,15",
                "8,测试舰改二,NA,-1,0,駆逐艦,10,75,92,35"
            }), Encoding.UTF8);
            Invoke(w, "LoadFile", path);
            var fleet = (ListBox)w.FindName("Fleet");
            var asw = (CheckBox)w.FindName("AswFilter");
            var luck = (CheckBox)w.FindName("LuckFilter");
            var dashboard = (Window)Invoke(w, "GetStrengthWindow");
            Func<int,object> row = id => fleet.Items.Cast<object>().Single(r => Field(r,"Id") == id);
            Func<int,object> skills = id => Property(row(id), "Skills");
            Func<int,string> label = id => (string)Property(Property(row(id), "Ability"), "Label");
            Action<Window,string,int,int> render = (window, name, width, height) => {
                if (!String.IsNullOrEmpty(preview)) Render(window, Path.ChangeExtension(preview, "." + name + ".png"), width, height);
            };
            var clean = (Window)Invoke(w, "CreateAbilityWindow", false);
            var initialList = (ListBox)clean.FindName("Forms");
            Check(initialList.Items.Count >= 871 && ((TextBox)clean.FindName("Luck")).Text=="30" &&
                ((TextBox)clean.FindName("Escort")).Text=="60" && ((TextBox)clean.FindName("Other")).Text=="100",
                "Unexpected default thresholds or incomplete catalog");
            render(clean, "ability-catalog", 1000, 680);
            var initialEditor = (Window)Invoke(clean, "CreateEditor", Hidden(skills(1),"Form"));
            render(initialEditor,"ability-default",564,581);
            initialEditor.Close();
            clean.Close();
            Check(!File.Exists(db), "Viewing rules created a user database");
            var update = (Window)Invoke(w, "CreateUpdateWindow", poi);
            Check(((TextBlock)update.FindName("PendingText")).Text.Contains("1 种") &&
                ((FrameworkElement)update.FindName("PendingBar")).Visibility == Visibility.Visible, "Unknown form not deduplicated");
            ((ComboBox)update.FindName("AfterUpdate")).SelectedIndex = 1;
            render(update, "pending", 930, 610);
            Click((Button)update.FindName("ApplyButton"));
            Check((bool)update.GetType().GetProperty("Maintain", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(update,null) && label(7) == "未知" && !((bool)Property(row(8), "CanTransport")), "Unknown landing or class inferred");
            var landing = (ListBox)w.FindName("LandingFilter");
            landing.SelectedIndex = 6;
            Check(fleet.Items.Count == 2, "Unknown filter");
            landing.SelectedIndex = 5;
            Check(fleet.Items.Cast<object>().All(r => Field(r,"Id") < 7), "Unknown treated as ineligible");
            landing.SelectedIndex = 0;
            Invoke(w, "SaveMarks", new[] { 1 }, true, true, "私人备注");
            byte[][] before = new[] { path, path + ".kcs.xml", path + ".kcs.history" }.Select(File.ReadAllBytes).ToArray();
            var page = (Window)Invoke(w, "CreateAbilityWindow", true);
            var list = (ListBox)page.FindName("Forms");
            var query = (TextBox)page.FindName("Query");
            var scope = (ComboBox)page.FindName("Scope");
            Check(list.Items.Count == 1 && (string)Property(list.Items[0],"Source") == "待确认", "Pending scope");
            scope.SelectedIndex = 0;
            Check(list.Items.Count >= 871, "No built-in catalog");
            foreach (string term in new[] { "xuefeng", "雪風", "雪风", "ゆきかぜ" })
            {
                query.Text = term;
                Check(list.Items.Cast<object>().Any(r => (string)Property(r,"Name") == "雪風改二"), "Form search " + term);
            }
            query.Clear();
            Func<int,Window> edit = id => (Window)Invoke(page,"CreateEditor",Hidden(skills(id),"Form"));
            Func<Window,ListBox[]> boxes = editor => {
                Layout(editor);
                var controls = OptionLists((ItemsControl)editor.FindName("Options")).ToArray();
                Check(controls.Length == 6, "Expected six rule selectors");
                return controls;
            };
            var dialog = edit(1);
            var opts = boxes(dialog);
            Check(((ComboBox)dialog.FindName("FormType")).ItemTemplate != null, "Type should display its localized label");
            opts[0].SelectedIndex = 2;
            opts[2].SelectedIndex = 2;
            opts[3].SelectedIndex = 1;
            opts[5].SelectedIndex = 1;
            render(dialog, "ability-edit", 564, 581);
            Click((Button)dialog.FindName("SaveButton"));
            Check(File.Exists(db) && label(1) == "仅内火艇" && label(2) == "仅内火艇" && label(3) == "双对陆", "Instance rules or remodel isolation");
            Check((string)Property(skills(1),"AirLabel") == "水战" && !(bool)Property(row(2),"CanTransport") &&
                (bool)Property(skills(2),"OpeningAsw"), "Override on missing stat");
            asw.IsChecked = true;
            Check(fleet.Items.Count == 4, "ASW inclusion");
            ((TextBox)page.FindName("Luck")).Text = "35";
            ((TextBox)page.FindName("Other")).Text = "101";
            ((TextBox)page.FindName("Escort")).Text = "61";
            Click((Button)page.FindName("ApplyThresholds"));
            Check(fleet.Items.Count == 2 && (string)Property(luck.DataContext,"Title") == "高运 > 35", "Live filter thresholds");
            asw.IsChecked = false;
            luck.IsChecked = true;
            Check(fleet.Items.Count == 1 && Field(fleet.Items[0],"Id")==4, "Strict luck threshold");
            luck.IsChecked = false;
            dialog = edit(7);
            opts = boxes(dialog);
            opts[0].SelectedIndex = 1;
            Click((Button)dialog.FindName("SaveButton"));
            Check(label(8) == "大发＋?" && (bool)Property(row(8),"CanLand"), "Partial capability");
            dialog = edit(7);
            opts = boxes(dialog);
            Check(opts[0].SelectedIndex == 1, "Editor lost selected value");
            for (int i=1; i<6; i++) opts[i].SelectedIndex = 2;
            Click((Button)dialog.FindName("SaveButton"));
            Check(label(7) == "仅大发" && ((TextBlock)w.FindName("PendingCount")).Text == "", "Confirming all fields");
            dialog = edit(5);
            opts = boxes(dialog);
            opts[4].SelectedIndex = 1;
            Click((Button)dialog.FindName("SaveButton"));
            Check((bool)Property(skills(5),"Bomber") && !(bool)Property(skills(6),"Bomber"), "Identical names in different types");
            scope.SelectedIndex = 1;
            render(page,"abilities",1000,680);
            Night(w, true);
            render(page,"abilities-dark",870,510);
            Night(w, false);
            scope.SelectedIndex = 2;
            Check(list.Items.Count == 3, "Custom filter");
            var added = (Window)Invoke(page, "CreateEditor", new object[] { null });
            ((TextBox)added.FindName("FormName")).Text = "示例改乙";
            var type = (ComboBox)added.FindName("FormType");
            type.SelectedItem = type.Items.Cast<object>().First(o => (string)Property(o,"Label") == "驱逐舰");
            boxes(added)[1].SelectedIndex = 1;
            Click((Button)added.FindName("SaveButton"));
            Check(list.Items.Count == 4, "Adding a new form outside the roster");
            var store = Hidden(w,"database");
            Invoke(store,"Export",shared,false);
            var share = XDocument.Load(shared);
            Check(share.Descendants("form").Count() == 4 && !share.Descendants("previous").Any() &&
                !share.ToString().Contains("私人备注"), "Export disclosed other data");
            string complete = Path.Combine(work, "全部.xml");
            Invoke(store,"Export",complete,true);
            Check(XDocument.Load(complete).Descendants("form").Count() >= 873, "Complete snapshot");
            var checkFull = (Window)Invoke(page,"CreateReview",complete);
            Check(((ListBox)checkFull.FindName("Differences")).Items.Count == 0, "Reimport pinned built-in defaults");
            checkFull.Close();
            var fullFile = XDocument.Load(complete);
            var entry = fullFile.Descendants("form").First(f => (string)f.Attribute("name") == "松輪改");
            entry.SetAttributeValue("drum", true);
            fullFile.Save(complete);
            checkFull = (Window)Invoke(page,"CreateReview",complete);
            Check(((ListBox)checkFull.FindName("Differences")).Items.Count == 1, "Missed edited baseline");
            checkFull.Close();

            var current = share.Root.Element("current");
            current.SetAttributeValue("luck", 40);
            var importedRule = current.Elements("form").Single(x => (string)x.Attribute("name")=="霞改二");
            importedRule.SetAttributeValue("daihatsu",true);
            importedRule.SetAttributeValue("bomber",true);
            importedRule.Attribute("asw").Remove();
            share.Save(shared);
            var review = (Window)Invoke(page,"CreateReview",shared);
            Check(((ListBox)review.FindName("Differences")).Items.Count == 1 && label(1) == "仅内火艇", "Read-only conflict preview");
            var apply = (Button)review.FindName("ApplyButton");
            Check(((ComboBox)review.FindName("Strategy")).SelectedIndex == 0 &&
                (string)Property(((ListBox)review.FindName("Differences")).Items[0],"After") == "水爆 可带", "Local conflict default");
            ((ComboBox)review.FindName("Strategy")).SelectedIndex = 1;
            ((CheckBox)review.FindName("IncludeThresholds")).IsChecked = true;
            render(review, "ability-import",860,510);
            Check(!apply.IsEnabled, "XML overwrite needs explicit confirmation");
            ((TextBox)review.FindName("Confirmation")).Text = "确认覆盖";
            Click(apply);
            Check(label(1) == "双对陆" && (bool)Property(skills(2),"OpeningAsw") &&
                (string)Property(luck.DataContext,"Title") == "高运 > 40", "Field-level merge");
            review = (Window)Invoke(page,"CreateReview",new object[] { null });
            render(review,"ability-history",860,505);
            Check(!((Button)review.FindName("ApplyButton")).IsEnabled, "Rollback must protect custom values");
            ((TextBox)review.FindName("Confirmation")).Text = "确认覆盖";
            Click((Button)review.FindName("ApplyButton"));
            Check(label(1) == "仅内火艇" && (string)Property(luck.DataContext,"Title") == "高运 > 35", "Database rollback");
            var openAgain = new Kcs.MainWindow();
            Invoke(openAgain, "LoadFile", path);
            var saved = ((ListBox)openAgain.FindName("Fleet")).Items.Cast<object>().Single(r => Field(r,"Id")==2);
            Check((string)Property(Property(saved,"Ability"),"Label") == "仅内火艇", "Custom rule not persisted");
            openAgain.Close();
            Invoke(w, "ExportWorkbook", output);
            using (var book = Package.Open(output, FileMode.Open, FileAccess.Read))
            {
                var assigned = WorkbookPart(book,"worksheets/sheet1");
                var summary = WorkbookPart(book,"worksheets/sheet2");
                var free = WorkbookPart(book,"worksheets/sheet4");
                Check(ExcelValue(assigned,"P6")=="仅内火艇" && ExcelValue(assigned,"N6")=="是" &&
                    ExcelValue(assigned,"Q6")=="—" && ExcelValue(assigned,"R6")=="水战", "Excel equipment");
                Check(ExcelValue(summary,"D8")=="2" && ExcelValue(summary,"D9")=="1" &&
                    ExcelValue(summary,"J9").Contains("35"), "Excel totals");
                int second = Enumerable.Range(6,7).Single(i => ExcelValue(free,"F"+i)=="2");
                Check(ExcelValue(free,"M"+second)=="是", "Excel special ASW override with missing value");
                var cards = (Array)Property(dashboard.DataContext,"Abilities");
                Check((int)Property(cards.GetValue(1),"Total")==2 && (int)Property(cards.GetValue(2),"Total")==1, "Live dashboard totals");
            }
            dialog = edit(1);
            Click((Button)dialog.FindName("Restore"));
            Click((Button)dialog.FindName("SaveButton"));
            Check(label(1) == "仅内火艇" && ((CheckBox)dialog.FindName("ApproveChange")).Visibility == Visibility.Visible,
                "Reset removed existing custom settings without warning");
            ((CheckBox)dialog.FindName("ApproveChange")).IsChecked = true;
            Click((Button)dialog.FindName("SaveButton"));
            Check(label(1)=="双对陆" && label(2)=="双对陆" && !(bool)Property(skills(2),"OpeningAsw"), "Reset rule");
            for (int version = 0; version < 12; version++)
            {
                ((TextBox)page.FindName("Luck")).Text = (version + 39).ToString();
                Click((Button)page.FindName("ApplyThresholds"));
            }
            Invoke(store, "Reload");
            review = (Window)Invoke(page, "CreateReview", new object[] { null });
            var versions = (ComboBox)review.FindName("Versions");
            Check(versions.Items.Count == 10, "Incorrect retention");
            versions.SelectedIndex = 9;
            Click((Button)review.FindName("ApplyButton"));
            Check((string)Property(luck.DataContext,"Title") == "高运 > 40", "Older rollback did not survive reload");
            page.Close();
            dashboard.Close();
            foreach (string broken in new[] { "<unrelated/>", "<!DOCTYPE x [<!ENTITY x 'bad'>]><x/>",
                share.ToString().Replace("bomber=\"true\"","bomber=\"oops\""),
                share.ToString().Replace("</current>",importedRule.ToString()+"</current>") })
            {
                File.WriteAllText(shared, broken, Encoding.UTF8);
                try { Invoke(store,"ReadImport",shared); throw new Exception("Accepted invalid data"); }
                catch (TargetInvocationException ex)
                {
                    Check(ex.InnerException is InvalidDataException || ex.InnerException is System.Xml.XmlException, "Unexpected import exception");
                }
            }
            Check(new[] { path, path + ".kcs.xml", path + ".kcs.history" }.Select((s,i) =>
                File.ReadAllBytes(s).SequenceEqual(before[i])).All(b=>b), "Abilities changed roster or activity state");
            File.AppendAllText(db, "\n");
            try { Invoke(store,"Verify"); throw new Exception("Missed concurrent change"); }
            catch (TargetInvocationException ex) { Check(ex.InnerException is IOException, "Stale database"); }
            Console.WriteLine("Ability editor, unknown forms, shared rules, thresholds, POI prompt, XLSX, import and rollback passed.");
        }
        finally
        {
            w.Close();
            if (File.Exists(db)) File.Delete(db);
            foreach (string file in Directory.GetFiles(work)) File.Delete(file);
            Directory.Delete(work);
        }
    }
}
