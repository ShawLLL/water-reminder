# CONTEXT — 你咋还不喝水啊（WaterReminder）

## 产品

Windows 桌面喝水提醒软件。WPF 悬浮球贴屏幕边缘，到点弹出提醒；单击 = 我喝了，右键 = 稍后。
托盘图标：左键开今日面板，右键菜单（面板/设置/退出）。

## 架构

```
src/WaterReminder.Engine   纯 C# 提醒状态机（无 UI 依赖，时间是注入的流逝时间）
src/WaterReminder.App      WPF 壳：托盘 + 悬浮球 + 仪表盘 + 设置，只做适配不含提醒逻辑
tests/                     Engine 状态机测试（假时钟驱动 Tick）+ App 存储/门控测试
```

关键边界：**提醒逻辑只在 Engine，UI 只呈现引擎事件**（ShowReminder / HideReminder / DrinkRecorded）。

## 核心机制

- **计时**：App 的 1 秒 DispatcherTimer 喂 `engine.Tick(Stopwatch.Elapsed)`；引擎内部是流逝时间状态机（倒计时 → 提醒 → 重试 ×3 → 坚持模式分岔）
- **作息门控**：`ActiveHours.IsActive(now, start, end)`（默认 09:00–21:00）；时段外**不喂 tick**（倒计时冻结，次日继续），悬浮球显示 😴。墙钟判断放 App 层，引擎保持纯净 —— 见 docs/adr/0001
- **坚持模式**（被忽略 4 次后）：有界重试（默认）/ 循环唤醒·封顶（5 分钟 × 6）/ 循环唤醒·持续
- **单例**：Mutex `WaterReminder.SingleInstance.v1`，重复启动弹提示后退出
- **悬浮球交互**：单击任意时刻 = 记一杯（3 秒防抖）；提醒中右键 = 稍后；平时右键 = 菜单；拖动换边吸附（任务栏所在边自动改投替代边）

## 持久化（%APPDATA%\WaterReminder\）

| 文件 | 内容 |
|---|---|
| `settings.json` | 间隔、坚持模式、吸附边、球大小、提醒时段、SetupCompleted（=false 时每次启动弹首启引导） |
| `logs/yyyy-MM-dd.json` | 当天喝水时间点数组（墙钟），仪表盘读取展示 |

## 打包发布

```bash
dotnet publish src/WaterReminder.App/WaterReminder.App.csproj -c Release -r win-x64 \
  --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
```

产物 ≈64 MB 单文件 exe（自含 .NET 8 运行时，目标机零依赖）；**`Assets/app.ico` 必须随 exe 分发**（托盘图标运行时从 `AppContext.BaseDirectory` 读文件）。见 docs/adr/0002

## UI 风格

水蓝清新：`Themes/WaterTheme.xaml` 全局资源（主色 #29B6F6、卡片白底浅蓝描边、圆角按钮/输入框）。悬浮球为径向渐变水球，提醒时脉冲动画。
