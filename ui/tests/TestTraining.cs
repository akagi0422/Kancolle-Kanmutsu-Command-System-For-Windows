using System;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Xml.Linq;

internal static partial class TestUi
{
    static void CheckTraining(Window main, string input, string preview)
    {
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        string db = Path.Combine(dir, "KCS.Abilities.xml");
        Check(dir.TrimEnd('\\').Split('\\').Last().StartsWith("KcsUi-") && !File.Exists(db), "Test in isolation");
        string csv = Path.Combine(dir,"training.csv"), next = Path.Combine(dir,"next.csv");
        string excel = Path.Combine(dir,"training.xlsx");
        Func<Window> open = () => (Window)Invoke(main,"CreateTrainingWindow");
        Action<Window,string> render = (w, name) => {
            if (!String.IsNullOrEmpty(preview)) Render(w,Path.ChangeExtension(preview,name + ".png"),1080,701);
        };
        try
        {
            var page = open();
            Check(((FrameworkElement)page.FindName("Welcome")).Visibility == Visibility.Visible &&
                !((Button)page.FindName("ExportButton")).IsEnabled, "Missing first-use prompt");
            render(page,"welcome");
            page.Close();
            var abilities = (Window)Invoke(main,"CreateAbilityWindow",false);
            var review = (Window)Invoke(abilities,"ReviewGame",Invoke(abilities,"PrepareGame",input),input);
            Click((Button)review.FindName("ApplyButton"));
            abilities.Close();
            // Upgrade an ability-only database without changing the master IDs or fitting rules.
            var legacy = XDocument.Load(db);
            var nodes = legacy.Descendants("ship").ToList();
            foreach (var node in nodes)
                foreach (string key in new[]{"no","next","level","speed","luck","slots","cost"})
                    node.Attribute(key).Remove();
            legacy.Save(db);
            main.Close();
            main = new Kcs.MainWindow();
            page = open();
            Check(((FrameworkElement)page.FindName("Welcome")).Visibility == Visibility.Visible,
                "Legacy database must ask to install training data");
            page.Close();
            abilities = (Window)Invoke(main,"CreateAbilityWindow",false);
            review = (Window)Invoke(abilities,"ReviewGame",Invoke(abilities,"PrepareGame",input),input);
            Click((Button)review.FindName("ApplyButton"));
            abilities.Close();
            Console.WriteLine("Legacy ability-only update recognized even with identical fit and IDs.");
            page = open();
            var records = (ListBox)page.FindName("Records");
            var scope = (ComboBox)page.FindName("Scope");
            Action<int,int,int> select = (tab, filter, key) => Invoke(page,"ChangeTab",tab,filter,key);
            Func<string,string> text = key => ((TextBlock)page.FindName(key)).Text;
            Func<string> status = () => (string)Property(records.SelectedItem,"Status");
            Func<string> label = () => (string)Property(records.SelectedItem,"Name");
            Action<string> action = name => Click(((Panel)page.FindName("Actions")).Children.OfType<Button>()
                .Single(b => (string)b.Content == name));
            Func<XElement> state = () => XDocument.Load(csv+".kcs.xml").Root.Element("training");
            Action update = () => {
                var change = (Window)Invoke(main,"CreateUpdateWindow",next);
                var apply = (Button)change.FindName("ApplyButton");
                if (!apply.IsEnabled) ((CheckBox)change.FindName("Acknowledge")).IsChecked=true;
                Click(apply);
            };
            Console.WriteLine("Training: "+text("Overview") + ", " + records.Items.Count+" families");
            Check(records.Items.Count > 300,"Missing line data");
            render(page,"full");
            if (!String.IsNullOrEmpty(preview))
                Render(page,Path.ChangeExtension(preview,"compact.png"),914,510);
            select(1,10,-1);
            Console.WriteLine("Unresolved: " + String.Join(" / ", records.Items.Cast<object>().Select(r => Property(r,"Name"))));
            Invoke(main,"ExportTraining",excel);
            page.Close();
            string header="舰 ID,舰名,假名,舰队,出击海域,舰种,速力,等级,后续改造";
            string[] rows = {header, "1,鈴谷改二,すずや,-1,0,航空巡洋艦,10,99,鈴谷航改二",
                "2,鈴谷航改二,すずや,-1,1,軽空母,10,92,鈴谷改二", "3,宗谷,そうや,-1,0,補給艦,5,81,宗谷",
                "4,伊勢,いせ,-1,0,戦艦,5,11,伊勢改", "5,Верный,ヴェールヌイ,-1,0,駆逐艦,10,93,NA"};
            File.WriteAllLines(csv,rows,Encoding.UTF8);
            Invoke(main,"LoadFile",csv);
            page = open();
            records = (ListBox)page.FindName("Records");
            scope = (ComboBox)page.FindName("Scope");
            select(0,1,-1);
            Check(records.Items.Count==4,"Renamed and duplicate ships grouped incorrectly");
            select(0,3,-1);
            Check(records.Items.Count==1 && label()=="鈴谷","Count duplicate lines only once");
            select(0,1,35);
            Check(label()=="響","Renamed Верный missing from 響 line");
            select(0,0,1);
            Check(label()=="睦月" && status()=="未持有","Expected absent ship");
            action("暂时忽略");
            select(0,4,-1);
            Check(records.Items.Count==1 && status()=="已忽略","Ignore filter");
            Invoke(main,"MoveHistory",false);
            Check(!File.Exists(csv+".kcs.xml"),"Undo ignore");
            Invoke(main,"MoveHistory",true);
            var log=main.GetType().GetField("history",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(main);
            Invoke(log,"CreateArchive","活动测试");
            select(1,0,3);
            Check(status()=="形态待确认","Ambiguous same-name form cannot be guessed");
            var panel = (Panel)page.FindName("Details");
            var combo = panel.Children.OfType<ComboBox>().First();
            combo.SelectedIndex=0;
            Click(panel.Children.OfType<Button>().First());
            Check(state().Element("pin")!=null && status()=="可逆改装","Manual resolution");
            var pinnedRow = ((ListBox)main.FindName("Fleet")).Items.Cast<object>().Single(r => Field(r,"Id")==3);
            var skill = Property(pinnedRow,"Skills");
            var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            Check(skill.GetType().GetField("Confirmed",flags).GetValue(skill)!=null,"Manual form not applied to fleet");
            select(1,0,4);
            Check(text("Overview").Contains("提醒 1 艘"),"Pure reversible forms counted");
            action("保留当前形态");
            Check(text("Overview").Contains("提醒 0 艘"),"Held form counted");
            action("解除保留");
            select(1,0,1);
            render(page,"remodel");
            page.Opacity=0;
            page.ShowActivated=false;
            page.Show();
            Check(page.IsVisible,"Training editor requires a live owner");
            Action<int,int,string> add = (id, option, level) => {
                select(1,0,id);
                bool applied = false;
                page.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(() => {
                    Window w = Application.Current.Windows.Cast<Window>().Single(x=>x is Kcs.GoalWindow);
                    try
                    {
                        ((ComboBox)w.FindName("Target")).SelectedIndex=option;
                        if (level!="") ((TextBox)w.FindName("Level")).Text=level;
                        ((TextBox)w.FindName("Note")).Text="练级与改装 ✓";
                        Click((Button)w.FindName("ApplyButton"));
                        applied=true;
                    }
                    finally { if (!applied) w.Close(); }
                }));
                action("添加计划");
                Check(applied,"Goal editor could not save");
            };
            add(1,1,"");
            add(4,2,"");
            add(5,0,"99");
            page.Close();
            page=open();
            records=(ListBox)page.FindName("Records");
            scope=(ComboBox)page.FindName("Scope");
            select(2,0,4);
            Check(records.Items.Count==3 && status()=="培养中","Plan records");
            render(page,"plans");
            select(3,0,0);
            Check((string)Property(records.SelectedItem,"B") == 5750.ToString("N0"), "Route sum: 800 + 150 + 4800");
            select(3,0,2);
            Check((string)Property(records.SelectedItem,"B")=="3", "Blueprint totals");
            render(page,"cost");
            scope.SelectedIndex=1;
            Check((string)Property(records.SelectedItem,"B")=="1", "Only next steps of ready ships");
            Invoke(main,"ExportTraining",excel);
            using (var package=Package.Open(excel,FileMode.Open,FileAccess.Read))
            {
                var xml = XDocument.Load(package.GetPart(new Uri("/xl/workbook.xml",UriKind.Relative)).GetStream());
                Check(String.Join("/",xml.Descendants().Where(x=>x.Name.LocalName=="sheet")
                    .Select(x=>(string)x.Attribute("name")))=="舰娘图鉴/改装一览/培养计划/改装资源", "Training workbook sheets");
                var summary = XDocument.Load(package.GetPart(new Uri("/xl/worksheets/sheet4.xml",UriKind.Relative)).GetStream());
                Check(summary.Descendants().Any(x=>x.Name.LocalName=="v" && x.Value=="5750") &&
                    summary.Descendants().Any(x=>x.Name.LocalName=="autoFilter"),"Numeric cost totals and filters");
            }
            var archives = (System.Collections.IList)log.GetType().GetField("Archives",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(log);
            Invoke(main,"SaveMarks",new[]{4},true,null,null);
            Check((bool)Invoke(log,"Restore",archives[0]),"No changes on archive restore");
            Check(state().Elements("goal").Count()==3 && state().Element("pin")!=null,"Archive overwrote goals");
            page.Close();
            Invoke(main,"LoadFile",csv);
            File.WriteAllLines(next,new[]{header,rows[1],rows[2],rows[3],
                "4,伊勢改,いせ,-1,0,航空戦艦,5,88,伊勢改二","6,睦月,むつき,-1,0,駆逐艦,10,3,睦月改"},Encoding.UTF8);
            update();
            page=open();
            records=(ListBox)page.FindName("Records");
            select(2,4,-1);
            Check(records.Items.Count==1 && label()=="Верный","Missing plan not retained");
            select(3,0,0);
            Check((string)Property(records.SelectedItem,"B")==5600.ToString("N0"),"Already paid step double-counted");
            Check(state().Element("ignore")==null,"Holding an ignored ship should remove ignore");
            File.WriteAllLines(next,new[]{header,rows[1],rows[2],rows[3],
                "4,伊勢改二,いせ,-1,0,航空戦艦,5,88,NA",rows[5].Replace("93","99")},Encoding.UTF8);
            update();
            Invoke(page,"Refresh");
            select(2,3,-1);
            Check(records.Items.Count==2 && state().Elements("goal").Count(x=>(bool)x.Attribute("done"))==2,"Plan completion");
            Invoke(main,"MoveHistory",false);
            Check(!state().Elements("goal").Any(x=>(bool)x.Attribute("done")),"Undo completion with POI update");
            Invoke(main,"MoveHistory",true);
            Check(state().Elements("goal").Count(x=>(bool)x.Attribute("done"))==2,"Redo completion with POI update");
            page.Close();
            log = main.GetType().GetField("history",flags).GetValue(main);
            var steps=(System.Collections.IList)log.GetType().GetField("Steps",flags).GetValue(log);
            Invoke(log,"Delete", steps.Cast<object>().Single(x=>(string)Property(x,"Name")=="确认当前形态"));
            Check(state().Element("pin")==null && state().Elements("goal").Count()==3 &&
                state().Elements("goal").Count(x=>(bool)x.Attribute("done"))==2,"Training edit replay across restore and two imports");
            Invoke(main,"ApplyHistory",true);
            if (!String.IsNullOrEmpty(preview))
            {
                var theme = typeof(Kcs.MainWindow).GetMethod("ApplyTheme",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
                theme.Invoke(null,new object[]{true});
                page=open();
                records=(ListBox)page.FindName("Records");
                select(1,0,1);
                render(page,"dark");
                page.Close();
                theme.Invoke(null,new object[]{false});
            }
            Console.WriteLine("Training UI, roster grouping, manual form, alerts, goals, resource sums, Excel, archive, POI and completion passed.");
        }
        finally
        {
            foreach(string path in new[]{csv,csv+".bak",csv+".kcs.xml",csv+".kcs.history",next,db,excel})
                if(File.Exists(path)) File.Delete(path);
        }
    }
}
