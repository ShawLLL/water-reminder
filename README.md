<div align="center">

# 💧 你咋还不喝水啊

**一只贴在你屏幕边缘的蓝色小水球，到点就冒出来问一句：你咋还不喝水啊？**

[![.NET 8](https://img.shields.io/badge/.NET-8-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![WPF](https://img.shields.io/badge/UI-WPF-29B6F6)](https://learn.microsoft.com/dotnet/desktop/wpf/)
[![Platform](https://img.shields.io/badge/平台-Windows_10%2F11-0078D4?logo=windows)](https://www.microsoft.com/windows)
[![Tests](https://img.shields.io/badge/测试-39_通过-4CAF50)](tests/)

免安装 · 单文件 exe · 零依赖 · 数据全在本地

</div>

---

## 这是什么

一个住在你电脑上的**喝水提醒小挂件**。

它平时只是屏幕边缘一颗安静的小蓝球，不抢焦点、不挡内容。到了该喝水的时候，它会滑出来、轻轻跳动，等你回应：

| 你怎么做 | 它的反应 |
|---|---|
| 🖱️ **单击**小球 | 「好，记一杯！」✓ 进入下一轮倒计时 |
| 🖱️ **右键**（提醒时） | 「行，3 分钟后再来烦你」 |
| 🙈 不理它 | 按你选的「坚持模式」决定是再来几次还是放弃 |

还有托盘图标：**左键**打开今日面板，**右键**出菜单。小球平时右键也能直接进设置。

## ✨ 功能亮点

- **⏰ 作息时段** — 只在你说的时间段里提醒（默认 09:00–21:00），下班后自动变灰 😴 休眠，不打扰
- **🔁 灵活间隔** — 1–480 分钟随便设，数字框可打字可点 ▲▼
- **💪 三档坚持模式** — 被无视 4 次之后：
  - `有界重试`：算了，下轮再说（推荐）
  - `循环唤醒·封顶`：每 5 分钟再弹，半小时后放弃
  - `循环唤醒·持续`：弹到你喝水为止 ☠️
- **📊 今日面板** — 今天喝了几杯、几点喝的、下一杯倒计时，一目了然
- **🎈 悬浮球个性化** — 吸附四条边任选（也能直接拖）、大小三档可调
- **🔒 单例运行** — 重复双击只会提醒「我已经在跑了」
- **🧭 首启引导** — 第一次启动 30 秒完成设置，之后双击即用，不再打扰

## 🚀 快速开始

1. 下载最新的 `WaterReminder-vX.X-win-x64.zip`
2. 解压到任意目录（**保留 `Assets` 文件夹**，托盘图标靠它）
3. 双击 `WaterReminder.exe` → 跟随首启引导完成设置

> 单文件约 64 MB，自含 .NET 8 运行时——**目标机器什么都不用装**。
> 首次启动慢 1–2 秒是单文件解压，属正常现象。

## 🎮 使用速查

| 入口 | 操作 |
|---|---|
| 悬浮球 | 单击 = 记一杯 · 拖动 = 换边 · 右键 = 菜单（提醒中 = 稍后） |
| 托盘图标 | 左键 = 今日面板 · 右键 = 菜单 |
| 今日面板 | 喝水次数 / 时间点列表 / 倒计时 / 一键记一杯 / 进设置 |

设置项一览：提醒时段（时:分下拉选）· 提醒间隔 · 坚持模式 · 吸附边 · 球大小。

## 🏗️ 技术架构

```
┌─────────────────────────────────────────────┐
│  WaterReminder.App (WPF 壳)                  │
│  托盘 · 悬浮球 · 仪表盘 · 设置 · 作息门控      │
│  —— 只做适配，不含提醒逻辑 ——                 │
├─────────────────────────────────────────────┤
│  WaterReminder.Engine (纯 C# 状态机)          │
│  倒计时 → 提醒 → 重试 → 坚持模式               │
│  时间由 Tick() 注入，假时钟可测               │
└─────────────────────────────────────────────┘
```

设计要点：

- **引擎纯净**：提醒逻辑全部在无 UI 依赖的状态机里，对外只发 `ShowReminder / HideReminder / DrinkRecorded` 事件
- **作息门控在壳层**：时段外不喂 tick，引擎冻结，次日续走（[ADR 0001](docs/adr/0001-active-hours-gating-in-app-layer.md)）
- **单文件打包**：自含 + 压缩 + 原生库内嵌（[ADR 0002](docs/adr/0002-single-file-packaging.md)）
- **数据本地**：`%APPDATA%\WaterReminder\` 下 `settings.json` + 每日 `logs/yyyy-MM-dd.json`，不上传任何东西

更多见 [CONTEXT.md](CONTEXT.md)。

## 🛠️ 开发

```bash
dotnet build        # 构建
dotnet test         # 39 个测试（引擎状态机 + 存储/门控）
```

发布单文件 exe：

```bash
dotnet publish src/WaterReminder.App/WaterReminder.App.csproj -c Release -r win-x64 \
  --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
```

## 🗺️ Roadmap

- [ ] 悬浮球水位动画（球内水面随今日进度上涨）
- [ ] 周统计视图
- [ ] 开机自启开关
- [ ] 自定义提醒文案

---

<div align="center">

水喝够了，代码才不会苦。💙

</div>
