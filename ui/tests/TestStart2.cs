using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

internal static partial class TestUi
{
    static string Start2Fixture()
    {
        return @"{
          'api_mst_slotitem_equiptype':[{'api_id':24},{'api_id':46},{'api_id':30},{'api_id':45},{'api_id':11}],
          'api_mst_slotitem':[
            {'api_id':68,'api_type':[0,0,24]}, {'api_id':167,'api_type':[0,0,46]},
            {'api_id':75,'api_type':[0,0,30]}, {'api_id':99,'api_type':[0,0,45]},
            {'api_id':194,'api_type':[0,0,11],'api_name':'限定水爆'}],
          'api_mst_stype':[
            {'api_id':2,'api_name':'駆逐艦','api_equip_type':{'24':0,'46':0,'30':1,'45':0,'11':0}},
            {'api_id':3,'api_name':'軽巡洋艦','api_equip_type':{'24':0,'46':0,'30':1,'45':0,'11':0}}],
          'api_mst_equip_ship':{
            '464':{'api_equip_type':{'24':null,'46':null,'30':null}},
            '1301':{'api_equip_type':{'11':[194],'45':null}},
            '1302':{'api_equip_type':{'11':null,'45':null,'24':null}}},
          'api_mst_ship':[
            {'api_id':464,'api_sortno':264,'api_stype':2,'api_name':'霞改二','api_yomi':'かすみ','api_maxeq':[0,0,0]},
            {'api_id':470,'api_sortno':270,'api_stype':2,'api_name':'霞改二乙','api_yomi':'かすみ','api_maxeq':[0,0,0]},
            {'api_id':1301,'api_sortno':301,'api_stype':3,'api_name':'示例舰改二','api_yomi':'てすと','api_maxeq':[1,0]},
            {'api_id':1302,'api_sortno':302,'api_stype':2,'api_name':'示例舰乙','api_yomi':'てすと','api_maxeq':[0]},
            {'api_id':1303,'api_sortno':303,'api_stype':2,'api_name':'示例舰丙','api_yomi':'てすと','api_slot_num':0,'api_maxeq':[0]},
            {'api_id':1600,'api_name':'敌舰'}]}".Replace('\'','"');
    }

    static void CheckStart2(string preview)
    {
        string folder = AppDomain.CurrentDomain.BaseDirectory;
        string db = Path.Combine(folder, "KCS.Abilities.xml");
        Check(!File.Exists(db) && Path.GetFileName(folder.TrimEnd('\\')).StartsWith("KcsUi-"), "Use an isolated test copy");
        string csv = Path.Combine(folder, "Start2.csv"), input = Path.Combine(folder, "Start2.json");
        string full = Path.Combine(folder, "full.xml");
        File.WriteAllText(db, @"<abilities format='1'><current version='2' luck='45' escort='60' other='100'>
            <form type='駆逐艦' name='霞改二' daihatsu='false' special='true' asw='true'/>
            <form type='軽巡洋艦' name='示例舰改二' asw='false'/>
            <form type='駆逐艦' name='本地保留' fighter='true'/>
            </current></abilities>", Encoding.UTF8);
        File.WriteAllLines(csv, new[] {
            "舰 ID,舰名,假名,舰队,出击海域,舰种,速力,等级,对潜,幸运",
            "1,霞改二,かすみ,-1,1,駆逐艦,10,90,70,37",
            "2,霞改二乙,かすみ,-1,0,駆逐艦,10,88,99,30",
            "3,示例舰改二,てすと,-1,0,軽巡洋艦,10,55,110,46",
            "4,示例舰乙,てすと,-1,0,駆逐艦,10,55,110,36",
            "5,示例舰丙,てすと,-1,0,駆逐艦,10,55,110,36"
        },Encoding.UTF8);
        var main = new Kcs.MainWindow();
        try
        {
            Invoke(main, "LoadFile", csv);
            Invoke(main, "SaveMarks", new[] { 1 }, true, true, "测试用备注");
            var protectedPaths = new[] { csv, csv + ".kcs.xml", csv + ".kcs.history" };
            var bytes = protectedPaths.Select(File.ReadAllBytes).ToArray();
            var page = (Window)Invoke(main, "CreateAbilityWindow", false);
            var fleet = (ListBox)main.FindName("Fleet");
            Func<int,object> skills = id => Property(fleet.Items.Cast<object>().Single(r => Field(r,"Id")==id),"Skills");
            Func<int,string,bool> has = (id,name) => (bool)Property(skills(id),name);
            Func<Window> prepare = () => (Window)Invoke(page, "ReviewGame", Invoke(page,"PrepareGame", input),input);
            Func<Window,Button> apply = window => (Button)window.FindName("ApplyButton");
            Func<XElement> current = () => XDocument.Load(db).Root.Element("current");
            Action<Window,string> render = (window, suffix) => {
                if (!String.IsNullOrEmpty(preview)) Render(window, Path.ChangeExtension(preview, "." + suffix + ".png"), 888, 600);
            };
            Check(!has(1,"Daihatsu") && has(1,"OpeningAsw") && !has(1,"HighLuck") && has(2,"Daihatsu") &&
                !has(3,"Fighter"), "Invalid legacy database setup");
            byte[] initial = File.ReadAllBytes(db);
            string raw = Start2Fixture();
            foreach (string invalid in new[] { "{}", "not-json", raw.Substring(0, raw.Length - 9),
                raw.Replace("api_mst_equip_ship","missing"), raw.Replace("[194]","[999]"),
                raw.Replace("1303","1302"), raw.Replace("\"30\":1","\"30\":8"),
                "{\"api_result\":0,\"api_data\":" + raw + "}" })
            {
                File.WriteAllText(input, invalid, Encoding.UTF8);
                try { prepare(); throw new Exception("Broken Start2 accepted"); }
                catch (TargetInvocationException ex) { Check(ex.InnerException is InvalidDataException, "Wrong Start2 error " + ex.InnerException); }
            }
            File.WriteAllText(input, "svdata={\"api_result\":1,\"api_data\":" + raw + "}", Encoding.UTF8);
            var review = prepare();
            var diff = (ListBox)review.FindName("Differences");
            var filter = (ComboBox)review.FindName("ShowOnly");
            Check(((ComboBox)review.FindName("Policy")).SelectedIndex == 0 && apply(review).IsEnabled,
                "Keep custom rules must be the default");
            render(review, "start2");
            filter.SelectedIndex = 1;
            Check(diff.Items.Count == 1 && ((string)Property(diff.Items[0],"Before")).Contains("大发 不可带"), "Missing custom conflict");
            filter.SelectedIndex = 2;
            Check(diff.Items.Count == 3, "New ship preview or enemy exclusion");
            review.Close();
            Check(File.ReadAllBytes(db).SequenceEqual(initial) && !has(3,"Fighter"), "Preview or cancellation wrote to disk");
            review = prepare();
            Click(apply(review));
            Check(!has(1,"Daihatsu") && has(1,"Special") && has(1,"OpeningAsw") && !has(1,"HighLuck") &&
                !has(2,"Daihatsu") && has(2,"Drum") && !has(3,"Drum") && has(3,"Fighter") && has(3,"Bomber") &&
                ((string)Property(skills(3),"AirTip")).Contains("限定水爆") && !has(3,"OpeningAsw") &&
                !has(4,"Bomber") && !has(4,"Fighter") && has(4,"Daihatsu") && !has(5,"Drum"), "Incorrect Start2 capabilities");
            Check(current().Elements("form").Count()==3 && current().Element("start2").Elements("ship").Count()==5,
                "Game data saved as custom rules");
            ((ComboBox)page.FindName("Scope")).SelectedIndex = 1;
            render(page,"start2-catalog");
            var store = Hidden(main,"database");
            Invoke(store,"Export",full,true);
            var fullReview = (Window)Invoke(page,"CreateReview", full);
            Check(!apply(fullReview).IsEnabled && !XDocument.Load(full).Descendants("start2").Any(), "Export pinned game defaults");
            fullReview.Close();

            File.WriteAllText(input,raw.Replace("\"api_sortno\":303","\"api_sortno\":0"), Encoding.UTF8);
            review = prepare();
            ((ComboBox)review.FindName("ShowOnly")).SelectedIndex = 4;
            var missing = (ListBox)review.FindName("Differences");
            Check(!apply(review).IsEnabled && missing.Items.Count == 1 &&
                ((string)Property(missing.Items[0],"Name")).Contains("示例舰丙"), "Missing records should remain and be listed");
            review.Close();
            File.WriteAllText(input,raw, new UTF8Encoding(false));
            Invoke(store,"Reload");
            review = prepare();
            var policy = (ComboBox)review.FindName("Policy");
            var text = (TextBox)review.FindName("Confirmation");
            Check(!apply(review).IsEnabled, "Identical update should not create a new version");
            policy.SelectedIndex = 1;
            Night(main,true);
            render(review,"start2-warning");
            Night(main,false);
            text.Text = "覆盖";
            Check(!apply(review).IsEnabled && ((FrameworkElement)review.FindName("Danger")).Visibility == Visibility.Visible,
                "Missing serious warning");
            Invoke(review,"Apply",new object[] { null, null });
            Check(!has(1,"Daihatsu"),"Bypassed the typed confirmation");
            text.Text = "确认覆盖";
            Check(apply(review).IsEnabled, "Typed confirmation did not enable the action");
            policy.SelectedIndex = 0;
            policy.SelectedIndex = 1;
            Check(text.Text == "" && !apply(review).IsEnabled, "Consent carried over between strategies");
            text.Text = "确认覆盖";
            Click(apply(review));
            var rule = current().Elements("form").Single(e => (string)e.Attribute("name")=="霞改二");
            Check(has(1,"Daihatsu") && has(1,"OpeningAsw") && rule.Attribute("daihatsu")==null &&
                (bool)rule.Attribute("special") && (bool)rule.Attribute("asw") && current().Elements("form").Count()==3,
                "Overwrite changed non-conflicting custom values");
            File.WriteAllText(input,raw.Replace("示例舰改二","示例舰改三").Replace("限定水爆","新限定水爆"),Encoding.UTF8);
            review = prepare();
            Click(apply(review));
            Check(current().Elements("form").Any(f => (string)f.Attribute("name")=="示例舰改三" && !(bool)f.Attribute("asw")) &&
                current().Elements("form").Any(f => (string)f.Attribute("name")=="示例舰改二"), "ID-based rename lost a local rule");
            Invoke(store,"Reload");
            var versions = (Window)Invoke(page,"CreateReview",new object[] { null });
            ((ComboBox)versions.FindName("Versions")).SelectedIndex = 1;
            var restore = (CheckBox)versions.FindName("RestoreRules");
            Check(restore.Visibility == Visibility.Visible && restore.IsChecked == false && apply(versions).IsEnabled,
                "Expected a game-only rollback with current custom rules preserved");
            render(versions,"start2-history");
            Click(apply(versions));
            Check(has(1,"Daihatsu") && has(3,"Bomber") &&
                current().Elements("form").Any(f => (string)f.Attribute("name")=="示例舰改三"), "Game-only rollback lost local rules");
            versions = (Window)Invoke(page,"CreateReview",new object[] { null });
            restore = (CheckBox)versions.FindName("RestoreRules");
            ((ComboBox)versions.FindName("Versions")).SelectedIndex = 3;
            Check(restore.Visibility == Visibility.Visible && !restore.IsChecked.Value, "Rollback strategy not reset");
            restore.IsChecked = true;
            restore.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Check(!apply(versions).IsEnabled, "Full restore should protect existing rules");
            ((ComboBox)versions.FindName("Versions")).SelectedIndex = 2;
            Check(restore.Visibility == Visibility.Collapsed && !apply(versions).IsEnabled, "Same-game history should restore rules");
            ((TextBox)versions.FindName("Confirmation")).Text = "确认覆盖";
            Click(apply(versions));
            Check(!has(1,"Daihatsu") && has(3,"Bomber") && ((string)Property(skills(3),"AirTip")).Contains("限定水爆"),
                "Rollback did not restore both layers after reload");
            versions = (Window)Invoke(page,"CreateReview",new object[] { null });
            var list = (ComboBox)versions.FindName("Versions");
            list.SelectedIndex = list.Items.Count - 1;
            Click(apply(versions));
            Check(!has(3,"Bomber") && has(2,"Daihatsu") && current().Element("start2")==null, "No rollback to embedded catalog");
            Check(protectedPaths.Select((p,i) => bytes[i].SequenceEqual(File.ReadAllBytes(p))).All(s=>s),
                "Start2 changed assignments, marks or history");
            page.Close();
            Console.WriteLine("Start2 local parse, diff, cancel, merge, explicit overwrite, ID rename, restart and rollback passed.");
        }
        finally
        {
            main.Close();
            foreach (string path in new[] { csv, csv + ".bak", csv + ".kcs.xml", csv + ".kcs.history", input, full, db })
                if (File.Exists(path)) File.Delete(path);
        }
    }
}
