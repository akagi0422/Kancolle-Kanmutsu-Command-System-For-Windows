using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Kcs
{
    public partial class EventWindow : Window
    {
        private sealed class Draft : INotifyPropertyChanged
        {
            public int Id { get; private set; }
            public string Number { get; private set; }
            public string Name { get; set; }
            private string color;
            public string Color
            {
                get { return color; }
                set
                {
                    color = value;
                    if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("Color"));
                }
            }
            public event PropertyChangedEventHandler PropertyChanged;

            public Draft(int id, string name, string color)
            {
                Id = id;
                Number = id.ToString("D2");
                Name = name;
                Color = color;
            }
        }

        private readonly List<Draft> drafts = new List<Draft>();
        private readonly EventPlan originalPlan;
        private readonly int minimum;
        private readonly string hint;
        private int count;

        internal EventPlan Result { get; private set; }

        internal EventWindow(EventPlan original, int highestSea)
        {
            InitializeComponent();
            originalPlan = original;
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            minimum = Math.Max(1, highestSea);
            hint = highestSea > 0
                ? "已有舰娘分配到贴条 " + highestSea + "，至少保留 " + minimum + " 个贴条。"
                : "可设置 1 至 " + EventPlan.Limit + " 个贴条。";
            EventNameBox.Text = original.Name;
            for (int id = 1; id <= original.Labels.Count; id++)
                drafts.Add(new Draft(id, original.Labels[id - 1], original.ColorFor(id)));
            CountBox.Text = Math.Max(minimum, drafts.Count).ToString();
        }

        private void CountChanged(object sender, TextChangedEventArgs e)
        {
            int next;
            bool valid = int.TryParse(CountBox.Text.Trim(), NumberStyles.None,
                CultureInfo.InvariantCulture, out next) && next >= minimum && next <= EventPlan.Limit;
            CountHint.Text = valid ? hint : "请输入 " + minimum + " 至 " + EventPlan.Limit + " 之间的整数。";
            CountHint.SetResourceReference(TextBlock.ForegroundProperty, valid ? "Muted" : "Rose");
            DecreaseButton.IsEnabled = valid && next > minimum;
            IncreaseButton.IsEnabled = valid && next < EventPlan.Limit;
            SaveButton.IsEnabled = valid;
            if (!valid || next == count) return;

            // Keep edited names and colors if the count briefly shrinks during typing.
            while (drafts.Count < next)
            {
                int id = drafts.Count + 1;
                drafts.Add(new Draft(id, EventPlan.DefaultLabel(id), TagColors.Default(id)));
            }
            bool revealLast = count != 0 && next > count;
            count = next;
            LabelList.ItemsSource = drafts.Take(count).ToList();
            if (revealLast) LabelList.ScrollIntoView(drafts[count - 1]);
        }

        private void Decrease(object sender, RoutedEventArgs e)
        {
            CountBox.Text = (count - 1).ToString();
        }

        private void Increase(object sender, RoutedEventArgs e)
        {
            CountBox.Text = (count + 1).ToString();
        }

        private void EditColor(object sender, RoutedEventArgs e)
        {
            var item = (Draft)((Button)sender).DataContext;
            var dialog = new ColorWindow(item.Id, item.Name, item.Color) { Owner = this };
            if (dialog.ShowDialog() == true) item.Color = dialog.Result;
        }

        private EventPlan CreateResult()
        {
            var next = originalPlan.WithSettings(EventNameBox.Text, drafts.Take(count).Select(item => item.Name));
            foreach (var item in drafts.Take(count)) next.SetColor(item.Id, item.Color);
            return next;
        }

        private void Save(object sender, RoutedEventArgs e)
        {
            Result = CreateResult();
            DialogResult = true;
        }
    }
}
