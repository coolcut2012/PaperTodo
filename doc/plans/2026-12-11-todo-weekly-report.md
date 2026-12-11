# 待办周报生成 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在一张待办纸内手动选择事项，把已选中项按“已完成 / 进行中”分成两段，生成可直接复制的中文周报文本。

**Architecture:** 新增一个纯文本格式化器，复用 `TodoClipboardFormatter` 的 Markdown 转义；UI 只在现有多选右键菜单增加一项，调用格式化器并写入剪贴板。不调用 AI、不新增数据字段、不创建周报纸片、不跨纸片汇总。

**Tech Stack:** C# / WPF 右键菜单、剪贴板、MarkdownSemanticChecks 与 LifecycleChecks 行为用例。

**Spec:** 用户确认（2026-12-11 brainstorming）：给领导看、体现产出、只放手动选中的事项、已完成和进行中分开列、可直接复制；当前不接 AI，后续再考虑。

## Global Constraints

- 只在单张纸的多选（`_selectedTodoItemIds.Count > 1`）右键菜单显示入口；不新增固定顶栏图标、不建中心式管理页。
- 选择语义与现有多选一致：只使用 `SelectedTodoItems()` 返回的项；不改变事项文本、完成状态、顺序、`Order`、撤销历史或自动保存时机。
- 输出不包含计划日期、象限、提醒、链接路径等字段；只输出事项文本，不把 Markdown 控制字符原样送进周报（`TodoClipboardFormatter` 的转义规则复用）。
- 复制入口沿用 `ClipboardHelper.TrySetText`，不引入第二套剪贴板写入。
- 文案必须新增到 `Resources/Strings.resx`、`Strings.en.resx`、`Strings.ja.resx`、`Strings.ko.resx` 四份文件；`ResourceTextVersion` 不参与运行时。
- 不调用任何第三方 `IPaperBodySession.Commit()`；不改持久化协议 `data.json`。
- `Unreleased` 更新需同时覆盖 `CHANGELOG.md` 与 `CHANGELOG.zh.md`。

## Review Focus

- 只选中已完成项、只选中进行中项、两类混合时分段是否仍正确，空段是否不输出。
- 事项文本含 `#`、`[x]`、换行、制表符时不会破坏周报结构。
- 选中项包含关联笔记/链接/提醒时不泄漏这些元数据。
- 复制失败（剪贴板占用）时不改变选择、不弹无关错误。
- 未选中任何项或只选中一项时不显示周报入口，且普通右键菜单不受影响。

---

### Task 1: 周报文本格式化器

**Files:**
- Create: `src/TodoWeeklyReportFormatter.cs`
- Modify: `tests/PaperTodo.MarkdownSemanticChecks/PaperTodo.MarkdownSemanticChecks.csproj:25`（编译链接）
- Test: `tests/PaperTodo.MarkdownSemanticChecks/CopyTranslationChecks.cs`

**Interfaces:**
- Consumes: `TodoClipboardFormatter.ToMarkdown(IEnumerable<(string Text, bool Done)>)`，见 `src/TodoClipboardFormatter.cs:9`。
- Produces: `internal static string TodoWeeklyReportFormatter.Build(IReadOnlyList<(string Text, bool Done)> items)`；空输入返回空字符串；已完成段标题使用 `Strings.Get("WeeklyReportCompletedSection")`，进行中段标题使用 `Strings.Get("WeeklyReportInProgressSection")`。

- [ ] **Step 1: 在 CopyTranslationChecks 写失败断言**

```csharp
var report = TodoWeeklyReportFormatter.Build([
    ("review PR", false),
    ("ship fix", true),
    ("write doc", false)
]);
var expected = Strings.Get("WeeklyReportCompletedSection") + Environment.NewLine +
    "- [x] ship fix" + Environment.NewLine + Environment.NewLine +
    Strings.Get("WeeklyReportInProgressSection") + Environment.NewLine +
    "- [ ] review PR" + Environment.NewLine +
    "- [ ] write doc";
Equal(expected, report, "weekly report groups selected items by completion");
Equal("", TodoWeeklyReportFormatter.Build([]), "empty selection produces empty report");
```

- [ ] **Step 2: 运行检查确认失败**

Run: `dotnet run --project tests/PaperTodo.MarkdownSemanticChecks/PaperTodo.MarkdownSemanticChecks.csproj -c Release`
Expected: FAIL，`TodoWeeklyReportFormatter` 不存在。

- [ ] **Step 3: 实现格式化器**

在 `src/TodoWeeklyReportFormatter.cs` 实现 `Build`：按 `Done` 分流为两组，保留输入顺序；每组先用 `TodoClipboardFormatter.ToMarkdown` 生成行，再拼“标题 + 换行 + 行”；组间用一个空行分隔；空组不输出标题；所有输入为空返回 `""`。使用 `Environment.NewLine`。

- [ ] **Step 4: 将新源文件链接进测试项目**

在 `tests/PaperTodo.MarkdownSemanticChecks/PaperTodo.MarkdownSemanticChecks.csproj` 的 `<ItemGroup>` 内添加：

```xml
<Compile Include="..\..\src\TodoWeeklyReportFormatter.cs" Link="TodoWeeklyReportFormatter.cs" />
```

- [ ] **Step 5: 运行检查确认通过**

Run: `dotnet run --project tests/PaperTodo.MarkdownSemanticChecks/PaperTodo.MarkdownSemanticChecks.csproj -c Release`
Expected: PASS，且原有 `TodoClipboardFormatter` 相关断言仍通过。

---

### Task 2: 四语文案与右键菜单入口

**Files:**
- Modify: `Resources/Strings.resx`、`Resources/Strings.en.resx`、`Resources/Strings.ja.resx`、`Resources/Strings.ko.resx`
- Modify: `src/PaperWindow.TodoLinksAndSelection.cs:778-805`（`TryPopulateTodoSelectionContextMenu`）

**Interfaces:**
- Consumes: Task 1 的 `TodoWeeklyReportFormatter.Build`；`SelectedTodoItems()`（同文件 `:676`）；`ClipboardHelper.TrySetText`。
- Produces: 多选右键菜单新增一项 `MenuGenerateWeeklyReport`，点击后复制周报文本。

- [ ] **Step 1: 在 LifecycleChecks 的 todo-context-menu 用例写失败断言**

在 `tests/PaperTodo.LifecycleChecks/TodoContextMenuChecks.cs` 中，找到多选菜单检查位置（已有 `MenuSelectedTodoCount` 相关断言处），增加：

```csharp
var reportItem = Item(opened, Strings.Get("MenuGenerateWeeklyReport"));
reportItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
var expectedReport = TodoWeeklyReportFormatter.Build(
    SelectedTodoTextsForFixture()); // 按当前选中顺序取 (Text, Done)
Require(Clipboard.GetText() == expectedReport,
    "weekly report menu copied the selected items grouped by completion");
```

并把 `TodoWeeklyReportFormatter.cs` 链接进 `tests/PaperTodo.LifecycleChecks/PaperTodo.LifecycleChecks.csproj`。

- [ ] **Step 2: 运行 todo-context-menu 用例确认失败**

Run: `dotnet run --project tests/PaperTodo.LifecycleChecks/PaperTodo.LifecycleChecks.csproj -c Release -- --case todo-context-menu`
Expected: FAIL，找不到 `MenuGenerateWeeklyReport` 菜单项。

- [ ] **Step 3: 新增四语文案**

在四份 `Strings*.resx` 中加入键：
- `MenuGenerateWeeklyReport`：中文“复制为周报” / EN “Copy as weekly report” / JA “週報としてコピー” / KO “주간 보고서로 복사”
- `WeeklyReportCompletedSection`：中文“已完成” / EN “Completed” / JA “完了” / KO “완료”
- `WeeklyReportInProgressSection`：中文“进行中” / EN “In progress” / JA “进行中” / KO “진행 중”

- [ ] **Step 4: 在菜单中加入入口**

在 `TryPopulateTodoSelectionContextMenu` 的 `MenuSelectedTodoCount` 标题之后、复制项之前插入：

```csharp
menu.Items.Add(MenuItem(
    Strings.Get("MenuGenerateWeeklyReport"),
    (_, _) => CopyWeeklyReport(SelectedTodoItems())));
```

在同文件新增私有方法 `CopyWeeklyReport(IReadOnlyList<PaperItem> items)`：调用 `TodoWeeklyReportFormatter.Build(items.Select(item => (item.Text, item.Done)).ToArray())`，再调用 `ClipboardHelper.TrySetText(report)`；空结果直接返回。

- [ ] **Step 5: 运行 todo-context-menu 用例确认通过**

Run: `dotnet run --project tests/PaperTodo.LifecycleChecks/PaperTodo.LifecycleChecks.csproj -c Release -- --case todo-context-menu`
Expected: PASS，且原有复制、完成、删除断言仍通过。

---

### Task 3: 文档与提交

**Files:**
- Modify: `CHANGELOG.md`、`CHANGELOG.zh.md`
- Modify: `doc/USER_GUIDE.md`、`doc/USER_GUIDE.en.md`（待办纸批量操作小节）

**Interfaces:**
- Consumes: Task 2 的最终菜单文案与行为。

- [ ] **Step 1: 更新用户可见文档**

在 `CHANGELOG.md` / `CHANGELOG.zh.md` 的 `Unreleased` 中增加周报条目，明确“单张纸内多选、已完成/进行中分段、纯文本复制、不接 AI”。在两份用户指南的待办批量操作段落补充入口：多选待办 → 右键 → 复制为周报。

- [ ] **Step 2: 构建并提交**

Run: `dotnet build PaperTodo.csproj -c Release`
Expected: 0 错误、0 警告。

```bash
git add src/TodoWeeklyReportFormatter.cs src/PaperWindow.TodoLinksAndSelection.cs Resources tests/PaperTodo.MarkdownSemanticChecks tests/PaperTodo.LifecycleChecks CHANGELOG.md CHANGELOG.zh.md doc/USER_GUIDE.md doc/USER_GUIDE.en.md
git commit -m "feat: copy selected todos as a weekly report"
```
