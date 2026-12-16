using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace Kcs
{
    public partial class AbilityEditWindow : Window
    {
        private sealed class Option
        {
            public string Name { get; private set; }
            public string DefaultValue { get; private set; }
            public string[] Choices { get; private set; }
            public int Index { get; set; }
            public bool? Value { get { return Index <= 0 ? (bool?)null : Index == 1; } }

            internal Option(int i, FormRule original, FormRule custom)
            {
                Name = FormRule.Labels[i];
                DefaultValue = FormRule.Text(i, original == null ? null : original.Values[i]);
                Choices = i == 5 ? new[] { "按阈值", "始终计入", "始终排除" } :
                    new[] { "跟随默认", "可以携带", "不可携带" };
                Index = custom == null || custom.Values[i] == null ? 0 : custom.Values[i].Value ? 1 : 2;
            }
        }

        private readonly AbilityStore store;
        private readonly FormRule original;
        private readonly Action<string> changed;
        private Option[] options;
        private int[] pending;
        internal string SavedKey { get; private set; }

        internal AbilityEditWindow(AbilityStore store, FormRule form, Action<string> changed)
        {
            InitializeComponent();
            this.store = store;
            this.changed = changed;
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            original = form == null ? null : store.Current.Baseline(form);
            if (form == null)
            {
                Title = Heading.Text = "新增形态";
                Info.Text = "请使用 POI 中的完整改装名。未设置的装备适性保留为未知。";
                FormType.ItemsSource = store.Current.Catalog().Values.Select(f => f.Type).Distinct()
                    .OrderBy(ShipCategory.Rank).Select(t => new ShipCategory(t)).ToArray();
                FormType.SelectedIndex = -1;
                System.Windows.Input.FocusManager.SetFocusedElement(this, FormName);
            }
            else
            {
                Info.Text = "保存后作用于所有名单中同名、同舰种的形态。其他改装形态保持不变。";
                if (store.Current.Game.Forms.ContainsKey(form.Key))
                {
                    DefaultLabel.Text = "Start2 规则";
                    string detail = store.Current.Game.Detail(form.Key, 0, 1, 2, 3, 4);
                    if (detail != "") Info.Text = "Start2　" + detail;
                }
                FormName.Text = form.Name;
                FormName.IsReadOnly = true;
                FormType.ItemsSource = new[] { new ShipCategory(form.Type) };
                FormType.SelectedIndex = 0;
                FormType.IsEnabled = false;
            }
            SetOptions(form == null ? null : store.Current.Patch(form.Key));
        }

        private void SetOptions(FormRule custom)
        {
            pending = null;
            ApproveChange.Visibility = Visibility.Collapsed;
            ApproveChange.IsChecked = false;
            options = Enumerable.Range(0, FormRule.Fields.Length).Select(i => new Option(i, original, custom)).ToArray();
            Options.ItemsSource = options;
            Feedback.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Muted");
            Feedback.Text = "先制对潜的特殊设置优先于全局阈值和换装试算。大发适性同时影响对陆与输送。";
        }

        private void Reset(object sender, RoutedEventArgs e)
        {
            SetOptions(null);
            Feedback.Text = "保存后将清除此形态的自定义规则。未收录的形态会重新显示为待确认。";
        }

        private void Save(object sender, RoutedEventArgs e)
        {
            try
            {
                var type = FormType.SelectedItem as ShipCategory;
                if (type == null) throw new InvalidDataException("请选择舰种。");
                var record = new FormRule(FormName.Text, type.Name, options.Select(o => o.Value).ToArray());
                record.Validate();
                if (original == null)
                {
                    if (store.Current.Catalog().ContainsKey(record.Key) || store.Current.Custom.ContainsKey(record.Key))
                        throw new InvalidDataException("此形态已收录，请在列表中搜索后点击编辑。");
                    if (record.Values.All(v => !v.HasValue)) throw new InvalidDataException("请至少设置一项适性。");
                }
                var next = store.Current.Copy();
                next.Set(record);
                var choices = options.Select(o => o.Index).ToArray();
                int count = store.Current.OverwrittenBy(next);
                if (count > 0 && (pending == null || !pending.SequenceEqual(choices) || ApproveChange.IsChecked != true))
                {
                    pending = choices;
                    Feedback.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Rose");
                    Feedback.Text = "警告　将覆盖或清除 " + count + " 项自定义规则，影响所有名单中的该形态。请确认后再次保存。";
                    ApproveChange.Visibility = Visibility.Visible;
                    ApproveChange.IsChecked = false;
                    ApproveChange.BringIntoView();
                    ApproveChange.Focus();
                    return;
                }
                string source = (original == null ? "新增 " : next.Patch(record.Key) == null ? "恢复默认 " : "编辑 ") +
                    record.Name + "（" + record.Type + "）";
                if (store.Save(next, source))
                {
                    SavedKey = record.Key;
                    changed("已保存 " + record.Name + " 的适性");
                }
                Close();
            }
            catch (Exception ex)
            {
                Feedback.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Rose");
                Feedback.Text = ex.Message;
            }
        }
    }
}
