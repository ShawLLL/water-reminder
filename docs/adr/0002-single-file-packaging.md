# ADR 0002：发布形态 = 自含单文件 exe + 外挂 Assets

## 状态

已采纳（v0.2 起，2026-11-06）

## 背景

目标用户场景：下载 zip → 解压 → 双击即用。目标机不能假设装了 .NET 运行时。

## 决策

```
dotnet publish -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none
```

- 自含运行时 + 单文件 + 压缩 + 原生库内嵌 + 去 pdb → 约 64 MB 单 exe
- **例外**：`Assets/app.ico` 不内嵌，随 exe 同目录分发 —— 托盘图标运行时从 `AppContext.BaseDirectory/Assets/app.ico` 读磁盘文件（`System.Drawing.Icon` 需要文件路径）

## 备选（未采纳）

- **框架依赖发布**：exe 只有几 MB，但目标机需装 .NET 8 Desktop Runtime，违背「下载即用」
- **图标内嵌为资源**：可行（改读 pack:// 资源即可去掉 Assets 目录），但当前两分发的代价可接受，留作后续优化
- **PublishTrimmed**：WPF 反射多，裁剪风险高，不启用

## 后果

- 分发物 = `WaterReminder.exe` + `Assets/`，zip 约 64 MB
- 首次启动有单文件解压开销（约 1–2 秒）
- 首次启动若被杀软扫描属正常（未签名 exe）
