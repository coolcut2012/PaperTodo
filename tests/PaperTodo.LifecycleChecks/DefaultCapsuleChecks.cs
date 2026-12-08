using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Threading;

namespace PaperTodo;

internal static class DefaultCapsuleChecks
{
    internal static async Task Run()
    {
        string firstTodoId;
        string noteId;
        string secondTodoId;
        using (var controller = new AppController())
        {
            await controller.StartAsync();
            await Dispatcher.CurrentDispatcher.InvokeAsync(static () => { }, DispatcherPriority.Render);

            var firstTodo = controller.State.Papers.Single();
            Program.Require(firstTodo.Type == PaperTypes.Todo &&
                firstTodo.IsVisible && firstTodo.IsCollapsed,
                "an empty workspace creates one visible Todo capsule");
            AssertSingleCapsule(firstTodo.Id);

            var note = controller.CreatePaper(PaperTypes.Note, show: true)!;
            var secondTodo = controller.CreatePaper(PaperTypes.Todo, show: true)!;
            Program.Require(!note.IsCollapsed && !secondTodo.IsCollapsed,
                "other paper types and later Todos do not create additional default capsules");

            // Recreate the persisted multi-capsule presentation used by older versions.
            note.Content = "legacy note content";
            foreach (var paper in new[] { note, secondTodo })
            {
                var window = Application.Current.Windows.OfType<PaperWindow>()
                    .Single(candidate => candidate.PaperId == paper.Id);
                window.SetCollapsedState(true, animate: false, saveGeometry: false);
            }
            firstTodoId = firstTodo.Id;
            noteId = note.Id;
            secondTodoId = secondTodo.Id;
            controller.SaveNow(sync: true);
        }

        // Existing installations have no migration marker in their persisted document.
        var dataPath = Path.Combine(AppContext.BaseDirectory, "data.json");
        var legacyDocument = JsonNode.Parse(File.ReadAllText(dataPath))!.AsObject();
        legacyDocument.Remove("defaultCapsuleLayoutApplied");
        File.WriteAllText(dataPath, legacyDocument.ToJsonString());

        using (var controller = new AppController())
        {
            await controller.StartAsync(createDefaultPaper: false);
            await Dispatcher.CurrentDispatcher.InvokeAsync(static () => { }, DispatcherPriority.Render);

            var restored = controller.State;
            var firstTodo = restored.Papers.Single(paper => paper.Id == firstTodoId);
            Program.Require(restored.DefaultCapsuleLayoutApplied &&
                restored.Papers.Single(paper => paper.IsVisible) == firstTodo &&
                firstTodo.IsCollapsed,
                "startup migrates a legacy workspace to exactly one visible Todo capsule");
            Program.Require(restored.Papers.Where(paper => paper.Id != firstTodoId)
                    .All(paper => !paper.IsVisible && !paper.IsCollapsed),
                "other papers are retained without cluttering the default desktop");
            Program.Require(restored.Papers.Single(paper => paper.Id == noteId).Content == "legacy note content" &&
                restored.Papers.Any(paper => paper.Id == secondTodoId),
                "the default layout migration preserves every paper and its content");
            AssertSingleCapsule(firstTodoId);

            controller.SaveNow(sync: true);
            var saved = new StateStore().Load();
            Program.Require(saved.DefaultCapsuleLayoutApplied &&
                saved.Papers.Single(paper => paper.IsVisible).Id == firstTodoId,
                "the clean default presentation survives another restart");
        }

        Console.WriteLine("PASS single default capsule, legacy restart migration and no master capsule");
    }

    private static void AssertSingleCapsule(string paperId)
    {
        var visibleWindows = Application.Current.Windows.OfType<PaperWindow>()
            .Where(window => window.HasVisibleSurface).ToArray();
        Program.Require(visibleWindows.Length == 1 &&
            visibleWindows[0].PaperId == paperId &&
            visibleWindows[0].IsDeepCapsuleSlotVisible,
            "exactly one real paper capsule is visible");
        Program.Require(!Application.Current.Windows.OfType<MasterCapsuleWindow>().Any(),
            "a single-capsule queue does not create a collapse-all master");
    }
}
