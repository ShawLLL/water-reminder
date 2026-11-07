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

## 持久化（便携模式）

数据根目录由 `DataDirectory` 解析：exe 旁 `data\` 存在即用；没有则自动创建、并把 %APPDATA% 旧数据复制迁入（原件保留）；exe 目录只读（如 Program Files）才回退 `%APPDATA%\WaterReminder\`。两个 Store 写盘失败（无权限/被占用）只降级不崩进程。

| 文件 | 内容 |
|---|---|
| `settings.json` | 间隔、坚持模式、吸附边、球大小、提醒时段、SetupCompleted（=false 时每次启动弹首启引导） |
| `logs/yyyy-MM-dd.json` | 当天喝水时间点数组（墙钟），仪表盘读取展示 |

## 打包发布

入口统一走根目录 `./publish.ps1`：先删净 `publish/` 与 `dist/` 旧产物 → dotnet publish（参数见 docs/adr/0002）→ 归位 `dist\WaterReminder\`（exe + `Assets\app.ico` 自定义副本 + `使用说明.txt`，母版在 `dist-template\`）。**分发只认 dist\ 这一份。**

产物 ≈70 MB 单文件 exe（自含 .NET 8 运行时，目标机零依赖）；app.ico 内嵌程序集，exe 旁外置副本仅作图标自定义覆盖（运行时优先读文件，缺失回退内嵌资源）。**csproj 切勿把 app.ico 同时声明为 Content + Resource**——pack URI 会解析成 Content 磁盘文件，单文件发布下打开任何带 `Icon` 的窗口即 XamlParseException。见 docs/adr/0002

## UI 风格

水蓝清新：`Themes/WaterTheme.xaml` 全局资源（主色 #29B6F6、卡片白底浅蓝描边、圆角按钮/输入框）。悬浮球靠屏幕边缘收起，鼠标触及时滑出。

### 悬浮球视觉原则

- 提醒中显示喝水动图，记录成功后短暂显示开心图；其余时间用程序绘制圆形水体和内部水位线。水位表达**距离下次提醒的倒计时进度**，不代表喝水量、身体含水量或每日目标。
- 鼠标悬停提示只显示简短倒计时文案，例如「15 分钟后要喝水了哦」；不在 Tooltip 里重复显示今日次数、操作说明等信息。
- 到点提醒时显示喝水动画，并保留现有交互：单击记录一次，右键稍后；动画不应改变提醒状态机语义。
- 具体 UI 规格和资源约定见 `docs/product/floating-widget-visual-refresh.md`。

### 视觉素材

- 素材源文件统一放在 `src/WaterReminder.App/Assets/`。
- 首次喝水提醒动画：`bubu-drinking.gif`；超时/稍后后再次提醒动画：`bubu-reminder-again.gif`；记录成功反馈：`bubu-happy.gif`（单次播放）。均建议为 512 × 512 像素透明正方形。制作、验收、嵌入、播放、回退全流程见 `docs/gif-asset-pipeline.md`。
- 两张状态图由程序按悬浮球大小自适应缩放；其余状态的水体、水位线与圆形裁切由 UI 绘制，不需要额外图片。
- 角色素材与 app.ico 均作为 WPF 程序资源嵌入程序集（pack URI 加载），发布后不要求用户另带图片文件；exe 旁的 `Assets\app.ico` 仅是用户自定义图标的覆盖位（publish.ps1 拷入 dist）。见 [ADR 0002](docs/adr/0002-single-file-packaging.md)。
