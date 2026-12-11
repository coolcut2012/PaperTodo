using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PaperTodo;

internal static class TodoWeeklyReportChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string PaperId = "weekly-report-todo";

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
            Id = PaperId,
            Type = PaperTypes.Todo,
            Items =
            [
                new PaperItem { Id = "done", Text = "shipped fix", Done = true, Order = 0 },
                new PaperItem { Id = "active", Text = "**draft** report", Done = false, Order = 1 },
                new PaperItem { Id = "untouched", Text = "not included", Done = false, Order = 2 }
            ],
            IsVisible = true,
            IsCollapsed = false,
            X = area.Left + 40,
            Y = area.Top + 40,
            Width = 520,
            Height = 420
        });
    }

    internal static async Task Run(AppController controller, IReadOnlyDictionary<string, PaperWindow> windows)
    {
        var window = windows[PaperId];
        await Dispatcher.CurrentDispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);
        var selected = (HashSet<string>)Field(window, "_selectedTodoItemIds");
        selected.UnionWith(["done", "active"]);

        var menu = new ContextMenu();
        var item = controller.State.Papers.Single(paper => paper.Id == PaperId).Items[0];
        var populated = (bool)typeof(PaperWindow)
            .GetMethod("TryPopulateTodoSelectionContextMenu", Private)!
            .Invoke(window, [item, menu])!;
        Require(populated, "multi-selection did not populate the todo context menu");

        var header = Strings.Get("MenuGenerateWeeklyReport");
        var reportItem = menu.Items.OfType<MenuItem>()
            .Single(candidate => Equals(candidate.Header, header));
        reportItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        var expected =
            Strings.Get("WeeklyReportCompletedSection") + Environment.NewLine +
            "- [x] shipped fix" + Environment.NewLine + Environment.NewLine +
            Strings.Get("WeeklyReportInProgressSection") + Environment.NewLine +
            "- [ ] \\*\\*draft\\*\\* report";
        Require(Clipboard.GetText() == expected,
            "weekly report menu did not copy only the selected Todos grouped by completion");
        Console.WriteLine("PASS weekly report menu copies selected todos by section");
    }

    private static object Field(object target, string name) =>
        target.GetType().GetField(name, Private)?.GetValue(target) ??
        throw new MissingFieldException(target.GetType().FullName, name);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
