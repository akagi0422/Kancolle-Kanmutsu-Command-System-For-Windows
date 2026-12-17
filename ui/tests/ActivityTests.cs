using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Kcs
{
    internal static partial class RosterTests
    {
        static FleetHistory OpenLog(string file)
        {
            var roster = Roster.Load(file);
            return FleetHistory.Open(roster, EventPlan.Load(file, roster.Ships.Max(s => s.Sea)));
        }

        static void CheckUpdate(string file, Encoding incomingEncoding)
        {
            string oldCsv = Header + First.Replace("-1,0,", "-1,2,") + "\r\n" +
                "12,吹雪,ふぶき,-1,3,駆逐艦,10,98,49\r\n" +
                "14,雷,いかずち,-1,0,駆逐艦,10,48,49\r\n" +
                "19,夕張,ゆうばり,-1,1,軽巡洋艦,10,99,49";
            string newCsv = Header.TrimEnd() + ",对潜,幸运,新列\n" +
                "14,雷,いかずち,-1,4,駆逐艦,10,48,49,70,31,\"a,b\"\n" +
                "12,吹雪,ふぶき,-1,1,駆逐艦,10,99,49,89,20,NA\n" +
                "99,吹雪,ふぶき,-1,0,駆逐艦,10,1,49,10,10,NA\n" +
                "42,吹雪改二,ふぶき,-1,\"NA\",駆逐艦,10,79,49,101,32,\"保留\n原格式⭐\"";
            string source = file + ".new.csv";
            File.WriteAllText(file, oldCsv, Gbk);
            File.WriteAllText(source, newCsv, incomingEncoding);
            var plan = new EventPlan("冬季", Labels).WithMarks(new[] { 42, 19 }, true, true, "後段\n⭐");
            plan.SetColor(2, "eCd496");
            plan.Save(file);
            var current = Roster.Load(file);
            var before = new FleetSnapshot(current, plan);
            var log = FleetHistory.Open(current, plan);
            Check(!File.Exists(file + HistoryStore.Suffix), "Opening a roster must not create files");
            Expect<IOException>(() => new RosterUpdate(current, plan, current), "Import into itself");
            var update = new RosterUpdate(current, plan, Roster.Load(source));
            Check(update.Conflicts == 1 && update.Rows.First().Id == 12 && update.Missing == 1 &&
                update.Rows.Single(r => r.Missing).Id == 19 && update.Matched == 3 && update.Added == 1, "Diff counts");
            Dictionary<int, int> follow;
            var result = update.Result(out follow);
            CheckBytes(file, Gbk, oldCsv);
            CheckBytes(source, incomingEncoding, newCsv);
            var ships = Roster.FromBytes(file, result.Csv).Ships.ToDictionary(s => s.Id);
            Check(ships[42].Name == "吹雪改二" && ships[42].Level == 79 && ships[42].Sea == 2 &&
                ships[42].Asw == 101 && ships[42].Luck == 32 && ships[99].Sea == 0 && ships[12].Sea == 3 &&
                ships[14].Sea == 4 && !ships.ContainsKey(19), "Merge by ID with default local conflicts");
            update.Rows.First().Choice = 1;
            result = update.Result(out follow);
            log.Record(EditKind.Import, "POI 更新", update.Summary, result, follow);
            CheckBytes(file, incomingEncoding, newCsv.Replace("\"NA\"", "\"2\""));
            CheckBytes(file + ".bak", Gbk, oldCsv);
            CheckBytes(source, incomingEncoding, newCsv);
            var loaded = EventPlan.Load(file, 4);
            Check(loaded.ColorFor(2) == "#ECD496" && loaded.ColorFor(4) == TagColors.Default(4),
                "POI import changed the color of a tag or a newly inferred tag");
            Check(loaded.MarkFor(42).Reserved && loaded.MarkFor(42).Favorite && loaded.MarkFor(42).Note == "後段\n⭐" &&
                loaded.MarkFor(99).IsEmpty && loaded.Labels[1] == Labels[1] && loaded.Labels.Count == 4 &&
                loaded.Absent[19] == 1 && loaded.MarkFor(19).Favorite, "Lost mark/label/absent tag");
            log = OpenLog(file);
            Check(log.Steps.Count == 1 && log.Move(false) && log.Current.SameAs(before), "Undo import on restart");
            CheckBytes(file, Gbk, oldCsv);
            log = OpenLog(file);
            Check(log.Move(true) && log.Current.SameAs(result), "Persistent redo of UTF-8 import");
            CheckBytes(file, incomingEncoding, newCsv.Replace("\"NA\"", "\"2\""));
            File.AppendAllText(source, "\n19,夕張改二,ゆうばり,-1,0,軽巡洋艦,10,103,55,120,40,NA", incomingEncoding);
            var returned = new RosterUpdate(Roster.Load(file), loaded, Roster.Load(source)).Result(out follow);
            Check(Roster.FromBytes(file, returned.Csv).Ships.Single(s => s.Id == 19).Sea == 1 &&
                !EventPlan.FromBytes(returned.Xml, 4).Absent.ContainsKey(19), "Restore previous tag for returning ID");
            Expect<IOException>(() => update.Result(out follow), "Preview should not accept source changed on disk");
            string local = file + ".conflict.csv";
            File.WriteAllText(local, Header + First, Gbk);
            var sequence = OpenLog(local);
            sequence.Record(EditKind.Assign, "本地预分配", "", new FleetSnapshot(Roster.Load(local).Render(s => 1), null));
            // Make an independent level edit in the export, so the import has an effect even with local priority.
            File.WriteAllText(source, Header + First.Replace("-1,0,", "-1,2,").Replace("63,49", "71,49"), Gbk);
            var conflict = new RosterUpdate(Roster.Load(local), EventPlan.Load(local, 1), Roster.Load(source));
            sequence.Record(EditKind.Import, "冲突保留当前", "", conflict.Result(out follow), follow);
            sequence = OpenLog(local);
            Check(Roster.Load(local).Ships.Single().Sea == 1 && sequence.Steps.Count == 2, "Local conflict priority");
            sequence.Delete(sequence.Steps[0]);
            var repaired = Roster.Load(local).Ships.Single();
            Check(repaired.Sea == 2 && repaired.Level == 71, "Removing preassignment discarded later POI tag");
            Console.WriteLine("POI GBK to UTF-8 ({0}), conflicts, absent/returning ships, byte-exact undo and redo passed.",
                incomingEncoding.GetPreamble().Length == 0 ? "no BOM" : "BOM");
        }

        static void CheckColors(string file)
        {
            File.WriteAllText(file, Header + First, Gbk);
            var log = OpenLog(file);
            var plan = EventPlan.Load(file, 0);
            Check(plan.ColorFor(1) == "#2367C8" && TagColors.TextFor("#FFFF00") == "#000000" &&
                TagColors.TextFor("#001122") == "#FFFFFF", "Default colors or contrast");
            foreach (var value in new[] { "", "#ff2", "blue", "##FFFF00", "#FF000000", "G00000" })
                Expect<InvalidDataException>(() => plan.SetColor(1, value), "Accepted invalid color");
            var csv = log.Current.Csv;
            plan.SetColor(1, " #0d32fa ");
            log.Record(EditKind.Settings, "调色", "", new FleetSnapshot(csv, plan.Serialize()));
            log.CreateArchive("蓝色");
            var rename = plan.WithSettings("冬季", new[] { "后段" });
            log.Record(EditKind.Settings, "改名", "", new FleetSnapshot(csv, rename.Serialize()));
            var changed = rename.WithMarks(new[] { 42 }, true, true, "保留");
            log.Record(EditKind.Marks, "标记", "", new FleetSnapshot(csv, changed.Serialize()));
            log = OpenLog(file);
            Check(EventPlan.Load(file, 0).ColorFor(1) == "#0D32FA", "Reopening lost the custom color");
            log.Delete(log.Steps[0]);
            var read = EventPlan.Load(file, 0);
            Check(read.Name == "冬季" && read.Labels[0] == "后段" && read.ColorFor(1) == TagColors.Default(1) &&
                read.MarkFor(42).Reserved, "Selective color deletion changed name or marks");
            log.Restore(log.Archives.Single());
            Check(EventPlan.Load(file, 0).ColorFor(1) == "#0D32FA", "Archive lost color");
            var named = plan.WithSettings("活动", new[] { "蓝色" });
            log.Record(EditKind.Settings, "改名", "", new FleetSnapshot(csv, named.Serialize()));
            named.SetColor(1, "CA3428");
            log.Record(EditKind.Settings, "红色", "", new FleetSnapshot(csv, named.Serialize()));
            log.Delete(log.Steps[log.Steps.Count - 2]);
            read = EventPlan.Load(file, 0);
            Check(read.Labels[0] == "贴条 1" && read.ColorFor(1) == "#CA3428", "Deleting rename discarded later color");
            Check(log.Move(false) && EventPlan.Load(file, 0).ColorFor(1) == "#0D32FA" &&
                log.Move(true) && EventPlan.Load(file, 0).ColorFor(1) == "#CA3428", "Undo/redo custom color");
            read.SetColor(1, TagColors.Default(1));
            Check(!Encoding.UTF8.GetString(read.Serialize()).Contains("color="), "Reset left an override");
            CheckBytes(file, Gbk, Header + First);
            Console.WriteLine("Tag colors, legacy defaults, archive, selective deletion and undo/redo passed.");
        }

        static void CheckTimeline(string file)
        {
            File.WriteAllText(file, Header + First, Gbk);
            var log = OpenLog(file);
            var start = log.Current;
            Check(!log.Move(false) && !log.Move(true), "Move on empty history");
            log.CreateArchive("开始 <&> ⭐");
            Check(!log.Record(EditKind.Marks, "noop", "", log.Current), "No-op must not create history");
            var initial = log.LiveRoster;
            var csv = initial.Render(s => 1);
            log.Record(EditKind.Assign, "A", "", new FleetSnapshot(csv, null));
            var assigned = log.LiveRoster;
            Check(assigned != initial && assigned.Ships.Single().Sea == 1, "Changed CSV must replace the live roster");
            var plan = EventPlan.Default(1).WithMarks(new[] { 42 }, true, null, null);
            log.Record(EditKind.Marks, "B", "", new FleetSnapshot(csv, plan.Serialize()));
            var after = plan.WithMarks(new[] { 42 }, null, true, "保留备注");
            log.Record(EditKind.Marks, "C", "", new FleetSnapshot(csv, after.Serialize()));
            log.Record(EditKind.Settings, "D", "", new FleetSnapshot(csv, after.WithSettings("春季", Labels).Serialize()));
            Check(log.LiveRoster == assigned && log.LivePlan.Name == "春季" && log.LivePlan.MarkFor(42).Reserved,
                "Metadata edits must reuse the validated roster and publish the new plan");
            string source = file + ".new.csv";
            File.WriteAllText(source, Header + First.Replace("63,49", "80,49"), Gbk);
            var update = new RosterUpdate(Roster.Load(file), EventPlan.Load(file, 1), Roster.Load(source));
            Dictionary<int, int> follow;
            log.Record(EditKind.Import, "E", "", update.Result(out follow), follow);
            Check(log.LiveRoster != assigned && log.LiveRoster.Ships.Single().Level == 80, "Stale roster after POI import");
            var full = log.Current;
            log.CreateArchive("部署完毕");
            log = OpenLog(file);
            Check(log.Archives[0].Name == "开始 <&> ⭐" && log.Archives.Count == 2 && log.Steps.Count == 5, "Named snapshots");
            log.Delete(log.Steps[1]);
            var read = EventPlan.Load(file, 1);
            Check(read.Name == "春季" && !read.MarkFor(42).Favorite && read.MarkFor(42).Reserved &&
                read.MarkFor(42).Note == "保留备注" && read.Labels.Count == 3, "Selective field replay");
            log.Delete(log.Steps[0]);
            var ship = Roster.Load(file).Ships.Single();
            Check(ship.Sea == 0 && ship.Level == 80, "Deleted assignment resurfaced after an inherited import");
            var partial = log.Current;
            Check(log.Move(false) && Roster.Load(file).Ships.Single().Level == 63, "Undo after deletion");
            log.Delete(log.Steps[0]);
            Check(log.Next.Name == "E" && log.Move(true) && EventPlan.Load(file, 1).MarkFor(42).IsEmpty,
                "Rebasing pending redo must not restore deleted marks");
            log = OpenLog(file);
            Check(log.Restore(log.Archives[1]) && log.Current.SameAs(full), "Restore independent archive");
            Check(log.Restore(log.Archives[0]) && log.Current.SameAs(start) && !File.Exists(file + ".kcs.xml"),
                "Restoring a roster without a sidecar");
            Check(log.Move(false) && log.Current.SameAs(full), "Undo restore");
            log.CreateArchive("存档");
            Check(log.Next != null, "Creating an archive cleared redo");
            log.Delete(log.Next);
            Check(log.Next == null && log.Current.SameAs(full), "Deleting a pending redo affected live data");
            log.Delete(log.Archives[2]);
            Check(OpenLog(file).Archives.Count == 2, "Delete individual archive");
            log.Move(false);
            log.Record(EditKind.Restore, "分支", "", partial);
            Check(log.Next == null && log.Archives.Count == 2, "New branch lost archives or retained redo");
            Console.WriteLine("Persistent history, selective deletion, rebased redo, branches and independent archives passed.");
        }

        static void CheckHistoryFailures(string file)
        {
            File.WriteAllText(file, Header + First, Gbk);
            string path = file + HistoryStore.Suffix;
            var log = OpenLog(file);
            var stale = OpenLog(file);
            var original = log.Current;
            log.CreateArchive("原始");
            Expect<IOException>(() => stale.CreateArchive("过时"), "Clobbered another history writer");
            var bytes = File.ReadAllBytes(path);
            var change = new FleetSnapshot(Roster.Load(file).Render(s => 2), EventPlan.Default(2).Serialize());
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                Expect<IOException>(() => log.Record(EditKind.Restore, "locked", "", change), "Locked roster should fail");
            Check(log.LiveRoster.Ships.Single().Sea == 0 && log.LivePlan.Labels.Count == 1,
                "Failed commit published the draft roster or settings");
            Check(log.Current.SameAs(original) && !File.Exists(file + ".kcs.xml") &&
                File.ReadAllBytes(path).SequenceEqual(bytes) && !File.Exists(file + ".bak"),
                "Failed commit changed XML, cursor, log or backup");
            File.WriteAllText(file + ".kcs.xml", "<event><label>他人变更</label></event>", Encoding.UTF8);
            Expect<IOException>(() => log.Record(EditKind.Restore, "stale", "", change), "Stale sidecar overwrite");
            CheckBytes(file, Gbk, Header + First);
            var external = OpenLog(file);
            Check(external.Previous.Kind == EditKind.External && external.Archives.Count == 1 &&
                File.ReadAllBytes(path).SequenceEqual(bytes), "External data did not form a read-only boundary");
            File.WriteAllText(path, "bad");
            Expect<Exception>(() => OpenLog(file), "Accepted corrupt log");
            Check(File.ReadAllText(path) == "bad", "Corrupt history overwritten");
            Console.WriteLine("Locked-file rollback, concurrent histories, external edits and malformed input passed.");
        }
    }
}
