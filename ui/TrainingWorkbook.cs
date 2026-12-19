using System;
using System.Linq;

namespace Kcs
{
    internal static class TrainingWorkbook
    {
        private static ReportCell Status(string value)
        {
            return new ReportCell(value, value == "已完成" || value == "已持有" || value == "等级达标" ? CellKind.Positive :
                value == "未持有" || value == "名单中消失" || value.Contains("待确认") ? CellKind.Hold : CellKind.Center);
        }

        internal static byte[] Create(TrainingFleet fleet)
        {
            var book = new ReportSheet("舰娘图鉴", "#3065BD", 3,
                "共 " + fleet.Collection.Count + " 名，已持有 " + fleet.Owned + " 名，尚未持有 " +
                (fleet.Collection.Count - fleet.Owned) + " 名，收集完成率 " + fleet.Rate + "，重复 " + fleet.Duplicates +
                " 种，额外 " + fleet.Extras + " 艘", "舰名", "状态", "初始舰种", "图鉴编号", "持有数量", "持有形态", "名单明细", "改装路线");
            foreach (var c in fleet.Collection)
                book.Add(c.Name, Status(c.Status), new ShipCategory(c.Line.First.Form.Type).Label, c.Line.First.Info.Number,
                    c.Copies.Count, c.Summary, String.Join("\n", c.Copies.Select(t => t.Title + "  " + fleet.Marks(t))), c.Line.Route);

            var remodel = new ReportSheet("改装一览", "#127D70", 3, TrainingFleet.Disclaimer,
                "舰名", "舰 ID", "舰种", "等级", "状态", "下一形态", "目标舰种", "要求等级", "还差等级", "下一步资源",
                "形态切换", "贴条与保留", "改装路线", "下一步属性与适性变化");
            foreach (var t in fleet.Ships)
            {
                var next = t.Next;
                string changes = "";
                if (next != null)
                {
                    var a = fleet.Profile(t.Form);
                    var b = fleet.Profile(next);
                    changes = String.Join("\n", Enumerable.Range(0, a.Length).Where(i => a[i]!=b[i])
                        .Select(i => TrainingFleet.Properties[i] + "  " + a[i] + " → " + b[i]));
                }
                remodel.Add(t.Name, t.Id, t.Type, t.Ship.Level, Status(t.Status), next == null ? "" : next.Label,
                    next == null ? "" : new ShipCategory(next.Form.Type).Label, next == null ? null : (object)t.Form.Info.Level,
                    next == null ? null : (object)Math.Max(0, t.Form.Info.Level - t.Ship.Level),
                    next == null ? "" : t.Form.Info.Expense, t.Cycle ? "可逆" : "", fleet.Marks(t),
                    t.Line == null ? "" : t.Line.Route, changes);
            }

            var plans = new ReportSheet("培养计划", "#7952AB", 3, "共 " + fleet.Plans.Count + " 项。已完成、待确认及消失的计划不计入需求。",
                "舰名", "舰 ID", "等级", "优先级", "目标形态", "目标等级", "状态", "进度", "剩余改装需求", "备注");
            foreach (var t in fleet.Plans)
                plans.Add(t.Name, t.Id, t.Ship == null ? null : (object)t.Ship.Level, Trainee.Priorities[t.Goal.Priority],
                    t.GoalName, t.Required, Status(t.GoalState), t.Progress,
                    Remodel.Resources(Trainee.Costs(fleet.Resources(t, false))), t.Goal.Note);

            var resources = new ReportSheet("改装资源", "#AC6823", 2, TrainingFleet.Disclaimer,
                "资源", "培养计划累计", "待改装下一步", "培养计划明细", "待改装明细");
            var usage = fleet.Ships.Select(t => new { t.Title, Goal = Trainee.Costs(fleet.Resources(t, false)),
                Next = Trainee.Costs(fleet.Resources(t, true)) }).ToList();
            for (int i = 0; i < Remodel.Materials.Length; i++)
            {
                int n = i;
                resources.Add(Remodel.Materials[i], new ReportCell(usage.Sum(u => u.Goal[n]), CellKind.Number),
                    new ReportCell(usage.Sum(u => u.Next[n]), CellKind.Number),
                    String.Join("\n", usage.Where(u => u.Goal[n] > 0).Select(u => u.Title + " × " + u.Goal[n])),
                    String.Join("\n", usage.Where(u => u.Next[n] > 0).Select(u => u.Title + " × " + u.Next[n])));
            }
            return new WorkbookWriter().Write("舰队培养", book, remodel, plans, resources);
        }
    }
}
