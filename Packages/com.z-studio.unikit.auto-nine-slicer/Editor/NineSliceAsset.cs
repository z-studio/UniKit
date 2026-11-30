using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ZStudio.UniKit.AutoNineSlicer.Editor {
    internal enum SliceStatus {
        Ready,
        Skipped,
        Applied,
        Failed
    }

    /// <summary>批量预览只保存方案。应用时重新读取原文件，核对后才写入。</summary>
    internal sealed class NineSliceAsset {
        public readonly string Path;
        public NineSliceLayout Layout { get; private set; }
        public SliceStatus Status { get; private set; }
        public string Message { get; private set; }
        public bool Included;

        private readonly string m_Guid;
        private Hash128 m_SourceHash;
        private bool m_UsesSourceAlpha;

        private NineSliceAsset(string path) {
            Path = path;
            m_Guid = AssetDatabase.AssetPathToGUID(path);
        }

        public static NineSliceAsset Analyze(string path, SliceOptions options) {
            var asset = new NineSliceAsset(path);

            try {
                var reason = CheckImporter(path, out var importer);

                if (reason != null) {
                    asset.SetStatus(SliceStatus.Skipped, reason);
                    return asset;
                }

                var bytes = File.ReadAllBytes(path);
                reason = CheckPng(bytes);

                if (reason != null) {
                    asset.SetStatus(SliceStatus.Skipped, reason);
                    return asset;
                }

                var pixels = Decode(bytes, out var width, out var height);
                
                // 忽略或重映射源 Alpha 时，透明像素中的 RGB 也可能实际显示。
                var useSourceAlpha = UsesSourceAlpha(importer);

                if (!NineSliceLayout.TryFind(pixels, width, height, options, out var layout, out reason, useSourceAlpha)) {
                    asset.SetStatus(SliceStatus.Skipped, reason);
                    return asset;
                }

                asset.m_SourceHash = Hash128.Compute(bytes);
                asset.m_UsesSourceAlpha = useSourceAlpha;
                asset.Layout = layout;
                asset.SetStatus(SliceStatus.Ready, "待转换");
            } catch (Exception ex) {
                asset.SetStatus(SliceStatus.Failed, ex.Message);
            }

            return asset;
        }

        public void Apply() {
            if (Status != SliceStatus.Ready || !Included) {
                return;
            }

            try {
                var reason = CheckImporter(Path, out var importer);

                if (reason != null) {
                    SetStatus(SliceStatus.Skipped, reason);
                    return;
                }

                var bytes = File.ReadAllBytes(Path);

                if (AssetDatabase.GUIDToAssetPath(m_Guid) != Path || Hash128.Compute(bytes) != m_SourceHash ||
                    UsesSourceAlpha(importer) != m_UsesSourceAlpha) {
                    SetStatus(SliceStatus.Skipped, "预览后源文件或透明度设置已改变，请重新分析。");
                    return;
                }

                var pixels = Decode(bytes, out _, out _);
                ReplaceAndReimport(importer, Encode(pixels));
                SetStatus(SliceStatus.Applied, "已转换");
            } catch (Exception ex) {
                SetStatus(SliceStatus.Failed, ex.Message);
            }
        }

        private void SetStatus(SliceStatus status, string message) {
            Status = status;
            Message = message;
            Included = status == SliceStatus.Ready;
        }

        public void Skip(string reason) {
            if (Status == SliceStatus.Ready) {
                SetStatus(SliceStatus.Skipped, reason);
            }
        }

        private static string CheckImporter(string path, out TextureImporter importer) {
            importer = AssetImporter.GetAtPath(path) as TextureImporter;

            if (!path.StartsWith("Assets/", StringComparison.Ordinal) ||
                !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || importer == null) {
                return "请选择 Assets 下的 PNG 图片。";
            }

            if (importer.textureShape != TextureImporterShape.Texture2D ||
                (importer.textureType != TextureImporterType.Default &&
                 importer.textureType != TextureImporterType.Sprite)) {
                return "仅支持普通 2D 纹理和 Sprite。";
            }

            if (importer.textureType == TextureImporterType.Sprite &&
                importer.spriteImportMode != SpriteImportMode.Single) {
                return "已有多 Sprite 或多边形切片。";
            }

            if (importer.spriteBorder != Vector4.zero) {
                return "已有九宫边距。";
            }

            if (importer.secondarySpriteTextures is { Length: > 0 }) {
                return "此 Sprite 关联了需要同步裁剪的辅助纹理。";
            }

            if (!AssetDatabase.IsOpenForEdit(path) || !AssetDatabase.IsOpenForEdit(path + ".meta") ||
                new FileInfo(path).IsReadOnly || new FileInfo(path + ".meta").IsReadOnly) {
                return "源图片或导入设置为只读。";
            }

            return null;
        }

        private static bool UsesSourceAlpha(TextureImporter importer) {
            return importer.alphaSource == TextureImporterAlphaSource.FromInput &&
                   importer.swizzleA == TextureImporterSwizzle.A;
        }

        private static string CheckPng(byte[] bytes) {
            if (bytes.Length < 33 || BinaryPrimitives.ReadUInt64BigEndian(bytes) != 0x89504E470D0A1A0AUL) {
                throw new InvalidDataException("文件缺少有效的 PNG 头。");
            }

            if (bytes[24] > 8) {
                return "高位深 PNG 需要保留原有色深。";
            }

            // APNG 的 acTL 块在首个 IDAT 之前。重编码会丢失后续帧。
            var offset = 8;

            while (offset <= bytes.Length - 12) {
                var length = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(offset, 4));

                if (length < 0 || length > bytes.Length - offset - 12) {
                    throw new InvalidDataException("PNG 数据块不完整。");
                }

                switch (Encoding.ASCII.GetString(bytes, offset + 4, 4)) {
                    case "acTL": return "动画 PNG 包含多帧。";
                    case "IDAT": return null;
                }

                offset += length + 12;
            }

            throw new InvalidDataException("PNG 缺少像素数据。");
        }

        private static Color32[] Decode(byte[] bytes, out int width, out int height) {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);

            try {
                if (!texture.LoadImage(bytes)) {
                    throw new InvalidDataException("无法解码 PNG 像素。");
                }

                width = texture.width;
                height = texture.height;

                if (width != BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4)) ||
                    height != BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4))) {
                    throw new InvalidDataException("解码尺寸与原 PNG 不符。");
                }

                return texture.GetPixels32();
            } finally {
                Object.DestroyImmediate(texture);
            }
        }

        private byte[] Encode(Color32[] pixels) {
            var texture = Layout.CreateTexture(pixels, true);

            try {
                return texture.EncodeToPNG();
            } finally {
                Object.DestroyImmediate(texture);
            }
        }

        private void ReplaceAndReimport(TextureImporter importer, byte[] png) {
            var original = new TextureImporterSettings();
            importer.ReadTextureSettings(original);
            
            var sliced = new TextureImporterSettings();
            original.CopyTo(sliced);
            sliced.textureType = TextureImporterType.Sprite;
            sliced.spriteMode = (int)SpriteImportMode.Single;
            sliced.spriteMeshType = SpriteMeshType.FullRect;
            sliced.npotScale = TextureImporterNPOTScale.None;
            sliced.spriteBorder = Layout.Border;

            // 同目录替换能保留 .meta 和 GUID。以 ~ 结尾的临时文件不被 Unity 导入。
            var temporary = Path + "." + Guid.NewGuid().ToString("N") + "~";
            var backup = temporary + ".original~";

            try {
                File.WriteAllBytes(temporary, png);
                File.Replace(temporary, Path, backup);

                try {
                    importer.SetTextureSettings(sliced);
                    importer.SaveAndReimport();
                    
                    var imported = (TextureImporter)AssetImporter.GetAtPath(Path);
                    imported.GetSourceTextureWidthAndHeight(out var width, out var height);
                    
                    var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Path);

                    if (width != Layout.OutputWidth || height != Layout.OutputHeight ||
                        imported.spriteBorder != Layout.Border || sprite == null || sprite.border == Vector4.zero) {
                        throw new IOException("重导入的 Sprite 尺寸或边距与预览不符。");
                    }
                } catch (Exception importError) {
                    try {
                        File.Replace(backup, Path, null);
                        var restored = (TextureImporter)AssetImporter.GetAtPath(Path);
                        restored.SetTextureSettings(original);
                        restored.SaveAndReimport();
                    } catch (Exception restoreError) {
                        var recovery = File.Exists(backup) ? $"原 PNG 备份位于 {backup}" : "请检查原图的导入设置";
                        throw new IOException($"转换失败，恢复时遇到错误：{restoreError.Message}。{recovery}。", importError);
                    }

                    throw new IOException($"已还原原图和导入设置。{importError.Message}", importError);
                }

                File.Delete(backup);
            } finally {
                File.Delete(temporary);
            }
        }
    }
}