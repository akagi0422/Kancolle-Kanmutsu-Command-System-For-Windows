using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Kcs
{
    // Per-roster compressed history. Unchanged files are shared and only the
    // differing byte range of an assignment is stored. Archives are self-contained.
    internal static class HistoryStore
    {
        private const int MaxDocument = 128 * 1024 * 1024;
        private const long MaxExpanded = 512L * 1024 * 1024;
        internal const string Suffix = ".kcs.history";

        private static XElement Part(string name, byte[] bytes, byte[] prior)
        {
            if (ReferenceEquals(bytes, prior)) return null;
            if (bytes == null) return new XElement(name, new XAttribute("absent", true));
            int start = 0, tail = 0;
            if (prior != null)
            {
                int common = Math.Min(bytes.Length, prior.Length);
                while (start < common && bytes[start] == prior[start]) start++;
                if (start == common && bytes.Length == prior.Length) return null;
                while (tail < common - start && bytes[bytes.Length - 1 - tail] == prior[prior.Length - 1 - tail]) tail++;
            }
            return new XElement(name, new XAttribute("start", start), new XAttribute("tail", tail),
                Convert.ToBase64String(bytes, start, bytes.Length - start - tail));
        }

        private static XElement Encode(string tag, FleetSnapshot state, FleetSnapshot prior, HistoryEntry entry)
        {
            var node = new XElement(tag);
            if (entry != null)
            {
                node.Add(new XAttribute("kind", (int)entry.Kind), new XAttribute("time", entry.Time),
                    new XAttribute("name", entry.Name), new XAttribute("detail", entry.Detail));
                if (entry.Follow != null)
                    node.Add(new XAttribute("local", String.Join(",", entry.Follow.Select(p =>
                        p.Value == 0 ? p.Key.ToString() : p.Key + "=" + p.Value))));
            }
            node.Add(Part("csv", state.Csv, prior == null ? null : prior.Csv),
                Part("xml", state.Xml, prior == null ? null : prior.Xml));
            return node;
        }

        private static byte[] Pack(FleetHistory history)
        {
            var root = new XElement("history", new XAttribute("version", 1), new XAttribute("cursor", history.Cursor),
                Encode("base", history.Baseline, null, null));
            FleetSnapshot prior = history.Baseline;
            long size = Size(prior, null);
            foreach (var step in history.Steps)
            {
                size += Size(step.State, prior);
                root.Add(Encode("step", step.State, prior, step));
                prior = step.State;
            }
            foreach (var archive in history.Archives)
            {
                size += Size(archive.State, null);
                root.Add(Encode("archive", archive.State, null, archive));
            }
            if (size > MaxExpanded || root.ToString(SaveOptions.DisableFormatting).Length > MaxDocument - 1024)
                throw new InvalidDataException("历史记录过大，请先备份并整理历史和存档。");
            using (var buffer = new MemoryStream())
            {
                using (var zip = new GZipStream(buffer, CompressionMode.Compress, true))
                    root.Save(zip, SaveOptions.DisableFormatting);
                return buffer.ToArray();
            }
        }

        private static long Size(FleetSnapshot state, FleetSnapshot prior)
        {
            return (prior != null && state.Csv == prior.Csv ? 0L : state.Csv.Length) +
                (state.Xml == null || (prior != null && state.Xml == prior.Xml) ? 0L : state.Xml.Length);
        }

        private static byte[] Expand(XElement part, byte[] prior, ref long budget)
        {
            if (part == null) return prior;
            if ((bool?)part.Attribute("absent") == true) return null;
            int start = (int)part.Attribute("start");
            int tail = (int)part.Attribute("tail");
            byte[] delta = Convert.FromBase64String(part.Value);
            int length = checked(start + delta.Length + tail);
            if (start < 0 || tail < 0 || start + tail > (prior == null ? 0 : prior.Length) || (budget -= length) < 0)
                throw new InvalidDataException("历史记录的快照范围无效。");
            var bytes = new byte[length];
            if (start != 0) Buffer.BlockCopy(prior, 0, bytes, 0, start);
            Buffer.BlockCopy(delta, 0, bytes, start, delta.Length);
            if (tail != 0) Buffer.BlockCopy(prior, prior.Length - tail, bytes, length - tail, tail);
            return bytes;
        }

        private static FleetSnapshot Decode(XElement node, FleetSnapshot prior, ref long budget)
        {
            if (node == null) throw new InvalidDataException("历史记录缺少初始名单。");
            var csv = Expand(node.Element("csv"), prior == null ? null : prior.Csv, ref budget);
            var xml = Expand(node.Element("xml"), prior == null ? null : prior.Xml, ref budget);
            if (csv == null) throw new InvalidDataException("历史记录中的名单为空。");
            return new FleetSnapshot(csv, xml);
        }

        private static HistoryEntry Entry(XElement node, FleetSnapshot prior, ref long budget)
        {
            var kind = (EditKind)(int)node.Attribute("kind");
            if (!Enum.IsDefined(typeof(EditKind), kind) || (kind == EditKind.Archive) != (prior == null))
                throw new InvalidDataException("历史记录的操作类型无效。");
            string local = (string)node.Attribute("local");
            Dictionary<int, int> follow = null;
            if (local != null)
            {
                follow = new Dictionary<int, int>();
                foreach (string item in local.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] pair = item.Split('=');
                    int id = Int32.Parse(pair[0]);
                    int tag = pair.Length == 1 ? 0 : Int32.Parse(pair[1]);
                    if (pair.Length > 2 || id < 1 || tag < 0 || tag > EventPlan.Limit)
                        throw new InvalidDataException("POI 合并选项无效。");
                    follow.Add(id, tag);
                }
            }
            if (kind == EditKind.Import && follow == null) throw new InvalidDataException("缺少 POI 合并选项。");
            return new HistoryEntry(kind, (string)node.Attribute("name"), (string)node.Attribute("detail"),
                Decode(node, prior, ref budget), follow, (DateTime)node.Attribute("time"));
        }

        internal static byte[] Load(FleetHistory history)
        {
            string file = history.Path + Suffix;
            if (!File.Exists(file)) return null;
            if (new FileInfo(file).Length > MaxDocument) throw new InvalidDataException("历史文件过大。");
            byte[] data = File.ReadAllBytes(file);
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = MaxDocument };
            using (var buffer = new MemoryStream(data))
            using (var zip = new GZipStream(buffer, CompressionMode.Decompress))
            using (var reader = XmlReader.Create(zip, settings))
            {
                var root = XElement.Load(reader);
                if (root.Name != "history" || (int?)root.Attribute("version") != 1)
                    throw new InvalidDataException("无法识别历史文件版本。");
                long budget = MaxExpanded;
                var prior = history.Baseline = Decode(root.Element("base"), null, ref budget);
                foreach (var node in root.Elements("step"))
                {
                    var entry = Entry(node, prior, ref budget);
                    history.Steps.Add(entry);
                    prior = entry.State;
                }
                foreach (var node in root.Elements("archive"))
                    history.Archives.Add(Entry(node, null, ref budget));
                history.Cursor = (int)root.Attribute("cursor");
                if (history.Cursor < 0 || history.Cursor > history.Steps.Count)
                    throw new InvalidDataException("历史记录的当前位置无效。");
            }
            return data;
        }

        private static void Verify(string file, byte[] expected)
        {
            if (expected == null ? File.Exists(file) : !File.Exists(file) ||
                new FileInfo(file).Length != expected.Length || !File.ReadAllBytes(file).SequenceEqual(expected))
                throw new IOException("名单、活动配置或历史已在其他程序中更改。请按 F5 重新加载后再操作。");
        }

        private static void Replace(string path, byte[] expected, byte[] bytes, bool backup = false)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                if (bytes != null) File.WriteAllBytes(temp, bytes);
                Verify(path, expected);
                if (bytes == null) File.Delete(path);
                else if (expected == null) File.Move(temp, path);
                else File.Replace(temp, path, backup ? path + ".bak" : null);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static byte[] Commit(FleetHistory draft, FleetSnapshot previous, byte[] saved)
        {
            string csv = draft.Path, xml = csv + ".kcs.xml", log = csv + Suffix;
            var next = draft.Current;
            var packed = Pack(draft);
            // Serialize GUI writers. Verify even unchanged files, then publish the CSV
            // last so that a failed metadata save never replaces the user's .bak.
            using (new FileStream(csv + ".kcs.lock", FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.None, 1, FileOptions.DeleteOnClose))
            {
                Verify(csv, previous.Csv);
                Verify(xml, previous.Xml);
                Replace(log, saved, packed);
                bool wroteXml = false;
                try
                {
                    if (!FleetSnapshot.Same(previous.Xml, next.Xml))
                    {
                        Replace(xml, previous.Xml, next.Xml);
                        wroteXml = true;
                    }
                    if (!FleetSnapshot.Same(previous.Csv, next.Csv)) Replace(csv, previous.Csv, next.Csv, true);
                }
                catch
                {
                    try { if (wroteXml) Replace(xml, next.Xml, previous.Xml); }
                    finally { Replace(log, packed, saved); }
                    throw;
                }
            }
            return packed;
        }
    }
}
