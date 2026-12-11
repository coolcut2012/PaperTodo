# 托盘双击只显示一张纸 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 双击托盘图标时只显示/激活一张默认纸片，替代当前显示所有纸片并弹出多个胶囊气泡的行为。

**Architecture:** 托盘事件层只决定“目标纸片”，真正显示仍走 `ShowPaper` / `BringPaperToFront` 与现有胶囊排布；不在托盘层复制预览状态机、不改 `EdgeCapsulePresenter` 或 preview owner。默认纸片按项目既有规则选择：第一个 Todo 纸，否则第一张纸（与 `ApplyDefaultCapsuleLayoutMigration` 一致）。

**Tech Stack:** C# / WPF / Hardcodet `TaskbarIcon` 双击事件，LifecycleChecks 真实窗口与可见性检查。

**Spec:** 用户确认（2026-12-11）：双击的是系统托盘图标；只弹出一个气泡；显示被点击的那张或默认那张纸。托盘图标没有“被点击的纸片”语义，因此选择默认纸片。

## Global Constraints

- 托盘技术路线不变：继续用 vendored `wpf-notifyicon` 的 `TaskbarIcon.IconSource`，不改回 `System.Drawing.Icon`，不做手动 popup、预热菜单或全局鼠标轮询（D-017、AGENTS.md「单实例与托盘」）。
- 双击处理仍在 `src/AppController.Tray.cs`，退出中 `IsExiting` 早退、`Dispatcher.Invoke` 与 `RefreshTopmostForForegroundWindow` 保留。
- 只调用单纸片 present/show 入口；禁止直接在托盘层修改 `AppState` 后自行保存或重排 Edge Capsule；`ShowPaper` 之后仍由 controller 统一 `ArrangeDeepCapsules` / `RefreshTrayMenu` / `MarkDirty`。
- 不改 `EdgeCapsulePreviewSession` owner 规则；不新增第二份 per-paper presenter 或 preview 状态；不改窗口形态 / DComp surface 的 visual authority。
- 若没有纸片，双击托盘不创建默认纸片（与 `exit` 命令同质边界）；若目标纸已可见，只激活/前置，不重复显示其他纸。
- 托盘菜单右键行为、单击行为、单实例行为不变；`ShowAllPapers()` 仍作为菜单「显示全部」和快捷键入口保留。

## Review Focus

- 全部纸片隐藏时双击托盘只出现一张纸/一个胶囊，不出现多个气泡。
- 默认纸片已可见时双击只前置/激活它，不把其他纸片带出来。
- 已有多个纸片可见时双击托盘不再把所有纸片都显示出来；其余纸片保持当前可见状态。
- 空工作区、只有 Note 纸、只有隐藏的 Todo 纸时选择目标是否确定且不新建纸片。
- 退出中、系统关机、窗口最小化/胶囊收起状态下双击不会调用保存或产生无效 visual authority。

---

### Task 1: 默认纸片选择逻辑

**Files:**
- Modify: `src/AppController.cs:1950-1960`（`ShowAllPapers` 附近）

**Interfaces:**
- Consumes: `State.Papers`、`PaperTypes.Todo`（`src/Models.cs`）。
- Produces: `public PaperData? GetDefaultPaperForTrayDoubleClick()`；返回第一个 Todo 纸，否则第一张纸，空工作区返回 `null`。

- [ ] **Step 1: 写失败断言**

在 `tests/PaperTodo.LifecycleChecks/TrayDoubleClickChecks.cs`（新建）中构造三条状态断言：

```csharp
Require(controller.GetDefaultPaperForTrayDoubleClick() is null,
    "empty workspace has no default paper");
// 加入一张 Note 后
Require(ReferenceEquals(controller.GetDefaultPaperForTrayDoubleClick(), note),
    "first paper is the fallback default");
// 再加入一张 Todo 后
Require(ReferenceEquals(controller.GetDefaultPaperForTrayDoubleClick(), todo),
    "Todo paper wins as the default");
```

按现有 `LifecycleChecks` 注册方式新增 `tray-double-click` case；在 `Program.cs` 的 `Cases` 与 `Prepare`/执行分支登记。

- [ ] **Step 2: 运行用例确认失败**

Run: `dotnet run --project tests/PaperTodo.LifecycleChecks/PaperTodo.LifecycleChecks.csproj -c Release -- --case tray-double-click`
Expected: FAIL，方法不存在。

- [ ] **Step 3: 实现默认纸片选择**

在 `src/AppController.cs` 的 `ShowAllPapers()` 附近加入：

```csharp
public PaperData? GetDefaultPaperForTrayDoubleClick() =>
    State.Papers.FirstOrDefault(paper => paper.Type == PaperTypes.Todo) ??
    State.Papers.FirstOrDefault();
```

- [ ] **Step 4: 运行用例确认通过**

Run: `dotnet run --project tests/PaperTodo.LifecycleChecks/PaperTodo.LifecycleChecks.csproj -c Release -- --case tray-double-click`
Expected: 该阶段仅默认纸片断言 PASS。

---

### Task 2: 托盘双击改走单纸显示

**Files:**
- Modify: `src/AppController.Tray.cs:50-62`
- Test: `tests/PaperTodo.LifecycleChecks/TrayDoubleClickChecks.cs`

**Interfaces:**
- Consumes: Task 1 的 `GetDefaultPaperForTrayDoubleClick()`；`ShowPaper(PaperData, bool)`（`src/AppController.cs:1313`）；`BringPaperToFront(PaperData)`（`:1510`）。
- Produces: 托盘双击只显示默认纸片；`ShowAllPapers()` 不再由托盘双击调用。

- [ ] **Step 1: 写失败断言**

在 `TrayDoubleClickChecks` 中构造三张隐藏纸片（Todo + Note），触发托盘双击对应 handler（通过反射找到 `TaskbarIcon` 的 `TrayMouseDoubleClick` 事件处理器或直接调用 controller 上新增的公开方法 `ShowDefaultPaperForTrayDoubleClick()`，二者选一并在用例中固定），断言：

```csharp
Require(State.Papers.Count(p => p.IsVisible) == 1,
    "tray double click shows exactly one paper");
Require(ReferenceEquals(State.Papers.Single(p => p.IsVisible), todo),
    "tray double click shows the default Todo paper");
```

再加入目标纸已可见的断言：调用两次后 `IsVisible` 仍只有一张；空工作区调用后仍为 0 张且不创建纸片。

- [ ] **Step 2: 运行用例确认失败**

Run: `dotnet run --project tests/PaperTodo.LifecycleChecks/PaperTodo.LifecycleChecks.csproj -c Release -- --case tray-double-click`
Expected: FAIL，隐藏纸片数量不是 1 或目标不是默认纸。

- [ ] **Step 3: 实现单纸显示入口**

在 `src/AppController.cs` 的 `ShowAllPapers()` 附近加入 `public void ShowDefaultPaperForTrayDoubleClick()`：

1. `IsExiting` 时返回。
2. `GetDefaultPaperForTrayDoubleClick()` 为 `null` 时返回。
3. 调用 `ShowPaper(target, activate: true)`。
4. 若目标已有可见窗口，调用 `BringPaperToFront(target)`。
5. 调用 `ArrangeDeepCapsules(animate: State.EnableAnimations)`、`RefreshTrayMenu()`、`MarkDirty()`；不调用 `ShowPapersBatch`。

保留 `ShowAllPapers()` 本身给托盘菜单「显示全部」和其它入口。

- [ ] **Step 4: 修改托盘双击 handler**

在 `src/AppController.Tray.cs:50-62` 的 `TrayMouseDoubleClick` 中，把 `ShowAllPapers()` 替换为 `ShowDefaultPaperForTrayDoubleClick()`；其余 `IsExiting` 判断、`Dispatcher.Invoke`、`RefreshTopmostForForegroundWindow` 不动。

- [ ] **Step 5: 运行用例确认通过**

Run: `dotnet run --project tests/PaperTodo.LifecycleChecks/PaperTodo.LifecycleChecks.csproj -c Release -- --case tray-double-click`
Expected: PASS，且默认纸片、重复双击、空工作区断言全部通过。

- [ ] **Step 6: 检查 Edge 回归边界**

Run: `dotnet run --project tests/PaperTodo.LifecycleChecks/PaperTodo.LifecycleChecks.csproj -c Release -- --case default-capsules`
Expected: PASS，默认胶囊布局不受影响。

---

### Task 3: 文档与提交

**Files:**
- Modify: `CHANGELOG.md`、`CHANGELOG.zh.md`
- Modify: `doc/USER_GUIDE.md:92`、`doc/USER_GUIDE.en.md`（托盘说明）

**Interfaces:**
- Consumes: Task 2 最终行为。

- [ ] **Step 1: 更新用户可见文档**

把中文用户指南“双击托盘图标即可召回”改为“双击托盘图标只召回默认待办纸（无待办则为第一张纸），其余纸片从托盘菜单单独显示”；英文同步。`CHANGELOG.md` / `CHANGELOG.zh.md` 的 `Unreleased` 记录行为变化。

- [ ] **Step 2: 构建并提交**

Run: `dotnet build PaperTodo.csproj -c Release`
Expected: 0 错误、0 警告。

```bash
git add src/AppController.cs src/AppController.Tray.cs tests/PaperTodo.LifecycleChecks CHANGELOG.md CHANGELOG.zh.md doc/USER_GUIDE.md doc/USER_GUIDE.en.md
git commit -m "fix: tray double click shows one default paper"
```
