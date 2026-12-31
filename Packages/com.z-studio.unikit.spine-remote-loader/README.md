# SpineRemoteLoader

把 Spine 导出的骨骼、图集和图片放到服务器，Unity 运行时按地址下载并播放。支持 UI 和场景动画、多张图集图片、内存缓存、取消与失败重试。

**第一次使用，推荐直接挂 `SpineRemotePlayer` 组件，不需要写代码。**

## 1. 准备资源

需要 **Unity 6（6000.0+）** 和 **spine-unity 4.2**。Spine 导出版本应与项目内的运行时版本一致；本库不会转换骨骼版本。

将同一次导出的文件一起上传，例如：

```text
https://example.com/spine/hero/
├── hero.skel           ← 或 hero.json，两种骨骼格式选一种
├── hero.atlas
├── hero.png            ← 实际图片名以 atlas 内容为准
└── hero_2.png          ← 多页图集才有
```

URL 可以填写：

```text
https://example.com/spine/hero/hero.skel    自动识别二进制格式
https://example.com/spine/hero/hero.json    自动识别 JSON 格式
https://example.com/spine/hero/hero         默认使用二进制，也可在配置里选 JSON
```

不要填目录、`.atlas` 或 `.png` 地址。上面的 `example.com` 是占位地址，使用时替换为自己的真实地址。

骨骼与 atlas 同名并放在同一目录。图片按 atlas 声明的路径下载，支持子目录，保留文件名大小写，不要求与骨骼同名。

## 2. 不写代码：挂组件

1. **显示在 UI 中**：在 Canvas 下创建空的 UI 物体，添加 `SpineRemotePlayer`。
2. **显示在场景中**：在场景中创建空物体，添加 `SpineRemotePlayer`，确保相机能看到该位置。
3. 在「资源 URL」填写真实地址。动画名留空，会播放第一个动画。
4. 点击 Unity 的运行按钮。默认自动加载并循环播放。

「渲染模式」保持「自动」即可：父节点位于 Canvas 下使用 `SkeletonGraphic`，其他位置使用 `SkeletonAnimation`。「父节点」留空时，动画会创建在当前物体下面。

- **播放 / 重播**：运行时打开组件右上角菜单，选择「播放 / 重新加载」。
- **停止**：同一菜单选择「停止播放」。停止会取消当前加载、清理播放物体，并保留下载缓存。
- **绑定按钮**：把播放器拖到 UI Button 的 `OnClick`，选择 `SpineRemotePlayer.Play()` 或 `Stop()`。
- **切换资源**：代码中修改 `player.Url`，然后调用 `player.Play()`。
- **调整大小**：「骨骼缩放」为 0 时使用 Spine 原生默认值 0.01。UI 还会应用 Canvas 的像素比例，通常无需修改；也可填正数，或调整父物体的缩放。

组件被销毁时会自动停止。禁用组件或隐藏物体不会主动释放资源；希望停止时请调用 `Stop()`。

## 3. 写代码：加载、播放与释放的完整示例

业务脚本使用 `using ZStudio.UniKit.Spine;`。自定义程序集仍引用 `ZStudio.Unikit.SpineRemoteLoader`，注意程序集名称中的 `Unikit` 保留原有大小写。

1. **准备脚本**：UPM 安装时，在 Package Manager 导入「快速开始示例」；直接放在 Assets 下安装时，将 `Samples~/Demo` 复制到 `Assets/SpineRemoteDemo`。Unity 会忽略带 `~` 的目录，需要复制出来才能挂载脚本。
2. **挂到空物体上**：添加 `SpineRemoteSample`。显示 UI 就把空物体放在 Canvas 下；显示场景动画就放在场景中，并确保相机能看到它。
3. **填写地址**：在「资源 URL」填写自己的完整 `.skel` 或 `.json` 地址。「动画名」先留空，会播放第一个动画。
4. **点击运行**：自动下载、创建并循环播放。动画会创建在这个空物体下面。

下面是 `Samples~/Demo/SpineRemoteSample.cs` 的完整代码。如果不导入示例，也可以新建同名脚本 `SpineRemoteSample.cs`，直接复制使用：

```csharp
using UnityEngine;

namespace ZStudio.UniKit.Spine.Samples {
    /// <summary>完整示例：填写 URL，运行后加载并播放，销毁时释放实例和下载缓存。</summary>
    public sealed class SpineRemoteSample : MonoBehaviour {
        [SerializeField, InspectorName("资源 URL"), Tooltip("填写你自己的完整 .skel 或 .json 地址。")]
        private string m_Url;

        [SerializeField, InspectorName("动画名"), Tooltip("留空播放第一个动画，也可以填写资源中存在的动画名。")]
        private string m_AnimationName;

        private SpineRemoteLoader m_Loader;
        private SpineRemoteLoadResult m_Result;

        private async void Start() {
            m_Loader = SpineRemoteLoader.Shared;

            // 下载资源，创建在当前物体下面，并自动循环播放。
            // 当前物体销毁时，会取消尚未完成的加载。
            m_Result = await m_Loader.LoadAndPlayAsync(
                m_Url,
                transform,
                m_AnimationName,
                destroyCancellationToken
            );

            if (!m_Result.success && !m_Result.canceled) {
                Debug.LogError("Spine 加载失败：" + m_Result.error, this);
            }
        }

        private void OnDestroy() {
            if (m_Result == null) {
                return;
            }

            // 停止播放，销毁动画物体及其材质等实例资源。
            m_Result.Dispose();

            // 同时清理这一组下载缓存。
            m_Loader.ReleaseCache(m_Result.cacheKey);
        }
    }
}
```

**怎样释放？** 运行时销毁挂着脚本的空物体，或切换场景让它随场景销毁，就会执行 `OnDestroy()`。在自己的脚本中主动销毁当前物体，可以调用 `Destroy(gameObject);`。只隐藏物体或禁用组件不会触发销毁。

示例中的 `Dispose()` 清理播放实例，`ReleaseCache()` 清理这一组下载缓存。希望下次播放时复用缓存，可以去掉 `ReleaseCache()` 这一行。

「动画名」可填写资源里存在的名字，例如 `idle`。名字填错时，失败结果会列出可用动画；资源没有动画且名字留空时显示初始姿势。

加载方法返回成功、失败或取消的结果。正常的加载失败不会向调用方抛出异常。调用方无需自己创建纹理、材质或管理引用计数。

## 4. 需要更多控制时

```csharp
var result = await SpineRemoteLoader.Shared.LoadAndPlayAsync(new SpineRemoteLoadOptions {
    url = "https://example.com/spine/hero/hero.json",
    parent = transform,
    animationName = "idle",                   // 留空播放第一个
    loop = true,
    renderMode = ESpineRenderMode.Auto,
    timeoutSeconds = 30,                      // 每个文件、每次请求的超时
    retryCount = 2,                            // 失败后最多再尝试 2 次
    progress = new System.Progress<float>(p => Debug.Log($"下载进度：{p:P0}")),
    cancellationToken = destroyCancellationToken
});

if (result.success) {
    // 两种组件只有对应模式的那个非空，可继续用 Spine 自己的 API。
    var graphic = result.SkeletonGraphic;
    var animation = result.SkeletonAnimation;
}
```

进度是按文件阶段估算的 0～1，表示下载进度，不是字节级进度。重试间隔按真实时间计算，游戏暂停时也能继续。所有方法在 Unity 主线程调用。

### 图片地址不符合默认规则

只有服务器上的实际图片地址与 atlas 声明不一致时，才需要设置 `pageImageUrls`。按 atlas 页的顺序填写，某项留空就使用默认地址：

```csharp
options.pageImageUrls = new[] {
    "https://example.com/images/custom.png"
};
```

基础 URL 的查询参数会传给骨骼、atlas 和默认图片地址，例如 `hero.json?token=abc`。自定义图片 URL 按原值使用，需自行带上认证参数。如果签名只适用于某一个文件，应使用自定义下载器处理各文件认证。

### 缓存与释放

默认只做**内存缓存**，不写磁盘，退出应用后不保留。

| 需要做什么 | 调用 |
| --- | --- |
| 停止一个实例并清理它 | `result.Dispose()`，重复调用安全 |
| 直接销毁播放物体 | `Destroy(result.gameObject)`，实例资源会自动清理 |
| 清理某一组下载缓存 | `loader.ReleaseCache(result.cacheKey)` |
| 清空已完成的下载缓存 | `loader.ReleaseAll()` |
| 播放器停止后清理它上次用过的缓存 | `player.ReleaseCache()` |

清理缓存不会破坏还在播放的实例；最后一个实例释放后，共享纹理才会销毁。`ReleaseAll()` 不取消正在下载的请求，它们完成后仍可写入缓存。缓存键包括地址、骨骼格式、透明度模式和自定义图片地址。

同一资源的并发请求会共用下载。每个调用可独立取消；所有等待者都取消时才取消实际下载。关闭 `useMemoryCache` 时不读取或保留缓存，当前仍可与同资源的其他请求共用下载。

### 提前下载，稍后创建

```csharp
var loader = SpineRemoteLoader.Shared;
var options = new SpineRemoteLoadOptions {
    url = "https://example.com/spine/hero/hero.json",
    cancellationToken = destroyCancellationToken
};

if (await loader.PrewarmAsync(options)) {
    options.parent = transform;
    var result = loader.CreateInstance(SpineRemoteLoader.GetCacheKey(options), options);
    // 使用结束后 result.Dispose()。
}
```

预热不需要父节点，也不创建物体，始终写入缓存。之后再次 `LoadAndPlayAsync` 也会命中缓存。

### 自定义下载器 / 独立缓存

实现 `ISpineDownloader.GetBytesAsync`，在里面完成**一次**请求：返回文件字节，失败返回 null 或抛出异常，取消抛出 `OperationCanceledException`。重试由库统一处理。

```csharp
var loader = new SpineRemoteLoader(myDownloader); // 拥有独立缓存
// 或更换共享实例的下载器：
SpineRemoteLoader.Shared.Downloader = myDownloader;
```

已有代码可继续使用 `ISpineRemoteLoader`、`Release(result)` 和原有 options 字段。`Release(result)` 与 `result.Dispose()` 等效。`Shared` 也可替换；每个结果自己管理资源，释放不依赖当前的 Shared。

## 常见问题

| 问题 | 检查方式 |
| --- | --- |
| 下载失败 / HTTP 404 | 看 `result.error` 中的具体文件地址；检查骨骼、atlas、所有图片是否上传，以及文件名大小写 |
| 骨骼解析失败 | 错误中会列出文件地址、可读取的导出版本以及具体解析原因；确认骨骼、atlas、图片来自同一次导出 |
| 动画名不存在 | 清空动画名先试播，或使用错误信息列出的名字 |
| UI 看不见 | 确认物体位于 Canvas 下、父节点可见、位置在屏幕内；检查缩放和遮罩 |
| 场景动画看不见 | 检查相机位置、裁剪范围、物体位置和缩放；渲染管线需支持所选 Spine Shader |
| 边缘发黑 / 发白 | 确认 atlas 和 PNG 来自同一次导出；旧 atlas 没有 pma 字段时，在组件中指定透明度模式，或设置 `options.pmaMode` |
| 自定义 Shader 打包后变粉 | 包内默认材质会保留 UI/场景的 PMA 与直通 Alpha 变体；使用 `spineShader` 自定义效果时，需自行保留该 Shader 和所需变体 |
| WebGL 下载被拦截 | 服务器需允许跨域访问（CORS），HTTPS 页面应使用 HTTPS 资源 |

目前支持 PNG 图集页。使用特殊混合模式、自定义渲染效果时，可能需要项目自己的材质或 Shader 配置。

## 想读或修改源码，从哪里开始

```text
SpineRemotePlayer       Inspector 配置、播放、停止
        ↓
SpineRemoteLoader       对外 API，协调下载、缓存和实例
        ├── SpineRemoteFetcher       拼接文件地址，下载骨骼、atlas 和图片
        │       └── SpineRemoteDownloader    统一失败重试
        │               └── ISpineDownloader / UnityWebRequestSpineDownloader
        ├── SpineRemoteCache         保存共享资源
        └── SpineAssetFactory        解码图片，创建材质和 Spine 组件
                └── SpineRemoteLoadResult.Dispose() / SpineRemoteInstance
                                             清理实例资源
```

`Samples~/Demo/SpineRemoteSample.cs` 是上面的完整示例；`MinimalRemoteSpine.cs` 演示如何取得 `SkeletonGraphic`，供已有 Spine 代码继续操作。两个示例都复用正式加载器。

日志等级可通过 `SpineRemoteLog.sLevel = ESpineLogLevel.Verbose` 调整，默认仅输出警告及错误。
