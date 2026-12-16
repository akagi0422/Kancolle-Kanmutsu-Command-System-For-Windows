using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Kcs
{
    // One export is a snapshot of the entire event, independent of grid filters or trial equipment.
    internal static class FleetWorkbook
    {
        private static readonly string[] Details = {
            "舰名", "舰种", "等级", "舰 ID", "星标收藏", "后段保留", "备注", "速力",
            "对潜", "幸运", "先制对潜", "高运", "对陆能力", "输送能力", "制空能力"
        };

        internal static byte[] Create(EventPlan plan, IList<FleetRow> rows)
        {
            if (rows.Any(r => r.Ship.Sea < 0 || r.Ship.Sea > plan.Labels.Count))
                throw new InvalidDataException("请检查贴条数量，确保所有已分配海域都包含在内。");
            var strength = new FleetStrength(rows, plan.Name);
            var sorted = rows.OrderBy(r => r.TypeRank).ThenBy(r => r.Ship.Type)
                .ThenBy(r => r.Ship.Name).ThenByDescending(r => r.Ship.Level).ThenBy(r => r.Ship.Id).ToList();
            var tags = sorted.ToLookup(r => r.Ship.Sea);
            var marked = sorted.Where(r => r.Mark.Favorite || r.Mark.Reserved).ToList();
            var headers = new[] { "贴条号", "贴条名称" }.Concat(Details).ToArray();
            var assigned = new ReportSheet("舰娘分配表", "#3065BD", 4,
                "已分配 " + strength.Fleet.Assigned + " 艘，共 " + plan.Labels.Count + " 个贴条", headers);
            for (int id = 1; id <= plan.Labels.Count; id++)
            {
                var number = ReportCell.Tag(id.ToString("D2"), plan.ColorFor(id));
                var label = ReportCell.Tag(plan.Labels[id - 1], plan.ColorFor(id));
                if (!tags.Contains(id)) assigned.Add(number, label, new ReportCell("暂无分配", CellKind.Muted));
                foreach (var row in tags[id]) AddShip(assigned, row, number, label);
            }

            var reserve = new ReportSheet("后段预留", "#AC6823", 4,
                marked.Count == 0 ? "暂无收藏或保留的舰娘" :
                "共 " + marked.Count + " 艘，其中星标收藏 " + marked.Count(r => r.Mark.Favorite) +
                " 艘，后段保留 " + marked.Count(r => r.Mark.Reserved) + " 艘。双重标记只列一次。", headers);
            foreach (var row in marked.OrderBy(r => r.Ship.Sea))
            {
                int id = row.Ship.Sea;
                if (id == 0) AddShip(reserve, row, null, new ReportCell("未分配", CellKind.Muted));
                else AddShip(reserve, row, ReportCell.Tag(id.ToString("D2"), plan.ColorFor(id)),
                    ReportCell.Tag(row.Tag.Name, plan.ColorFor(id)));
            }

            var free = new ReportSheet("未分配舰娘", "#127D70", 3,
                "剩余 " + strength.Fleet.Remaining + " 艘，其中可用 " + strength.Fleet.Available +
                " 艘，后段保留 " + strength.Fleet.Reserved + " 艘",
                new[] { "调配状态" }.Concat(Details).ToArray());
            foreach (var row in tags[0])
                AddShip(free, row, row.Available ? new ReportCell("可用", CellKind.Available)
                    : new ReportCell("后段保留", CellKind.Hold));

            return new WorkbookWriter().Write(plan.Name, assigned, Summary(strength), reserve, free);
        }

        private static void AddShip(ReportSheet sheet, FleetRow row, params object[] prefix)
        {
            var ship = row.Ship;
            var mark = row.Mark;
            var skills = row.Skills;
            var fields = new object[] {
                ship.Name, ship.Type, ship.Level, ship.Id,
                mark.Favorite ? new ReportCell("★ 收藏", CellKind.Star) : null,
                mark.Reserved ? new ReportCell("保留", CellKind.Hold) : null, mark.Note,
                new ReportCell(row.SpeedName + " " + ship.Speed, CellKind.Center),
                ship.Asw, ship.Luck, Flag(skills.AswKnown, skills.OpeningAsw), Flag(ship.Luck.HasValue, skills.HighLuck),
                new ReportCell(row.Ability.Label, CellKind.Center), new ReportCell(skills.TransportLabel, CellKind.Center),
                new ReportCell(skills.AirLabel, CellKind.Center)
            };
            sheet.Add(prefix.Concat(fields).ToArray());
        }

        private static ReportCell Flag(bool known, bool qualifies)
        {
            return new ReportCell(!known ? "未知" : qualifies ? "是" : "否",
                qualifies ? CellKind.Positive : CellKind.Muted);
        }

        private static ReportSheet Summary(FleetStrength strength)
        {
            var sheet = new ReportSheet("剩余战力", "#574B99", 3, strength.Coverage.Replace("　·　", "，"),
                "类别", "统计对象", "总数", "已分配", "剩余", "后段保留", "可用", "剩余占比", "统计说明");
            foreach (var line in new[] { strength.Fleet }.Concat(strength.Abilities).Concat(strength.Types))
            {
                string section = line.Kind == GroupKind.Fleet ? "总览" : line.Kind == GroupKind.Type ? "舰种" : "能力";
                if (!line.HasData)
                {
                    sheet.Add(section, line.Name, "—", "—", "—", "—", "—", "—", line.Hint);
                    continue;
                }
                // The counters are from the dashboard. Cache the calculated columns for read-only viewers.
                int i = sheet.NextRow;
                sheet.Add(section, new ReportCell(line.Name, CellKind.Emphasis),
                    new ReportCell(line.Total, CellKind.Number, "E" + i + "+F" + i),
                    line.Assigned, new ReportCell(line.Remaining, CellKind.Remaining), line.Reserved,
                    new ReportCell(line.Available, CellKind.FreeCount, "F" + i + "-G" + i),
                    line.Total == 0 ? new ReportCell("—", CellKind.Muted)
                        : new ReportCell((double)line.Remaining / line.Total, CellKind.Percent,
                            "IFERROR(F" + i + "/D" + i + ",\"n.a.\")"),
                    line.Kind == GroupKind.Fleet ? "剩余包含后段保留，扣除后为可用舰娘" :
                    line.Kind == GroupKind.Type ? line.Code : line.Hint);
            }
            return sheet;
        }
    }
}
