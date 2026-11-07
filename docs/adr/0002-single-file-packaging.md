# ADR 0002：发布形态 = 自含单文件 exe + 外挂 Assets

## 状态

已采纳（v0.2 起，2026-11-06）；v0.5.1 修订（2026-11-07）：app.ico 改为内嵌 + 外置覆盖

## 背景

目标用户场景：下载 zip → 解压 → 双击即用。目标机不能假设装了 .NET 运行时。

## 决策

```
dotnet publish -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none
```

发布入口统一走根目录 `publish.ps1`：先删净 `publish/` 与 `dist/` 旧产物再编译，产物只放 `dist/WaterReminder/`（`publish/` 仅是中间产物）——任何时刻全仓库只有一份权威 exe，避免拿到过时版本。

- 自含运行时 + 单文件 + 压缩 + 原生库内嵌 + 去 pdb → 约 64 MB 单 exe
- **图标（v0.5.1 修订）**：`Assets/app.ico` 嵌入程序集，托盘图标运行时优先读 exe 旁的外置文件（用户换图自定义）、缺失回退内嵌资源（`System.Drawing.Icon` 支持流构造，原「需要文件路径」的顾虑不成立）——单 exe 即可分发

## 备选（未采纳）

- **框架依赖发布**：exe 只有几 MB，但目标机需装 .NET 8 Desktop Runtime，违背「下载即用」
- **图标内嵌为资源**：可行（改读 pack:// 资源即可去掉 Assets 目录），但当前两分发的代价可接受，留作后续优化
- **PublishTrimmed**：WPF 反射多，裁剪风险高，不启用

## 后果

- 分发物 = `dist\WaterReminder\`：`WaterReminder.exe`（实测 v0.5.1 约 70 MB，裸 exe 即可运行）+ `Assets\app.ico`（图标自定义，非必需）+ `使用说明.txt`（母版在 `dist-template\`，发布脚本自动拷贝）
- 首次启动有单文件解压开销（约 1–2 秒）
- 首次启动若被杀软扫描属正常（未签名 exe）
