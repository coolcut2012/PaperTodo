using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PaperTodo;

public sealed partial class PaperWindow
{
    internal const string TodoQuadrantMarkerTag = "todo-quadrant";
    internal const string TodoPlanMarkerTag = "todo-plan";

    private MenuItem BuildTodoQuadrantMenuItem(PaperItem item)
    {
        var menu = new MenuItem { Header = Strings.Get("MenuTodoQuadrant") };
        PopulateTodoQuadrantItems(menu.Items, item);
        return menu;
    }

    private void PopulateTodoQuadrantItems(ItemCollection items, PaperItem item)
    {
        AddQuadrant(TodoQuadrant.ImportantUrgent, "TodoQuadrantImportantUrgent");
        AddQuadrant(TodoQuadrant.ImportantNotUrgent, "TodoQuadrantImportantNotUrgent");
        AddQuadrant(TodoQuadrant.NotImportantUrgent, "TodoQuadrantNotImportantUrgent");
        AddQuadrant(TodoQuadrant.NotImportantNotUrgent, "TodoQuadrantNotImportantNotUrgent");
        items.Add(MenuSeparator());
        var clear = MenuItem(Strings.Get("TodoQuadrantClear"),
            (_, _) => SetTodoQuadrant(item, TodoQuadrant.Unspecified));
        clear.IsEnabled = item.Quadrant != TodoQuadrant.Unspecified;
        items.Add(clear);

        void AddQuadrant(TodoQuadrant quadrant, string resourceKey)
        {
            var option = MenuItem(Strings.Get(resourceKey), (_, _) => SetTodoQuadrant(item, quadrant));
            option.IsCheckable = true;
            option.IsChecked = item.Quadrant == quadrant;
            items.Add(option);
        }
    }

    private MenuItem BuildTodoPlanMenuItem(PaperItem item)
    {
        var menu = new MenuItem { Header = Strings.Get("MenuTodoInsertDate") };
        // Every submenu level shares the same snapshot, including a menu kept open over midnight.
        PopulateTodoPlanItems(menu.Items, item, DateOnly.FromDateTime(DateTime.Today));
        return menu;
    }

    private void PopulateTodoPlanItems(ItemCollection items, PaperItem item, DateOnly today)
    {
        var culture = UiLanguages.EffectiveCulture;
        items.Add(MenuItem(DatedLabel(Strings.Get("TodoPlanToday"), today, culture),
            (_, _) => SetTodoPlan(item, today, byWeek: false)));
        items.Add(MenuItem(DatedLabel(Strings.Get("TodoPlanTomorrow"), today.AddDays(1), culture),
            (_, _) => SetTodoPlan(item, today.AddDays(1), byWeek: false)));

        var thisWeek = new MenuItem { Header = Strings.Get("TodoPlanThisWeek") };
        var weekStart = TodoPlanningRules.WeekStart(today);
        AddWeekDays(thisWeek.Items, weekStart);
        items.Add(thisWeek);

        var nextWeek = new MenuItem { Header = Strings.Get("TodoPlanNextWeek") };
        var nextWeekStart = TodoPlanningRules.NextWeekStart(today);
        var nextWeekEnd = TodoPlanningRules.PlanEnd(nextWeekStart, byWeek: true);
        nextWeek.Items.Add(MenuItem(
            $"{Strings.Get("TodoPlanWholeWeek")} · {AbsoluteRange(nextWeekStart, nextWeekEnd, culture)}",
            (_, _) => SetTodoPlan(item, nextWeekStart, byWeek: true)));
        nextWeek.Items.Add(MenuSeparator());
        AddWeekDays(nextWeek.Items, nextWeekStart);
        items.Add(nextWeek);

        items.Add(MenuSeparator());
        items.Add(MenuItem(Strings.Get("TodoPlanChooseDate"), (_, _) =>
        {
            if (TodoPlanDialog.TryShow(this, item.PlannedDate ?? today, out var selected))
                SetTodoPlan(item, selected, byWeek: false);
        }));
        if (item.PlannedDate.HasValue)
            items.Add(MenuItem(Strings.Get("TodoPlanClearDate"),
                (_, _) => SetTodoPlan(item, null, byWeek: false)));

        void AddWeekDays(ItemCollection parent, DateOnly monday)
        {
            for (var offset = 0; offset < 7; offset++)
            {
                var date = monday.AddDays(offset);
                parent.Add(MenuItem(DatedDayLabel(date, culture),
                    (_, _) => SetTodoPlan(item, date, byWeek: false)));
            }
        }
    }

    private FrameworkElement? BuildTodoMetadataControls(PaperItem item, TodoVisualMetrics metrics)
    {
        if (item.Quadrant == TodoQuadrant.Unspecified && !item.PlannedDate.HasValue) return null;

        var host = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(1, 0, 1, 0)
        };
        if (item.Quadrant != TodoQuadrant.Unspecified)
            host.Children.Add(BuildTodoQuadrantMarker(item, metrics));
        if (item.PlannedDate.HasValue)
            host.Children.Add(BuildTodoPlanMarker(item, metrics));
        return host;
    }

    private static void FitTodoMetadataToRow(Border row, FrameworkElement metadata)
    {
        if (metadata is not StackPanel host || row.ActualWidth <= 0) return;
        var maximum = Math.Clamp(
            row.ActualWidth - AppTypography.Scale(132),
            AppTypography.Scale(24),
            AppTypography.Scale(112));
        foreach (var marker in host.Children.OfType<Border>()
                     .Where(child => Equals(child.Tag, TodoPlanMarkerTag)))
        {
            marker.MaxWidth = maximum;
            if (marker.Child is TextBlock label)
                label.MaxWidth = Math.Max(AppTypography.Scale(10), maximum - marker.Padding.Left - marker.Padding.Right);
        }
    }

    private Border BuildTodoQuadrantMarker(PaperItem item, TodoVisualMetrics metrics)
    {
        var size = Math.Max(AppTypography.Scale(9), metrics.TextFontSize - AppTypography.Scale(3));
        var grid = new Grid
        {
            Width = size,
            Height = size,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (var quadrantValue = 1; quadrantValue <= 4; quadrantValue++)
        {
            var quadrant = (TodoQuadrant)quadrantValue;
            var cell = new Rectangle
            {
                Fill = item.Quadrant == quadrant ? Theme.ActiveBrush : WeakTextBrush,
                Opacity = item.Quadrant == quadrant ? 0.95 : 0.22,
                Margin = new Thickness(0.65),
                RadiusX = 0.7,
                RadiusY = 0.7
            };
            var index = quadrantValue - 1;
            Grid.SetRow(cell, index / 2);
            Grid.SetColumn(cell, index % 2);
            grid.Children.Add(cell);
        }

        var marker = new Border
        {
            Tag = TodoQuadrantMarkerTag,
            Width = Math.Max(AppTypography.Scale(18), size + AppTypography.Scale(7)),
            MinHeight = metrics.RowMinHeight,
            Background = Brushes.Transparent,
            CornerRadius = new CornerRadius(RadiusSmall),
            Cursor = Cursors.Hand,
            ToolTip = Strings.Get(TodoQuadrantResourceKey(item.Quadrant)),
            Child = grid
        };
        ConfigureMetadataMarker(marker, () => OpenTodoQuadrantMarkerMenu(marker, item), grid);
        return marker;
    }

    private Border BuildTodoPlanMarker(PaperItem item, TodoVisualMetrics metrics)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var date = item.PlannedDate!.Value;
        var culture = UiLanguages.EffectiveCulture;
        var label = new TextBlock
        {
            Text = item.PlannedByWeek
                ? $"{Strings.Get("TodoPlanWeekShort")} {CompactAbsoluteDate(TodoPlanningRules.WeekStart(date), culture, today)}–{CompactAbsoluteDate(TodoPlanningRules.PlanEnd(date, true), culture, today)}"
                : $"{culture.DateTimeFormat.GetAbbreviatedDayName(date.DayOfWeek)} {CompactAbsoluteDate(date, culture, today)}",
            Foreground = Theme.ActiveBrush,
            FontFamily = AppTypography.UiFontFamily,
            FontSize = Math.Max(AppTypography.Scale(9.5), metrics.TextFontSize - AppTypography.Scale(2.5)),
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            MaxWidth = AppTypography.Scale(104),
            VerticalAlignment = VerticalAlignment.Center
        };
        var marker = new Border
        {
            Tag = TodoPlanMarkerTag,
            MinHeight = metrics.RowMinHeight,
            MaxWidth = AppTypography.Scale(112),
            Padding = new Thickness(3, 0, 3, 0),
            Margin = new Thickness(1, 0, 0, 0),
            Background = Brushes.Transparent,
            CornerRadius = new CornerRadius(RadiusSmall),
            Cursor = Cursors.Hand,
            ToolTip = item.PlannedByWeek
                ? AbsoluteRange(TodoPlanningRules.WeekStart(date), TodoPlanningRules.PlanEnd(date, true), culture, longFormat: true)
                : date.ToString("D", culture),
            Child = label
        };
        ConfigureMetadataMarker(marker, () => OpenTodoPlanMarkerMenu(marker, item), label);
        return marker;
    }

    private void ConfigureMetadataMarker(Border marker, Action open, UIElement content)
    {
        marker.MouseEnter += (_, _) => marker.Background = HoverBrush;
        marker.MouseLeave += (_, _) =>
        {
            marker.Background = Brushes.Transparent;
            marker.Opacity = 1;
        };
        marker.MouseLeftButtonDown += (_, e) =>
        {
            marker.Opacity = 0.72;
            e.Handled = true;
        };
        marker.MouseLeftButtonUp += (_, e) =>
        {
            marker.Opacity = 1;
            open();
            e.Handled = true;
        };
        content.IsHitTestVisible = false;
    }

    private void OpenTodoQuadrantMarkerMenu(FrameworkElement target, PaperItem item)
    {
        var menu = CreateContextMenu();
        PopulateTodoQuadrantItems(menu.Items, item);
        OpenTodoMetadataMenu(target, menu);
    }

    private void OpenTodoPlanMarkerMenu(FrameworkElement target, PaperItem item)
    {
        var menu = CreateContextMenu();
        PopulateTodoPlanItems(menu.Items, item, DateOnly.FromDateTime(DateTime.Today));
        OpenTodoMetadataMenu(target, menu);
    }

    private void OpenTodoMetadataMenu(FrameworkElement target, ContextMenu menu)
    {
        menu.PlacementTarget = target;
        menu.Placement = PlacementMode.Bottom;
        target.ContextMenu = menu;
        BeginPaperContextMenuOpening();
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(target.ContextMenu, menu)) target.ContextMenu = null;
        };
        menu.IsOpen = true;
    }

    private void SetTodoQuadrant(PaperItem item, TodoQuadrant quadrant) =>
        CommitTodoMetadataChange(item, () => item.Quadrant = quadrant);

    private void SetTodoPlan(PaperItem item, DateOnly? plannedDate, bool byWeek) =>
        CommitTodoMetadataChange(item, () =>
        {
            item.PlannedDate = plannedDate;
            item.PlannedByWeek = plannedDate.HasValue && byWeek;
            TodoPlanningRules.Normalize(item);
        });

    private void CommitTodoMetadataChange(PaperItem item, Action mutate)
    {
        var before = (item.Quadrant, item.PlannedDate, item.PlannedByWeek);
        mutate();
        var after = (item.Quadrant, item.PlannedDate, item.PlannedByWeek);
        if (before == after) return;

        // PushUndoSnapshot commits a pending text edit first. Restore the desired metadata after
        // that boundary so one user choice is exactly one undoable local mutation.
        item.Quadrant = before.Item1;
        item.PlannedDate = before.Item2;
        item.PlannedByWeek = before.Item3;
        var focusedId = CurrentFocusedTodoItemId();
        PushUndoSnapshot();
        mutate();
        TodoPlanningRules.Normalize(item);
        _controller.MarkDirty();
        ReconcileTodoRows([item.Id], focusedId);
    }

    private MenuItem BuildTodoDisplayOrderMenuItem()
    {
        var menu = new MenuItem { Header = Strings.Get("TodoDisplayOrder") };
        var manual = MenuItem(Strings.Get("TodoOrderManual"), (_, _) => SetTodoDisplaySortMode(false));
        manual.IsCheckable = true;
        manual.IsChecked = !_paper.AutoSortTodosByWeight;
        var weighted = MenuItem(Strings.Get("TodoOrderByWeight"), (_, _) => SetTodoDisplaySortMode(true));
        weighted.IsCheckable = true;
        weighted.IsChecked = _paper.AutoSortTodosByWeight;
        menu.Items.Add(manual);
        menu.Items.Add(weighted);
        return menu;
    }

    private void SetTodoDisplaySortMode(bool autoSortByWeight)
    {
        if (_paper.AutoSortTodosByWeight == autoSortByWeight) return;
        if (autoSortByWeight) EndTodoMouseDrag(commit: false);
        _paper.AutoSortTodosByWeight = autoSortByWeight;
        _controller.MarkDirty();
        // The handle's gesture and explanation depend on the paper-wide display policy, not only the item metadata.
        ReconcileTodoRows(_paper.Items.Select(item => item.Id), CurrentFocusedTodoItemId());
    }

    private bool CanDragTodoManually(Border handle) =>
        !_paper.AutoSortTodosByWeight ||
        ShowWeightedTodoDragExplanation(handle);

    private static bool ShowWeightedTodoDragExplanation(Border handle)
    {
        // The persistent tooltip explains the disabled gesture without opening a modal dialog on a
        // pointer-down that users may simply be using to focus or browse the row.
        if (handle.ToolTip is not ToolTip tooltip)
        {
            tooltip = new ToolTip { Content = handle.ToolTip };
            handle.ToolTip = tooltip;
        }
        tooltip.PlacementTarget = handle;
        tooltip.Placement = PlacementMode.MousePoint;
        tooltip.IsOpen = true;
        return false;
    }

    private static string TodoQuadrantResourceKey(TodoQuadrant quadrant) => quadrant switch
    {
        TodoQuadrant.ImportantUrgent => "TodoQuadrantImportantUrgent",
        TodoQuadrant.ImportantNotUrgent => "TodoQuadrantImportantNotUrgent",
        TodoQuadrant.NotImportantUrgent => "TodoQuadrantNotImportantUrgent",
        _ => "TodoQuadrantNotImportantNotUrgent"
    };

    private static string DatedLabel(string label, DateOnly date, CultureInfo culture) =>
        $"{label} · {date.ToString("d", culture)}";

    private static string DatedDayLabel(DateOnly date, CultureInfo culture) =>
        $"{culture.DateTimeFormat.GetDayName(date.DayOfWeek)} · {date.ToString("d", culture)}";

    private static string CompactAbsoluteDate(DateOnly date, CultureInfo culture, DateOnly today) =>
        date.ToString(date.Year == today.Year ? "M/d" : "yyyy/M/d", culture);

    private static string AbsoluteRange(DateOnly start, DateOnly end, CultureInfo culture, bool longFormat = false)
    {
        var format = longFormat ? "D" : "d";
        return $"{start.ToString(format, culture)}–{end.ToString(format, culture)}";
    }
}
