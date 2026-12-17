using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Kcs
{
    public partial class MainWindow
    {
        private FleetRow pressedRow;
        private Point pressPoint;
        private List<FleetRow> dragging;
        private ListBoxItem highlightedArea;
        private readonly DispatcherTimer edgeScroll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) };
        private int direction;

        private static ListBoxItem Container(ListBox list, DependencyObject element)
        {
            return element == null ? null : ItemsControl.ContainerFromElement(list, element) as ListBoxItem;
        }

        private static bool IsButton(DependencyObject source, ListBoxItem row)
        {
            for (var part = source; part != null && part != row; )
            {
                if (part is ButtonBase) return true;
                part = part is Visual ? VisualTreeHelper.GetParent(part) : LogicalTreeHelper.GetParent(part);
            }
            return false;
        }

        // Defer a normal click until mouse-up. The default Multiple behaviour would
        // deselect an already checked row before it could become the drag source.
        private void PressShip(object sender, MouseButtonEventArgs e)
        {
            if (history == null || e.RightButton == MouseButtonState.Pressed) return;
            var source = e.OriginalSource as DependencyObject;
            var item = Container(Fleet, source);
            if (item == null || IsButton(source, item)) return;
            item.Focus();
            if (!Fleet.CaptureMouse()) return;
            StartGesture((FleetRow)item.DataContext, e.GetPosition(Board));
            e.Handled = true;
        }

        private void StartGesture(FleetRow row, Point point)
        {
            pressedRow = row;
            pressPoint = point;
        }

        private void MoveShip(object sender, MouseEventArgs e)
        {
            if (pressedRow == null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { CancelDrag(); return; }
            MoveGesture(e.GetPosition(Board));
            e.Handled = true;
        }

        private void MoveGesture(Point point)
        {
            if (dragging == null)
            {
                if (Math.Abs(point.X - pressPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(point.Y - pressPoint.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                dragging = Fleet.SelectedItems.Contains(pressedRow) ? Fleet.SelectedItems.Cast<FleetRow>().ToList() :
                    new List<FleetRow> { pressedRow };
                DragTitle.Text = dragging.Count == 1 ? pressedRow.Ship.Name + "  ·  Lv." + pressedRow.Ship.Level :
                    "已选 " + dragging.Count + " 艘舰娘";
                DragBadge.Visibility = Visibility.Visible;
                edgeScroll.Tick += ScrollArea;
                Fleet.ForceCursor = true;
            }
            var local = Board.TranslatePoint(point, Areas);
            int next = 0;
            if (local.X >= 0 && local.X < Areas.ActualWidth && local.Y >= 0 && local.Y < Areas.ActualHeight)
                next = local.Y < 16 ? -1 : local.Y > Areas.ActualHeight - 16 ? 1 : 0;
            if (direction != next)
            {
                direction = next;
                if (next == 0) edgeScroll.Stop();
                else edgeScroll.Start();
            }
            var item = ItemAt(Areas, point);
            var area = item == null ? null : item.DataContext as Area;
            bool eligible = area != null && dragging.Any(r => r.Ship.Sea != area.Id);
            Highlight(eligible ? item : null);
            Fleet.Cursor = eligible ? Cursors.Hand : Cursors.SizeAll;
            DragHint.Text = area == null ? "拖到左侧贴条  ·  Esc 取消" :
                eligible ? "松开分配至「" + area.Name + "」" : "已在此贴条";
            DragBadge.Measure(new Size(300, Double.PositiveInfinity));
            // Leave every target visible as the pointer travels down the sidebar.
            bool overSidebar = point.X <= Sidebar.ActualWidth;
            double x = overSidebar ? Sidebar.ActualWidth + 10 : point.X + 16;
            double y = overSidebar ? point.Y - DragBadge.DesiredSize.Height / 2 : point.Y + 12;
            Canvas.SetLeft(DragBadge, Math.Max(0, Math.Min(x, Board.ActualWidth - DragBadge.DesiredSize.Width - 6)));
            Canvas.SetTop(DragBadge, Math.Max(0, Math.Min(y, Board.ActualHeight - DragBadge.DesiredSize.Height - 6)));
        }

        private ListBoxItem ItemAt(ListBox list, Point point)
        {
            // Test the actual rendered row, independent of which element owns mouse capture.
            Point local = Board.TranslatePoint(point, list);
            if (!new Rect(list.RenderSize).Contains(local)) return null;
            var hit = VisualTreeHelper.HitTest(list, local);
            return hit == null ? null : Container(list, hit.VisualHit);
        }

        private void Highlight(ListBoxItem item)
        {
            if (highlightedArea == item) return;
            if (highlightedArea != null) highlightedArea.ClearValue(TagProperty);
            highlightedArea = item;
            if (item != null) item.Tag = "Drop";
        }

        private void ScrollArea(object sender, EventArgs e)
        {
            if (dragging == null || direction == 0) return;
            var viewer = FindScroll(Areas);
            if (viewer == null) return;
            if (direction < 0) viewer.LineUp();
            else viewer.LineDown();
            Areas.UpdateLayout();
            MoveGesture(Mouse.GetPosition(Board));
        }

        private static ScrollViewer FindScroll(DependencyObject element)
        {
            var viewer = element as ScrollViewer;
            for (int i = 0; viewer == null && i < VisualTreeHelper.GetChildrenCount(element); i++)
                viewer = FindScroll(VisualTreeHelper.GetChild(element, i));
            return viewer;
        }

        private void ReleaseShip(object sender, MouseButtonEventArgs e)
        {
            if (pressedRow == null) return;
            e.Handled = true;
            FinishGesture(e.GetPosition(Board), this.Confirm);
        }

        private void FinishGesture(Point point, Func<string, string, bool> confirm)
        {
            var source = pressedRow;
            var batch = dragging;
            var target = batch == null ? null : ItemAt(Areas, point);
            var area = target == null ? null : target.DataContext as Area;
            CancelDrag();
            if (batch != null)
            {
                if (area != null) AssignRows(batch, area.Id, confirm);
                return;
            }
            var item = ItemAt(Fleet, point);
            if (item != null && item.DataContext == source) item.IsSelected = !item.IsSelected;
        }

        private void CaptureLost(object sender, MouseEventArgs e)
        {
            if (pressedRow != null && !Fleet.IsMouseCaptured) CancelDrag();
        }

        private void CancelDrag()
        {
            if (pressedRow == null) return;
            pressedRow = null;
            if (dragging != null)
            {
                dragging = null;
                direction = 0;
                edgeScroll.Stop();
                edgeScroll.Tick -= ScrollArea;
                Highlight(null);
                DragBadge.Visibility = Visibility.Collapsed;
                Fleet.ClearValue(CursorProperty);
                Fleet.ForceCursor = false;
            }
            if (Fleet.IsMouseCaptured) Fleet.ReleaseMouseCapture();
        }

        private void RightPress(object sender, MouseButtonEventArgs e)
        {
            if (pressedRow != null) { CancelDrag(); e.Handled = true; return; }
            var item = Container(Fleet, e.OriginalSource as DependencyObject);
            if (item == null || history == null) return;
            SelectForMenu((FleetRow)item.DataContext);
            item.Focus();
            e.Handled = true;
        }

        private void SelectForMenu(FleetRow row)
        {
            if (Fleet.SelectedItems.Contains(row)) return;
            Fleet.UnselectAll();
            Fleet.SelectedItems.Add(row);
        }

        private void OpenShipMenu(object sender, ContextMenuEventArgs e)
        {
            bool keyboard = e.CursorLeft == -1 && e.CursorTop == -1;
            var item = Container(Fleet, e.OriginalSource as DependencyObject);
            if (history == null || pressedRow != null || (item == null && !keyboard))
            {
                e.Handled = true;
                return;
            }
            if (item != null) SelectForMenu((FleetRow)item.DataContext);
            if (Fleet.SelectedItems.Count == 0) { e.Handled = true; return; }
            BuildShipMenu(this.Confirm, ShowMarkEditor);
        }

        private MenuItem CommandItem(string title, string icon, Action action)
        {
            var item = new MenuItem { Header = title, Icon = icon, Style = (Style)FindResource("ShipCommand") };
            if (action != null) item.Click += (s, e) => { e.Handled = true; action(); };
            return item;
        }

        private void BuildShipMenu(Func<string, string, bool> confirm, Action<IList<FleetRow>> edit)
        {
            var batch = Fleet.SelectedItems.Cast<FleetRow>().ToList();
            var ids = batch.Select(r => r.Ship.Id).ToArray();
            bool starred = batch.All(r => r.Mark.Favorite);
            bool reserved = batch.All(r => r.Mark.Reserved);
            // A closed WPF context menu is outside the window's resource tree.
            ShipMenu.Background = (Brush)FindResource("Surface");
            ShipMenu.BorderBrush = (Brush)FindResource("Line");
            ShipMenu.Items.Clear();
            var heading = CommandItem(batch.Count == 1 ?
                batch[0].Ship.Name + "   #" + ids[0] : "已选 " + batch.Count + " 艘舰娘", "\uE8D4", null);
            heading.IsEnabled = false;
            heading.Tag = "Caption";
            ShipMenu.Items.Add(heading);
            var quick = CommandItem("快速分配", "\uE8EC", null);
            foreach (Area area in Areas.Items)
            {
                int id = area.Id;
                var tag = CommandItem(area.Title, null, () => AssignRows(batch, id, confirm));
                tag.Icon = new Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(3),
                    Background = area.Marker, BorderBrush = (Brush)FindResource("Line"),
                    BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left };
                tag.IsEnabled = batch.Any(r => r.Ship.Sea != id);
                tag.ToolTip = area.Title + "  ·  " + area.Count + " 艘";
                quick.Items.Add(tag);
            }
            ShipMenu.Items.Add(quick);
            ShipMenu.Items.Add(CommandItem(starred ? "取消收藏" : "收藏为关键舰娘", starred ? "\uE735" : "\uE734",
                () => SaveMarks(ids, !starred, null, null)));
            ShipMenu.Items.Add(CommandItem(reserved ? "解除保留" : "保留至后段", reserved ? "\uE72E" : "\uE785",
                () => SaveMarks(ids, null, !reserved, null)));
            ShipMenu.Items.Add(CommandItem(batch.Count > 1 ? "批量编辑备注" : "编辑备注", "\uE70F", () => edit(batch)));
            var release = CommandItem("取消派遣", "\uE777", () => AssignRows(batch, 0, confirm));
            release.IsEnabled = batch.Any(r => r.Ship.Sea > 0);
            ShipMenu.Items.Add(release);
            var ability = CommandItem("编辑舰娘适性", "\uE8F1", () => EditForm(batch[0].Skills.Form));
            ability.IsEnabled = batch.All(r => r.Skills.Form.Key == batch[0].Skills.Form.Key);
            ability.ToolTip = ability.IsEnabled ? "同一改装形态的所有舰娘共享适性" : "请只选一种改装形态";
            ShipMenu.Items.Add(ability);
        }
    }
}
