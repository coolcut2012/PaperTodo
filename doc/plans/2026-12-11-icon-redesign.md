# PaperTodo 图标重设计 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把应用、默认托盘、网站 favicon 和 `assets/` 中的 SVG/PNG 源图统一为已确认的 B「折角纸片」图标。

**Architecture:** `assets/PaperTodo-icon.svg` 保存 B 方案的矢量源；从同一组几何参数导出两份内容相同的 ICO 和三份内容相同的 PNG。`assets/PaperTodo.svg` 同步为 B 图形，但不接管 ICO/PNG 导出职责。托盘覆盖入口、应用图标引用和网站 favicon 引用均不改。

**Tech Stack:** SVG 1.1、Python 3 + Pillow、ICO/PNG 文件校验、`dotnet build`。

**Spec:** `doc/plans/2026-12-11-icon-redesign-design.md`

## Global Constraints

- 画布 `256×256`，外缘留 `8px`。
- 底色 `#17465B`，圆角半径 `56px`。
- 纸张 `#FFFFFF`，上边从 `x=62` 到 `x=158`，右上角折至 `x=200, y=96`。
- 折角 `#B9E7EA`。
- 对勾 `#159B59`，圆头圆角连接，线宽 `22px`。
- 不加渐变、阴影、纹理或滤镜。
- `assets/PaperTodo.ico` 与 `website/assets/favicon.ico` 内容相同，保留 16、24、32、48、64、128、256 七档。
- `assets/papertodo-icon-1.png`、`papertodo-icon-2.png`、`papertodo-icon-3.png` 内容相同，尺寸均为 `1254×1254`。
- 保留程序目录自定义 `PaperTodo.ico` 覆盖托盘图标的兼容入口（D-017）。
- 不改托盘技术路线、双击行为、命令行参数或持久化协议。
- 只改写 `CHANGELOG.md` / `CHANGELOG.zh.md` 中已有的 Unreleased 图标条目，不新增重复条目。

## Review Focus

- 16px 托盘图标是否仍能看出深青底和绿色对勾，而不是糊成一团。
- 白色纸张和折角是否在 32/64px 保持清晰且没有遮挡对勾。
- 两份 ICO 是否字节一致且七档齐全，旧版尺寸档位是否丢失。
- 三份 PNG 是否都更新为 B 且保持 1254×1254，是否仍有旧白底绿勾残留。
- 用户自定义 `PaperTodo.ico` 覆盖默认托盘图标的行为是否仍可用。

---

### Task 1: 更新两个 SVG 源文件

**Files:**
- Modify: `assets/PaperTodo-icon.svg`
- Modify: `assets/PaperTodo.svg`

**Interfaces:**
- Consumes: Spec 中的 B 方案几何和颜色。
- Produces: 两个只包含 B 图形、无渐变/滤镜的 SVG 文件；`PaperTodo-icon.svg` 作为后续位图导出的逻辑源。

- [ ] **Step 1: 写失败检查**

Run:

```bash
python -c "from pathlib import Path; files=['assets/PaperTodo-icon.svg','assets/PaperTodo.svg']; assert all(all(c in Path(f).read_text() for c in ['#17465B','#FFFFFF','#B9E7EA','#159B59']) and not any(x in Path(f).read_text() for x in ['linearGradient','radialGradient','filter']) for f in files), 'SVG sources are not B style'"
```

Expected: FAIL，当前 SVG 不含 B 的四种颜色。

- [ ] **Step 2: 写入 B 方案 SVG**

把两个文件都写成同一套 `256×256` 图形：深青圆角底、白纸折角、绿色对勾；不要写 `<defs>`、渐变或滤镜。几何按 Global Constraints。

- [ ] **Step 3: 运行检查确认通过**

Run: 与 Step 1 相同的命令。
Expected: PASS，两个 SVG 都含四种指定颜色且无渐变/滤镜。

- [ ] **Step 4: 提交**

```bash
git add assets/PaperTodo-icon.svg assets/PaperTodo.svg
git commit -m "feat: update PaperTodo SVG icons to folded-paper design"
```

---

### Task 2: 导出 ICO 与 PNG

**Files:**
- Modify: `assets/PaperTodo.ico`
- Modify: `website/assets/favicon.ico`
- Modify: `assets/papertodo-icon-1.png`
- Modify: `assets/papertodo-icon-2.png`
- Modify: `assets/papertodo-icon-3.png`
- Temp: `D:/work/projects/codebuddy_work/scratch/render_papertodo_icon.py`（生成后删除）

**Interfaces:**
- Consumes: Task 1 的两个 SVG 源和 Spec 几何。
- Produces: 内容一致的两份 ICO、内容一致的三份 PNG，尺寸与档位符合 Global Constraints。

- [ ] **Step 1: 写失败检查**

Run:

```bash
python -c "from PIL import Image; from pathlib import Path; icos=[Image.open(p) for p in ['assets/PaperTodo.ico','website/assets/favicon.ico']]; assert all(sorted(i.ico.sizes())==[(16,16),(24,24),(32,32),(48,48),(64,64),(128,128),(256,256)] for i in icos); assert Path('assets/PaperTodo.ico').read_bytes()==Path('website/assets/favicon.ico').read_bytes(); pngs=[Path(p).read_bytes() for p in ['assets/papertodo-icon-1.png','assets/papertodo-icon-2.png','assets/papertodo-icon-3.png']]; assert len(set(pngs))==1 and all(Image.open(p).size==(1254,1254) for p in ['assets/papertodo-icon-1.png','assets/papertodo-icon-2.png','assets/papertodo-icon-3.png']); im=Image.open('assets/papertodo-icon-1.png').convert('RGB'); s=1254/256; assert im.getpixel((int(30*s),int(128*s)))==(23,70,91), 'background is not the B dark teal'"
```

Expected: FAIL，尺寸档位和内容一致性可能通过，但背景像素仍是旧版白色。

- [ ] **Step 2: 写临时导出脚本**

在 scratch 目录创建 `render_papertodo_icon.py`，用 Pillow 按 Spec 几何绘制 B 图形：先在 4 倍分辨率绘制，再缩放抗锯齿；用同一绘制函数输出 16–256 七档 ICO 和 1254×1254 PNG。脚本不得写入仓库。

- [ ] **Step 3: 运行导出脚本覆盖五个位图文件**

Run: `python D:/work/projects/codebuddy_work/scratch/render_papertodo_icon.py`
Expected: 五个目标文件修改时间更新，无异常。

- [ ] **Step 4: 用颜色采样加强检查**

Run:

```bash
python -c "from PIL import Image; p='assets/papertodo-icon-1.png'; im=Image.open(p).convert('RGB'); s=1254/256; assert im.getpixel((int(30*s),int(128*s)))==(23,70,91); assert im.getpixel((int(90*s),int(90*s)))==(255,255,255); assert im.getpixel((int(180*s),int(88*s)))==(185,231,234); assert im.getpixel((int(110*s),int(158*s))) in [(21,155,89),(159,214,180)]"
```

Expected: PASS，采样点分别命中深青底、白纸、折角和绿色/抗锯齿对勾。

- [ ] **Step 5: 运行 Step 1 完整检查**

Expected: PASS，七档齐全、ICO 一致、PNG 一致且尺寸正确。

- [ ] **Step 6: 删除临时脚本并提交**

Run: `rm -f D:/work/projects/codebuddy_work/scratch/render_papertodo_icon.py`

```bash
git add assets/PaperTodo.ico website/assets/favicon.ico assets/papertodo-icon-1.png assets/papertodo-icon-2.png assets/papertodo-icon-3.png
git commit -m "feat: update app and website icons to folded-paper design"
```

---

### Task 3: 同步用户可见说明并验证

**Files:**
- Modify: `CHANGELOG.md`
- Modify: `CHANGELOG.zh.md`

**Interfaces:**
- Consumes: Task 1–2 的最终图标。
- Produces: 中英 Unreleased 中已有的图标条目被改写为 B 方案，且没有重复演进条目。

- [ ] **Step 1: 写失败检查**

Run:

```bash
python -c "from pathlib import Path; en=Path('CHANGELOG.md').read_text(); zh=Path('CHANGELOG.zh.md').read_text(); assert en.count('folded paper')==1 and 'flat white paper tile and green check' not in en; assert zh.count('折角纸片')==1 and '白色纸片与绿色对勾' not in zh"
```

Expected: FAIL，当前条目仍是旧描述。

- [ ] **Step 2: 改写现有条目**

把 `CHANGELOG.md` 和 `CHANGELOG.zh.md` 的 Unreleased 中已有“应用图标优化”条目改写为 B 方案：深青圆角底、白纸折角、绿色对勾，应用/托盘/网站图标统一；不新增第二个图标条目。

- [ ] **Step 3: 运行检查确认通过**

Run: Step 1 命令。
Expected: PASS。

- [ ] **Step 4: 构建与视觉确认**

Run: `dotnet build PaperTodo.csproj -c Release`
Expected: 0 错误、0 警告。

用图片查看工具打开 `assets/papertodo-icon-1.png` 与 `assets/PaperTodo.ico` 的 16/32/64px 导出预览，确认 B 方案清楚可辨；必要时只调整导出抗锯齿参数并重跑 Task 2 的验证，不新增冗余源文件。

- [ ] **Step 5: 提交**

```bash
git add CHANGELOG.md CHANGELOG.zh.md
git commit -m "docs: update icon changelog entries"
```
