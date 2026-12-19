using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace Kcs
{
    // Both entry points parse the same public master data. Never send a roster or a local path.
    internal sealed class Start2Reader
    {
        internal const string Endpoint = "https://api.kcwiki.moe/start2";
        private const int Limit = 16 * 1024 * 1024;
        private static readonly int[] Categories = { 24, 46, 30, 45, 11 };
        private readonly Dictionary<int, Map> classes, equipment;
        private readonly Map exceptions;

        internal static GameCatalog Load(string file)
        {
            if (file != null)
            {
                using (var stream = File.OpenRead(file)) return Read(stream);
            }
            // Framework 4 targets may otherwise negotiate only TLS 1.0 on older installations.
            if ((int)ServicePointManager.SecurityProtocol != 0)
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            var request = (HttpWebRequest)WebRequest.Create(Endpoint);
            request.UserAgent = "KCS.UI/1.0 (user-requested Start2 check)";
            request.Accept = "application/json";
            request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            request.Timeout = 60000;
            request.ReadWriteTimeout = 30000;
            request.AllowAutoRedirect = false;
            using (var response = (HttpWebResponse)request.GetResponse())
            {
                if (response.StatusCode != HttpStatusCode.OK)
                    throw new InvalidDataException("KCWiki 返回 HTTP " + (int)response.StatusCode + "。");
                using (var stream = response.GetResponseStream()) return Read(stream);
            }
        }

        private static GameCatalog Read(Stream stream)
        {
            string json;
            using (var data = new MemoryStream())
            {
                var block = new byte[32768];
                int count;
                while ((count = stream.Read(block, 0, block.Length)) > 0)
                {
                    if (data.Length + count > Limit) throw new InvalidDataException("Start2 文件超过 16 MB。");
                    data.Write(block, 0, count);
                }
                json = new UTF8Encoding(false, true).GetString(data.GetBuffer(), 0, (int)data.Length);
            }
            json = json.TrimStart('\uFEFF', ' ', '\n', '\r', '\t');
            if (json.StartsWith("svdata=", StringComparison.Ordinal)) json = json.Substring(7);
            Map root;
            try
            {
                var serializer = new JavaScriptSerializer { MaxJsonLength = Limit, RecursionLimit = 64 };
                root = serializer.DeserializeObject(json) as Map;
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("无法解析 JSON，请选择完整的 UTF-8 Start2.json。", ex);
            }
            if (root == null) throw Invalid("JSON 根对象");
            if (root.ContainsKey("api_result") && Number(root["api_result"]) != 1) throw Invalid("api_result");
            if (root.ContainsKey("api_data")) root = Object(root, "api_data");
            return new Start2Reader(root).Parse(root);
        }

        private Start2Reader(Map root)
        {
            classes = Index(root, "api_mst_stype");
            equipment = Index(root, "api_mst_slotitem");
            exceptions = Object(root, "api_mst_equip_ship");
            // Require the category table and matching equipment so a different schema cannot
            // quietly turn every ability off. A ship-specific list can omit a category.
            var categories = Index(root, "api_mst_slotitem_equiptype");
            var found = new HashSet<int>(equipment.Values.Select(Category));
            foreach (int category in Categories)
                if (!categories.ContainsKey(category) || !found.Contains(category))
                    throw Invalid("装备类别 " + category);
            if (!equipment.ContainsKey(75) || Category(equipment[75]) != 30) throw Invalid("运输桶 #75");
        }

        private GameCatalog Parse(Map root)
        {
            var ships = new List<GameShip>();
            // Older ability-only fixtures have no upgrade table. Never infer missing resources from them.
            var upgrades = new Dictionary<int, Map>();
            bool training = root.ContainsKey("api_mst_shipupgrade");
            if (training)
                foreach (var value in ArrayOf(root, "api_mst_shipupgrade"))
                {
                    var u = value as Map;
                    if (u == null || !u.ContainsKey("api_current_ship_id")) throw Invalid("api_mst_shipupgrade");
                    int from = Number(u["api_current_ship_id"]);
                    if (from == 0) continue;
                    if (from < 0 || upgrades.ContainsKey(from)) throw Invalid("改装来源 #" + from);
                    upgrades.Add(from, u);
                }
            foreach (var entry in Index(root, "api_mst_ship"))
            {
                int id = entry.Key;
                var row = entry.Value;
                // Enemy and map-only entries have no positive player sort number.
                if (!row.ContainsKey("api_sortno") || Number(row["api_sortno"]) <= 0) continue;
                Map type;
                if (!classes.TryGetValue(Id(row, "api_stype"), out type)) throw Invalid("舰种 #" + id);
                string name = Text(row, "api_name"), kana = Text(row, "api_yomi");
                var slots = ArrayOf(row, "api_maxeq").Select(Number).ToArray();
                int count = row.ContainsKey("api_slot_num") ? Number(row["api_slot_num"]) : slots.Length;
                if (count < 0 || count > slots.Length || slots.Any(n => n < 0)) throw Invalid("搭载数 #" + id);
                bool specific = exceptions.ContainsKey(id.ToString());
                var rule = Object(specific ? Object(exceptions, id.ToString()) : type, "api_equip_type");
                if (rule.Count == 0) throw Invalid(name + " 的装备适性");
                var values = new bool?[FormRule.Fields.Length];
                var notes = new string[Categories.Length];
                for (int i = 0; i < Categories.Length; i++)
                {
                    bool allowed = Allowed(rule, specific, Categories[i], out notes[i]);
                    if (count == 0)
                    {
                        allowed = false;
                        notes[i] = "";
                    }
                    else if (i >= 3 && allowed && !slots.Take(count).Any(n => n > 0))
                    {
                        allowed = false;
                        notes[i] = "搭载数为 0";
                    }
                    values[i] = allowed;
                }
                var form = new FormRule(name, Text(type, "api_name"), values, kana);
                Remodel info = null;
                if (training)
                {
                    int target;
                    if (!row.ContainsKey("api_aftershipid") || !Int32.TryParse(Convert.ToString(row["api_aftershipid"]), out target))
                        throw Invalid("api_aftershipid");
                    var cost = new int[Remodel.Materials.Length];
                    // api_afterfuel is steel. api_upgrade_level is the stage, not the required level.
                    cost[0] = Required(row, "api_afterbull");
                    cost[1] = Required(row, "api_afterfuel");
                    Map upgrade;
                    if (upgrades.TryGetValue(id, out upgrade))
                    {
                        if (Id(upgrade, "api_id") != target) throw Invalid("改装路线 #" + id);
                        for (int i = 0; i < Remodel.Extra.Length; i++)
                            if (upgrade.ContainsKey(Remodel.Extra[i])) cost[i + 2] = Number(upgrade[Remodel.Extra[i]]);
                    }
                    info = new Remodel(Id(row, "api_sortno"), target, Required(row, "api_afterlv"), Required(row, "api_soku"),
                        ArrayOf(row, "api_luck").Select(Number).ToArray(), slots.Take(count).ToArray(), cost);
                }
                ships.Add(new GameShip(id, form, notes, info));
            }
            if (training && ships.Count > 100 && upgrades.Count == 0)
                throw Invalid("api_mst_shipupgrade");
            if (ships.Count == 0 || (ships.Count > 100 && exceptions.Count == 0))
                throw Invalid("可用的舰娘或单舰适性");
            return new GameCatalog(ships);
        }

        private bool Allowed(Map rule, bool specific, int category, out string note)
        {
            note = "";
            object value;
            bool listed = rule.TryGetValue(category.ToString(), out value);
            if (!specific)
            {
                if (!listed) throw Invalid("舰种适性 " + category);
                int flag = Number(value);
                if (flag != 0 && flag != 1) throw Invalid("舰种适性 " + category);
                return flag == 1;
            }
            // api_mst_equip_ship replaces the class list. A null value allows the whole
            // category, whereas an array permits only the listed item IDs.
            if (!listed) return false;
            if (value == null) return true;
            var list = value as object[];
            if (list == null) throw Invalid("单舰适性 " + category);
            var ids = list.Select(Number).Distinct().OrderBy(n => n).ToArray();
            if (ids.Length == 0) return false;
            foreach (int id in ids)
                if (!equipment.ContainsKey(id) || Category(equipment[id]) != category)
                    throw Invalid("限定装备 #" + id);
            if (category == 30) return ids.Contains(75);
            note = "仅限 " + String.Join("、", ids.Select(id => Text(equipment[id], "api_name")));
            return true;
        }

        private static int Category(Map item)
        {
            var parts = ArrayOf(item, "api_type");
            if (parts.Length < 3) throw Invalid("装备类别 api_type");
            return Number(parts[2]);
        }

        private static Dictionary<int, Map> Index(Map data, string field)
        {
            var result = new Dictionary<int, Map>();
            foreach (object value in ArrayOf(data, field))
            {
                var row = value as Map;
                if (row == null) throw Invalid(field);
                int id = Id(row, "api_id");
                if (result.ContainsKey(id)) throw Invalid(field + " 重复 ID " + id);
                result.Add(id, row);
            }
            if (result.Count == 0) throw Invalid(field);
            return result;
        }

        private static int Required(Map row, string key)
        {
            if (!row.ContainsKey(key)) throw Invalid(key);
            return Number(row[key]);
        }

        private static int Id(Map row, string key)
        {
            if (!row.ContainsKey(key) || Number(row[key]) <= 0) throw Invalid(key);
            return (int)row[key];
        }

        private static int Number(object value)
        {
            if (!(value is int)) throw Invalid("数值字段");
            return (int)value;
        }

        private static object[] ArrayOf(Map row, string key)
        {
            object result;
            if (!row.TryGetValue(key, out result) || !(result is object[])) throw Invalid(key);
            return (object[])result;
        }

        private static Map Object(Map row, string key)
        {
            object result;
            if (!row.TryGetValue(key, out result) || !(result is Map)) throw Invalid(key);
            return (Map)result;
        }

        private static string Text(Map row, string key)
        {
            object value;
            if (!row.TryGetValue(key, out value) || String.IsNullOrWhiteSpace(value as string)) throw Invalid(key);
            return ((string)value).Trim();
        }

        private static InvalidDataException Invalid(string field)
        {
            return new InvalidDataException("Start2 数据缺失或格式有误（" + field + "）。请使用完整的 Start2.json。");
        }
    }
}
