using System.Windows;
using System.Windows.Threading;
using PaperTodo;

internal static class TrayDoubleClickChecks
{
    internal static void Prepare(AppState state)
    {
        state.Papers.Clear();
        state.EnableAnimations = false;
        state.UseCapsuleMode = false;
        state.UseDeepCapsuleMode = false;
        state.ExperimentalEdgeCapsuleHoverPreview = false;
        var area = SystemParameters.WorkArea;
        state.Papers.Add(new PaperData
        {
            Id = "tray-note", Type = PaperTypes.Note, Content = "tray fixture note",
            IsVisible = false, IsCollapsed = false,
            X = area.Left + 60, Y = area.Top + 60, Width = 300, Height = 240
        });
        state.Papers.Add(new PaperData
        {
            Id = "tray-todo", Type = PaperTypes.Todo, Title = "tray fixture todo",
            Items = [new PaperItem { Id = "tray-item", Text = "todo", Order = 0 }],
            IsVisible = false, IsCollapsed = false,
            X = area.Left + 400, Y = area.Top + 60, Width = 300, Height = 240
        });
    }

    internal static async Task Run(AppController controller)
    {
        Require(ReferenceEquals(controller.GetDefaultPaperForTrayDoubleClick(),
                controller.State.Papers.Single(paper => paper.Id == "tray-todo")),
            "the first Todo paper must be the tray double-click default");

        controller.ShowDefaultPaperForTrayDoubleClick();
        await Dispatcher.CurrentDispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
        Require(controller.State.Papers.Count(paper => paper.IsVisible) == 1 &&
                controller.State.Papers.Single(paper => paper.IsVisible).Id == "tray-todo",
            "tray double click must show exactly the default Todo paper");

        controller.ShowDefaultPaperForTrayDoubleClick();
        await Dispatcher.CurrentDispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
        Require(controller.State.Papers.Count(paper => paper.IsVisible) == 1,
            "repeated tray double click must not show additional papers");

        controller.State.Papers.Clear();
        var countBeforeEmpty = controller.State.Papers.Count;
        controller.ShowDefaultPaperForTrayDoubleClick();
        Require(controller.GetDefaultPaperForTrayDoubleClick() is null &&
                controller.State.Papers.Count == countBeforeEmpty,
            "empty workspace must not create a paper on tray double click");
        Console.WriteLine("PASS tray double click shows one default paper");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
