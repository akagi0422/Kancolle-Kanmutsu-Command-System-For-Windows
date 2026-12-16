using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Kcs
{
    public partial class MarkWindow : Window
    {
        private readonly Func<bool?, bool?, string, bool> apply;

        internal MarkWindow(IList<FleetRow> rows, Func<bool?, bool?, string, bool> apply)
        {
            InitializeComponent();
            this.apply = apply;
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);
            bool batch = rows.Count > 1;
            FavoriteBox.IsThreeState = ReserveBox.IsThreeState = batch;
            FavoriteBox.IsChecked = CommonValue(rows.Select(r => r.Mark.Favorite));
            ReserveBox.IsChecked = CommonValue(rows.Select(r => r.Mark.Reserved));
            ReplaceNote.IsChecked = !batch;
            if (batch)
            {
                ShipTitle.Text = "批量标记 " + rows.Count + " 艘舰娘";
                Detail.Text = String.Join("、", rows.Take(5).Select(r => r.Ship.Name)) + (rows.Count > 5 ? " 等" : "");
                MarkHint.Text = "勾选表示全部开启，空框表示全部取消，横线表示保留各自状态。";
                ReplaceNote.Checked += (s, e) => {
                    NoteHint.Text = "将替换所选舰娘的备注。留空保存会清除这些备注。";
                    NoteBox.Focus();
                };
                ReplaceNote.Unchecked += (s, e) => NoteHint.Text = "保留每艘舰娘原有的备注";
                NoteHint.Text = "保留每艘舰娘原有的备注";
            }
            else
            {
                var row = rows[0];
                ShipTitle.Text = row.Ship.Name + "   Lv." + row.Ship.Level;
                Detail.Text = "#" + row.Ship.Id + "   ·   " + row.Ship.Type + "   ·   " + row.Tag.Name;
                ReplaceNote.Visibility = Visibility.Collapsed;
                NoteBox.Text = row.Mark.Note;
                NoteBox.CaretIndex = NoteBox.Text.Length;
                Loaded += (s, e) => NoteBox.Focus();
            }
        }

        private static bool? CommonValue(IEnumerable<bool> values)
        {
            var distinct = values.Distinct().ToArray();
            return distinct.Length == 1 ? distinct[0] : (bool?)null;
        }

        private void Save(object sender, RoutedEventArgs e)
        {
            string note = ReplaceNote.IsChecked == true ? NoteBox.Text : null;
            if (apply(FavoriteBox.IsChecked, ReserveBox.IsChecked, note)) Close();
        }
    }
}
