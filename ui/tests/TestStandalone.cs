using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;

// A separate application base ensures the app sees only the distributed EXE at startup.
// No internet access unless the caller explicitly passes --online.
internal static class TestStandalone
{
    static object Call(object target, string name, params object[] args)
    {
        return target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);
    }

    static void Check(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
    }

    static void Probe(string input)
    {
        string folder = AppDomain.CurrentDomain.BaseDirectory;
        string db = Path.Combine(folder, "KCS.Abilities.xml");
        Check(Directory.GetFiles(folder).Length == 1 && File.Exists(Path.Combine(folder, "KCS.UI.exe")),
            "Expected only KCS.UI.exe");
        var app = new Kcs.App();
        app.InitializeComponent();
        var main = new Kcs.MainWindow();
        var page = (Window)Call(main, "CreateAbilityWindow", false);
        Check(((ListBox)main.FindName("Fleet")).Items.Count == 0 &&
            ((ListBox)page.FindName("Forms")).Items.Count >= 871 && !File.Exists(db), "Failed offline startup");
        Check(((FrameworkElement)main.FindName("EncodingBadge")).Visibility == Visibility.Collapsed,
            "No roster should mean no encoding label");
        Console.WriteLine("Standalone EXE startup, no CSV, no sidecars passed.");
        if (input != "")
        {
            string file = input == "--online" ? null : input;
            var update = Call(page, "PrepareGame", file);
            var review = (Window)Call(page, "ReviewGame", update, file);
            Console.WriteLine(((TextBlock)review.FindName("Guide")).Text);
            var apply = (Button)review.FindName("ApplyButton");
            Check(apply.IsEnabled && !File.Exists(db), "No preview or unexpected early write");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var doc = XDocument.Load(db);
            int count = doc.Descendants("ship").Count();
            Check(count >= 800 && !doc.Descendants("form").Any(), "Expected full catalog without overrides");
            var current = doc.Root.Element("current");
            var ship = current.Element("start2").Elements("ship").Single(s => (int)s.Attribute("id") == 488);
            Check((string)ship.Attribute("fit") == "11111", "Incorrect 由良改二 record");
            var next = new Kcs.MainWindow();
            var reopened = (Window)Call(next, "CreateAbilityWindow", false);
            Check(((ListBox)reopened.FindName("Forms")).Items.Cast<object>().Any(
                r => (string)r.GetType().GetProperty("Source").GetValue(r, null) == "Start2"), "Did not reload game data");
            if (file != null)
            {
                var repeated = (Window)Call(reopened, "ReviewGame", Call(reopened,"PrepareGame",file), file);
                Check(!((Button)repeated.FindName("ApplyButton")).IsEnabled, "Duplicate version generated");
                repeated.Close();
            }
            var versions = (Window)Call(reopened, "CreateReview", new object[] { null });
            ((Button)versions.FindName("ApplyButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(XDocument.Load(db).Root.Element("current").Element("start2") == null, "Failed rollback to built-ins");
            reopened.Close();
            next.Close();
            Console.WriteLine("{0} update, {1} ships, restart and rollback passed.", file == null ? "KCWiki HTTPS" : "Local Start2", count);
        }
        page.Close();
        main.Close();

        string utf8 = Path.Combine(folder, "KanmutsuListUTF8.csv");
        File.WriteAllText(utf8, "艦 ID,艦名,假名,艦隊,出擊海域,艦種,速力,等級\n" +
            "32,雪風改二,ゆきかぜ,-1,0,駆逐艦,10,99", new System.Text.UTF8Encoding(false));
        var auto = new Kcs.MainWindow();
        Check(((ListBox)auto.FindName("Fleet")).Items.Count == 1 &&
            ((TextBlock)auto.FindName("FileName")).Text == "KanmutsuListUTF8.csv" &&
            ((TextBlock)auto.FindName("RosterEncoding")).Text == "UTF-8" &&
            ((string)((FrameworkElement)auto.FindName("EncodingBadge")).ToolTip).Contains("无 BOM"),
            "Did not auto-load UTF-8 CSV without BOM");
        auto.Close();
        Console.WriteLine("Standalone UTF-8 startup and encoding indicator passed.");
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 2 && args[0] == "--probe")
            {
                Probe(args[1]);
                return 0;
            }
            string input = args.Length == 0 ? "" : args[0];
            if (input != "" && input != "--online") input = Path.GetFullPath(input);
            string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "KcsStandalone-" + Guid.NewGuid())).FullName;
            var exe = Path.GetFullPath(Path.Combine("build", "KCS.UI.exe"));
            File.Copy(exe, Path.Combine(folder, "KCS.UI.exe"));
            var domain = AppDomain.CreateDomain("KcsStandalone", null, new AppDomainSetup { ApplicationBase = folder });
            try
            {
                return domain.ExecuteAssembly(Assembly.GetExecutingAssembly().Location, new[] { "--probe", input });
            }
            finally
            {
                AppDomain.Unload(domain);
                foreach (string name in new[] { "KCS.UI.exe", "KCS.Abilities.xml", "KCS.UI.theme", "KanmutsuListUTF8.csv" })
                    File.Delete(Path.Combine(folder, name));
                Directory.Delete(folder);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.GetBaseException());
            return 1;
        }
    }
}
