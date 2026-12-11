# 标签页边界 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 多标签页时给每个未选中标签加浅色细边框和少量间距，使点击目标清楚可辨。

**Architecture:** 只改 `PaperWindow.Tabs.cs` 中动态生成的标签按钮外观，以及 `BuildIconButtonStyle` 的模板绑定，让按钮支持边框；不新增控件层级、不复制 title edit surface、不改 tab 数据与激活逻辑。主题切换由 `DynamicResource` 引用自动刷新。

**Tech Stack:** C# / WPF (`Button`, `ControlTemplate`, `TemplateBinding`, `DynamicResource`)，LifecycleChecks 真实窗口检查。

**Spec:** 用户确认的方案 A（2026-12-11 brainstorming）：未选中标签加浅色细边框和少量间距，选中态保持现状。

## Global Constraints

- 标签按钮仍只由 `RefreshTabStrip()` 生成；选中页继续把 `_titleEditLayer` 作为内容，不为它创建第二套文本 surface（D-019）。
- 不把 `_addTabButton` 或其它图标按钮改出可见边框：修改模板绑定时保持默认 `BorderThickness=0`。
- `Focusable=true`、`IsTabStop=true`、点击激活、标题编辑进入/取消等交互不变；`paper-tabs` 用例已检查的行为不得回退。
- 边框颜色用现有可刷新资源键，不写死颜色值；主题变化时动态控件必须刷新（AGENTS.md「待办、笔记、主题与资源」）。
- 用户可见文案不变；若新增资源名必须同步中文、英文、日文、韩文四份 `Strings*.resx`。

## Review Focus

- 只有一个标签时仍是普通标题编辑区，没有多余边框或 Tab 按钮。
- 选中标签保持现有底色和标题编辑能力，边框不与底色冲突。
- 标签溢出横向滚动时，间距增大后仍能滚动到最后一个标签。
- 切换主题、皮肤、高对比度后，未选中标签边框跟随主题，不残留旧颜色。
- 点击每个标签只激活对应页，不触发标题编辑或误触 `+` 按钮。

---

### Task 1: 让图标按钮模板支持边框绑定

**Files:**
- Modify: `src/PaperWindow.cs:537-565`（`BuildIconButtonStyle` 的 Border factory）

**Interfaces:**
- Consumes: 现有 `BuildIconButtonStyle()` 的模板结构。
- Produces: 模板中的 `Border` 通过 `TemplateBinding` 绑定 `Control.BorderBrushProperty` 与 `Control.BorderThicknessProperty`；style 默认值仍为 `BorderThickness=0`、无边框。

- [ ] **Step 1: 在 Border factory 加两个 TemplateBinding**

在 `src/PaperWindow.cs` 的 `BuildIconButtonStyle()` 中，`border.SetValue(Border.BackgroundProperty, ...)` 附近增加：

```csharp
border.SetValue(Border.BorderBrushProperty,
    new TemplateBindingExtension(Control.BorderBrushProperty));
border.SetValue(Border.BorderThicknessProperty,
    new TemplateBindingExtension(Control.BorderThicknessProperty));
```

- [ ] **Step 2: 编译确认模板改动不影响其它图标按钮**

Run: `dotnet build PaperTodo.csproj -c Release`
Expected: 0 错误；普通图标按钮因 style 默认 `BorderThickness=0` 外观不变。

---

### Task 2: 给未选中标签加边框与间距

**Files:**
- Modify: `src/PaperWindow.Tabs.cs:63-76`（`RefreshTabStrip` 中 header 初始化）

**Interfaces:**
- Consumes: Task 1 的模板绑定；`TitleBarDividerBrushKey`（`src/PaperWindow.cs:1628`，主题刷新时更新）。
- Produces: 未选中标签 `BorderThickness=1`、`BorderBrush` 引用 `TitleBarDividerBrushKey`、`Margin.Right=4`；选中标签维持 `Background=HoverBrush` 且无可见边框。

- [ ] **Step 1: 在真实标签页用例中写失败断言**

在 `tests/PaperTodo.LifecycleChecks/PaperTabChecks.cs` 中增加 helper `Header(window, paper, tabId)` 已返回的按钮检查（该文件已有此 helper），在多标签建立后加入：

```csharp
var headers = paper.Tabs.Select(tab => Header(window, paper, tab.Id)).ToList();
Require(headers.All(header => header.BorderThickness.Left > 0),
    "unselected and selected tab headers must expose a visible border thickness");
Require(headers.Where(header => !ReferenceEquals(header.Content, Field(window, "_titleEditLayer")))
        .All(header => header.BorderBrush is not null),
    "unselected tab headers must have a theme border brush");
Require(headers.Skip(1).All(header => header.Margin.Right >= 4),
    "tab headers need visible spacing between clickable targets");
```

- [ ] **Step 2: 运行 paper-tabs 用例确认失败**

Run: `dotnet run --project tests/PaperTodo.LifecycleChecks/PaperTodo.LifecycleChecks.csproj -c Release -- --case paper-tabs`
Expected: FAIL，提示标签没有可见边框或间距。

- [ ] **Step 3: 修改 header 初始化**

在 `src/PaperWindow.Tabs.cs` 创建 `Button header` 时加入：

```csharp
BorderThickness = new Thickness(1),
Margin = new Thickness(0, 0, 4, 0),
```

并在 `if (!selected)` 分支（即 `header.Content` 为 `TextBlock` 时）设置：

```csharp
header.SetResourceReference(Border.BorderBrushProperty, "TitleBarDividerBrushKey");
```

选中分支不设置可见边框颜色（或设为 `Brushes.Transparent`），保持当前底色和标题编辑体验。

- [ ] **Step 4: 运行 paper-tabs 用例确认通过**

Run: `dotnet run --project tests/PaperTodo.LifecycleChecks/PaperTodo.LifecycleChecks.csproj -c Release -- --case paper-tabs`
Expected: PASS，且原有的标题编辑、切换、溢出滚动断言仍通过。

- [ ] **Step 5: 补单页与主题刷新边界检查**

在同一用例初期（只有一个标签时）断言 `_titleEditLayer` 直接挂在 `_topBarTitleHost.Child`，没有标签按钮；测试结束前触发主题刷新路径（调用现有内部刷新方法或切换 `ColorScheme` 后重绘），再次断言未选中标签 `BorderBrush` 非空且不是旧对象引用。

- [ ] **Step 6: 提交**

```bash
git add src/PaperWindow.cs src/PaperWindow.Tabs.cs tests/PaperTodo.LifecycleChecks/PaperTabChecks.cs
git commit -m "feat: make paper tab boundaries visible"
```
