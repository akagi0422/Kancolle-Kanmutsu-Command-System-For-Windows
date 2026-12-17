using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Kcs
{
    internal static partial class RosterTests
    {
        const string Header = "舰 ID,舰名,假名,舰队,出击海域,舰种,速力,等级,状态\r\n";
        const string First = "42,吹雪,ふぶき,-1,0,駆逐艦,10,63,49";
        static readonly Encoding Gbk = Encoding.GetEncoding(936);
        static readonly string[] Labels = { "贴条 1", "贴条,2", "贴条 3" };

        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }

        static void Expect<T>(Action action, string message) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new Exception(message);
        }

        static void CheckBytes(string file, Encoding encoding, string expected)
        {
            Check(File.ReadAllBytes(file).SequenceEqual(encoding.GetPreamble().Concat(encoding.GetBytes(expected))),
                "Unexpected file contents or encoding: " + file);
        }

        static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        // Only compare the reference report for the unmodified bundled POI file.
        static void CheckSample(string source, string copy)
        {
            File.Copy(source, copy);
            byte[] original = File.ReadAllBytes(copy);
            var roster = Roster.Load(copy);
            if (Hash(original) == "9aef38b2c745cc10785f99cb7708c24fb0ac6426804a3876f9b0a236cb37a420")
            {
                var plan = EventPlan.Default(13);
                string report = copy + ".report.csv";
                roster.Export(report, plan.Name, plan.Labels);
                string hash = Hash(File.ReadAllBytes(report));
                Check(hash == "8a6ebccefd0d9fcd4a68d328b751c8be2c3f9716b02774e66ccbecefd222dc39",
                    "Unexpected default export: " + hash);
                Console.WriteLine("Bundled roster: 13-area report matches the reference export.");
            }
            var target = roster.Ships.First();
            int sea = target.Sea == 998 ? 0 : 998;
            roster.Assign(new[] { target }, sea);
            var updated = Roster.Load(copy).Ships.ToDictionary(s => s.Id);
            Check(updated.Count == roster.Ships.Count && updated[target.Id].Sea == sea, "Assignment by ID");
            Check(roster.Ships.All(s => updated[s.Id].Sea == s.Sea), "Unselected ships changed");
            Check(File.ReadAllBytes(copy + ".bak").SequenceEqual(original), "Sample backup");
            Console.WriteLine("POI copy: {0} ships, {1} types, {2}", roster.Ships.Count,
                roster.Ships.Select(s => s.Type).Distinct().Count(), roster.EncodingName);
        }

        static void CheckRoundTrip(string file, Encoding encoding)
        {
            const string csv = Header + First + "\n" +
                "4,雷,いかずち,-1,0,駆逐艦,10,48,\r\n" +
                "7,吹雪,ふぶき,-1,3,駆逐艦,10,99,49\r\n" +
                "91,\"夕張,\"\"改\"\"\",,-1,1,軽巡洋艦,15,100,\"一行目\r\n二行目\"";
            File.WriteAllText(file, csv, encoding);
            var roster = Roster.Load(file);
            var ships = roster.Ships;
            Check(ships.Select(s => s.Id).SequenceEqual(new[] { 91, 7, 42, 4 }), "GBK type/name and level order");
            Check(ships[0].Name == "夕張,\"改\"" && ships[0].Speed == 15 && ships[2].Kana == "ふぶき", "CSV fields");
            roster.Assign(new[] { ships[2], ships[0] }, 3);
            string edited = csv.Replace("-1,0,駆逐艦,10,63", "-1,3,駆逐艦,10,63").Replace("-1,1,", "-1,3,");
            CheckBytes(file, encoding, edited);
            CheckBytes(file + ".bak", encoding, csv);
            Check(ships[0].Sea == 3 && ships[2].Sea == 3, "Batch update in memory");

            string output = file + ".report.csv";
            Expect<InvalidDataException>(() => roster.Export(output, "夏季", new[] { "贴条 1" }), "Missing areas");
            roster.Export(output, "夏季", Labels);
            CheckBytes(output, encoding.CodePage == 65001 ? Encoding.UTF8 : Gbk,
                "夏季 锁船表\r\n贴条 1\r\n艦种,艦名,等级\r\n未分配\r\n" +
                "\"贴条,2\"\r\n艦种,艦名,等级\r\n未分配\r\n贴条 3\r\n艦种,艦名,等级\r\n" +
                "軽巡洋艦,\"夕張,\"\"改\"\"\",100\r\n駆逐艦,吹雪,99\r\n駆逐艦,吹雪,63\r\n");

            roster.Assign(new[] { ships[0] }, 0);
            CheckBytes(file + ".bak", encoding, edited);
            Check(Roster.Load(file).Ships[0].Sea == 0, "Release");
            roster.Assign(ships, 0);
            Check(Roster.Load(file).Ships.All(s => s.Sea == 0), "Reset");
            CheckBytes(file, encoding, edited.Replace("-1,3,", "-1,0,"));
        }

        static void CheckUtf8(string dir)
        {
            string file = Path.Combine(dir, "KanmutsuListGBK.csv");
            string[] headers = {
                "艦 ID,艦名,假名,艦隊,出擊海域,艦種,速力,等級,對潛,幸運,裝備",
                "\"艦　ＩＤ\",艦名,読み,艦隊,出撃海域,艦種,速力,レベル,対潜,運,装備"
            };
            foreach (bool bom in new[] { false, true })
            {
                var encoding = new UTF8Encoding(bom, true);
                foreach (string header in headers)
                {
                    string csv = header + "\n37,\U00020BB7野,よしの,-1,\"NA\",軽巡洋艦,10,91,111,45,\"艦隊,⚓\r\n\U0001F30A\"";
                    File.WriteAllText(file, csv, encoding);
                    var roster = Roster.Load(file);
                    var ship = roster.Ships.Single();
                    Check(roster.EncodingName == "UTF-8" && roster.EncodingLabel == (bom ? "UTF-8（带 BOM）" : "UTF-8（无 BOM）"),
                        "Encoding detection depended on filename or missed BOM");
                    Check(ship.Id == 37 && ship.Name == "\U00020BB7野" && ship.Asw == 111 && ship.Luck == 45,
                        "Unicode ship name or localized header");
                    roster.Assign(roster.Ships, 15);
                    CheckBytes(file, encoding, csv.Replace("\"NA\"", "\"15\""));
                    CheckBytes(file + ".bak", encoding, csv);
                }
            }
            byte[] broken = Encoding.UTF8.GetPreamble().Concat(Gbk.GetBytes(Header + First)).ToArray();
            File.WriteAllBytes(file, broken);
            Expect<InvalidDataException>(() => Roster.Load(file), "Invalid UTF-8 with BOM fell back to GBK");
            Check(File.ReadAllBytes(file).SequenceEqual(broken), "Invalid UTF-8 was rewritten");
            Console.WriteLine("UTF-8 with and without BOM, multilingual headers and lossless Unicode assignments passed.");
        }

        static void CheckStartupNames(string dir)
        {
            string child = Directory.CreateDirectory(Path.Combine(dir, "app")).FullName;
            try
            {
                File.WriteAllText(Path.Combine(dir, "export.csv"), Header + First, Encoding.UTF8);
                Check(Roster.FindDefault(child) == null, "Should not auto-open arbitrary CSV files");
                string parent = Path.Combine(dir, "KanmutsuListUTF8.csv");
                File.WriteAllText(parent, Header + First, Encoding.UTF8);
                Check(Roster.FindDefault(child) == parent, "UTF-8 startup in parent folder");
                foreach (string name in new[] { "KanmutsuList.csv", "KanmutsuListUTF-8.csv", "KanmutsuListUTF8.csv", "KanmutsuListGBK.csv" })
                {
                    string path = Path.Combine(child, name);
                    File.WriteAllText(path, Header + First, Gbk);
                    Check(Roster.FindDefault(child) == path && Roster.Load(path).EncodingName == "GBK",
                        "Startup order or GBK detection failed for " + name);
                }
            }
            finally
            {
                foreach (string file in Directory.GetFiles(child)) File.Delete(file);
                Directory.Delete(child);
            }
        }

        static void CheckFailures(string file)
        {
            foreach (string invalid in new[] { Header + First + "\n" + First, Header + "1,2,3",
                Header + First.Replace("-1,0,", "-1,999,"), Header + "\"missing closing quote",
                Header.Replace("出击海域", "无关列") + First })
            {
                File.WriteAllText(file, invalid, Gbk);
                Expect<InvalidDataException>(() => Roster.Load(file), "Accepted malformed roster: " + invalid);
                CheckBytes(file, Gbk, invalid);
            }

            File.WriteAllText(file, Header + First, Gbk);
            var roster = Roster.Load(file);
            Expect<ArgumentException>(() => roster.Assign(Roster.Load(file).Ships, 1), "Stale selection");
            foreach (int sea in new[] { -1, 999 })
                Expect<ArgumentOutOfRangeException>(() => roster.Assign(roster.Ships, sea), "Invalid sea");
            foreach (string path in new[] { file, file + ".bak", file + ".kcs.xml", file + ".kcs.history" })
                Expect<IOException>(() => roster.Export(path, "活动", Labels), "Export to protected path");
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                Expect<IOException>(() => roster.Assign(roster.Ships, 1), "Locked roster");
            CheckBytes(file, Gbk, Header + First);

            File.AppendAllText(file, "\r\n", Gbk);
            Expect<IOException>(() => roster.Assign(roster.Ships, 2), "Overwrote external edits");
            CheckBytes(file, Gbk, Header + First + "\r\n");
            Check(roster.Ships.Single().Sea == 0, "Failed writes changed the in-memory roster");
        }

        static void CheckStats(string file)
        {
            string csv = Header.TrimEnd() + ",裸装幸运,装备0,对潜,幸运,幸运改修\r\n" +
                First + ",50,三式水中探信儀,\"100\",30,3\r\n" +
                "7,吹雪,ふぶき,-1,0,駆逐艦,10,99,49,50,NA,0,0,0\r\n" +
                "8,吹雪,ふぶき,-1,0,駆逐艦,10,98,49,50,NA,NA,,5\r\n" +
                "9,吹雪,ふぶき,-1,1,駆逐艦,10,88,49,50,NA,-1,?,7\r\n";
            File.WriteAllText(file, csv, Gbk);
            var roster = Roster.Load(file);
            var byId = roster.Ships.ToDictionary(s => s.Id);
            Check(byId[42].Asw == 100 && byId[42].Luck == 30, "Read POI totals, never bare or improvement columns");
            Check(byId[7].Asw == 0 && byId[7].Luck == 0, "Zeros must remain known");
            Check(new[] { 8, 9 }.All(i => byId[i].Asw == null && byId[i].Luck == null), "Invalid stats must be unknown");
            roster.Assign(new[] { byId[42] }, 1);
            CheckBytes(file, Gbk, csv.Replace(First, First.Replace("-1,0,", "-1,1,")));
            CheckBytes(file + ".bak", Gbk, csv);
            File.WriteAllText(file, Header + First, Encoding.UTF8);
            var old = Roster.Load(file).Ships.Single();
            Check(old.Asw == null && old.Luck == null, "Older rosters should load without stats");
        }

        static void CheckMarks(string file)
        {
            string xml = file + ".kcs.xml";
            const string note = "⭐ 王牌 <A> & B\n后段再用，舰娘 #42";
            File.WriteAllText(file, Header + First, Gbk);
            var old = EventPlan.Load(file, 2);
            Check(old.MarkFor(42).IsEmpty && !File.Exists(xml), "Reads must not create a sidecar");
            File.WriteAllText(xml, "<event name=\"旧活动\"><label>一队</label><label>二队</label></event>");
            Expect<IOException>(() => old.WithMarks(new[] { 42 }, true, false, null).Save(file, old),
                "Overwrote settings created in another instance");
            var original = EventPlan.Load(file, 2);
            var edit = original.WithMarks(new[] { 42 }, true, false, note);
            Check(original.MarkFor(42).IsEmpty, "Editing the draft mutated the original plan");
            edit.Save(file, original);
            var current = EventPlan.Load(file, 2);
            Check(current.Name == "旧活动" && current.Labels[1] == "二队" && current.MarkFor(42).Note == note,
                "Labels and multiline Unicode note did not round trip");
            var batch = current.WithMarks(new[] { 42, 9 }, null, true, null);
            batch.Save(file, current);
            var renamed = batch.WithSettings("冬季", Labels);
            renamed.Save(file, batch);
            var reopened = EventPlan.Load(file, 1);
            Check(reopened.MarkFor(42).Favorite && reopened.MarkFor(42).Reserved &&
                reopened.MarkFor(42).Note == note && reopened.MarkFor(9).Reserved &&
                !reopened.MarkFor(9).Favorite && !reopened.MarkFor(9).HasNote,
                "Batch or event edit lost ship marks");
            var before = File.ReadAllBytes(xml);
            Expect<IOException>(() => edit.Save(file, original), "Stale ship mark overwrite");
            Check(File.ReadAllBytes(xml).SequenceEqual(before), "Failed write changed ship marks");
            reopened.WithMarks(new[] { 42 }, false, false, "").Save(file, reopened);
            var removed = EventPlan.Load(file, 3);
            Check(removed.MarkFor(42).IsEmpty && removed.MarkFor(9).Reserved &&
                !File.ReadAllText(xml).Contains("id=\"42\""), "Removing one mark changed another ship");
            CheckBytes(file, Gbk, Header + First);
            Check(!File.Exists(file + ".bak"), "Metadata created a CSV backup");
            File.WriteAllText(xml, "<event><label>A</label><ship id=\"1\"/><ship id=\"1\"/></event>");
            Expect<InvalidDataException>(() => EventPlan.Load(file, 1), "Duplicate mark IDs");
            Console.WriteLine("Marks, mixed batch edits, Unicode, legacy settings and stale writes passed.");
        }

        static void CheckPlans(string file)
        {
            File.WriteAllText(file, Header + First, Gbk);
            var plan = EventPlan.Load(file, 0);
            Check(plan.Name == "活动海域" && plan.Labels.SequenceEqual(new[] { "贴条 1" }), "Default plan");
            new EventPlan(" 夏 & 秋 ", new[] { "  ", "北<海>" }).Save(file);
            plan = EventPlan.Load(file, 3);
            Check(plan.Name == "夏 & 秋" && plan.Labels.SequenceEqual(new[] { "贴条 1", "北<海>", "贴条 3" }),
                "Plan escaping, defaults and extension");
            EventPlan.Default(998).Save(file);
            Check(EventPlan.Load(file, 2).Labels.Count == 998, "Replaced plan or lost empty areas");
            Expect<InvalidDataException>(() => EventPlan.Default(999), "Too many areas");
            File.WriteAllText(file + ".kcs.xml", "<unrelated />");
            Expect<InvalidDataException>(() => EventPlan.Load(file, 2), "Invalid plan format");
            CheckBytes(file, Gbk, Header + First);
        }

        static int Main(string[] args)
        {
            string dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "Kcs-" + Guid.NewGuid())).FullName;
            try
            {
                if (args.Length > 0 && File.Exists(args[0])) CheckSample(args[0], Path.Combine(dir, "copy.csv"));
                CheckRoundTrip(Path.Combine(dir, "GBK 名单.csv"), Gbk);
                CheckRoundTrip(Path.Combine(dir, "UTF8.csv"), new UTF8Encoding(false));
                CheckRoundTrip(Path.Combine(dir, "BOM.csv"), new UTF8Encoding(true));
                CheckStartupNames(dir);
                CheckUtf8(dir);
                CheckFailures(Path.Combine(dir, "bad.csv"));
                CheckStats(Path.Combine(dir, "stats.csv"));
                CheckPlans(Path.Combine(dir, "event.csv"));
                CheckColors(Path.Combine(dir, "colors.csv"));
                CheckMarks(Path.Combine(dir, "marks.csv"));
                CheckUpdate(Path.Combine(dir, "update.csv"), new UTF8Encoding(true));
                CheckUpdate(Path.Combine(dir, "update-no-bom.csv"), new UTF8Encoding(false));
                CheckTimeline(Path.Combine(dir, "history.csv"));
                CheckHistoryFailures(Path.Combine(dir, "stale.csv"));
                Console.WriteLine("All roster tests passed.");
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                return 1;
            }
            finally
            {
                foreach (string path in Directory.GetFiles(dir)) File.Delete(path);
                Directory.Delete(dir);
            }
        }
    }
}
