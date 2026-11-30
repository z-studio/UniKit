# Auto 9-Slicer

将按钮底图、面板和空心边框制作成可拉伸的 Sprite。工具扫描整行和整列的 RGBA 像素，找出可以缩短的部分，保留四角、四边和一小块中心，并把左右上下四个边距写入 Sprite。

## 安装

本仓库已内嵌此包。在其他 Unity 6 项目中，打开 **Window → Package Manager → Install package from disk**，选择本目录的 `package.json`。工具仅在编辑器运行，使用 Unity 内置的图像编解码与 IMGUI 模块。

## 使用

1. 在 Project 窗口选中 `Assets` 中的一张或多张 PNG，右键 **转换成9宫图**。也可从 **Tools → UniKit → Auto 9-Slicer** 打开窗口，再点击 **分析 Project 中选中的资源**。
2. 点击列表中的文件名查看原图。绿线标出可拉伸方向的切线，绿色区域在该方向上缩至指定的中心大小。核对拉伸方向、输出尺寸和四边边距，取消勾选想保留原样的图片。
3. 点击 **应用到勾选的原图** 并确认。工具会**覆盖原 PNG**，沿用其 GUID，重新导入为 Single、Full Rect 的 Sprite。需要恢复原尺寸时，从备份或版本控制还原 PNG 及其 `.meta`。
4. 在 UGUI 的 **Image** 上指定该 Sprite，把 **Image Type** 设为 **Sliced**，用 Rect Transform 设置目标宽高。例如，把压缩后的按钮设回设计稿尺寸即可检查四角。**Set Native Size** 使用裁剪后的尺寸。

批处理结束后，Console 会列出每项结果、跳过原因和总耗时。在进度条中取消会保留已经完成的转换。

在 Sprite Editor 中也可以检查生成的四个边距。[Unity 6.3 九宫切片说明](https://docs.unity.com/en-us/engine/6000.3/manual/unity2d/sprite/9-slice/set-sprite-9slicing)

## 参数

| 参数 | 默认值 | 作用 |
| --- | --- | --- |
| 像素容差 | 2（0–20） | RGBA 每个通道允许的最大差值。0 要求可见像素完全一致。 |
| 边缘缓冲 | 1 px（0–10） | 从稳定区域的每一侧向内缩进，给阴影和装饰多留一些像素。 |
| 保留中心 | 2 px（1–5） | 每个可压缩方向保留的中心像素数。双向切割时默认保留 2 × 2 像素。 |

参数保存在当前用户的本项目偏好中。改动参数后重新分析即可查看新的切线。

## 切割规则

- 每一行或列同时和前一条、当前候选段的起点比较，避免把相邻像素色差很小的长渐变整段裁掉。候选段按长度、平滑度和距图心的位置评分。
- 使用源 Alpha 时，完全透明像素的隐藏 RGB 不参与差异判断。整条透明的外侧留白不能单独成为伸缩区。空心边框仍可通过上下边、左右边的可见像素识别。导入器忽略或重映射 Alpha 时，会比较完整 RGBA。
- 横纵分别识别。只有列重复时保留整张图的高度，上下边距为 0，适合固定高度、横向拉宽的斜边标签。只有行重复时保留原宽，左右边距为 0。两个方向都有稳定区时可同时拉宽和拉高。
- 至少一个方向需要容得下缓冲和保留像素，并且能缩短。输出宽度等于左边距加保留的中心宽度加右边距，高度同理。切线穿过文字、Logo 或重要装饰时，可取消勾选。
- 处理普通 2D 纹理和 Single Sprite 的静态 PNG，支持每通道最多 8 位。已有 Border、多 Sprite 切片、辅助纹理、只读文件和无合适稳定区的图片会显示跳过原因。分析直接读取源文件，无需开启 Read/Write。
- 应用前重新核对源文件和导入器。单图重导入失败时会尝试还原原图和导入设置，再继续处理后续图片。PNG 重新编码会移除源文件中的文本、色彩配置等附加信息。

## 从编辑器脚本调用

PSD 转 UGUI 等导入工具可以直接处理内存中可读取的图层。调用方的 Editor 程序集可引用 `ZStudio.UniKit.AutoNineSlicer.Editor`。下面的函数返回压缩后的 PNG 字节及边距，无合适中心时返回空字节引用。

```csharp
using UnityEngine;
using ZStudio.UniKit.AutoNineSlicer.Editor;

static (byte[] Png, Vector4 Border) ConvertLayer(Texture2D layer) {
    var sliced = Slicer.Slice(layer, SliceOptions.Default);
    
    if (sliced.Texture == null) {
        return (null, Vector4.zero);
    }

    try {
        return (sliced.Texture.EncodeToPNG(), sliced.Border);
    } finally {
        Object.DestroyImmediate(sliced.Texture);
    }
}
```
