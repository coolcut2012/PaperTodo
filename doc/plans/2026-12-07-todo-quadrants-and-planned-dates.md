# 待办四象限、权重排序与右键日期插入实施计划

状态：产品行为已确认；本文只是实施计划，不代表现有条件或已实现能力。

日期入口以用户最新要求为准：**通过待办项右键菜单选择日期或星期插入**，不实现 `@` 手动文本解析。这里的“插入”是为该待办设置结构化计划日期，并在行内显示日期标记，不向 `PaperItem.Text` 拼接日期文字。

相关边界：[Architecture](../ARCHITECTURE.md)、[D-001 / D-002 / D-020 / D-021 / D-039](../DECISIONS.md) 及仓库根 `AGENTS.md`。

## 1. 最终用户行为

### 1.1 四象限

- 每条待办新增五种区分状态：未分类、重要且紧急、重要不紧急、紧急不重要、不重要不紧急。
- 已有待办及新待办默认为“未分类”，不能把旧数据静默解释为用户主动选择了第四象限。
- 在待办项右键菜单设置象限；已分类行显示紧凑的 2×2 状态图标，点击图标打开同一四象限选择面板。
- 提供“清除分类”。象限只由用户选择，不从正文、完成状态、计划日期或提醒推断。

| 象限 | 权重 |
| --- | ---: |
| 重要且紧急 | 3 |
| 重要不紧急 | 2 |
| 紧急不重要 | 1 |
| 不重要不紧急 | 0 |
| 未分类 | 0 |

权重是运行时派生值，不持久化。未分类与第四象限权重相同，但显示和外部合同仍保留“未明确分类”的区别。

### 1.2 每张纸独立的排序方式

- `PaperData` 新增默认关闭的 `AutoSortTodosByWeight`。关闭为现有手动排序，开启为权重排序；旧纸片及新纸片均默认关闭。
- 该开关属于一张纸，而不是单个标签页或全局设置。切换纸片内标签页继续遵循同一纸片的选择。
- 入口位于待办纸现有更多菜单，不增加固定顶栏图标或中心式管理页面。
- 权重模式下，显示顺序为：
  1. 若已启用“已完成待办自动置底”，未完成项先于已完成项；其他完成策略不变。
  2. 象限权重降序。
  3. 有计划日期的项先于无计划日期的项。
  4. `PlannedDate` 升序；周计划以该周周一参与比较。
  5. 原手动 `Order` 升序。
  6. 如出现异常的重复 `Order`，以 `Id` 的 ordinal 比较保证结果确定。
- 选择象限、选择计划日期或清除属性后，在命令提交时刷新显示顺序；普通正文输入不触发权重重排。
- 权重模式禁用拖拽排序，并给出“当前按权重排序”的说明。拖到其他象限不能隐式修改象限或计划日期。
- 权重排序只决定显示序列，不改写底层 `_paper.Items` 及 `PaperItem.Order`，不把重排写入撤销历史，不产生自动保存或外部 `Order` 变更事件。
- 切回手动模式后恢复此前手动排列。创建、删除、粘贴、完成策略和用户明确拖拽产生的正常顺序变化仍然保留。

### 1.3 右键插入日期或星期

待办项右键新增“插入日期”入口，展开时按本机当天动态生成菜单；沿用现有“待办提醒”的懒展开菜单模式：

- 今天、明天。
- “本周”子菜单：周一至周日，每项同时显示具体日期。
- “下周”子菜单：下周整周，以及下周一至周日，每项同时显示具体日期。
- “选择日期…”：打开 WPF 日历对话框，选择任意过去或未来的某一天；不需要填写时间，也不复用“必须晚于当前时刻”的提醒校验。
- 已设置计划日期时显示“清除日期”。

一周固定为周一至周日。“下周”不是永久相对表达式：选择时立即解析为具体周。例如本机日期为 2026-12-07 时：

- “下周整周”保存 2026-12-14，并标记按周计划，界面显示“下周 12/14–12/20”。
- “下周三”保存日计划 2026-12-16，界面显示“周三 12/16”。绝对日期放入可访问说明或普通操作提示，跨年标签不得省略到无法区分年份。

选中有效日期后，原待办正文保持逐字不变。日期标记可点击并打开相同日期菜单；无日期时不常驻额外新增按钮，入口仍在右键菜单。

### 1.4 周计划与提醒边界

- 日计划保存一个本地日历日期，不保存当天零点时间或 UTC 瞬间。
- 周计划保存该周周一及“按周”粒度；周日由周一加六天派生，不另保存易失配的结束日期。
- 下周及其他未来事项继续显示在原来待办纸中，不隐藏、不移到其他页面。
- 已过的计划日期不自动后移、不自动完成、不自动改紧急，也不使用“截止日/逾期”语义。界面可显示已过计划日，但不能伪装成实际截止时间。
- 完成或取消完成待办时保留象限和计划日期。提醒仍按现有规则清理或恢复，不因计划日期自动创建提醒。
- `ReminderAt` 继续独占通知时刻语义；不得把日历计划写入提醒调度器。

## 2. 数据与规则结构

采用加法字段，不新增第二套存储、全局 schema 版本或插件私有状态：

| 位置 | 字段 | 约定 |
| --- | --- | --- |
| `PaperItem` | `Quadrant` | `Unspecified=0` 及四个明确象限值；缺字段为未分类 |
| `PaperItem` | `PlannedDate: DateOnly?` | `null` 无计划；日计划为具体日，周计划为该周周一 |
| `PaperItem` | `PlannedByWeek` | 仅在 `PlannedDate` 存在时有意义；`false` 为日、`true` 为周 |
| `PaperData` | `AutoSortTodosByWeight` | `false` 为手动，`true` 为权重显示 |

`data.json` 保持当前 camelCase、未知字段跳过、Tabs 权威及旧激活页镜像规则。为默认字段按需省略 JSON；日期序列化为 ISO `yyyy-MM-dd`。不需要创建相对星期、相对周或派生权重字段。

### 第一步：核心模型、日期规则与稳定比较器

修改：

- `src/Models.cs`：加入上述字段和共享的核心象限枚举，注释写清未分类、日期粒度和纸级开关。
- `src/TodoRules.cs`：
  - `HasMeaningfulContent` / `HasNonTextContent` 纳入象限和计划，防止只设属性而正文为空的行被当占位符清掉。
  - `Clone` / `CopyValues` 纳入全部新字段。
  - 增加纯权重比较与显示排序规则；函数不修改传入列表或任何 `Order`。
  - `NormalizeOrders` 仍只连续编号，不在其中偷加权重排序。
- 新增按职责放置的纯日期规则（如 `TodoPlanningRules`）：计算本周一、下周范围、下一个菜单预设及计划有效性；不调用 WPF，不读取系统当前时间，将 `DateOnly today` 作为参数传入。

行为检查先扩展 `tests/PaperTodo.SettingsApiChecks/Program.cs` 中现有 `TodoMoveBehavior`，或同一项目的相邻 Todo 规则检查：

- 五种分类、无日期、同权重稳定次序及最终确定性。
- 有计划先于同权重无计划；周计划按周一比较。
- 完成置底启用/关闭两种组合。
- 输入列表与所有原始 `Order` 在显示排序后逐字不变。
- 周一、周六、周日、跨月与跨年周界；`2026-12-07` 的下周范围为 `2026-12-14` 至 `2026-12-20`。
- 无计划规范化后不残留“按周”标记；非法象限值不能取得高于重要且紧急的权重。

不要新建一个只复制现有行为的测试工程。

### 第二步：右键菜单、选择面板与行内标记

修改：

- `src/PaperWindow.Todo.cs` / `PaperWindow.Todo*.cs`：挂载新右键入口，并在项目已有行尾控件区加入仅在有值时出现的象限和日期标记。
- 新增 `src/PaperWindow.TodoPlanning.cs`：负责计划菜单、预设提交及日期标记，不把计划逻辑塞进 `PaperWindow.Reminders.cs`。
- 新增轻量 `TodoPlanDialog`：复用当前窗口、主题、动画和对话框模式；核心输入为 `System.Windows.Controls.Calendar`，不接受时分秒。
- 使用现有待办 mutation、重绘、历史快照和保存入口。GUI 不必另造并行命令栈，但不能直接在 transport 或控件回调里独自改状态并绕开公共规则。
- 使用 `UiLanguages.EffectiveCulture` 生成星期和日期标签；显式传入本次菜单打开的 `today`，整棵菜单共享同一天快照，避免跨午夜时不同菜单项参照不同日期。
- 保留已有窄纸片的文字换行与行高策略；新增标记不能遮住复选框、文本、关联入口、提醒铃铛或长文本折叠按钮。

扩展 `tests/PaperTodo.LifecycleChecks/TodoContextMenuChecks.cs`，沿用真实窗口及菜单操作：

- 右键可选择四个象限、清除分类、下周整周、下周某一天、日历任意日和清除计划。
- 星期菜单的文字包含对应的绝对日期；原 `Text` 未改变。
- 行尾标记与结构化字段一致；再次点击可修改。
- 设置属性后正文为空的待办仍保留；清除所有属性且正文为空时才恢复普通空行语义。
- 菜单在已完成但未自动清除的待办上仍可编辑象限与计划；提醒入口行为不受影响。
- 窄纸片中新增标记不吞掉其他已有操作入口。

### 第三步：把权重排序限制在显示与视觉导航层

修改 `src/PaperWindow.Todo.cs` 与所属更多菜单代码：

1. 保留一份现有按手动 `Order` 获取 **mutation 序列** 的入口，供创建、粘贴、删除、移动、完成策略、历史恢复及 `_paper.Items` 写回使用。
2. 新增按 `AutoSortTodosByWeight` 选择手动或权重结果的 **显示序列**，供完整纸片、胶囊/边缘预览的列表构建及需要遵循视觉次序的上/下键导航共用。先核对预览的实际取数入口，不允许它另写一套权重比较器。
3. 不把现有 `OrderedItems()` 全局替换成自动排序结果后让全部写入调用方沿用。特别核对 `AddItemAfter`、多行粘贴、批量多选、`NormalizeOrders` 及 `EndTodoMouseDrag`，禁止把显示数组重新编号后写回底层列表。
4. 权重模式禁用真正拖拽提交；仅修改象限、日期或纸片排序模式后刷新显示，不调用 `NormalizeOrders`。
5. 同一待办的创建与 Enter 插入仍保留确定的手动次序，使其成为可靠的同权重 tie-break；不要求它在手动模式和视觉模式中处于相同邻接位置。

在 `tests/PaperTodo.LifecycleChecks/TodoHistoryChecks.cs` 扩展真实窗口流程：

- 元数据修改可整体撤销/重做，包含日期粒度与清除操作。
- 自动显示遵守权重、日期、手动 tie-break 与完成置底的组合规则。
- 在权重模式新增、编辑、多行粘贴、勾选、删除后，手动模式仍恢复预期排列。
- 自动模式不能拖拽；切回手动后原拖拽及多选整组移动正常。
- 显示排序本身不增加待办历史记录、不标脏、不触发保存或 `Order` 插件事件。

### 第四步：持久化、三方合并与恢复

修改：

- `src/StateStore.cs`：加入默认值和规范化；无 `PlannedDate` 时清除无意义的 `PlannedByWeek`，象限与开关保持缺字段兼容。不得因旧数据缺字段重排其数组。
- `src/StateJsonMerge.cs` / `src/StateStore.Reload*.cs`：
  - `Quadrant` 和 `AutoSortTodosByWeight` 使用普通独立字段合并。
  - `PlannedDate` / `PlannedByWeek` 作为一个逻辑计划变更比较与应用，避免合并出“日期来自一侧、日/周粒度来自另一侧”的混合记录。
  - 数组继续表达用户手动次序；视图权重排序不得成为 `$order` 冲突或差异来源。
- 检查 `StateReloadModels` 原位 reconcile 保留新增字段，不因镜像/Tabs 序列化顺序覆盖权威值。

扩展：

- `tests/PaperTodo.PersistenceChecks/Program.cs`：
  - 旧单页数据缺全部新字段时可加载，保持原文和原数组顺序，初始化未分类、无计划和手动模式。
  - 新字段同时写入权威 Tab 及兼容镜像；Tabs 仍拥有唯一读取权威。
  - 保存/重开后保留四象限、日计划、周计划、过去日期和纸级开关。
- `tests/PaperTodo.DataReloadChecks/MergeChecks.cs` 及必要相邻冲突检查：
  - 独立修改正文、象限或计划可以合并。
  - 同一计划的冲突修改保留可见冲突，不静默拼合半份计划。
  - 自动显示重排没有改动 `$order`；用户实际手动移动仍有原合并行为。

### 第五步：插件与 MCP 端到端合同

保持 `PaperCommandService` 为插件和 MCP 唯一业务 mutation 边界。核对当前代码后，既有插件底栏已经使用 2.5；本次新字段采用加法扩展并按 D-039 归入运行时插件协议 2.6，保留 2.5 的底栏与既有 2.1～2.4 兼容边界，不借用旧 minor 或只改注释。

修改：

- `PaperTodo.Plugin.Abstractions/PaperTodoHostContracts.cs`：
  - `TodoSnapshot` 通过 additive `init` 属性暴露象限、计划日期、按周粒度，沿用 `LinkedPathIsDirectory` 的非破坏扩展方式，不改旧 positional constructor 的含义。
  - `TodoCreateItem` 接受可选象限与计划。
  - `UpdateTodoRequest` 接受可选象限；计划沿用 `UpdateLinkedPaper` 式显式更新标记，使“省略保持原值”和“清除计划”可区分。
  - `TodoChangedFields` 添加 `Quadrant` 和 `Plan` 位，不复用 `Reminder`。
- `src/AppController.PluginApi.cs`、`PaperBodyPluginEventHub.cs`、`PaperBodyPluginHostApi.cs`：同步快照、事件字段检测和权限裁剪重建。无读取权限的插件不能经 before/after 快照侧漏新字段。
- `src/PaperCommandService.cs`：统一验证枚举范围、计划原子更新、权限、提交、回滚和事件。元数据创建遵守 additive 权限，修改已有项需要 full writes；计划不需要提醒 capability。
- `src/McpTools.cs`、`McpCommandService.cs`：
  - 创建、追加、读取与更新都携带新字段。
  - 日期只接受精确 ISO `yyyy-MM-dd`，避免区域性格式猜测；`PlannedByWeek` 说明日期必须是该周周一。
  - 象限和清除计划均为幂等更新；省略参数不重置旧值。
  - `order` 文档补充：它仍修改底层手动位置；启用完成策略或权重显示后，请求位置不保证等于可见位置。
- Web 插件复用通用 DTO 和同一 command service，不建立 Web 专用计划 setter。
- `plugin-samples/README.md` / `README.zh.md` 标注新增字段自新 minor 可用的版本和权限，不伪造旧版本兼容。

扩展 `tests/PaperTodo.SettingsApiChecks/PluginBoundaryChecks.cs`、`Program.cs` 与必要的 `tests/PaperTodo.PluginApiChecks`：

- 创建/追加/更新/权限拒绝/回滚、changed fields、before/after 快照及生成 MCP schema。
- Native 与 Web 对同一待办观察到同一结果。
- 元数据在更新失败时完整恢复，不只恢复正文。
- 自动显示变化不发出虚假 `Order` 事件，显式 `MoveTodo` 仍产生原有事件。

### 第六步：多语言、文档与用户可见记录

- 在 `Resources/Strings*.resx` 同步加入中文、英文、日文、韩文：四象限、未分类/清除分类、排序方式、自动模式拖拽说明、插入日期、周计划、选择/清除日期等概念性文案。星期与日期格式使用现有文化设置，不为每种语言手写日期计算。
- 更新 `doc/USER_GUIDE.md` 与 `doc/USER_GUIDE.en.md`：右键路径、显示标记、手动/权重差异、计划与提醒区别、下周整周行为。
- 更新 `doc/ARCHITECTURE.md`：事项元数据归属、纸级显示策略、手动 `Order` 仍是数据次序、计算权重不持久化以及计划与提醒的边界。
- 在 `doc/DECISIONS.md` 增加一条新决策，记录“保留未分类与第四象限区别”“显示排序不覆盖手动次序”“周计划锚定绝对周一”“右键日期插入取代文本解析”的已确认取舍，并从本计划链接过去。实施完成后按当前代码校正，不能把计划文字冒充已实现事实。
- 实现完成后更新 `CHANGELOG.md` / `CHANGELOG.zh.md` 的 `Unreleased`，只写用户可感知能力，不写内部阶段或本计划本身。
- 本计划完成后可保留在 `doc/plans/` 作为施工记录；无需为了计划额外创建全局 Glossary、中心式看板文档或另一套架构说明。

## 3. 实施顺序与提交边界

建议按下列顺序推进，每段只有在代码、直接调用方和对应行为断言一致后才运行该段检查：

1. 模型 + 纯日期/权重规则 + 空行/复制规则。
2. 显示序列与 mutation 序列拆分 + 纸级模式。
3. 右键象限/日期交互 + 行内标记 + 历史。
4. 持久化/恢复/合并。
5. 插件与 MCP 公共合同及协议版本。
6. 四语资源、指南、架构、决策和更新日志。

若第一段到第四段不能独立构建和回滚，合为一个核心功能提交；公共协议及文档在自己的边界可独立成立时再拆分，不把互相依赖的字段、事件和回滚拆成不可运行的提交。

## 4. 最终验收

前提是 Windows、.NET 10 SDK、PowerShell 7 和固定的 `vendor/wpf-notifyicon` 子模块可用。实现收尾先运行登记清单，随后使用 `tools/testing/Run-Checks.ps1` 的实际组名和配置，不写入本机 SDK 或 PowerShell 绝对路径，也不从目录名猜命令：

```powershell
pwsh ./tools/testing/Run-Checks.ps1 -Group all -List
dotnet build PaperTodo.csproj -c Release

# 只运行与本次行为直接相关、且经 -List 确认的项目。
pwsh ./tools/testing/Run-Checks.ps1 -Group regression -Project LifecycleChecks
pwsh ./tools/testing/Run-Checks.ps1 -Group persistence -Project PersistenceChecks,DataReloadChecks
pwsh ./tools/testing/Run-Checks.ps1 -Group plugins -Project SettingsApiChecks,PluginApiChecks
```

开发期可使用 `LifecycleChecks --case todo-context-menu` / `todo-history` 和 `DataReloadChecks --check <片段>` 缩小迭代，但最后必须分别运行受影响项目完整登记路径；不能把筛选通过包装成整个项目通过。

最终人工/真实 WPF 核对：

- 在一张纸完整走通：右键设象限 → 右键插入下周三 → 自动排序置前 → 切回手动恢复原位置。
- 在另一张纸验证排序开关不串扰。
- 展开、折叠及边缘预览看到同一事项元数据和视觉顺序，不新增预览自己的排序器。
- 暖纸/深色、文字缩放及窄窗口下控件无截断，动态主题切换后菜单和标记可读。
- 主程序真实重启后日期、星期显示与排序正确；过去和未来的计划均保持原绝对日期，不随当天变化自动滚动。
- 当前正常提醒仍可设置、取消和触发；插入计划日期没有创建通知。

## 5. 明确不做

- 不实现 `@`、自然语言文本解析或向待办正文自动拼接日期。
- 不把计划日期变成提醒、截止时刻或倒计时。
- 不新增全局四象限看板、周计划管理页、跨纸统一排序或隐藏未来事项的设置。
- 不新增重复任务、依赖、标签、项目体系、自动滚动旧计划或按剩余天数动态跳分。
