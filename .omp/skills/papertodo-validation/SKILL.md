---
name: papertodo-validation
description: 在 PaperTodo 仓库执行构建、行为测试、真实 WPF 验收，或排查 dotnet/MSBuild、旧测试产物、Tabs 数据兼容和测试焦点问题时使用。防止错误跳过依赖、使用旧产物、混淆环境故障和实际缺陷。
---

# PaperTodo 构建与行为验证

目标：用最窄且真实的行为覆盖尽快定位问题，同时保留持久化、公共接口和窗口交接的必要验收。不得用缩小最终范围、删除断言或复用旧产物制造通过。

## 先确认入口和工具链

1. 以仓库根目录为当前目录，先读取 `tests/README.md`。
2. 项目、配置和分组的唯一清单是 `tools/testing/Run-Checks.ps1` 的 `$checks`。先查看登记，不从目录名猜测构建方式：

```powershell
pwsh ./tools/testing/Run-Checks.ps1 -Group all -List
```

3. Windows、.NET 10 **SDK**、PowerShell 7 和固定的 `vendor/wpf-notifyicon` 子模块必须可用。先用 `dotnet --version` 判断 SDK 是否可调用。仅有运行时、PATH 指错、NuGet 资产缺失或 RID 不匹配都是环境问题，先修环境，不改变产品行为或测试断言。
4. 不将本机某次使用的 SDK 绝对路径写进仓库命令。依赖已可用时使用 `--no-restore`；资产缺失时先对实际测试项目执行 `dotnet restore`。恢复不同 RID 后重新检查同一项目的资产目标，不要混用上一次还原结果。

## 正常构建与验收路径

普通主项目编译：

```powershell
dotnet build PaperTodo.csproj -c Release
```

最终按行为范围选择已登记项目，例如：

```powershell
pwsh ./tools/testing/Run-Checks.ps1 -Group persistence -Project PersistenceChecks,DataReloadChecks
pwsh ./tools/testing/Run-Checks.ps1 -Group regression -Project LifecycleChecks
```

主项目改动后，测试必须走正常 `ProjectReference` 链，让产品、宿主和实际加载的 DLL 同版。**常规验证不使用 `--no-dependencies` 跳过引用更新，也不手动覆盖测试目录中的产品 DLL。**

- 需要直接运行 apphost 时，先确认它来自刚完成的同版构建；`obj` 中的旧输出不算当前产物。
- “修改没有生效”时先检查实际构建输出路径和加载产物是否一致；不要继续改业务逻辑来追逐旧 DLL 的行为。
- 一次诊断 hash 或文件时间只用于证明版本错配，不能替代行为检查。
- 默认构建不关闭 Fody。确需隔离诊断时使用有界、临时设置，最后仍须通过默认配置编译。
- 不把编译器参数混入 `dotnet run` 的应用参数。`--` 后只传测试宿主自己的参数；MSBuild 参数用于显式构建步骤，避免宿主报 `Use --case...` 而未进入用例。

## 提速：缩小迭代，不缩小最终验收

先完成一处行为修改、直接调用方和对应测试断言，再运行最窄覆盖检查；不要每改一半就反复构建整组。

### 单个 WPF 用例

共享执行器的 `-Case` 只用于单独选择 `LifecycleChecks` 或 `MicaChecks`；不传时仍运行所选项目的完整登记检查。两个宿主都提供 `--list-cases`。`MicaChecks` 的 case 是原生检查分组，不是把其他未运行场景计为通过。

`LifecycleChecks` 已支持 `--case`。例如修改纸片内标签页时：

```powershell
dotnet run --project tests/PaperTodo.LifecycleChecks/PaperTodo.LifecycleChecks.csproj -c Release -- --case paper-tabs
```

只运行名称已登记的用例，真实创建窗口并检查可见结构；不要改成只反射调用私有处理器来冒充 UI 通过。

### 显式重载／合并局部检查

`DataReloadChecks` 已支持 `--check <名称片段>`：

```powershell
dotnet run --project tests/PaperTodo.DataReloadChecks/PaperTodo.DataReloadChecks.csproj -c Release -r win-x64 -- --check independent
```

`--check` 同时筛选顶层与嵌套行为项，匹配不到必须失败，不能零项通过。需要定位一个真实隔离交界场景时使用 `--live-check`，名称对应宿主已有入口但去掉前导 `--`：

```powershell
dotnet run --project tests/PaperTodo.DataReloadChecks/PaperTodo.DataReloadChecks.csproj -c Release -r win-x64 -- --live-check workspace-fixture
```

这些入口只用于开发迭代。**收尾时运行所有受影响项目的完整登记路径；报告筛选数量时不得称为整个项目通过。** 不把“曾经跑过一部分”加“后来跑过另一部分”自行包装成一次全量绿结果。

## 工具或 MSBuild 表现异常时

先区分实际行为失败和工具收尾失败：编译成功、用例已退出与 `output incomplete`、长时间等待输出通道结束不是同一个问题。

若在当前工具环境中遇到编译／测试已结束却长期没有最终输出，先只为本次命令禁用 MSBuild 节点复用，不改变系统级配置：

```powershell
$env:MSBUILDDISABLENODEREUSE = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
# 后续执行上述默认构建或已登记测试入口。
```

Bash 工具中使用 `export MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_TELEMETRY_OPTOUT=1`。它处理的是工作节点和继承输出句柄的收尾问题，不是通过关闭测试来提速。

- 禁用复用后使用正常项目引用链，不借机跳过依赖。
- 若仍有残留进程，只结束本次启动且已确认归属的进程或工具作业。先核对命令行、父子关系和启动时间，不全局清杀 `dotnet`、MSBuild 或用户程序。
- 不为等待而反复增大超时。拿到完整异常、进程状态或目标构建日志后再定位；一次性探针确认后必须删除。
- 源文件尚在连续修改时不要启动新的构建。独立 UI 检查不并行争用鼠标、前台窗口或共享构建输出。

## Tabs／持久化测试的硬边界

这些是可复用的数据协议约束，不是某一次夹具的临时假设：

- 文档含 `tabs` 时，**Tabs 是唯一正文权威**，旧 `type/title/textZoom/bodyProviderId/items/content` 等激活页镜像不能按 JSON 属性顺序覆盖它。没有 `tabs` 才迁移旧单页。
- `PaperData.Tabs` 的反序列化使用替换语义，setter 需要记录 wire authority；不能使用默认 getter 填充绕过标记。
- 外部重载／合并测试中必须修改权威 Tab。当前测试已提供 `ActiveBody`；实时文件场景使用 `LiveBody`。修改 `x/y`、Paper ID、可见性、折叠状态和删除根纸片仍使用 `LivePaper`，不能混为一层。
- 内置 Markdown 的 provider ID 是 `builtin.markdown`。`markdown` 可作为另一个合法 provider，不得为了通过测试擅做别名或强制转换。
- 当前保存继续生成旧镜像供兼容使用；三方合并输入只比较权威 Tab，避免同一逻辑修改产生重复冲突。
- 预览合并不写外部源文件。需要验证这一点时比较原文件内容与写盘前快照，不读取旧镜像猜测。
- `StateReloadModels` 按 Paper ID → Tab ID → Todo ID 原位协调。保留 Tabs 集合引用跨越临时空状态；`Clear()` 后再次惰性访问 `paper.Tabs` 会创建默认首页，必须先持有同一列表引用再清空和追加。

## 真实 WPF 验收与焦点

- WPF 用例需要可用桌面、临时数据目录和独立进程。不要让用户日常应用、另一套测试、鼠标或键盘输入争用前台窗口。
- 单个内置页仍可沿用普通标题编辑区；从一页变为多页时才需要 Tab 按钮，不能要求初始就有一个 Tab 按钮。
- **可见不等于可聚焦。** 检查 `Focusable` 和实际 `Keyboard.FocusedElement`。普通图标按钮样式目前 `Focusable=false`，Markdown 浏览态也不能接键盘焦点；需要标题失焦提交时使用当前实际可聚焦的控件。
- 当前 Tab 按钮有显式 `Focusable=true`，可在不点击切换的前提下用于真实焦点转移；如果未来样式改变，以检查到的实际焦点为准，不写死输入目标。
### 响应式布局

标题新增按钮会占用横向空间；固定宽度下列表按钮组可移入溢出菜单，关闭和菜单入口仍须存在。测试置顶按钮时给足宽度；测试窄窗口时应走实际溢出菜单，不得把折叠误判为数据错误。

## 完成时的报告

- 在最后一份改动之后编译并按受影响范围运行检查；显式覆盖用户点名的错误路径、空输入、顺序、焦点和持久化边界。
- 报告实际执行的命令、通过数量、配置和退出结果。未执行的范围不写成已通过。
- 删除临时探针、临时数据副本、运行日志和诊断入口；不留下第二套持久化或 UI 机制。
- 用户可见行为、四语文案与文档按 `AGENTS.md` 的 owner 规则同步。测试／CI 内部工作流只更新测试文档和本 Skill，不写用户更新日志。
