using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Kcs
{
    public partial class MainWindow
    {
        private readonly AbilityStore database;
        private Exception abilityError;

        private void ReadAbilities()
        {
            try { database.Reload(); abilityError = null; }
            catch (Exception error) { abilityError = error; }
            ShowPending();
        }

        private void ShowPending()
        {
            RefreshTrainingCount();
            int count = rows == null ? 0 : rows.Where(r => r.Skills.Form.Incomplete)
                .Select(r => r.Skills.Form.Key).Distinct().Count();
            PendingCount.Text = abilityError != null ? "读取失败" : count == 0 ? "" : "待确认 " + count;
            AbilitiesButton.ToolTip = abilityError == null ? "检查游戏更新、导入 Start2、编辑适性与全局阈值\n" + database.Current.Caption :
                "适性库加载失败，继续使用上次成功加载的规则。请检查文件后按 F5。\n" + abilityError.Message;
        }

        private void AbilitiesChanged(string message)
        {
            if (roster == null) { ShowPending(); return; }
            var selection = SelectionIds();
            Rebuild(Destination.SelectedIndex, true);
            RestoreSelection(selection);
            Status.Text = message;
        }

        private bool CanEditAbilities()
        {
            if (abilityError == null) return true;
            this.Warn("适性库加载失败，请检查文件后按 F5", database.FilePath + "\n" +
                abilityError.Message + "\n当前沿用 " + database.Current.Caption + "，原文件未被覆盖。");
            return false;
        }

        private void ManageAbilities(object sender, RoutedEventArgs e) { OpenAbilities(false); }

        private TrainingFleet training;

        private void RefreshTrainingCount()
        {
            TrainingCount.Text = training == null || training.Alerts == 0 ? "" : training.Alerts.ToString();
            TrainingButton.ToolTip = database.Current.Game.Training == null ?
                "首次使用请检查游戏更新或导入完整 Start2.json" :
                "提醒包括等级达标的下一步改装，排除保留形态及未设目标的循环改装。";
        }

        private TrainingWindow CreateTrainingWindow()
        {
            return new TrainingWindow(database, () => training, SaveTraining, AbilitiesChanged,
                () => history != null, ExportTraining, redo => MoveHistory(redo));
        }

        private void ManageTraining(object sender, RoutedEventArgs e)
        {
            if (CanEditAbilities()) CreateTrainingWindow().ShowFor(this);
        }

        private void ExportTraining(string path)
        {
            roster.VerifyCurrent();
            plan.VerifyCurrent(roster.FilePath);
            database.Verify();
            roster.SaveWorkbook(path, TrainingWorkbook.Create(training));
        }

        private void SaveTraining(TrainingState state, string name, string detail)
        {
            var next = plan.Copy();
            next.Training = state;
            var selected = SelectionIds();
            var snapshot = new FleetSnapshot(roster.Data, next.SerializeUnlessUnchanged(plan));
            if (history.Record(EditKind.Training, name, detail, TrainingFleet.Reconcile(snapshot, roster, next, database.Current)))
            {
                ApplyHistory(false);
                RestoreSelection(selected);
                Status.Text = name + "  ·  " + detail;
            }
        }

        private AbilityWindow CreateAbilityWindow(bool pendingOnly)
        {
            return new AbilityWindow(database, roster == null ? new List<Ship>() : roster.Ships, pendingOnly, AbilitiesChanged);
        }

        private void OpenAbilities(bool pendingOnly)
        {
            if (!CanEditAbilities()) return;
            CreateAbilityWindow(pendingOnly).ShowFor(this);
        }

        private void EditForm(FormRule form)
        {
            if (!CanEditAbilities()) return;
            new AbilityEditWindow(database, form, AbilitiesChanged).ShowFor(this);
        }
    }

    internal sealed class FormRow
    {
        internal readonly FormRule Form;
        internal readonly bool Custom;
        public string Name { get { return Form.Name; } }
        public string Type { get; private set; }
        public string Detail { get; private set; }
        public int Count { get; private set; }
        public string Source { get; private set; }
        public string[] Values { get; private set; }

        internal FormRow(FormRule form, int count, AbilityRules rules)
        {
            Form = rules.Effective(form);
            Count = count;
            Custom = rules.Patch(form.Key) != null;
            string ids = rules.Game.Ids(form.Key);
            string detail = rules.Game.Detail(form.Key, 0, 1, 2, 3, 4);
            Source = Custom ? "自定义" : Form.Incomplete ? "待确认" : ids != "" ? "Start2" : "内置";
            var type = new ShipCategory(form.Type);
            Type = type.Code == "—" ? form.Type : type.Code;
            Detail = form.Name + "　" + form.Type + "　名单中 " + count + " 艘" +
                (ids == "" ? "" : "\nStart2 #" + ids + (detail == "" ? "" : "　" + detail)) +
                (Form.Incomplete ? "\n存在未确认项目" : "");
            Values = Form.Values.Select((v, i) => FormRule.Text(i, v)).ToArray();
        }
    }
}
