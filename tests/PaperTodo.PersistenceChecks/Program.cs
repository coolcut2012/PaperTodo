using System.IO;
using System.Text;
using System.Text.Json;
using PaperTodo;

var checks = new (string Name, Action Run)[]
{
    ("note-html-embeds-images-and-rejects-missing-assets", NoteHtmlChecks.Run),
    ("new-workspace-and-legacy-markdown-defaults", NewWorkspaceAndLegacyMarkdownDefaults),
    ("paper-tabs-migrate-and-round-trip", PaperTabsMigrateAndRoundTrip),
    ("paper-tabs-authoritative-before-legacy-mirror", PaperTabsAreAuthoritativeBeforeLegacyMirror),
    ("todo-planning-round-trip-and-normalization", TodoPlanningRoundTripAndNormalization),
    ("paper-background-preferences-are-core-settings", PaperBackgroundPreferencesAreCoreSettings),
    ("primary-save-faults-keep-a-loadable-generation", PrimarySaveFaultsKeepALoadableGeneration),
    ("backup-refresh-fault-keeps-old-backup", BackupRefreshFaultKeepsOldBackup),
    ("corrupt-primary-never-refreshes-backup", CorruptPrimaryNeverRefreshesBackup),
    ("older-save-version-cannot-overwrite-newer", OlderSaveVersionCannotOverwriteNewer),
    ("backup-recovery-is-preserved-until-normal-save", BackupRecoveryIsPreservedUntilNormalSave),
    ("plugin-data-uses-one-normal-file", PluginDataUsesOneNormalFile),
    ("unreadable-plugin-data-does-not-become-empty", UnreadablePluginDataDoesNotBecomeEmpty),
    ("plugin-data-non-file-path-is-not-treated-as-missing", PluginDataNonFilePathIsNotTreatedAsMissing),
    ("plugin-system-shutdown-skips-final-flush", PluginSystemShutdownSkipsFinalFlush),
    ("plugin-normal-dispose-still-final-flushes", PluginNormalDisposeStillFinalFlushes),
    ("plugin-save-failure-retry-is-bounded", PluginSaveFailureRetryIsBounded),
    ("plugin-blocked-write-keeps-cached-state-available", PluginPersistenceConcurrencyChecks.BlockedWriteKeepsCachedStateAvailable),
    ("plugin-old-snapshot-cannot-restore-deleted-paper", PluginPersistenceConcurrencyChecks.OldSnapshotCannotRestoreDeletedPaper),
    ("plugin-old-failure-does-not-spend-new-mutation-retry", PluginPersistenceConcurrencyChecks.OldFailureDoesNotSpendNewMutationRetry),
    ("plugin-dispose-waits-and-flushes-latest-state", PluginPersistenceConcurrencyChecks.DisposeWaitsAndFlushesLatestState),
    ("plugin-suppression-stops-writes-after-returning", PluginPersistenceConcurrencyChecks.SuppressionStopsWritesAfterReturning),
    ("temp-validator-failure-keeps-old-target", TempValidatorFailureKeepsOldTarget),
    ("flush-failure-keeps-old-target", FlushFailureKeepsOldTarget),
    ("replace-retries-transient-sharing-failures", ReplaceRetriesTransientSharingFailures),
    ("disabled-capsule-mode-keeps-queue-layout-memory", DisabledCapsuleModeKeepsQueueLayoutMemory),
};

var failed = 0;
foreach (var check in checks)
{
    try
    {
        check.Run();
        Console.WriteLine($"PASS {check.Name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.Error.WriteLine($"FAIL {check.Name}: {ex}");
    }
}

if (failed != 0)
{
    Console.Error.WriteLine($"Persistence checks failed: {failed}/{checks.Length}");
    return 1;
}

Console.WriteLine($"Persistence checks passed: {checks.Length}/{checks.Length}");
return 0;

static void NewWorkspaceAndLegacyMarkdownDefaults()
{
    using var scope = new TempDirectory();
    var store = NewStore(scope.Path, DurableAtomicFileWriter.Shared);
    var fresh = store.Load(out var initializedEmpty);
    Assert(initializedEmpty && fresh.MarkdownRenderMode == MarkdownRenderModes.Full,
        "a new workspace must default to full Markdown rendering");
    foreach (var type in new[] { PaperTypes.Note, PaperTypes.Todo })
    {
        Assert(PaperTopBarShortcuts.Contains(fresh, type, PaperTopBarShortcuts.NewNote) &&
               PaperTopBarShortcuts.Contains(fresh, type, PaperTopBarShortcuts.NewTodo),
            "both creation shortcuts must appear on the top bar by default");
    }

    File.WriteAllText(store.FilePath, """
        {"papers":[],"markdownRenderMode":"enhanced","showTopBarNewNoteButton":false}
        """);
    var upgraded = store.Load();
    Assert(upgraded.MarkdownRenderMode == MarkdownRenderModes.Full &&
           !PaperTopBarShortcuts.IsPinned(upgraded, PaperTopBarShortcuts.NewNote),
        "a 3.x default must upgrade to full rendering and preserve shortcut choices");
    store.SaveJsonSync(store.SerializeState(upgraded), version: 1);
    using (var saved = JsonDocument.Parse(File.ReadAllText(store.FilePath)))
    {
        Assert(saved.RootElement.GetProperty("markdownRenderMode").GetString() == MarkdownRenderModes.Full,
            "an upgraded workspace must save the current rendering value");
    }

    File.WriteAllText(store.FilePath, """
        {"papers":[],"markdownRenderMode":"off","topBarShortcutOrder":["workspace"],"topBarPinnedCount":1}
        """);
    var customized = store.Load();
    Assert(customized.MarkdownRenderMode == MarkdownRenderModes.Off &&
           PaperTopBarShortcuts.Pinned(customized).SequenceEqual([PaperTopBarShortcuts.Workspace]),
        "explicit rendering and top-bar choices must survive loading");
    customized.MarkdownRenderMode = MarkdownRenderModes.Basic;
    store.SaveJsonSync(store.SerializeState(customized), version: 2);
    Assert(store.Load().MarkdownRenderMode == MarkdownRenderModes.Basic,
        "a saved basic rendering choice must survive a restart");
}

static void PaperTabsMigrateAndRoundTrip()
{
    using var scope = new TempDirectory();
    var store = NewStore(scope.Path, DurableAtomicFileWriter.Shared);
    File.WriteAllText(store.FilePath, """
        {
          "papers": [{
            "id": "legacy-paper",
            "type": "note",
            "title": "密码",
            "textZoom": 1.35,
            "items": [{"id":"legacy-item","text":"legacy Todo payload","done":true,"order":0}],
            "content": "# legacy markdown\nplain account details",
            "x": 145.5,
            "y": 90.25,
            "width": 333,
            "height": 377,
            "isVisible": true,
            "isCollapsed": false
          }]
        }
        """);

    var migrated = store.Load();
    var paper = migrated.Papers.Single();
    Assert(paper.Id == "legacy-paper" && paper.X == 145.5 && paper.Y == 90.25 &&
           paper.Width == 333 && paper.Height == 377 && paper.IsVisible && !paper.IsCollapsed,
        "legacy tab migration changed the paper id, visibility or root geometry");
    Assert(paper.Tabs.Count == 1 && paper.ActiveTabId == paper.Tabs[0].Id &&
           paper.ActiveTab.Type == PaperTypes.Note && paper.ActiveTab.Title == "密码" &&
           paper.ActiveTab.TextZoom == 1.4 && paper.ActiveTab.Content == "# legacy markdown\nplain account details" &&
           paper.ActiveTab.Items.Single() is { Id: "legacy-item", Text: "legacy Todo payload", Done: true } &&
           paper.ActiveTab.BodyProviderId == PaperBodyProviderIds.Markdown,
        "legacy wire fields were not migrated into the first authoritative tab");
    var legacyTabId = paper.ActiveTabId;

    paper.Tabs.Add(new PaperTabData
    {
        Id = "saved-todo", Type = PaperTypes.Todo, Title = "计划", TextZoom = 0.9,
        Items = [new PaperItem { Id = "saved-item", Text = "only this Todo", Done = true }]
    });
    paper.Tabs.Add(new PaperTabData
    {
        Id = "saved-note", Type = PaperTypes.Note, Title = "第二笔记", TextZoom = 1.1,
        Content = "second markdown body"
    });
    paper.ActiveTabId = "saved-note";
    store.SaveJsonSync(store.SerializeState(migrated), version: 1);

    using (var raw = JsonDocument.Parse(File.ReadAllText(store.FilePath)))
    {
        var savedPaper = raw.RootElement.GetProperty("papers").EnumerateArray().Single();
        Assert(savedPaper.GetProperty("id").GetString() == "legacy-paper" &&
               savedPaper.GetProperty("x").GetDouble() == 145.5 &&
               savedPaper.GetProperty("y").GetDouble() == 90.25 &&
               savedPaper.GetProperty("width").GetDouble() == 333 &&
               savedPaper.GetProperty("height").GetDouble() == 377,
            "saving tabs changed stable root paper identity or geometry");
        Assert(savedPaper.GetProperty("activeTabId").GetString() == "saved-note" &&
               savedPaper.GetProperty("type").GetString() == PaperTypes.Note &&
               savedPaper.GetProperty("title").GetString() == "第二笔记" &&
               savedPaper.GetProperty("content").GetString() == "second markdown body" &&
               savedPaper.GetProperty("textZoom").GetDouble() == 1.1 &&
               savedPaper.GetProperty("items").GetArrayLength() == 0,
            "legacy active mirror was not retained for older consumers");
    }

    var reloaded = NewStore(scope.Path, DurableAtomicFileWriter.Shared).Load().Papers.Single();
    Assert(reloaded.Id == "legacy-paper" && reloaded.ActiveTabId == "saved-note" &&
           reloaded.X == 145.5 && reloaded.Y == 90.25 &&
           reloaded.Width == 333 && reloaded.Height == 377,
        "tab round-trip did not preserve active id, paper id or root geometry");
    Assert(reloaded.Tabs.Count == 3 &&
           reloaded.Tabs[0].Id == legacyTabId && reloaded.Tabs[0].Title == "密码" &&
           reloaded.Tabs[0].Type == PaperTypes.Note &&
           reloaded.Tabs[0].Content == "# legacy markdown\nplain account details" &&
           reloaded.Tabs[0].TextZoom == 1.4 &&
           reloaded.Tabs[0].Items.Single() is { Id: "legacy-item", Text: "legacy Todo payload", Done: true },
        "the migrated ordinary Markdown page was not preserved by save/reload");
    var savedTodo = reloaded.Tabs.Single(tab => tab.Id == "saved-todo");
    Assert(savedTodo.Title == "计划" && savedTodo.Type == PaperTypes.Todo &&
           savedTodo.TextZoom == 0.9 && savedTodo.Content == "" &&
           savedTodo.Items.Single() is { Id: "saved-item", Text: "only this Todo", Done: true },
        "Todo tab body, title or zoom did not survive save/reload independently");
    Assert(reloaded.ActiveTab.Id == "saved-note" && reloaded.ActiveTab.Title == "第二笔记" &&
           reloaded.ActiveTab.Content == "second markdown body" && reloaded.ActiveTab.TextZoom == 1.1 &&
           reloaded.Content == "second markdown body" && reloaded.Title == "第二笔记",
        "active note projection or its independent Markdown body did not survive save/reload");
}

static void TodoPlanningRoundTripAndNormalization()
{
    using var scope = new TempDirectory();
    var store = NewStore(scope.Path, DurableAtomicFileWriter.Shared);
    File.WriteAllText(store.FilePath, """
        {"papers":[{"id":"legacy","type":"todo","title":"legacy","items":[
          {"id":"second","text":"second","done":false,"order":9,"plannedByWeek":true},
          {"id":"first","text":"first","done":false,"order":2}
        ]}]}
        """);
    var legacy = store.Load().Papers.Single();
    Assert(!legacy.AutoSortTodosByWeight &&
           legacy.Items.Select(item => item.Id).SequenceEqual(["second", "first"]) &&
           legacy.Items.All(item => item.Quadrant == TodoQuadrant.Unspecified &&
                              item.PlannedDate == null && !item.PlannedByWeek) &&
           legacy.Items.Select(item => item.Order).SequenceEqual([0, 1]),
        "legacy defaults or no-plan normalization moved the manual array");

    File.WriteAllText(store.FilePath, """
        {"papers":[{
          "id":"planned","autoSortTodosByWeight":true,
          "tabs":[{"id":"tab","type":"todo","title":"planned","items":[
            {"id":"q4","text":"quadrant","done":false,"order":0,"quadrant":4,"plannedDate":"2026-12-14","plannedByWeek":true},
            {"id":"day","text":"past","done":false,"order":1,"quadrant":1,"plannedDate":"2020-01-02"},
            {"id":"invalid","text":"invalid","done":false,"order":2,"quadrant":99,"plannedByWeek":true}
          ]}],
          "activeTabId":"tab",
          "items":[{"id":"stale","text":"stale","done":false,"order":0}]
        }]}
        """);
    var state = store.Load();
    var paper = state.Papers.Single();
    Assert(paper.AutoSortTodosByWeight && paper.Items.Select(item => item.Id).SequenceEqual(["q4", "day", "invalid"]) &&
           paper.Items[0] is { Quadrant: TodoQuadrant.NotImportantNotUrgent, PlannedByWeek: true } item &&
           item.PlannedDate == new DateOnly(2026, 12, 14) &&
           paper.Items[1].PlannedDate == new DateOnly(2020, 1, 2) &&
           paper.Items[2].Quadrant == TodoQuadrant.Unspecified && !paper.Items[2].PlannedByWeek,
        "tabs did not retain plans or normalize invalid and no-plan metadata without reordering");
    store.SaveJsonSync(store.SerializeState(state), version: 1);
    using (var raw = JsonDocument.Parse(File.ReadAllText(store.FilePath)))
    {
        var saved = raw.RootElement.GetProperty("papers").EnumerateArray().Single();
        var tabItems = saved.GetProperty("tabs").EnumerateArray().Single().GetProperty("items").EnumerateArray().ToArray();
        var mirrorItems = saved.GetProperty("items").EnumerateArray().ToArray();
        Assert(saved.GetProperty("autoSortTodosByWeight").GetBoolean() &&
               tabItems[0].GetProperty("plannedDate").GetString() == "2026-12-14" &&
               mirrorItems[0].GetProperty("plannedDate").GetString() == "2026-12-14" &&
               tabItems[0].GetProperty("plannedByWeek").GetBoolean() &&
               mirrorItems[0].GetProperty("plannedByWeek").GetBoolean(),
            "authoritative tab and legacy active mirror did not receive the same planning fields");
    }
    var roundTripped = NewStore(scope.Path, DurableAtomicFileWriter.Shared).Load().Papers.Single();
    Assert(roundTripped.AutoSortTodosByWeight && roundTripped.Items[0].PlannedByWeek &&
           roundTripped.Items[0].PlannedDate == new DateOnly(2026, 12, 14) &&
           roundTripped.Items[1].PlannedDate == new DateOnly(2020, 1, 2) &&
           roundTripped.Items[0].Quadrant == TodoQuadrant.NotImportantNotUrgent &&
           !roundTripped.Items[2].PlannedByWeek,
        "paper sorting, quadrants, past days and week plans did not survive reopening");
}

static void PaperTabsAreAuthoritativeBeforeLegacyMirror()
{
    using var scope = new TempDirectory();
    var store = NewStore(scope.Path, DurableAtomicFileWriter.Shared);
    File.WriteAllText(store.FilePath, """
        {
          "papers": [{
            "id": "ordered-paper",
            "tabs": [
              {
                "id": "real-todo",
                "type": "todo",
                "title": "真正待办",
                "textZoom": 1.2,
                "items": [{"id":"real-item","text":"real Todo body","done":false,"order":0}],
                "content": ""
              },
              {
                "id": "real-note",
                "type": "note",
                "title": "真正笔记",
                "textZoom": 1.4,
                "bodyProviderId": "builtin.markdown",
                "items": [],
                "content": "real Markdown body"
              }
            ],
            "activeTabId": "real-note",
            "type": "todo",
            "title": "stale legacy mirror",
            "textZoom": 0.5,
            "bodyProviderId": "stale-provider",
            "bodyHeaderText": "stale header",
            "bodyCapsuleText": "stale capsule",
            "items": [{"id":"stale-item","text":"stale legacy item","done":true,"order":0}],
            "content": "stale legacy body",
            "x": 211,
            "y": 112,
            "width": 321,
            "height": 345,
            "isVisible": true,
            "isCollapsed": false
          }]
        }
        """);

    var state = store.Load();
    var paper = state.Papers.Single();
    Assert(paper.Id == "ordered-paper" && paper.ActiveTabId == "real-note" &&
           paper.ActiveTab.Type == PaperTypes.Note && paper.Title == "真正笔记" &&
           paper.TextZoom == 1.4 && paper.Content == "real Markdown body" &&
           paper.BodyProviderId == PaperBodyProviderIds.Markdown &&
           paper.BodyHeaderText == "" && paper.BodyCapsuleText == "" && paper.Items.Count == 0,
        "legacy fields after tabs overrode the authoritative active tab");
    Assert(paper.Tabs.Count == 2 && paper.Tabs[0].Id == "real-todo" &&
           paper.Tabs[0].Title == "真正待办" && paper.Tabs[0].TextZoom == 1.2 &&
           paper.Tabs[0].Items.Single() is { Id: "real-item", Text: "real Todo body", Done: false },
        "legacy active mirror overwrote a non-active tab body");
    Assert(paper.X == 211 && paper.Y == 112 && paper.Width == 321 && paper.Height == 345,
        "ordered tab migration changed root paper geometry");

    store.SaveJsonSync(store.SerializeState(state), version: 1);
    var reloaded = NewStore(scope.Path, DurableAtomicFileWriter.Shared).Load().Papers.Single();
    Assert(reloaded.ActiveTabId == "real-note" && reloaded.Content == "real Markdown body" &&
           reloaded.Title == "真正笔记" && reloaded.Tabs[0].Items.Single().Text == "real Todo body",
        "authoritative tabs did not remain stable after an actual save/reload");
    using var saved = JsonDocument.Parse(File.ReadAllText(store.FilePath));
    var activeMirror = saved.RootElement.GetProperty("papers")[0];
    Assert(activeMirror.GetProperty("activeTabId").GetString() == "real-note" &&
           activeMirror.GetProperty("title").GetString() == "真正笔记" &&
           activeMirror.GetProperty("content").GetString() == "real Markdown body" &&
           activeMirror.GetProperty("type").GetString() == PaperTypes.Note,
        "saved old active mirror no longer reflects the authoritative active tab");
}

static void PaperBackgroundPreferencesAreCoreSettings()
{
    using var scope = new TempDirectory();
    var store = NewStore(scope.Path, DurableAtomicFileWriter.Shared);
    store.SaveJsonSync("""{"papers":[]}""", version: 1);
    var state = store.Load();
    Assert(state.PaperBackgroundBlendWithTheme && !state.PaperBackgroundStretch &&
           state.PaperBackgroundLayout == PaperBackgroundLayouts.Center,
        "a workspace without background preferences should use the defaults");

    state.PaperBackgroundBlendWithTheme = false;
    state.PaperBackgroundStretch = true;
    state.PaperBackgroundLayout = PaperBackgroundLayouts.BottomRight;
    store.SaveJsonSync(store.SerializeState(state), version: 2);

    using var destination = new TempDirectory();
    var copiedStore = NewStore(destination.Path, DurableAtomicFileWriter.Shared);
    File.Copy(store.FilePath, copiedStore.FilePath);
    var loaded = copiedStore.Load();
    Assert(!loaded.PaperBackgroundBlendWithTheme && loaded.PaperBackgroundStretch &&
           loaded.PaperBackgroundLayout == PaperBackgroundLayouts.BottomRight,
        "the background preferences should travel inside data.json");

    copiedStore.SaveJsonSync("""{"papers":[],"paperBackgroundLayout":"unknown"}""", version: 3);
    Assert(copiedStore.Load().PaperBackgroundLayout == PaperBackgroundLayouts.Center,
        "an unknown saved background position should fall back to center");
}

static void PrimarySaveFaultsKeepALoadableGeneration()
{
    var stages = new[]
    {
        DurableAtomicWriteStage.BeforeTempOpen,
        DurableAtomicWriteStage.AfterTempWrite,
        DurableAtomicWriteStage.AfterFlush,
        DurableAtomicWriteStage.BeforeReplace
    };

    foreach (var stage in stages)
    {
        using var scope = new TempDirectory();
        var seed = NewStore(scope.Path, DurableAtomicFileWriter.Shared);
        seed.SaveJsonSync(seed.SerializeState(NewState("light")), version: 1);
        Assert(seed.TryRefreshBackupFromPrimary(), $"seed backup failed for {stage}");

        var failingWriter = new DurableAtomicFileWriter((current, _) =>
        {
            if (current == stage)
            {
                throw new IOException($"Injected failure at {stage}");
            }
        });
        var store = NewStore(scope.Path, failingWriter);
        var nextJson = store.SerializeState(NewState("dark"));

        AssertThrows<IOException>(
            () => store.SaveJsonSync(nextJson, version: 2),
            $"save should fail at {stage}");

        var recovered = NewStore(scope.Path, DurableAtomicFileWriter.Shared).Load();
        Assert(recovered.Theme == "light", $"old generation was not recoverable after {stage}");
    }
}

static void BackupRefreshFaultKeepsOldBackup()
{
    using var scope = new TempDirectory();
    var seed = NewStore(scope.Path, DurableAtomicFileWriter.Shared);
    seed.SaveJsonSync(seed.SerializeState(NewState("light")), version: 1);
    Assert(seed.TryRefreshBackupFromPrimary(), "initial backup refresh failed");
    seed.SaveJsonSync(seed.SerializeState(NewState("dark")), version: 2);

    var failingWriter = new DurableAtomicFileWriter((stage, target) =>
    {
        if (stage == DurableAtomicWriteStage.BeforeReplace &&
            target.EndsWith("data.backup.json", StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException("Injected backup replace failure");
        }
    });

    var store = NewStore(scope.Path, failingWriter);
    Assert(!store.TryRefreshBackupFromPrimary(), "failed backup refresh unexpectedly succeeded");
    Assert(ReadTheme(store.BackupPath) == "light", "old backup was overwritten on failed refresh");
}

static void CorruptPrimaryNeverRefreshesBackup()
{
    using var scope = new TempDirectory();
    var store = NewStore(scope.Path, DurableAtomicFileWriter.Shared);
    store.SaveJsonSync(store.SerializeState(NewState("light")), version: 1);
    Assert(store.TryRefreshBackupFromPrimary(), "initial backup refresh failed");

    File.WriteAllBytes(store.FilePath, Enumerable.Repeat((byte)0, 4096).ToArray());
    Assert(!store.TryRefreshBackupFromPrimary(), "corrupt primary was accepted for backup refresh");
    Assert(ReadTheme(store.BackupPath) == "light", "healthy backup changed after corrupt primary");

    // Keep all supported BOMs readable, but reject a bad text byte even inside a JSON string.
    const string healthy = """{"theme":"dark","papers":[{"id":"note","content":"原文"}]}""";
    foreach (var encoding in new[] { Encoding.UTF8, Encoding.Unicode, Encoding.BigEndianUnicode,
                 Encoding.UTF32, new UTF32Encoding(bigEndian: true, byteOrderMark: true) })
    {
        File.WriteAllBytes(store.FilePath, [.. encoding.GetPreamble(), .. encoding.GetBytes(healthy)]);
        Assert(store.Load().Papers.Single().Content == "原文", "cannot read " + encoding.WebName);
    }
    var damaged = Encoding.UTF8.GetBytes(healthy);
    damaged[Array.IndexOf(damaged, (byte)0xe5)] = 0xff;
    File.WriteAllBytes(store.FilePath, damaged);
    Assert(!store.TryRefreshBackupFromPrimary() && store.Load().Theme == "light" &&
        store.NeedsStartupRecoverySave, "malformed text displaced the healthy backup");
}

static void OlderSaveVersionCannotOverwriteNewer()
{
    using var scope = new TempDirectory();
    var store = NewStore(scope.Path, DurableAtomicFileWriter.Shared);
    store.SaveJsonSync(store.SerializeState(NewState("dark")), version: 2);
    store.SaveJsonSync(store.SerializeState(NewState("light")), version: 1);

    Assert(NewStore(scope.Path, DurableAtomicFileWriter.Shared).Load().Theme == "dark",
        "older save version overwrote the newer state");
}

static void BackupRecoveryIsPreservedUntilNormalSave()
{
    using var scope = new TempDirectory();
    var seed = NewStore(scope.Path, DurableAtomicFileWriter.Shared);
    const string legacyJson = """{"theme":"light","papers":[{"id":"legacy-note","type":"note","content":"\u4e2d\u6587\n\"<&>\""}]}""";
    const string content = "中文\n\"<&>\"";
    seed.SaveJsonSync(legacyJson, version: 1);
    Assert(seed.TryRefreshBackupFromPrimary(), "initial backup refresh failed");

    File.WriteAllText(seed.FilePath, "not-json");
    var recoveredStore = NewStore(scope.Path, DurableAtomicFileWriter.Shared);
    var recovered = recoveredStore.Load();
    Assert(recovered.Theme == "light" && recovered.Papers.Single().Content == content,
        "escaped note text did not survive backup recovery");
    Assert(!recoveredStore.TryRefreshBackupFromPrimary(),
        "backup used for recovery was allowed to refresh immediately");
    Assert(ReadTheme(recoveredStore.BackupPath) == "light", "recovery backup was changed");

    recoveredStore.SaveJsonSync(recoveredStore.SerializeState(recovered), version: 2);
    Assert(File.ReadAllText(seed.FilePath).Contains("中文", StringComparison.Ordinal) &&
        NewStore(scope.Path, DurableAtomicFileWriter.Shared).Load().Papers.Single().Content == content,
        "the next save did not round-trip readable Chinese and JSON delimiters");
}

static void DisabledCapsuleModeKeepsQueueLayoutMemory()
{
    using var scope = new TempDirectory();
    var state = NewState("light");
    state.UseCapsuleMode = false;
    state.UseDeepCapsuleMode = true;
    state.UseCapsuleCollapseAll = true;
    state.UseCapsuleFreeQueues = true;
    state.CapsuleCollapseAllActiveQueues["DISPLAY1|left"] = true;
    state.DeepCapsuleQueueStartTopMargins["DISPLAY1|left"] = 37.5;

    var store = NewStore(scope.Path, DurableAtomicFileWriter.Shared);
    store.SaveJsonSync(store.SerializeState(state), version: 1);
    var loaded = NewStore(scope.Path, DurableAtomicFileWriter.Shared).Load();

    Assert(loaded.DeepCapsuleQueueStartTopMargins.TryGetValue("DISPLAY1|left", out var margin) &&
           Math.Abs(margin - 37.5) < 0.001,
        "disabled capsule mode discarded remembered queue layout");
    Assert(!loaded.UseCapsuleMode && loaded.UseDeepCapsuleMode &&
           loaded.UseCapsuleCollapseAll && loaded.UseCapsuleFreeQueues &&
           loaded.CapsuleCollapseAllActiveQueues.GetValueOrDefault("DISPLAY1|left"),
        "loading a disabled parent discarded selected edge/master/free modes or folded groups");
}

static void PluginDataUsesOneNormalFile()
{
    using var scope = new TempDirectory();
    var path = Path.Combine(scope.Path, "data", "sample.plugin.json");
    using (var store = new PaperBodyPluginDataStore(scope.Path))
    {
        Assert(!store.TryReadPaperState("sample.plugin", "p", out _), "missing file is a new plugin");
        store.SavePaperState("sample.plugin", "p", 1, "{\"value\":7}");
    }
    using var loaded = new PaperBodyPluginDataStore(scope.Path);
    Assert(loaded.TryReadPaperState("sample.plugin", "p", out var state), "normal file was not persisted");
    using var json = JsonDocument.Parse(state.Json);
    Assert(json.RootElement.GetProperty("value").GetInt32() == 7, "saved state did not roundtrip");
    Assert(Directory.GetFiles(Path.GetDirectoryName(path)!).Single() == path, "created an alternate state file");
}

static void UnreadablePluginDataDoesNotBecomeEmpty()
{
    using var scope = new TempDirectory();
    var path = Path.Combine(scope.Path, "data", "sample.plugin.json");
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    const string original = "{broken plugin data";
    File.WriteAllText(path, original);
    using (var store = new PaperBodyPluginDataStore(scope.Path))
    {
        AssertThrows<JsonException>(() => store.ReadPaperState("sample.plugin", "p"), "unreadable data was hidden");
        AssertThrows<JsonException>(() => store.SavePaperState("sample.plugin", "p", 1, "{}"), "write accepted an unreadable document");
    }
    Assert(File.ReadAllText(path) == original, "failed read replaced original data");
    Assert(Directory.GetFiles(Path.GetDirectoryName(path)!).Length == 1, "failed read created a recovery file");
}

static void PluginDataNonFilePathIsNotTreatedAsMissing()
{
    using var scope = new TempDirectory();
    var path = Path.Combine(scope.Path, "data", "sample.plugin.json");
    Directory.CreateDirectory(path);
    using var store = new PaperBodyPluginDataStore(scope.Path);
    try
    {
        _ = store.ReadPaperState("sample.plugin", "p");
        throw new InvalidOperationException(
            "A non-file plugin data path was treated as a missing file.");
    }
    catch (UnauthorizedAccessException)
    {
    }
    catch (IOException)
    {
    }
    Assert(Directory.Exists(path),
        "Plugin data read failure replaced the existing path.");
}

static void PluginSystemShutdownSkipsFinalFlush()
{
    using var scope = new TempDirectory();
    var writer = new RecordingWriter();
    var store = new PaperBodyPluginDataStore(scope.Path, writer);
    store.SavePaperState("sample.plugin", "paper-1", 1, "{\"value\":1}");
    store.SuppressFinalFlushOnDispose();
    store.Dispose();

    Assert(writer.WriteCount == 0, "system-shutdown disposal started a plugin final write");
}

static void PluginNormalDisposeStillFinalFlushes()
{
    using var scope = new TempDirectory();
    var writer = new RecordingWriter();
    var store = new PaperBodyPluginDataStore(scope.Path, writer);
    store.SavePaperState("sample.plugin", "paper-1", 1, "{\"value\":1}");
    store.Dispose();

    Assert(writer.WriteCount == 1, "normal plugin disposal did not flush dirty state exactly once");
}

static void PluginSaveFailureRetryIsBounded()
{
    using var scope = new TempDirectory();
    var writer = new FailingRecordingWriter(failuresRemaining: 2);
    using var store = new PaperBodyPluginDataStore(
        scope.Path,
        writer,
        saveDebounceMilliseconds: 10,
        forceSaveMilliseconds: 30);

    store.SavePaperState("sample.plugin", "paper-1", 1, "{\"value\":1}");
    Assert(
        SpinWait.SpinUntil(() => writer.WriteCount >= 2, 1_000),
        "plugin save did not perform its one delayed retry after the first failure");
    Thread.Sleep(120);
    Assert(writer.WriteCount == 2,
        $"plugin save kept retrying after the bounded second failure: {writer.WriteCount} writes");

    store.SavePaperState("sample.plugin", "paper-1", 1, "{\"value\":2}");
    Assert(
        SpinWait.SpinUntil(() => writer.WriteCount >= 3, 1_000),
        "a real plugin-state mutation did not reset the save retry budget");
    Thread.Sleep(80);
    Assert(writer.WriteCount == 3,
        $"successful post-mutation save scheduled unexpected extra retries: {writer.WriteCount} writes");
}

static void TempValidatorFailureKeepsOldTarget()
{
    using var scope = new TempDirectory();
    var target = Path.Combine(scope.Path, "state.json");
    File.WriteAllText(target, "old");

    var writer = new DurableAtomicFileWriter();
    AssertThrows<InvalidDataException>(
        () => writer.Write(target, "new"u8.ToArray(), _ => false),
        "validator failure should reject the temp file");

    Assert(File.ReadAllText(target) == "old", "validator failure replaced the old target");
}

static void FlushFailureKeepsOldTarget()
{
    using var scope = new TempDirectory();
    var target = Path.Combine(scope.Path, "state.json");
    File.WriteAllText(target, "old");

    var operations = new ScriptedFileOperations
    {
        FailFlush = true
    };
    var writer = new DurableAtomicFileWriter(fileOperations: operations);

    AssertThrows<IOException>(
        () => writer.Write(target, "new"u8.ToArray()),
        "flush failure should abort the durable write");
    Assert(File.ReadAllText(target) == "old", "flush failure replaced the old target");
    Assert(operations.ReplaceCalls == 0, "replace ran after flush failure");
}

static void ReplaceRetriesTransientSharingFailures()
{
    using var scope = new TempDirectory();
    var target = Path.Combine(scope.Path, "state.json");
    File.WriteAllText(target, "old");

    var operations = new ScriptedFileOperations
    {
        ReplaceFailuresRemaining = 2
    };
    var writer = new DurableAtomicFileWriter(fileOperations: operations);
    var guardedChecks = 0;
    writer.Write(target, "new"u8.ToArray(), beforeReplace: () =>
    {
        if (Monitor.IsEntered(DurableAtomicFileWriter.SnapshotReadReplaceGate)) guardedChecks++;
    });
    Assert(guardedChecks == operations.ReplaceCalls, "a replacement was not revalidated inside the snapshot gate");

    Assert(File.ReadAllText(target) == "new", "transient replace failures did not eventually commit");
    Assert(operations.ReplaceCalls == 3, $"expected 3 replace attempts, got {operations.ReplaceCalls}");
    Assert(operations.DelayCalls == 2, $"expected 2 retry delays, got {operations.DelayCalls}");
}

static StateStore NewStore(string directory, IDurableAtomicFileWriter writer) =>
    new(directory, writer);

static AppState NewState(string theme) => new()
{
    Theme = theme,
    Papers = []
};

static string ReadTheme(string path)
{
    using var document = JsonDocument.Parse(File.ReadAllText(path));
    return document.RootElement.GetProperty("theme").GetString()
        ?? throw new InvalidDataException($"Missing theme in {path}");
}

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

static void AssertThrows<TException>(Action action, string message)
    where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        return;
    }

    throw new InvalidOperationException(message);
}

internal sealed class FailingRecordingWriter : IDurableAtomicFileWriter
{
    private readonly object _gate = new();
    private int _failuresRemaining;
    private int _writeCount;

    public FailingRecordingWriter(int failuresRemaining)
    {
        _failuresRemaining = failuresRemaining;
    }

    public int WriteCount
    {
        get
        {
            lock (_gate)
            {
                return _writeCount;
            }
        }
    }

    public void Write(
        string targetPath,
        byte[] bytes,
        Func<string, bool>? validateTemp = null, Action? beforeReplace = null)
    {
        lock (_gate)
        {
            _writeCount++;
            if (_failuresRemaining > 0)
            {
                _failuresRemaining--;
                throw new IOException("Injected plugin data save failure.");
            }
        }
    }
}

internal sealed class RecordingWriter : IDurableAtomicFileWriter
{
    public int WriteCount { get; private set; }

    public void Write(
        string targetPath,
        byte[] bytes,
        Func<string, bool>? validateTemp = null, Action? beforeReplace = null)
    {
        WriteCount++;
    }
}

internal sealed class ScriptedFileOperations : IDurableAtomicFileOperations
{
    public bool FailFlush { get; init; }
    public int ReplaceFailuresRemaining { get; set; }
    public int ReplaceCalls { get; private set; }
    public int DelayCalls { get; private set; }

    public void FlushToDisk(FileStream stream)
    {
        if (FailFlush)
        {
            throw new IOException("Injected Flush(true) failure.");
        }

        stream.Flush(flushToDisk: true);
    }

    public void Replace(string tempPath, string targetPath)
    {
        ReplaceCalls++;
        if (ReplaceFailuresRemaining > 0)
        {
            ReplaceFailuresRemaining--;
            throw new IOException("Injected transient sharing violation.");
        }

        File.Move(tempPath, targetPath, overwrite: true);
    }

    public void Delay(TimeSpan delay)
    {
        DelayCalls++;
    }

    public void Delete(string path)
    {
        File.Delete(path);
    }
}

internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "PaperTodo.PersistenceChecks",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch
        {
        }
    }
}
