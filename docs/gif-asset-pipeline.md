# GIF 素材流水线（桌面悬浮小组件）

适用场景：WPF 常驻桌面小组件需要状态动画（提醒 / 反馈 / 休息）时，从需求到上线的完整流程。
基准案例：「你咋还不喝水啊」布布三张状态 GIF（2026-11 验证通过）。

## 0. 总览

```
规格先行 → 素材制作 → 脚本验收 → 嵌入程序集 → 自研播放器 → 清晰度调优 → 回退兜底 → 真机验收 → 同名替换迭代
```

核心思想：**规格和验收由文档与脚本卡死，素材同名替换即升级，代码零改动。**

## 1. 规格先行（写进产品文档）

每个 UI 状态一个文件，语义化命名。规格项：

| 规格项 | 本案值 | 说明 |
|---|---|---|
| 尺寸 | 512 × 512 正方形 | 显示尺寸(DIP) × 最高 DPI 缩放 × 2 富余；52 DIP 球 → 512 覆盖 200%+ DPI |
| 背景 | 透明（四角 alpha=0） | 悬浮球是圆形，素材必须透明底 |
| 构图 | 角色居中，四周约 8% 安全边距 | 圆形裁切不咬角色 |
| 循环 | 提醒态循环；成功反馈单次 | 单次播完停末帧至反馈期结束（本案 2.5s） |
| 时长/帧率 | 1–2 秒，10–15 帧（约 8–12 fps） | 常驻小组件，帧率够用即可 |
| 体积 | 每张 ≤ 500 KB | 嵌入程序集，直接计入 exe 体积 |

规格写在产品文档的 Asset Requirements 段（本案：`docs/product/floating-widget-visual-refresh.md`），素材到货后对表验收。

## 2. 素材制作

本案素材由 Claude 之外的工具制作（工具链待补充）。制作侧只要满足第 1 节规格表，
**验收不依赖制作工具**——用第 3 节脚本卡结果，不管过程。

## 3. 入库验收（脚本，PIL）

素材放进 `src/<App>/Assets/` 后先跑验收脚本，不合格不进库：

```python
from PIL import Image
import sys

SPECS = {  # 文件名: (期望边长, 最大体积KB)
    "bubu-drinking.gif":       (512, 500),
    "bubu-reminder-again.gif": (512, 500),
    "bubu-happy.gif":          (512, 500),
}

for f, (side, max_kb) in SPECS.items():
    im = Image.open(f)
    n = getattr(im, "n_frames", 1)
    total = 0
    for i in range(n):
        im.seek(i); total += im.info.get("duration", 100)
    rgba = Image.open(f).convert("RGBA")
    w, h = rgba.size
    corners = [rgba.getpixel(p)[3] for p in [(0,0),(w-1,0),(0,h-1),(w-1,h-1)]]
    import os; kb = os.path.getsize(f) // 1024
    print(f"{f}: {w}x{h} {n}帧 {total/1000:.1f}s {kb}KB 四角alpha={corners}")
    if w != side:
        print(f"  提示：未达 {side} 目标（显示尺寸小可暂用），可同名替换升级")
    assert w == h, "必须正方形"
    assert all(a == 0 for a in corners), "背景必须透明"
    assert kb <= max_kb, f"超体积预算 {max_kb}KB"
print("OK")
```

实测基线（2026-11-07）：`bubu-drinking.gif` 512×512 / 15 帧 / 1.8s / 350 KB；
`bubu-reminder-again.gif` 220×220 / 10 帧 / 1.0s / 52 KB；`bubu-happy.gif` 132×132 / 10 帧 / 1.0s / 34 KB。
后两张分辨率低于 512 目标，因显示尺寸小（≤64 DIP）影响有限，可同名替换升级。

## 4. 嵌入程序集

csproj 里以 `Resource` 嵌入，运行时 pack URI 加载，发布后零附带文件：

```xml
<Resource Include="Assets\bubu-drinking.gif" />
```

```csharp
new Uri("pack://application:,,,/Assets/bubu-drinking.gif")
```

例外：需要文件路径读取的资源（本案托盘图标 `app.ico`，见 ADR 0002）仍外置随包分发。

## 5. WPF 播放（最大的坑）

**WPF 的 `Image.Source` 不会自动播放 GIF**——解码器给帧，播放自己来。本案 `GifImage.cs` 的做法：

- `GifBitmapDecoder` 一次性解码全部帧并 `Freeze()`
- 帧延迟读元数据 `/grctlext/Delay`（单位 1/100 秒，缺失按 100ms）
- `DispatcherTimer` 逐帧切换，`Interval` 随每帧延迟更新
- `repeat` 参数分循环/单次；单次播完停末帧并抛 `Completed` 事件
- **离开对应 UI 状态必须 `Stop()` 释放帧计时**，否则隐藏状态空耗
- `Load` 返回 bool，失败不抛异常，交给调用方走回退
- GIF 内部循环标记（NETSCAPE2.0）与播放器无关，循环语义由代码控制

## 6. 清晰度（第二个坑）

素材 512 像素、球 44–64 DIP，**必经大比例缩小**。WPF 默认 Linear 重采样缩这么小会糊：

```csharp
RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); // Fant 重采样
```

素材端更优解：出图尺寸贴近实际显示（128–256 像素），小图缩小压力最小，比任何重采样算法都干净。
本案用 512 源图 + HighQuality 已达到可用清晰度。

## 7. 回退兜底

素材缺失/损坏时**逐状态独立回退**，不阻断启动和提醒流程：

- 提醒 GIF 加载失败 → 渐变球 + 💧
- 成功动画加载失败 → ✓ 符号
- 一张坏了不影响其他状态

## 8. 真机验收清单

- [ ] 脚本验收过（第 3 节）
- [ ] 各球尺寸（44/52/64）下动画清晰、不变形
- [ ] 四条吸附边、提醒/成功/休息各状态视觉正确
- [ ] 离开提醒状态后动画停止（帧计时不空耗）
- [ ] 删掉素材文件后回退视觉正常、应用正常启动
- [ ] 发布后单文件 exe 能从程序集加载素材（不依赖 Assets 目录里的 GIF）

## 9. 迭代

- 素材升级 = **同名替换**，代码、csproj、pack URI 全不动
- 替换后跑第 3 节脚本 + 真机看一眼
- 同步更新产品文档里的素材现状表（本案两处：`docs/product/phase-2.md`、`docs/product/floating-widget-visual-refresh.md`）
