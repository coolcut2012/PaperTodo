using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace PaperTodo;

internal static class TodoPlanDialog
{
    // Real menu tests replace only the native modal picker boundary; production always uses Calendar.
    internal static Func<Window, DateOnly?, DateOnly?>? CalendarPickerForTests { get; set; }

    internal static bool TryShow(Window owner, DateOnly? initialValue, out DateOnly plannedDate)
    {
        if (CalendarPickerForTests is { } picker)
        {
            var picked = picker(owner, initialValue);
            if (picked.HasValue)
            {
                plannedDate = picked.Value;
                return true;
            }

            plannedDate = default;
            return false;
        }

        plannedDate = default;
        var initial = initialValue ?? DateOnly.FromDateTime(DateTime.Today);
        DateOnly? result = null;
        var dialog = new Window
        {
            Owner = owner,
            Title = Strings.Get("TodoPlanCalendarTitle"),
            Width = 340,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            Topmost = owner.Topmost,
            FontFamily = AppTypography.UiFontFamily,
            FontSize = AppTypography.Scale(12),
            Language = AppTypography.Language,
            SnapsToDevicePixels = true,
            UseLayoutRounding = true
        };
        AppTypography.ApplyTextRendering(dialog);

        var root = new Border
        {
            Margin = new Thickness(10),
            Padding = new Thickness(16, 14, 16, 15),
            Background = Theme.PaperBrush,
            BorderBrush = Theme.PaperBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Effect = new DropShadowEffect
            {
                BlurRadius = 20,
                ShadowDepth = 3,
                Opacity = Theme.IsDark ? 0.34 : 0.2
            }
        };
        var content = new StackPanel();
        var title = new TextBlock
        {
            Text = Strings.Get("TodoPlanCalendarTitle"),
            Foreground = Theme.TextBrush,
            FontSize = AppTypography.Scale(14),
            FontWeight = FontWeights.SemiBold
        };
        var close = TodoReminderDialogControls.Button("×", compact: true);
        close.IsCancel = true;
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(title);
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        var dragSurface = new Border
        {
            Cursor = Cursors.SizeAll,
            Margin = new Thickness(-4, -4, -4, 8),
            Padding = new Thickness(4, 4, 4, 8),
            Child = header
        };
        dragSurface.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Left || close.IsMouseOver) return;
            try { dialog.DragMove(); }
            catch (InvalidOperationException) { }
        };
        content.Children.Add(dragSurface);

        var selected = initial.ToDateTime(TimeOnly.MinValue);
        var calendar = new System.Windows.Controls.Calendar
        {
            SelectedDate = selected,
            DisplayDate = selected,
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = Theme.TextBrush,
            Background = Theme.PaperBrush,
            BorderBrush = Theme.PaperBorderBrush,
            Language = AppTypography.Language
        };
        content.Children.Add(calendar);

        var cancel = TodoReminderDialogControls.Button(Strings.Get("CommonCancel"));
        cancel.IsCancel = true;
        var confirm = TodoReminderDialogControls.Button(Strings.Get("CommonOk"), primary: true);
        confirm.IsDefault = true;
        confirm.Margin = new Thickness(8, 0, 0, 0);
        confirm.Click += (_, _) =>
        {
            if (calendar.SelectedDate is not { } date) return;
            result = DateOnly.FromDateTime(date);
            dialog.DialogResult = true;
        };
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };
        actions.Children.Add(cancel);
        actions.Children.Add(confirm);
        content.Children.Add(actions);
        root.Child = content;
        dialog.Content = root;
        dialog.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            dialog.DialogResult = false;
            e.Handled = true;
        };
        if (dialog.ShowDialog() == true && result.HasValue)
        {
            plannedDate = result.Value;
            return true;
        }
        return false;
    }
}
