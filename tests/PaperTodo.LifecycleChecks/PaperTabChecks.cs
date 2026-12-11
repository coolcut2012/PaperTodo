using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace PaperTodo;

internal static class PaperTabChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string NoteBody = "# ordinary markdown\r\naccount: demo\r\npassword: plain-text";

    internal static async Task Run(
        AppController controller,
        Dictionary<string, PaperWindow> windows,
        StateStore store)
    {
        var paper = controller.State.Papers.Single(value => value.Id == "fixture-0");
        var window = windows[paper.Id];
        window.Activate();
        await Until(() => window.IsShellBuilt && window.HasExpandedPaperSurface &&
                        ((Button)Field(window, "_addTabButton")).IsVisible,
            "expanded tab fixture surface");

        var paperId = paper.Id;
        var rootTodo = paper.ActiveTab;
        Require(rootTodo.Type == PaperTypes.Todo && rootTodo.Items.Single().Text == "root todo",
            "the expanded fixture did not start with its own Todo page");
        Require(HeaderButtons(window, paper).Count == 0 &&
                ReferenceEquals(((Border)Field(window, "_topBarTitleHost")).Child, Field(window, "_titleEditLayer")),
            "a single page must stay a plain title editor without tab headers");

        await AddTab(window, paper, PaperTypes.Note);
        var passwordNote = paper.ActiveTab;
        Require(passwordNote.Type == PaperTypes.Note && passwordNote.Id != rootTodo.Id,
            "New Note Tab did not create and activate a second page");
        Require(paper.Id == paperId && windows[paperId] == window,
            "adding a tab replaced the paper identity or its real window");
        Require(NoteEditor(window).IsVisible, "the new note has no visible Markdown editor");

        await RenameActiveTab(window, paper, "密码");
        var noteEditor = NoteEditor(window);
        noteEditor.Text = NoteBody;
        LifecycleInput.Focus(window, noteEditor);
        await Idle();
        Require(AutomationProperties.GetName(Header(window, paper, passwordNote.Id)) == "密码",
            "the actual Tab header did not display the edited custom title");

        var boundaryHeaders = paper.Tabs.Select(tab => Header(window, paper, tab.Id)).ToList();
        var boundaryActive = Header(window, paper, paper.ActiveTabId);
        Require(boundaryHeaders.All(header => header.BorderThickness.Left > 0),
            "tab headers must expose a visible border thickness");
        Require(boundaryHeaders.Where(header => !ReferenceEquals(header, boundaryActive))
                .All(header => header.BorderBrush is not null),
            "unselected tab headers must have a theme border brush");
        Require(boundaryHeaders.Skip(1).All(header => header.Margin.Right >= 4),
            "tab headers need visible spacing between clickable targets");

        window.UpdateTheme();
        await Idle();
        var refreshedHeaders = paper.Tabs.Select(tab => Header(window, paper, tab.Id)).ToList();
        var refreshedActive = Header(window, paper, paper.ActiveTabId);
        Require(refreshedHeaders.All(header => header.BorderThickness.Left > 0) &&
                refreshedHeaders.Where(header => !ReferenceEquals(header, refreshedActive))
                    .All(header => header.BorderBrush is not null),
            "theme refresh rebuilt tab headers without visible border brushes");

        await SelectTab(window, paper, rootTodo.Id);
        Require(paper.Id == paperId && passwordNote.Content == NoteBody,
            "switching away from the real note editor lost its body or changed the paper id");
        var rootEditor = TodoEditor(window, rootTodo.Items.Single().Id);
        Require(rootEditor.Text == "root todo", "the note body leaked into the original Todo page");
        rootEditor.Text = "root todo edited";
        await Idle();
        Require(rootTodo.Items.Single().Text == "root todo edited",
            "the real original Todo editor was not connected to its own page");

        await AddTab(window, paper, PaperTypes.Todo);
        var secondTodo = paper.ActiveTab;
        Require(secondTodo.Type == PaperTypes.Todo && secondTodo.Id != rootTodo.Id &&
                rootTodo.Items.Single().Text == "root todo edited",
            "New Todo Tab overwrote the original Todo page");
        var secondEditor = TodoEditor(window, secondTodo.Items.Single().Id);
        secondEditor.Text = "second todo only";
        await Idle();
        Require(secondTodo.Items.Single().Text == "second todo only" &&
                rootTodo.Items.Single().Text == "root todo edited",
            "the two Todo pages share one body");

        await SelectTab(window, paper, passwordNote.Id);
        Require(NoteEditor(window).Text == NoteBody && rootTodo.Items.Single().Text == "root todo edited" &&
                secondTodo.Items.Single().Text == "second todo only",
            "round-trip tab activation did not rebuild the correct independent bodies");
        await SelectTab(window, paper, rootTodo.Id);
        Require(TodoEditor(window, rootTodo.Items.Single().Id).Text == "root todo edited",
            "the original Todo editor showed stale or foreign text after a round trip");
        await SelectTab(window, paper, secondTodo.Id);
        Require(TodoEditor(window, secondTodo.Items.Single().Id).Text == "second todo only",
            "the second Todo editor showed stale or foreign text after a round trip");

        // Use enough real headers to overflow the constrained top strip. No native mouse
        // movement is needed; activating a rebuilt header also exercises its BringIntoView path.
        for (var index = 0; index < 5; index++)
            await AddTab(window, paper, PaperTypes.Note);
        await Idle();
        var scroll = Descendants(window).OfType<ScrollViewer>()
            .Single(value => HeaderButtons(value, paper).Count == paper.Tabs.Count);
        await Until(() => scroll.ExtentWidth > scroll.ViewportWidth + 0.5,
            "tab strip horizontal overflow");
        Require(paper.Tabs.Count == 8 && scroll.ViewportWidth > 0,
            "the real tab strip did not lay out all pages");

        foreach (var tab in paper.Tabs)
        {
            await SelectTab(window, paper, tab.Id);
            var headers = HeaderButtons(window, paper);
            Require(headers.Count == paper.Tabs.Count,
                "tab activation left stale header buttons in the real UI");
            var activeHeader = Header(window, paper, tab.Id);
            var index = paper.Tabs.IndexOf(tab);
            Require(AutomationProperties.GetName(activeHeader) ==
                    PaperTitles.DisplayTitle(tab, index + 1, controller.State.MaxTitleLength),
                $"active header for {tab.Id} did not show its own title");
        }

        await SelectTab(window, paper, passwordNote.Id);
        Require(NoteEditor(window).Text == NoteBody && paper.Id == paperId,
            "the named Markdown page changed while cycling through every tab");
        controller.SaveNow(sync: true);

        using var saved = JsonDocument.Parse(File.ReadAllText(store.FilePath));
        var savedPaper = saved.RootElement.GetProperty("papers").EnumerateArray()
            .Single(value => value.GetProperty("id").GetString() == paperId);
        Require(savedPaper.GetProperty("activeTabId").GetString() == passwordNote.Id &&
                savedPaper.GetProperty("type").GetString() == PaperTypes.Note &&
                savedPaper.GetProperty("title").GetString() == "密码" &&
                savedPaper.GetProperty("content").GetString() == NoteBody,
            "saved active id or legacy active mirror does not describe the actual Markdown page");
        var savedTabs = savedPaper.GetProperty("tabs").EnumerateArray().ToArray();
        Require(savedTabs.Length == paper.Tabs.Count, "data.json did not save every tab");
        foreach (var expected in paper.Tabs)
        {
            var actual = savedTabs.Single(value => value.GetProperty("id").GetString() == expected.Id);
            Require(actual.GetProperty("type").GetString() == expected.Type &&
                    actual.GetProperty("title").GetString() == expected.Title &&
                    actual.GetProperty("content").GetString() == expected.Content,
                $"saved title/type/Markdown body differs for tab {expected.Id}");
            var actualItems = actual.GetProperty("items").EnumerateArray()
                .Select(value => (Id: value.GetProperty("id").GetString(), Text: value.GetProperty("text").GetString()))
                .ToArray();
            Require(actualItems.Select(value => value.Id).SequenceEqual(expected.Items.Select(value => value.Id)) &&
                    actualItems.Select(value => value.Text).SequenceEqual(expected.Items.Select(value => value.Text)),
                $"saved Todo items differ for tab {expected.Id}");
        }
    }

    private static async Task AddTab(PaperWindow window, PaperData paper, string type)
    {
        var count = paper.Tabs.Count;
        var add = (Button)Field(window, "_addTabButton");
        Require(add.IsVisible, "the real add-tab button is not visible");
        add.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, add));
        await Idle();
        var menu = add.ContextMenu;
        Require(menu is { IsOpen: true }, "clicking add did not open the real Tab ContextMenu");
        var label = Strings.Get(type == PaperTypes.Note ? "MenuNewNoteTab" : "MenuNewTodoTab");
        var command = menu.Items.OfType<MenuItem>().Single(value => Equals(value.Header, label));
        command.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, command));
        var host = typeof(PaperWindow).GetField("_tabHeadersHost", Private)?.GetValue(window) as StackPanel;
        var titleHost = (Border)Field(window, "_topBarTitleHost");
        var editingTitle = (bool)Field(window, "_isEditingTitle");
        await Until(() => paper.Tabs.Count == count + 1 && paper.ActiveTab.Type == type &&
                        HeaderButtons(window, paper).Count == count + 1,
            $"add {type} tab through ContextMenu: count={paper.Tabs.Count}, " +
            $"active={paper.ActiveTab.Type}/{paper.ActiveTabId}, headers={HeaderButtons(window, paper).Count}, " +
            $"hostChildren={host?.Children.Count ?? -1}, titleChild={titleHost.Child?.GetType().Name ?? "null"}, " +
            $"editing={editingTitle}");
        await Idle();
    }

    private static async Task RenameActiveTab(PaperWindow window, PaperData paper, string title)
    {
        var active = Header(window, paper, paper.ActiveTabId);
        active.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        {
            RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent,
            Source = active
        });
        await Idle();
        var editor = Descendants(active).OfType<TextBox>().SingleOrDefault(value => value.IsVisible);
        Require(editor != null, "clicking the active header did not expose its real title editor");
        editor!.Text = title;
        var otherTabId = paper.Tabs.First(tab => tab.Id != paper.ActiveTabId).Id;
        LifecycleInput.Focus(window, Header(window, paper, otherTabId));
        await Until(() => paper.ActiveTab.Title == title,
            $"commit custom title from real title editor: actual={paper.ActiveTab.Title}, " +
            $"editor={editor.Text}, editing={Field(window, "_isEditingTitle")}, " +
            $"focus={Keyboard.FocusedElement?.GetType().FullName ?? "none"}");
    }

    private static async Task SelectTab(PaperWindow window, PaperData paper, string tabId)
    {
        var header = Header(window, paper, tabId);
        header.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, header));
        await Until(() => paper.ActiveTabId == tabId, $"activate header {tabId}");
        await Idle();
        Require(HeaderButtons(window, paper).Count == paper.Tabs.Count,
            $"activating {tabId} left stale header UI");
    }

    private static MarkdownTextBox NoteEditor(PaperWindow window)
    {
        var registered = (MarkdownTextBox)Field(window, "_noteBox");
        Require(Descendants(window).OfType<MarkdownTextBox>().Any(value => ReferenceEquals(value, registered) && value.IsVisible),
            "the registered Markdown editor is not in the visible PaperWindow UI");
        return registered;
    }

    private static TodoTextBox TodoEditor(PaperWindow window, string itemId)
    {
        var row = Descendants(window).OfType<Border>().Single(value => Equals(value.Tag, itemId));
        var editor = Descendants(row).OfType<TodoTextBox>().Single();
        Require(editor.IsVisible, $"Todo editor {itemId} is not visible");
        return editor;
    }

    private static Button Header(PaperWindow window, PaperData paper, string tabId) =>
        HeaderButtons(window, paper).Single(value => Equals(value.Tag, tabId));

    private static List<Button> HeaderButtons(DependencyObject root, PaperData paper) =>
        Descendants(root).OfType<Button>()
            .Where(value => value.Tag is string id && paper.Tabs.Any(tab => tab.Id == id))
            .ToList();

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, index)))
                yield return child;
    }

    private static object Field(object target, string name) =>
        target.GetType().GetField(name, Private)?.GetValue(target) ??
        target.GetType().GetProperty(name, Private)?.GetValue(target) ??
        throw new MissingMemberException(target.GetType().FullName, name);

    private static Task Idle() =>
        Dispatcher.CurrentDispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle).Task;

    private static async Task Until(Func<bool> ready, string name)
    {
        var started = Stopwatch.GetTimestamp();
        while (!ready())
        {
            if (Stopwatch.GetElapsedTime(started).TotalSeconds > 5)
                throw new TimeoutException(name);
            await Task.Delay(10);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
