using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PaperTodo;
using PaperTodo.Plugin;

internal static class TodoContextMenuChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string PaperId = "context-menu-todo";
    private const string LinkedPaperId = "context-menu-note";

    internal static void Prepare(AppState state)
    {
        state.Papers.Clear();
        state.EnableAnimations = false;
        state.UseCapsuleMode = false;
        state.UseDeepCapsuleMode = false;
        state.ExperimentalEdgeCapsuleHoverPreview = false;
        state.ExperimentalTodoReminders = true;
        state.ExperimentalTodoReminderShowButton = true;
        state.EnableTodoPaperLinks = true;
        state.ShowTodoBottomBar = true;
        var path = Path.Combine(AppContext.BaseDirectory, "context-menu-target.txt");
        File.WriteAllText(path, "isolated context-menu target");
        var items = new[] { "mouse", "keyboard", "apps", "path", "paper", "reminder", "done" }
            .Select((id, index) => new PaperItem { Id = id, Text = "Todo " + id, Order = index })
            .ToList();
        items[3].LinkPath(path, isDirectory: false);
        items[4].LinkPaper(LinkedPaperId);
        items[5].ReminderAt = DateTimeOffset.Now.AddDays(2);
        items[6].Done = true;
        var area = SystemParameters.WorkArea;
        state.Papers.Add(new PaperData
        {
            Id = PaperId, Type = PaperTypes.Todo, Items = items,
            IsVisible = true, IsCollapsed = false,
            X = area.Left + 40, Y = area.Top + 40, Width = 640, Height = 500
        });
        state.Papers.Add(new PaperData
        {
            Id = LinkedPaperId, Type = PaperTypes.Note, Title = "Linked menu fixture",
            Content = "linked note", IsVisible = false, IsCollapsed = false,
            X = area.Left + 60, Y = area.Top + 60, Width = 300, Height = 240
        });
    }

    internal static async Task Run(AppController controller, IReadOnlyDictionary<string, PaperWindow> windows)
    {
        var window = windows[PaperId];
        var rows = (List<Border>)Part(window, "_todoRows");
        var editors = (Dictionary<string, TodoTextBox>)Part(window, "_todoEditors");
        var selected = (HashSet<string>)Part(window, "_selectedTodoItemIds");
        await Flush();
        LifecycleInput.Focus(window, editors["mouse"]);
        await Flush();
        Require(rows.Count == 7 && rows.All(row => row.ActualHeight > 0), "menu fixture rows were not laid out");

        var invocations = new List<PaperTodoActionInvocation>();
        controller.SetPluginTodoActions(Guid.NewGuid(), "fixture.context-menu", PaperId, "mouse",
            [new PaperTodoAction
            {
                Id = "menu-action", Text = "Fixture plugin action", Icon = PaperTopBarIcon.Character("+"),
                Placement = PaperTodoActionPlacement.ContextMenu
            }], () => true, invocations.Add);
        await Flush();
        ContextMenu? opened = null;
        TodoTextBox? textMenuOwner = null;
        string? menuClosedTrace = null;
        try
        {
            opened = await Open(editors["mouse"], "mouse");
            AssertSingleItemMenu(opened);
            var plugin = Item(opened, "Fixture plugin action");
            plugin.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Require(invocations.Count == 1 && invocations[0].PaperId == PaperId &&
                    invocations[0].TodoId == "mouse" && invocations[0].Todo.Text == "Todo mouse",
                "the first-open plugin menu did not invoke the current Todo target");
            await Close();

            LifecycleInput.Focus(window, editors["mouse"]);
            editors["mouse"].Select(editors["mouse"].Text.Length, 0);
            LifecycleInput.Text("!");
            await Until(() => editors["mouse"].Text == "Todo mouse!", "editing after the first menu close");
            LifecycleInput.KeyChord(0x11, 0x5A);
            await Until(() => editors["mouse"].Text == "Todo mouse", "native text undo after the first menu close");

            opened = await Open(editors["keyboard"], "shift-f10");
            AssertSingleItemMenu(opened);
            await Close();
            opened = await Open(editors["apps"], "apps");
            AssertSingleItemMenu(opened);
            await Close();

            var row = Row("mouse");
            opened = await Open(row, "mouse", new Point(1, row.ActualHeight / 2));
            AssertSingleItemMenu(opened);
            await Close();
            opened = await Open(((Grid)row.Child).Children.OfType<CheckBox>().Single(), "mouse");
            AssertSingleItemMenu(opened);
            await Close();

            var handle = Descendants(row).OfType<Border>()
                .Single(border => border.Cursor == Cursors.SizeAll);
            opened = await Open((FrameworkElement)handle.Child, "mouse");
            Require(ReferenceEquals(handle.ContextMenu, opened) &&
                    opened.Items.OfType<MenuItem>().Count(item => Header(item) == "Fixture plugin action") == 1,
                "a drag-handle child glyph opened or decorated the row's different menu");
            await Close();

            foreach (var id in new[] { "path", "paper" })
            {
                var link = ((Grid)Row(id).Child).Children.OfType<Border>()
                    .Single(border => Grid.GetColumn(border) == 2);
                opened = await Open(link, "mouse");
                Item(opened, Strings.Get(id == "path" ? "MenuUnlinkPath" : "MenuUnlinkPaper"));
                if (id == "path") Item(opened, Strings.Get("MenuOpenLinkedPathLocation"));
                await Close();
            }

            foreach (var id in new[] { "mouse", "reminder" })
            {
                var reminderHost = ((Grid)Row(id).Child).Children.OfType<Grid>()
                    .Single(grid => Grid.GetColumn(grid) == 3);
                var reminder = reminderHost.Children.OfType<Border>()
                    .Single(border => border.Visibility == Visibility.Visible);
                opened = await Open(reminder, "mouse");
                var submenu = Item(opened, Strings.Get("TodoReminderSet"));
                Require(submenu.IsEnabled, "an unfinished item's reminder menu was disabled");
                submenu.IsSubmenuOpen = true;
                await Until(() => submenu.Items.OfType<MenuItem>().Any(item => item.IsEnabled),
                    "reminder submenu population");
                submenu.IsSubmenuOpen = false;
                await Close();
            }
            opened = await Open(editors["done"], "apps");
            Require(!Item(opened, Strings.Get("TodoReminderSet")).IsEnabled,
                "a completed item's reminder menu was enabled");
            await Close();

            Select("mouse", "keyboard");
            opened = await Open(editors["mouse"], "shift-f10");
            Require(selected.SetEquals(["mouse", "keyboard"]), "keyboard first-open lost the selected group");
            Item(opened, Strings.Get("MenuCopySelectedTodos"));
            var translated = Item(opened, CopyTranslationStrings.Get("MenuCopyAsMarkdown"));
            Require(opened.Items.OfType<MenuItem>().Count(item => Header(item) == Header(translated)) == 1,
                "translated copy was duplicated during lazy construction");
            Require(opened.Items.OfType<MenuItem>().Count(item => Header(item) == "Fixture plugin action") == 1,
                "multi-selection first-open lost or duplicated the plugin action");
            translated.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Require(Clipboard.GetText() == TodoClipboardFormatter.ToMarkdown(
                    controller.State.Papers.Single(paper => paper.Id == PaperId).Items.Take(2)
                        .Select(item => (item.Text, item.Done))),
                "translated copy did not use the selected current Todos");

            await Close();

            opened = await Open(editors["apps"], "apps");
            Require(selected.Count == 0, "keyboard context menu outside the group retained stale selection");
            AssertSingleItemMenu(opened);
            await Close();

            Select("mouse", "keyboard");
            opened = await Open((FrameworkElement)handle.Child, "mouse");
            var complete = Item(opened, Strings.Get("MenuCompleteSelectedTodos"));
            await Close();
            complete.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Flush();
            Require(controller.State.Papers.Single(paper => paper.Id == PaperId).Items
                    .Where(item => item.Id is "mouse" or "keyboard").All(item => item.Done),
                "a lazily constructed selection action did not update both live Todos");
            Console.WriteLine("PASS Todo lazy menus: native mouse, Shift+F10, Apps, child owners, selection, reminders, links, plugin and translated copy");
        }
        finally
        {
            if (opened != null) opened.IsOpen = false;
            selected.Clear();
        }

        Border Row(string id) => rows.Single(row => row.Tag as string == id);
        void Select(params string[] ids)
        {
            selected.Clear();
            selected.UnionWith(ids);
            foreach (var editor in editors.Values) editor.Select(0, 0);
            typeof(PaperWindow).GetMethod("ApplyTodoSelectionVisuals", Private)!.Invoke(window, null);
        }
        async Task<ContextMenu> Open(FrameworkElement target, string input, Point? point = null)
        {
            var owner = ContextMenuOwner(target);
            Require(owner != null, "context-menu test target had no owner");
            if (input != "mouse") LifecycleInput.Focus(window, target);
            else LifecycleInput.Focus(window, null);
            await Flush();
            var requested = owner!.ContextMenu!;
            textMenuOwner = owner as TodoTextBox;
            if (input == "mouse")
            {
                var localPoint = point ?? new Point(target.ActualWidth / 2, target.ActualHeight / 2);
                var screenPoint = target.PointToScreen(localPoint);
                // Startup first shows a transparent HWND. Wait until the requested
                // screen point belongs to this paper before sending any mouse input.
                await Until(() => LifecycleInput.IsMouseTarget(window, screenPoint),
                    "native context-menu target window is ready");
                // Inject actual movement, then let WPF establish the target before
                // injecting buttons. Moving the cursor alone can leave DirectlyOver null.
                LifecycleInput.MoveCursor(screenPoint);
                await Until(() => ReferenceEquals(ContextMenuOwner(Mouse.DirectlyOver as DependencyObject), owner),
                    "native cursor reaches the requested context-menu owner");
                LifecycleInput.RightClick();
            }
            else if (input == "shift-f10") LifecycleInput.KeyChord(0x10, 0x79);
            else LifecycleInput.KeyChord(0x5D);
            await Until(() => owner.ContextMenu?.IsOpen == true, input + " first context-menu opening");
            var menu = owner!.ContextMenu!;
            await Flush();
            Require(ReferenceEquals(menu, requested), input + " replaced the menu after WPF installed its close handler");
            await Until(() => menu.IsVisible && menu.ActualWidth > 0, input + " menu becomes visible before dismissal");
            var closedEditor = textMenuOwner;
            menu.Closed += (_, _) => menuClosedTrace = closedEditor == null
                ? "closed callback without editor"
                : $"closed callback editorOpen={TextEditorMenuIsOpen(closedEditor)}";
            if (textMenuOwner != null)
                Require(TextEditorMenuIsOpen(textMenuOwner), input + " bypassed WPF's text-editor context-menu state");
            Require(menu.Items.Count > 0, input + " displayed the empty placeholder");
            return menu;
        }
        async Task Close()
        {
            if (opened == null) return;
            if (opened.IsOpen)
            {
                LifecycleInput.KeyChord(0x1B);
                await Until(() => !opened.IsOpen, "native context-menu close");
            }
            var closed = opened;
            opened = null;
            await Flush();
            if (textMenuOwner != null)
                await Until(() => !TextEditorMenuIsOpen(textMenuOwner),
                    $"the closed menu stranded WPF's text-editor context-menu state; " +
                    $"sameOwnerMenu={ReferenceEquals(textMenuOwner.ContextMenu, closed)}, " +
                    $"closedPlacement={closed?.PlacementTarget?.GetType().FullName ?? "null"}, " +
                    $"ownerPlacement={textMenuOwner.ContextMenu?.PlacementTarget?.GetType().FullName ?? "null"}, " +
                    $"focus={System.Windows.Input.Keyboard.FocusedElement?.GetType().FullName ?? "null"}, " +
                    $"windowActive={window.IsActive}, editorFocus={textMenuOwner.IsKeyboardFocusWithin}, " +
                    $"closeTrace={menuClosedTrace ?? "no close callback"}");
            textMenuOwner = null;
        }
    }

    internal static async Task RunPlanning(
        AppController controller,
        IReadOnlyDictionary<string, PaperWindow> windows)
    {
        var window = windows[PaperId];
        var paper = controller.State.Papers.Single(value => value.Id == PaperId);
        controller.State.AutoMoveCompletedTodosToBottom = false;
        paper.AutoSortTodosByWeight = false;
        paper.Items =
        [
            new PaperItem { Id = "plan-main", Text = "Literal @text stays unchanged", Order = 0 },
            new PaperItem { Id = "plan-second", Text = "Manual second", Order = 1 },
            new PaperItem { Id = "plan-third", Text = "Manual third", Order = 2 },
            new PaperItem { Id = "plan-blank", Text = "", Order = 3 }
        ];
        window.RefreshTodoRowsForExternalChange();
        await Flush();
        var today = DateOnly.FromDateTime(DateTime.Today);
        ContextMenu? opened = null;
        try
        {
            var originalText = paper.Items[0].Text;
            foreach (var quadrant in Enum.GetValues<TodoQuadrant>().Where(value => value != TodoQuadrant.Unspecified))
            {
                opened = await OpenMenu(Editors()["plan-main"]);
                Click(Item(opened, Strings.Get("MenuTodoQuadrant")), QuadrantHeader(quadrant));
                await Flush();
                Require(Current("plan-main").Quadrant == quadrant && Current("plan-main").Text == originalText,
                    "quadrant menu changed the wrong field or rewrote Todo text");
            }

            opened = await OpenMenu(Editors()["plan-main"]);
            Click(Item(opened, Strings.Get("MenuTodoQuadrant")), Strings.Get("TodoQuadrantClear"));
            await Flush();
            Require(Current("plan-main").Quadrant == TodoQuadrant.Unspecified, "clear quadrant did not clear the value");
            opened = await OpenMenu(Editors()["plan-main"]);
            Click(Item(opened, Strings.Get("MenuTodoQuadrant")), Strings.Get("TodoQuadrantImportantUrgent"));
            await Flush();
            LifecycleInput.KeyChord(0x11, 0x5A);
            await Until(() => Current("plan-main").Quadrant == TodoQuadrant.Unspecified, "quadrant undo through the window");
            LifecycleInput.KeyChord(0x11, 0x59);
            await Until(() => Current("plan-main").Quadrant == TodoQuadrant.ImportantUrgent, "quadrant redo through the window");

            opened = await OpenMenu(Editors()["plan-main"]);
            var dateMenu = Item(opened, Strings.Get("MenuTodoInsertDate"));
            var thisWeek = Item(dateMenu, Strings.Get("TodoPlanThisWeek"));
            var expectedMonday = TodoPlanningRules.WeekStart(today);
            var weekActions = thisWeek.Items.OfType<MenuItem>().ToArray();
            Require(weekActions.Length == 7 && weekActions.Select((action, index) =>
                    Header(action)!.Contains(expectedMonday.AddDays(index).ToString("d", UiLanguages.EffectiveCulture),
                        StringComparison.CurrentCulture)).All(value => value),
                "this-week menu did not show all seven concrete localized dates");
            var nextWeek = Item(dateMenu, Strings.Get("TodoPlanNextWeek"));
            var nextWeekStart = TodoPlanningRules.NextWeekStart(today);
            var wholeWeek = nextWeek.Items.OfType<MenuItem>()
                .Single(action => Header(action)!.StartsWith(Strings.Get("TodoPlanWholeWeek"), StringComparison.CurrentCulture));
            Require(Header(wholeWeek)!.Contains(nextWeekStart.ToString("d", UiLanguages.EffectiveCulture), StringComparison.CurrentCulture) &&
                    Header(wholeWeek)!.Contains(nextWeekStart.AddDays(6).ToString("d", UiLanguages.EffectiveCulture), StringComparison.CurrentCulture),
                "whole-week menu omitted its concrete date range");
            opened.IsOpen = false;
            wholeWeek.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Flush();
            Require(Current("plan-main").PlannedDate == nextWeekStart && Current("plan-main").PlannedByWeek &&
                    Current("plan-main").Text == originalText && !Current("plan-main").ReminderAt.HasValue,
                "whole-week choice did not store an absolute Monday/week plan without a reminder");
            LifecycleInput.KeyChord(0x11, 0x5A);
            await Until(() => !Current("plan-main").PlannedDate.HasValue && !Current("plan-main").PlannedByWeek,
                "whole-week undo through the window");
            LifecycleInput.KeyChord(0x11, 0x59);
            await Until(() => Current("plan-main").PlannedDate == nextWeekStart && Current("plan-main").PlannedByWeek,
                "whole-week redo through the window");

            opened = await OpenMenu(Editors()["plan-main"]);
            nextWeek = Item(Item(opened, Strings.Get("MenuTodoInsertDate")), Strings.Get("TodoPlanNextWeek"));
            opened.IsOpen = false;
            nextWeek.Items.OfType<MenuItem>().Skip(1).ElementAt(2).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Flush();
            Require(Current("plan-main").PlannedDate == nextWeekStart.AddDays(2) && !Current("plan-main").PlannedByWeek,
                "next-week Wednesday did not become a concrete day plan");

            DateOnly? calendarInitial = null;
            TodoPlanDialog.CalendarPickerForTests = (owner, initial) =>
            {
                Require(ReferenceEquals(owner, window), "calendar did not use the real paper as owner");
                calendarInitial = initial;
                return new DateOnly(2020, 1, 2);
            };
            opened = await OpenMenu(Editors()["plan-main"]);
            Click(Item(opened, Strings.Get("MenuTodoInsertDate")), Strings.Get("TodoPlanChooseDate"));
            await Flush();
            Require(calendarInitial == nextWeekStart.AddDays(2) && Current("plan-main").PlannedDate == new DateOnly(2020, 1, 2) &&
                    !Current("plan-main").PlannedByWeek && Current("plan-main").Text == originalText,
                "calendar seam did not apply an arbitrary past day through the real menu");

            opened = await OpenMenu(Editors()["plan-main"]);
            Click(Item(opened, Strings.Get("MenuTodoInsertDate")), Strings.Get("TodoPlanClearDate"));
            await Flush();
            Require(!Current("plan-main").PlannedDate.HasValue && !Current("plan-main").PlannedByWeek,
                "clear date left a partial plan");

            opened = await OpenMenu(Editors()["plan-blank"]);
            Click(Item(opened, Strings.Get("MenuTodoInsertDate")), Strings.Get("TodoPlanToday"));
            await Flush();
            Require(paper.Items.Count == 4 && TodoRules.HasMeaningfulContent(Current("plan-blank")) &&
                    string.IsNullOrEmpty(Current("plan-blank").Text), "metadata-only blank row was discarded");
            opened = await OpenMenu(Editors()["plan-blank"]);
            Click(Item(opened, Strings.Get("MenuTodoQuadrant")), Strings.Get("TodoQuadrantNotImportantNotUrgent"));
            await Flush();
            Require(Current("plan-blank").Quadrant == TodoQuadrant.NotImportantNotUrgent && paper.Items.Count == 4,
                "a quadrant did not independently retain a blank row");
            opened = await OpenMenu(Editors()["plan-blank"]);
            Click(Item(opened, Strings.Get("MenuTodoInsertDate")), Strings.Get("TodoPlanClearDate"));
            await Flush();
            Require(TodoRules.HasMeaningfulContent(Current("plan-blank")), "clearing only the date discarded independent quadrant metadata");

            Current("plan-second").Done = true;
            window.RefreshTodoRowsForExternalChange();
            await Flush();
            opened = await OpenMenu(Editors()["plan-second"]);
            Click(Item(opened, Strings.Get("MenuTodoInsertDate")), Strings.Get("TodoPlanTomorrow"));
            await Flush();
            Require(Current("plan-second").Done && Current("plan-second").PlannedDate == today.AddDays(1) &&
                    Current("plan-second").Quadrant == TodoQuadrant.Unspecified &&
                    !Current("plan-second").ReminderAt.HasValue,
                "completed retained row lost metadata or creation of a plan created a reminder");
            opened = await OpenMenu(Editors()["plan-second"]);
            Click(Item(opened, Strings.Get("MenuTodoQuadrant")), Strings.Get("TodoQuadrantNotImportantUrgent"));
            await Flush();
            Require(Current("plan-second").Quadrant == TodoQuadrant.NotImportantUrgent && Current("plan-second").Done,
                "completed retained row did not offer quadrant editing");

            var planMarker = Marker("plan-main", PaperWindow.TodoPlanMarkerTag);
            if (planMarker == null)
            {
                opened = await OpenMenu(Editors()["plan-main"]);
                Click(Item(opened, Strings.Get("MenuTodoInsertDate")), Strings.Get("TodoPlanTomorrow"));
                await Flush();
                planMarker = Marker("plan-main", PaperWindow.TodoPlanMarkerTag);
            }
            Require(planMarker != null && ((TextBlock)planMarker.Child).Text.Length > 0, "planned day/week label was not rendered");
            await ClickMarker(window, planMarker!);
            opened = planMarker!.ContextMenu;
            Require(opened?.IsOpen == true, "planned label did not open the shared date menu");
            Click(Item(opened!, Strings.Get("TodoPlanNextWeek")), null, childIndex: 3);
            await Flush();

            var quadrantMarker = Marker("plan-main", PaperWindow.TodoQuadrantMarkerTag);
            Require(quadrantMarker != null && Descendants(quadrantMarker).OfType<System.Windows.Shapes.Rectangle>().Count() == 4,
                "classified row did not render its compact 2x2 marker");
            await ClickMarker(window, quadrantMarker!);
            opened = quadrantMarker!.ContextMenu;
            Click(opened!.Items.OfType<MenuItem>().Single(action => Header(action) == Strings.Get("TodoQuadrantImportantNotUrgent")), null);
            await Flush();
            Require(Current("plan-main").Quadrant == TodoQuadrant.ImportantNotUrgent, "quadrant icon did not open its chooser");

            var more = (Button)Part(window, "_moreActionsButton");
            more.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => more.ContextMenu?.IsOpen == true, "paper more menu for weighted order");
            opened = more.ContextMenu;
            Click(Item(opened!, Strings.Get("TodoDisplayOrder")), Strings.Get("TodoOrderByWeight"));
            await Flush();
            var visualIds = Rows().Select(row => (string)row.Tag).ToArray();
            var preview = TodoEdgeCapsulePreviewProvider.CaptureSnapshot(paper, controller.State.AutoMoveCompletedTodosToBottom);
            Require(Rows().First().Tag as string == "plan-main" &&
                    paper.Items.Select(item => item.Id).SequenceEqual(["plan-main", "plan-second", "plan-third", "plan-blank"]) &&
                    preview.Items.Select(item => item.Id).SequenceEqual(visualIds),
                "weighted view and edge preview did not share order, or display sorting rewrote the manual list");
            var handle = Descendants(Rows().First(row => row.Tag as string == "plan-main")).OfType<Border>()
                .Single(border => Equals(border.ToolTip, Strings.Get("TodoWeightedDragExplanation")));
            Require(Equals(handle.ToolTip, Strings.Get("TodoWeightedDragExplanation")), "weighted drag has no explanation");
            await Point(window, handle);
            LifecycleInput.LeftClick();
            await Flush();
            Require(Part(window, "_todoDrag") == null, "weighted mode started a manual drag");

            more.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => more.ContextMenu?.IsOpen == true, "paper more menu for manual order");
            opened = more.ContextMenu;
            Click(Item(opened!, Strings.Get("TodoDisplayOrder")), Strings.Get("TodoOrderManual"));
            await Flush();
            Require(Rows().Select(row => row.Tag as string).SequenceEqual(["plan-main", "plan-second", "plan-third", "plan-blank"]),
                "manual mode did not restore the untouched manual order");
            Console.WriteLine("PASS Todo planning menus: quadrants, dated presets, calendar, markers, metadata-only rows, weighted/manual UI and preview");
        }
        finally
        {
            TodoPlanDialog.CalendarPickerForTests = null;
            if (opened != null) opened.IsOpen = false;
        }

        PaperItem Current(string id) => paper.Items.Single(item => item.Id == id);
        List<Border> Rows() => (List<Border>)Part(window, "_todoRows");
        Dictionary<string, TodoTextBox> Editors() => (Dictionary<string, TodoTextBox>)Part(window, "_todoEditors");
        Border? Marker(string id, string tag) => Descendants(Rows().Single(row => row.Tag as string == id))
            .OfType<Border>().SingleOrDefault(border => Equals(border.Tag, tag));

        async Task<ContextMenu> OpenMenu(TodoTextBox editor)
        {
            if (opened != null) opened.IsOpen = false;
            LifecycleInput.Focus(window, editor);
            await Flush();
            // Pixel hit-testing alone does not establish foreground keyboard ownership.
            var point = editor.PointToScreen(new Point(editor.ActualWidth / 2, editor.ActualHeight / 2));
            await Until(() => LifecycleInput.IsMouseTarget(window, point), "planning keyboard target");
            await Until(() =>
                window.IsActive &&
                ReferenceEquals(Keyboard.FocusedElement, editor) &&
                GetForegroundWindow() == new WindowInteropHelper(window).Handle,
                "planning keyboard foreground focus");
            LifecycleInput.KeyChord(0x5D);
            await Until(() => editor.ContextMenu?.IsOpen == true, "planning context menu");
            opened = editor.ContextMenu;
            await Flush();
            return opened!;
        }

        void Click(MenuItem parent, string? header, int? childIndex = null)
        {
            var action = childIndex.HasValue
                ? parent.Items.OfType<MenuItem>().ElementAt(childIndex.Value)
                : header == null
                    ? parent
                    : parent.Items.OfType<MenuItem>().Single(item => Header(item) == header ||
                        Header(item)!.StartsWith(header + " · ", StringComparison.CurrentCulture));
            if (opened != null) opened.IsOpen = false;
            action.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }

        string QuadrantHeader(TodoQuadrant quadrant) => Strings.Get(quadrant switch
        {
            TodoQuadrant.ImportantUrgent => "TodoQuadrantImportantUrgent",
            TodoQuadrant.ImportantNotUrgent => "TodoQuadrantImportantNotUrgent",
            TodoQuadrant.NotImportantUrgent => "TodoQuadrantNotImportantUrgent",
            _ => "TodoQuadrantNotImportantNotUrgent"
        });
    }

    private static async Task ClickMarker(PaperWindow window, Border marker)
    {
        await Point(window, marker);
        LifecycleInput.LeftClick();
        await Until(() => marker.ContextMenu?.IsOpen == true, "metadata marker menu");
    }

    private static async Task Point(PaperWindow window, FrameworkElement element)
    {
        window.UpdateLayout();
        await Flush();
        var point = element.PointToScreen(new Point(element.ActualWidth / 2, element.ActualHeight / 2));
        await Until(() => LifecycleInput.IsMouseTarget(window, point), "planning pointer target");
        LifecycleInput.MoveCursor(point);
        await Flush();
    }

    internal static async Task RunBindings(
        AppController controller,
        IReadOnlyDictionary<string, PaperWindow> windows)
    {
        var todo = controller.State.Papers.Single(paper => paper.Id == PaperId);
        var note = controller.State.Papers.Single(paper => paper.Id == LinkedPaperId);
        var todoWindow = windows[PaperId];
        Require(todoWindow.LinkPaperToTodo("apps", LinkedPaperId), "second link could not be prepared");
        controller.OpenLinkedPaper(LinkedPaperId, todoWindow);
        await Until(() => windows.TryGetValue(LinkedPaperId, out var opened) && opened.IsVisible,
            "linked note opens for association actions");
        var noteWindow = windows[LinkedPaperId];
        var button = (Button)Part(noteWindow, "_windowBindingButton");
        await Flush();

        controller.HidePaper(todo);
        var menu = await OpenBindingMenu(noteWindow, button);
        Require(Header((MenuItem)menu.Items[0]) == Strings.Get("MenuCancelBinding") &&
                Header((MenuItem)menu.Items[1]) == Strings.Get("MenuOpenBindingTodo"),
            "paper binding actions were missing, mislabeled, or out of order");
        InvokeMenuAction(menu, 1);
        await Until(() => todoWindow.IsVisible && todo.IsVisible && !todo.IsCollapsed,
            "binding menu opens its hidden Todo target");

        await PointAtBindingButton(noteWindow, button);
        LifecycleInput.DoubleClick();
        await Until(() => todo.Items.All(item => item.LinkedPaperId != LinkedPaperId),
            "double click removes every link to the current note");
        var editors = (Dictionary<string, TodoTextBox>)Part(todoWindow, "_todoEditors");
        LifecycleInput.Focus(todoWindow, editors["paper"]);
        LifecycleInput.KeyChord(0x11, 0x5A);
        await Until(() => todo.Items.Count(item => item.LinkedPaperId == LinkedPaperId) == 2,
            "one undo restores both links removed by the association button");
        menu = await OpenBindingMenu(noteWindow, button);
        InvokeMenuAction(menu, 0);
        Require(todo.Items.All(item => item.LinkedPaperId != LinkedPaperId),
            "the first context action did not remove the paper associations");

        var executable = Path.Combine(AppContext.BaseDirectory, "PaperTodo.BindingTarget.exe");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "PaperTodo.LifecycleChecks.exe"), executable);
        using var targetProcess = Process.Start(new ProcessStartInfo(executable) { UseShellExecute = false })!;
        Process? reopenedProcess = null;
        try
        {
            ExternalWindowSnapshot target = default;
            await Until(() => ExternalWindowNative.TryFindProgramWindow(
                executable, "PaperTodo binding fixture", out target) && target.IsUsableTarget,
                "isolated app target becomes visible");
            LifecycleInput.Focus(noteWindow, null);
            var attach = typeof(PaperWindow).GetMethods(Private).Single(method =>
                method.Name == "AttachExperimentalWindowTether" && method.GetParameters().Length == 1);
            Require((bool)attach.Invoke(noteWindow, [target.Identity])!,
                "binding to the real external process failed");
            menu = await OpenBindingMenu(noteWindow, button);
            Require(Header((MenuItem)menu.Items[1]) == Strings.Get("MenuOpenBindingProgram"),
                "window binding did not offer the app action in second position");
            InvokeMenuAction(menu, 1);
            await Until(() => ExternalWindowNative.ForegroundWindow == target.Identity.Handle,
                "opening a running app brings its existing window to the foreground");

            _ = PostMessage(target.Identity.Handle, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
            await Until(() => targetProcess.HasExited, "bound app closes normally");
            await Until(() => noteWindow.IsVisible && noteWindow.HasExperimentalExternalWindowAttachment,
                "closed app leaves a visible paper with its binding intact");
            controller.HidePaper(note);
            controller.ShowPaper(note);
            await Until(() => noteWindow.IsVisible && noteWindow.Opacity > .99,
                "manual show of a paper whose target app is closed");
            Require(noteWindow.HasExperimentalExternalWindowAttachment,
                "manual show removed the retained closed-app binding");

            controller.State.UseCapsuleMode = true;
            noteWindow.SetCollapsedState(true, animate: false, saveGeometry: false);
            Require(note.IsCollapsed && noteWindow.HasExperimentalExternalWindowAttachment,
                "collapsing a closed-app binding removed the association");
            noteWindow.SetCollapsedState(false, animate: false, saveGeometry: false);
            Require(!note.IsCollapsed && noteWindow.HasExperimentalExternalWindowAttachment,
                "expanding a closed-app binding removed the association");

            menu = await OpenBindingMenu(noteWindow, button);
            InvokeMenuAction(menu, 1);
            await Until(() => ExternalWindowNative.TryFindProgramWindow(
                executable, "PaperTodo binding fixture", out target) && target.IsUsableTarget,
                "opening a closed app starts its executable");
            reopenedProcess = Process.GetProcessById((int)target.Identity.ProcessId);
            await Until(() => noteWindow.TracksExperimentalExternalWindow(target.Identity.Handle),
                "the retained binding automatically reconnects to the restarted app");
            var before = noteWindow.Left;
            Require(SetWindowPos(target.Identity.Handle, IntPtr.Zero,
                target.Bounds.Left + 40, target.Bounds.Top, 0, 0, 0x0015), "target move failed");
            await Until(() => Math.Abs(noteWindow.Left - before) > 10,
                "reopened target continues moving its bound paper");

            _ = ShowWindow(target.Identity.Handle, 6); // SW_MINIMIZE
            await Until(() => ExternalWindowNative.TryGetSnapshot(target.Identity, out var minimized) &&
                minimized.IsMinimized, "bound target minimizes");
            typeof(PaperWindow).GetMethod("OpenWindowBindingTarget", Private)!.Invoke(noteWindow, null);
            await Until(() => ExternalWindowNative.TryGetSnapshot(target.Identity, out var restored) &&
                restored.IsUsableTarget && noteWindow.IsVisible,
                "open-app action restores a minimized target without clearing the binding");
            Require(noteWindow.HasExperimentalExternalWindowAttachment,
                "restoring the minimized app cleared its binding");
            await PointAtBindingButton(noteWindow, button);
            LifecycleInput.DoubleClick();
            await Until(() => !noteWindow.HasExperimentalExternalWindowAttachment,
                "double click also cancels a window binding");
            Require(!reopenedProcess.HasExited, "unbinding closed the target application");
            Console.WriteLine("PASS paper bindings: menu order, target open, native double click, batch unlink undo, app close/reopen, form changes and restored window tracking");
        }
        finally
        {
            if (button.ContextMenu != null) button.ContextMenu.IsOpen = false;
            foreach (var process in Process.GetProcessesByName("PaperTodo.BindingTarget"))
            {
                using (process)
                {
                    if (!process.HasExited && string.Equals(
                        ExternalWindowNative.GetExecutablePath((uint)process.Id), executable,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        process.Kill(entireProcessTree: true);
                        process.WaitForExit();
                    }
                }
            }
            reopenedProcess?.Dispose();
        }
    }

    private static async Task PointAtBindingButton(PaperWindow window, Button button)
    {
        LifecycleInput.Focus(window, null);
        await Flush();
        Require(button.IsVisible, "association button is not reachable");
        var point = button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2));
        await Until(() => LifecycleInput.IsMouseTarget(window, point),
            $"binding button HWND is ready; initial={point}, " +
            $"current={button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2))}, " +
            $"visible={button.IsVisible}, hitTest={button.IsHitTestVisible}, active={window.IsActive}, " +
            $"captured={System.Windows.Input.Mouse.Captured?.GetType().FullName ?? "null"}, " +
            LifecycleInput.DescribeNativeInputTarget(window, point));
        LifecycleInput.MoveCursor(point);
        await Until(() => button.IsMouseOver,
            $"native cursor reaches the association button; initial={point}, " +
            $"current={button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2))}, " +
            $"actualCursor={WindowNative.TryGetCursorScreenPosition(out var cursor)},{cursor}, " +
            $"mouseOver={System.Windows.Input.Mouse.DirectlyOver?.GetType().FullName ?? "null"}, " +
            $"visible={button.IsVisible}, enabled={button.IsEnabled}, hitTest={button.IsHitTestVisible}, " +
            $"opacity={button.Opacity}, windowActive={window.IsActive}, position={window.Left},{window.Top}");
    }

    private static async Task<ContextMenu> OpenBindingMenu(PaperWindow window, Button button)
    {
        await PointAtBindingButton(window, button);
        LifecycleInput.RightClick();
        await Until(() => button.ContextMenu?.IsOpen == true, "native binding context menu opens");
        return button.ContextMenu!;
    }

    private static void InvokeMenuAction(ContextMenu menu, int index)
    {
        var action = (MenuItem)menu.Items[index];
        menu.IsOpen = false;
        action.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }

    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();

    private static void AssertSingleItemMenu(ContextMenu menu)
    {
        Item(menu, Strings.Get("MenuTodoItem"));
        Item(menu, Strings.Get("MenuDeleteItem"));
    }

    private static MenuItem Item(ItemsControl menu, string header) =>
        menu.Items.OfType<MenuItem>().SingleOrDefault(item => Header(item) == header) ??
        throw new InvalidOperationException("Missing context menu action: " + header);

    private static string? Header(MenuItem item) => item.Header is TextBlock text ? text.Text : item.Header as string;
    private static bool TextEditorMenuIsOpen(TodoTextBox textBox)
    {
        var editor = typeof(TextBoxBase).GetProperty("TextEditor", Private)!.GetValue(textBox)!;
        return (bool)editor.GetType().GetProperty("IsContextMenuOpen", Private)!.GetValue(editor)!;
    }
    private static object Part(object target, string name) => target.GetType().GetField(name, Private)!.GetValue(target)!;
    private static FrameworkElement? ContextMenuOwner(DependencyObject? target)
    {
        while (target != null)
        {
            if (target is FrameworkElement { ContextMenu: not null } owner) return owner;
            target = target is Visual ? VisualTreeHelper.GetParent(target) : LogicalTreeHelper.GetParent(target);
        }
        return null;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, index))) yield return child;
    }

    private static async Task Flush() =>
        await Dispatcher.CurrentDispatcher.InvokeAsync(static () => { }, DispatcherPriority.ApplicationIdle);

    private static async Task Until(Func<bool> ready, string name)
    {
        var started = Stopwatch.GetTimestamp();
        while (!ready())
        {
            if (Stopwatch.GetElapsedTime(started).TotalSeconds > 4) throw new TimeoutException(name);
            await Task.Delay(10);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

internal static class LifecycleInput
{
    internal static void Focus(PaperWindow window, IInputElement? element)
    {
        window.Activate();
        SetForegroundWindow(new WindowInteropHelper(window).Handle);
        if (element != null) Keyboard.Focus(element);
    }

    internal static void KeyChord(params ushort[] keys)
    {
        var input = keys.Select(key => Key(key, up: false))
            .Concat(keys.Reverse().Select(key => Key(key, up: true))).ToArray();
        Send(input);
    }

    internal static void MoveCursor(Point point)
    {
        var left = GetSystemMetrics(76); // SM_XVIRTUALSCREEN
        var top = GetSystemMetrics(77); // SM_YVIRTUALSCREEN
        var width = GetSystemMetrics(78); // SM_CXVIRTUALSCREEN
        var height = GetSystemMetrics(79); // SM_CYVIRTUALSCREEN
        if (width <= 0 || height <= 0) throw new InvalidOperationException("No virtual desktop for native input.");
        // As in WPF's UIAutomation input provider, target the center of the desired
        // pixel's normalized range so truncation cannot move into an adjacent pixel.
        var x = (int)Math.Clamp((Math.Round(point.X) - left + 0.5) * 65536 / width, 0, 65535);
        var y = (int)Math.Clamp((Math.Round(point.Y) - top + 0.5) * 65536 / height, 0, 65535);
        Send([new Input { Type = 0, Data = new InputData { Mouse = new MouseInput
        {
            X = x, Y = y, Flags = 0x0001 | 0x8000 | 0x4000 // MOVE | ABSOLUTE | VIRTUALDESK
        } } }]);
    }

    internal static bool IsMouseTarget(PaperWindow window, Point point) =>
        WindowFromPoint(new NativePoint { X = (int)Math.Round(point.X), Y = (int)Math.Round(point.Y) }) ==
        new WindowInteropHelper(window).Handle;

    internal static string DescribeNativeInputTarget(PaperWindow window, Point point)
    {
        var expected = new WindowInteropHelper(window).Handle;
        var hit = WindowFromPoint(new NativePoint { X = (int)Math.Round(point.X), Y = (int)Math.Round(point.Y) });
        var foreground = GetForegroundWindow();
        GetWindowThreadProcessId(hit, out var hitPid);
        GetWindowThreadProcessId(foreground, out var foregroundPid);
        var root = GetAncestor(hit, 2);
        string Name(uint id)
        {
            try { using var process = Process.GetProcessById((int)id); return process.ProcessName; }
            catch { return "?"; }
        }
        return $"point={point.X:F1},{point.Y:F1}, expected=0x{expected:X}, hit=0x{hit:X}, " +
               $"hitRoot=0x{root:X}, hitProcess={hitPid}:{Name(hitPid)}, " +
               $"foreground=0x{foreground:X}, foregroundProcess={foregroundPid}:{Name(foregroundPid)}, " +
               $"active={window.IsActive}";
    }


    internal static void RightClick()
    {
        Send([new Input { Type = 0, Data = new InputData { Mouse = new MouseInput { Flags = 0x0008 } } },
            new Input { Type = 0, Data = new InputData { Mouse = new MouseInput { Flags = 0x0010 } } }]);
    }

    internal static void LeftClick() => Send(
    [
        new Input { Type = 0, Data = new InputData { Mouse = new MouseInput { Flags = 0x0002 } } },
        new Input { Type = 0, Data = new InputData { Mouse = new MouseInput { Flags = 0x0004 } } }
    ]);

    internal static void DoubleClick()
    {
        LeftClick();
        LeftClick();
    }

    internal static void Text(string value) => Send(value.SelectMany(character => new[]
    {
        new Input { Type = 1, Data = new InputData { Keyboard = new KeyboardInput { ScanCode = character, Flags = 0x0004 } } },
        new Input { Type = 1, Data = new InputData { Keyboard = new KeyboardInput { ScanCode = character, Flags = 0x0006 } } }
    }).ToArray());

    private static Input Key(ushort key, bool up) => new()
    {
        Type = 1,
        Data = new InputData { Keyboard = new KeyboardInput
        {
            VirtualKey = key, Flags = (up ? 0x0002u : 0u) | (key == 0x5D ? 0x0001u : 0u)
        } }
    };

    private static void Send(Input[] input)
    {
        if (SendInput((uint)input.Length, input, Marshal.SizeOf<Input>()) != input.Length)
            throw new InvalidOperationException("Native fixture input injection failed: " + Marshal.GetLastWin32Error());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public InputData Data; }
    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { public int X, Y; public uint MouseData, Flags, Time; public UIntPtr ExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput { public ushort VirtualKey, ScanCode; public uint Flags, Time; public UIntPtr ExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] input, int size);
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(NativePoint point);

}
