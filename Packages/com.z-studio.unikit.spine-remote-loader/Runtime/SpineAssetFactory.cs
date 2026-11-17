using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Spine;
using Spine.Unity;
using UnityEngine;

namespace ZStudio.Unikit.SpineRemoteLoader {
    /// <summary>把下载好的字节转为共享资源，再创建每个播放物体独有的 Spine 组件和材质。</summary>
    internal static class SpineAssetFactory {
        public static SpineRemoteCacheEntry BuildEntry(SpineRemoteRawData raw,
            SpineRemoteLoadOptions options,
            string cacheKey) {
            if (raw == null || !raw.IsValid()) {
                throw new InvalidOperationException("下载的 Spine 数据不完整，请检查骨骼、atlas 和图片文件。");
            }

            var textures = new Texture2D[raw.pages.Count];

            var entry = new SpineRemoteCacheEntry(cacheKey,
                new TextAsset(raw.skeletonBytes) { name = $"runtime.{raw.skeletonExtension}" },
                new TextAsset(raw.atlasText) { name = "runtime.atlas" },
                textures,
                ResolvePremultiplyAlpha(options, raw.atlasText)) { sourceUrl = options.url };

            try {
                for (var i = 0; i < raw.pages.Count; i++) {
                    var page = raw.pages[i];

                    // 先保存引用，解码失败时也能回收这张纹理。
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                    textures[i] = texture;

                    if (!texture.LoadImage(page.pngBytes)) {
                        throw new InvalidOperationException($"图片无法解码：{page.name}.png，请确认服务器返回的是 PNG 文件。");
                    }

                    texture.name = page.name;
                }

                return entry;
            } catch {
                entry.DestroyShared();
                throw;
            }
        }

        public static SpineRemoteLoadResult CreateInstance(SpineRemoteCacheEntry entry,
            SpineRemoteLoadOptions options,
            string cacheKey) {
            var result = new SpineRemoteLoadResult { cacheKey = cacheKey, entry = entry };
            entry.Retain();

            try {
                var isUI = options.renderMode == SpineRenderMode.Graphic;

                // 每张图集页对应一份材质。直接传材质给 Spine，所有权清晰，失败时也便于清理。
                var pageMaterials = new Material[entry.textures.Length];
                result.materials = pageMaterials;

                for (var i = 0; i < pageMaterials.Length; i++) {
                    pageMaterials[i] = CreateMaterial(options.spineShader, entry.premultiplyAlpha, isUI);
                    pageMaterials[i].name = entry.textures[i].name;
                    pageMaterials[i].mainTexture = entry.textures[i];
                }

                result.atlasAsset = SpineAtlasAsset.CreateRuntimeInstance(entry.atlasText, pageMaterials, false,
                    _ => new PageTextureLoader(pageMaterials));

                if (result.atlasAsset.GetAtlas() == null) {
                    throw new InvalidOperationException("atlas 解析失败，请确认 atlas 和图片来自同一次 Spine 导出。");
                }

                // 与 Spine 原生默认值一致；SkeletonGraphic 还会乘 Canvas.referencePixelsPerUnit。
                var scale = options.scale > 0f ? options.scale : 0.01f;
                result.skeletonDataAsset = SkeletonDataAsset.CreateRuntimeInstance(
                    entry.skeletonData, result.atlasAsset, false, scale);

                var skeletonData = result.skeletonDataAsset.GetSkeletonData(true);

                if (skeletonData == null) {
                    throw new InvalidOperationException(DescribeSkeletonFailure(entry, result.atlasAsset.GetAtlas(),
                        scale));
                }

                result.gameObject = isUI
                    ? new GameObject("Remote Spine", typeof(RectTransform))
                    : new GameObject("Remote Spine");

                // 在挂到可能隐藏的父节点前添加，确保生命周期组件至少激活过一次。
                result.gameObject.AddComponent<SpineRemoteInstance>().result = result;
                result.gameObject.transform.SetParent(options.parent, false);

                if (isUI) {
                    var graphic = result.gameObject.AddComponent<SkeletonGraphic>();
                    graphic.skeletonDataAsset = result.skeletonDataAsset;
                    graphic.material = pageMaterials[0];
                    graphic.raycastTarget = false;
                    graphic.allowMultipleCanvasRenderers = pageMaterials.Length > 1;
                    graphic.MeshGenerator.settings.pmaVertexColors = true;
                    graphic.MeshGenerator.settings.canvasGroupCompatible = true;
                    graphic.Initialize(false);
                    result.skeletonComponent = graphic;
                    Play(graphic.AnimationState, skeletonData, options);
                } else {
                    var animation = result.gameObject.AddComponent<SkeletonAnimation>();
                    animation.skeletonDataAsset = result.skeletonDataAsset;
                    animation.pmaVertexColors = true;
                    animation.Initialize(false);
                    result.skeletonComponent = animation;
                    Play(animation.AnimationState, skeletonData, options);
                }

                result.success = true;
                return result;
            } catch (Exception e) {
                result.Dispose();
                return SpineRemoteLoadResult.Fail(e.Message, cacheKey);
            }
        }

        private static void Play(Spine.AnimationState state, SkeletonData data, SpineRemoteLoadOptions options) {
            if (state == null) {
                throw new InvalidOperationException("Spine 组件初始化失败，无法播放动画。");
            }

            var name = options.animationName;

            if (string.IsNullOrWhiteSpace(name)) {
                // 只有骨骼、没有动画时保留初始姿势，同样可以正常显示。
                if (data.Animations.Count == 0) {
                    return;
                }

                name = data.Animations.Items[0].Name;
            }

            if (data.FindAnimation(name) == null) {
                var available = new List<string>();

                foreach (var animation in data.Animations) {
                    available.Add(animation.Name);
                }

                throw new InvalidOperationException($"找不到动画“{name}”。可用动画：{string.Join(", ", available)}。留空可播放第一个动画。");
            }

            state.SetAnimation(0, name, options.loop);
        }

        private static Material CreateMaterial(Shader customShader, bool premultiplyAlpha, bool isUI) {
            Material material;

            if (customShader != null) {
                material = new Material(customShader);
            } else {
                // 四份小材质直接引用默认 Shader 和所需变体，Resources 会随构建保留它们。
                var path = $"SpineRemoteLoader/{(isUI ? "UI" : "Scene")}{(premultiplyAlpha ? "Pma" : "Straight")}";
                var template = Resources.Load<Material>(path);

                if (template == null || template.shader == null) {
                    throw new InvalidOperationException(
                        $"默认材质缺失：Resources/{path}。请完整导入 SpineRemoteLoader 和 spine-unity。");
                }

                material = new Material(template);
            }

            if (material.HasProperty("_StraightAlphaInput")) {
                material.SetFloat("_StraightAlphaInput", premultiplyAlpha ? 0f : 1f);

                if (!premultiplyAlpha) {
                    material.EnableKeyword("_STRAIGHT_ALPHA_INPUT");
                } else {
                    material.DisableKeyword("_STRAIGHT_ALPHA_INPUT");
                }
            }

            if (isUI && material.HasProperty("_CanvasGroupCompatible")) {
                material.SetFloat("_CanvasGroupCompatible", 1f);
                material.EnableKeyword("_CANVAS_GROUP_COMPATIBLE");
            }

            return material;
        }

        // SkeletonDataAsset 会吞掉解析异常。只在失败后重新诊断，正常加载不会重复解析。
        private static string DescribeSkeletonFailure(SpineRemoteCacheEntry entry, Atlas atlas, float scale) {
            var binary = entry.skeletonData.name.EndsWith(".skel", StringComparison.Ordinal);
            string version = null;
            var reason = "Spine 未返回有效的骨骼数据。";

            try {
                var loader = new AtlasAttachmentLoader(atlas);

                if (binary) {
                    using var stream = new MemoryStream(entry.skeletonData.bytes);
                    version = SkeletonBinary.GetVersionString(stream);
                    stream.Position = 0;
                    new SkeletonBinary(loader) { Scale = scale }.ReadSkeletonData(stream);
                } else {
                    var text = entry.skeletonData.text;
                    var match = Regex.Match(text, "\"spine\"\\s*:\\s*\"([^\"]+)\"");

                    if (match.Success) {
                        version = match.Groups[1].Value;
                    }

                    using var reader = new StringReader(text);
                    new SkeletonJson(loader) { Scale = scale }.ReadSkeletonData(reader);
                }
            } catch (Exception e) {
                reason = e.Message;

                while (e.InnerException != null) {
                    e = e.InnerException;
                    reason += " → " + e.Message;
                }
            }

            var url = string.IsNullOrEmpty(entry.sourceUrl) ? entry.skeletonData.name
                : SpineRemoteFetcher.WithExtension(entry.sourceUrl, binary ? "skel" : "json");
            return
                $"骨骼解析失败：{url}\n格式：{(binary ? ".skel" : ".json")}；导出版本：{version ?? "未能读取"}；本库支持：Spine 4.2。\n原因：{reason}\n请确认骨骼、atlas 和图片来自同一次导出，且导出版本与项目内运行时一致。";
        }

        // 按 atlas 的完整页名绑定，目录不同但文件名相同的图集页也不会混淆。
        private sealed class PageTextureLoader : TextureLoader {
            private readonly Material[] m_Materials;
            public PageTextureLoader(Material[] materials) => m_Materials = materials;

            public void Load(AtlasPage page, string path) {
                var name = page.name.Substring(0, page.name.LastIndexOf('.'));

                foreach (var material in m_Materials) {
                    if (material.name != name) {
                        continue;
                    }

                    page.rendererObject = material;

                    if (page.width == 0 || page.height == 0) {
                        page.width = material.mainTexture.width;
                        page.height = material.mainTexture.height;
                    }

                    return;
                }

                throw new FormatException($"图集页“{page.name}”没有匹配的纹理。");
            }

            public void Unload(object texture) {
                // TextureLoader 接口要求实现；这里只绑定外部传入的材质，不负责销毁。
                // 材质由 SpineRemoteLoadResult.Dispose() 释放，共享纹理由缓存引用归零后释放。
            }
        }

        private static bool ResolvePremultiplyAlpha(SpineRemoteLoadOptions options, string atlasText) {
            return options.pmaMode switch {
                SpinePmaMode.ForceOn => true,
                SpinePmaMode.ForceOff => false,
                _ => SpineAtlasPageParser.DetectPremultiplyAlpha(atlasText)
            };
        }
    }
}