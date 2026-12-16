using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Kcs
{
    // Current rules and their independent rollback history are replaced in one file.
    internal sealed class AbilityStore
    {
        private const int Limit = 16 * 1024 * 1024;
        private const int MaxVersions = 10;
        private readonly string path;
        private byte[] snapshot;
        internal AbilityRules Current { get; private set; }
        internal List<AbilityRules> Previous { get; private set; }
        internal string FilePath { get { return path; } }

        internal AbilityStore(string file)
        {
            path = Path.GetFullPath(file);
            Current = new AbilityRules();
            Previous = new List<AbilityRules>();
        }

        internal void Reload()
        {
            var old = new List<AbilityRules>();
            var bytes = ReadFile(path);
            var next = bytes == null ? new AbilityRules() : Parse(bytes, old);
            Current = next;
            Previous = old;
            snapshot = bytes;
        }

        private static byte[] ReadFile(string file)
        {
            if (!File.Exists(file)) return null;
            if (new FileInfo(file).Length > Limit) throw new InvalidDataException("适性数据库超过 16 MB。");
            return File.ReadAllBytes(file);
        }

        internal AbilityRules ReadImport(string file)
        {
            var bytes = ReadFile(file);
            if (bytes == null) throw new FileNotFoundException("找不到适性数据库。");
            return Parse(bytes, null, Current);
        }

        private static AbilityRules Parse(byte[] data, List<AbilityRules> previous, AbilityRules local = null)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = Limit, IgnoreComments = true, IgnoreWhitespace = true };
            using (var buffer = new MemoryStream(data))
            using (var reader = XmlReader.Create(buffer, settings))
            {
                var root = XElement.Load(reader);
                if (root.Name != "abilities" || (string)root.Attribute("format") != "1" ||
                    root.Elements("current").Count() != 1 || root.Elements("previous").Count() > MaxVersions ||
                    root.Elements().Any(e => e.Name != "current" && e.Name != "previous"))
                    throw new InvalidDataException("请选择 KCS 适性数据库 XML（格式版本 1）。");
                var next = ReadVersion(root.Element("current"), local);
                if (previous != null)
                {
                    int latest = next.Version;
                    foreach (var element in root.Elements("previous"))
                    {
                        var prior = ReadVersion(element);
                        if (prior.Version >= latest) throw new InvalidDataException("适性历史版本顺序有误。");
                        latest = prior.Version;
                        previous.Add(prior);
                    }
                }
                return next;
            }
        }

        private static AbilityRules ReadVersion(XElement element, AbilityRules local = null)
        {
            var result = new AbilityRules();
            if (element.Attribute("escort") == null || element.Attribute("other") == null || element.Attribute("luck") == null)
                throw new InvalidDataException("适性文件中缺少全局阈值。");
            result.SetThresholds((int)element.Attribute("escort"), (int)element.Attribute("other"), (int)element.Attribute("luck"));
            result.Version = (int?)element.Attribute("version") ?? 0;
            if (result.Version < 0) throw new InvalidDataException("适性版本号无效。");
            result.Source = (string)element.Attribute("source") ?? "外部数据";
            if (result.Source.Length > 256) throw new InvalidDataException("来源说明过长。");
            if (element.Attribute("updated") != null)
                result.Updated = XmlConvert.ToDateTime((string)element.Attribute("updated"), XmlDateTimeSerializationMode.Utc);
            if (element.Elements("start2").Count() > 1) throw new InvalidDataException("Start2 资料重复。");
            if (element.Element("start2") != null) result.Game = GameCatalog.Read(element.Element("start2"));
            var seen = new HashSet<string>();
            foreach (var item in element.Elements().Where(e => e.Name != "start2"))
            {
                if (item.Name != "form" || !String.IsNullOrWhiteSpace(item.Value) || item.HasElements)
                    throw new InvalidDataException("适性数据库中存在未知项目。");
                var values = new bool?[FormRule.Fields.Length];
                foreach (var attr in item.Attributes())
                {
                    if (attr.Name == "name" || attr.Name == "type" || attr.Name == "defaults") continue;
                    int index = Array.IndexOf(FormRule.Fields, attr.Name.ToString());
                    if (index < 0 || (attr.Value != "true" && attr.Value != "false"))
                        throw new InvalidDataException("无法识别适性字段或取值 " + attr);
                    values[index] = attr.Value == "true";
                }
                var form = new FormRule((string)item.Attribute("name"), (string)item.Attribute("type"), values);
                form.Validate();
                if (values.All(v => v == null)) throw new InvalidDataException(form.Name + " 未填写任何适性。");
                if (!seen.Add(form.Key)) throw new InvalidDataException("重复的形态记录 " + form.Name + " / " + form.Type);
                // A full export carries effective values and the fields that followed the original defaults.
                // Matching defaults stay unpinned, while edits or differences between catalogs still import.
                if (item.Attribute("defaults") != null)
                {
                    var baseline = (local ?? result).Baseline(form);
                    foreach (string field in ((string)item.Attribute("defaults")).Split(' '))
                    {
                        int i = Array.IndexOf(FormRule.Fields, field);
                        if (i < 0 || !values[i].HasValue) throw new InvalidDataException("无效的默认适性项目 " + field);
                        if (values[i] == baseline.Values[i]) values[i] = null;
                    }
                }
                result.Set(form);
            }
            return result;
        }

        private static XElement SerializeVersion(string name, AbilityRules rules, bool complete, bool database)
        {
            var element = new XElement(name, new XAttribute("version", rules.Version), new XAttribute("source", rules.Source),
                new XAttribute("escort", rules.Escort), new XAttribute("other", rules.Other), new XAttribute("luck", rules.Luck));
            if (rules.Updated != DateTime.MinValue) element.Add(new XAttribute("updated", rules.Updated));
            if (database && rules.Game.Ships.Count != 0) element.Add(rules.Game.Write());
            IEnumerable<FormRule> forms = rules.Custom.Values;
            var catalog = complete ? rules.Catalog() : null;
            if (complete)
                forms = catalog.Values.Select(rules.Effective)
                    .Where(f => f.Values.Any(v => v.HasValue)).Concat(forms.Where(f => !catalog.ContainsKey(f.Key)));
            foreach (var rule in forms.OrderBy(f => f.Key, StringComparer.Ordinal))
            {
                var item = new XElement("form", new XAttribute("name", rule.Name), new XAttribute("type", rule.Type));
                if (complete && catalog.ContainsKey(rule.Key))
                {
                    var custom = rules.Patch(rule.Key);
                    var inherited = FormRule.Fields.Where((f, i) => rule.Values[i].HasValue &&
                        (custom == null || !custom.Values[i].HasValue)).ToArray();
                    if (inherited.Length > 0) item.Add(new XAttribute("defaults", String.Join(" ", inherited)));
                }
                for (int i = 0; i < rule.Values.Length; i++)
                    if (rule.Values[i].HasValue) item.Add(new XAttribute(FormRule.Fields[i], rule.Values[i].Value));
                element.Add(item);
            }
            return element;
        }

        private static byte[] Serialize(AbilityRules current, IEnumerable<AbilityRules> old, bool complete, bool database = true)
        {
            var root = new XElement("abilities", new XAttribute("format", 1), SerializeVersion("current", current, complete, database),
                old.Select(v => SerializeVersion("previous", v, false, database)));
            using (var stream = new MemoryStream())
            {
                root.Save(stream);
                if (stream.Length > Limit) throw new InvalidDataException("适性数据库超过 16 MB，请减少导入记录。");
                return stream.ToArray();
            }
        }

        internal void Verify()
        {
            if (!FleetSnapshot.Same(snapshot, ReadFile(path)))
                throw new IOException("适性数据库已被其他程序更改。请重新加载后再操作。");
        }

        internal bool Save(AbilityRules draft, string source)
        {
            if (!Current.ChangesTo(draft).Any()) return false;
            var next = draft.Copy();
            next.Version = checked(Current.Version + 1);
            next.Updated = DateTime.UtcNow;
            next.Source = source.Length > 250 ? source.Substring(0, 250) : source;
            var old = new[] { Current }.Concat(Previous).Take(MaxVersions).ToList();
            var data = Serialize(next, old, false);
            using (new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
                4096, FileOptions.DeleteOnClose))
            {
                Verify();
                Write(path, data);
            }
            snapshot = data;
            Current = next;
            Previous = old;
            return true;
        }

        internal void Export(string destination, bool complete)
        {
            destination = Path.GetFullPath(destination);
            if (!String.Equals(Path.GetExtension(destination), ".xml", StringComparison.OrdinalIgnoreCase) ||
                destination.EndsWith(".kcs.xml", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(Path.GetFileName(destination), "KCS.Abilities.xml", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(path, destination, StringComparison.OrdinalIgnoreCase))
                throw new IOException("请选择其他 XML 文件名，避免覆盖活动设置或正在使用的数据库。");
            Verify();
            Write(destination, Serialize(Current, new AbilityRules[0], complete, false));
        }

        private static void Write(string target, byte[] data)
        {
            string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, data);
                if (File.Exists(target)) File.Replace(temp, target, null);
                else File.Move(temp, target);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
