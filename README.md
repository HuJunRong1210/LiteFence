<div align="center">
  <img src="assets/logo.png" width="84" height="84" alt="LiteFence Logo" />
  <h1>LiteFence</h1>
  <p><strong>极简、轻量化、Windows 11 原生风格的桌面收纳框工具</strong></p>
  <p>
    单文件不到 100 KB · 零外部依赖 · 仅存引用不改原文件 · 支持全透明与边界吸附
  </p>
  <p>
    <img src="https://img.shields.io/badge/Platform-Windows%2011%20%2F%2010-0078D4?style=flat-square&logo=windows" alt="Platform" />
    <img src="https://img.shields.io/badge/Runtime-.NET%20Framework%204.x-512BD4?style=flat-square" alt="Runtime" />
    <img src="https://img.shields.io/badge/Size-~93%20KB-success?style=flat-square" alt="Size" />
    <img src="https://img.shields.io/badge/License-MIT-blue?style=flat-square" alt="License" />
  </p>
</div>

---

## ✨ 项目简介

**LiteFence** 是一款专为追求桌面整洁与低资源占用的用户打造的轻量化桌面图标整理工具。  
它不向 `explorer.exe` 注入任何代码，也不移动磁盘上的原始文件，只需在桌面上自定义几个半透明或全透明的“收纳框”，将快捷方式、应用、文件或文件夹拖入其中，即可完成分类整理。

---

## 🎯 核心特性

- **📦 自定义分类收纳框**
  - 自由新建、重命名（右键 / `F2`）、折叠/展开（双击标题栏或点击 `▾`）、拖动位置、四边/四角缩放大小、锁定位置防误触或删除框。
- **🔗 仅保存引用，绝不误删原文件**
  - 支持从系统桌面或资源管理器直接拖入 `.lnk`、`.exe`、普通文件与文件夹，也支持通过右键菜单选择文件或文件夹添加。
  - 仅在同目录 `config.json` 中保存路径引用；支持**框内拖动排序**与**跨框拖拽分类**（带半透明悬浮预览）。
- **📐 双模式图标布局（单框独立可切换）**
  - **网格自动对齐**：按列自动换行对齐，支持鼠标滚轮滚动浏览。
  - **自由坐标摆放**：可在框内任意坐标自由摆放，支持一键“按网格整理一次”或随时切回网格模式（双向切换自动保留原有视觉顺序/位置）。
- **🪟 Windows 11 统一风格与全透明体验**
  - 采用 32 位逐像素透明渲染（`UpdateLayeredWindow`），支持 `0% (全透明)` / `15%` / `30%` / `50%` / `75%` / `90%` / `100%` 多档背景透明度。
  - 即使设置为 `0%` 全透明，图标与文字依然清晰显示（低透明度下自动加绘文字阴影以适配亮/暗壁纸）。
  - **较低透明度悬停高亮**：背景透明度 `<= 45%` 时，鼠标移入框内显示主题强调色高亮边框与柔和外光晕提示边界。
  - **自动隐藏头部与滚动条**：鼠标未移入框内时自动淡出隐藏头部标题、操作按钮和滚动条；鼠标移入时以缓动动画平滑淡入显现，移出后自动隐去。
  - **自适应深/浅色主题**：默认跟随 Windows 11 系统主题实时切换，也可手动固定为深色或浅色模式。
- **🧲 边界自动吸附与防叠加**
  - 移动和缩放框体时，自动吸附到**屏幕工作区边缘**（支持多显示器）及**其他框的相邻/对齐边界**。
  - **默认禁止框与框互相叠加**（移动、缩放、新建框、展开折叠框时均自动避让），可在菜单中自由开启或关闭“允许框与框互相叠加”。
- **🙈 双重隐藏控制（防迷路恢复）**
  - **隐藏系统原生桌面图标**：托盘与框内菜单一键隐藏/恢复 Windows 原生桌面图标；若退出时桌面图标仍处于隐藏状态，托盘会额外提供“退出并恢复桌面图标”。
  - **隐藏软件自身任务栏图标**：支持隐藏 LiteFence 右下角任务栏托盘图标，并提供 3 种恢复方式：
    1. 全局快捷键 `Ctrl + Alt + L`
    2. 在任意收纳框右上角 `···`（或右键）菜单 -> `软件设置与控制` -> `取消隐藏本软件任务栏图标`
    3. 再次运行 `LiteFence.exe` 自动唤醒恢复

---

## ⌨️ 常用操作与快捷键

| 操作 | 效果 |
| --- | --- |
| 拖拽桌面/资源管理器项目到框内 | 添加文件/文件夹/快捷方式引用 |
| 拖动框内图标到另一框 | 跨框移动分类 |
| 拖动框标题栏 / 边框 | 移动位置 / 调整大小（自动吸附边界） |
| 双击框标题栏 | 折叠 / 展开收纳框 |
| 点击标题栏右上角 `网格` / `自由` | 切换当前框的布局模式 |
| 鼠标悬停 + 滚轮 | 在内容溢出时滚动浏览（仅移入时显示滚动条） |
| 选中图标后按 `Enter` | 打开/启动目标项目 |
| 选中图标（或框）后按 `F2` | 内联重命名显示名称或框标题 |
| 选中图标后按 `Delete` | 仅从框中移除引用（不删除原文件） |
| 全局快捷键 `Ctrl + Alt + L` | 恢复已隐藏的托盘图标，或切换收纳框显隐 |

---

## 🚀 快速使用

### 方式一：直接下载运行
1. 前往本仓库 [Releases](https://github.com/HuJunRong1210/LiteFence/releases) 页面下载最新的 `LiteFence.exe`（绿色单文件，无需安装）。
2. 双击运行即可在桌面看到默认创建的收纳框，配置文件 `config.json` 会自动保存在程序同目录。

### 方式二：从源码一键编译
系统内置 Windows `.NET Framework 4.x` 编译器（`csc.exe`），无需安装 Visual Studio 或额外 SDK：

```bat
git clone https://github.com/HuJunRong1210/LiteFence.git
cd LiteFence
build.bat
```

编译成功后将在当前目录生成 `LiteFence.exe`（约 93 KB）。

---

## ⚙️ 配置文件说明 (`config.json`)

首次运行会在同目录生成 UTF-8 格式的 `config.json`，主要字段如下：

- `ThemeMode`：`System`（跟随系统） / `Dark` / `Light`
- `OpacityPercent`：背景不透明度（`0` ~ `100`，默认 `90`）
- `AutoHideHeader`：鼠标离开时是否自动隐藏头部（默认 `true`）
- `SnapEdges`：是否启用边界互相吸附与屏幕边缘吸附（默认 `true`）
- `AllowBoxOverlap`：是否允许框与框互相叠加（默认 `false`）
- `HideTrayIcon`：是否隐藏软件自身任务栏托盘图标（默认 `false`）
- `HideDesktopIconsOnStart`：启动时是否隐藏系统原生桌面图标（默认 `false`）
- `Boxes`：各收纳框的位置、尺寸、折叠/锁定状态、布局模式与图标列表

---

## 📁 项目结构

```text
├── assets/
│   ├── app.ico                    # 多分辨率 Windows 11 风格应用图标
│   └── logo.png                   # README 展示图标
├── src/
│   ├── Program.cs                 # 单实例互斥锁与唤醒入口
│   ├── Config.cs                  # JSON 配置模型与持久化（兼容 UTF-8 BOM）
│   ├── NativeMethods.cs           # Win32 / DWM / Shell 图标提取 / 热键与桌面句柄封装
│   ├── Win11Renderer.cs           # Windows 11 Fluent 深浅色主题配色与菜单渲染器
│   ├── BoxBoundsSolver.cs         # 边界吸附与防叠加几何求解器
│   ├── FenceBoxForm.cs            # 逐像素透明收纳框窗体、双模式布局与过渡动画
│   └── FenceManager.cs            # 托盘管理、跨框拖拽、主题同步与全局快捷键
├── .github/workflows/release.yml  # GitHub Actions 自动编译与 Tag Release 发布
├── build.bat                      # 一键编译脚本（调用系统自带 csc.exe）
├── LICENSE                        # MIT 开源协议
└── README.md
```

---

## 📄 开源协议

本项目基于 [MIT License](LICENSE) 开源。
