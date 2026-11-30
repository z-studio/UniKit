using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace ZStudio.UniKit.AutoNineSlicer.Editor {
    internal sealed class AutoNineSlicerWindow : EditorWindow {
        private const string k_ContextMenu = "Assets/转换成9宫图";
        private readonly List<NineSliceAsset> m_Assets = new();
        private SliceOptions m_Options;
        private int m_Selected;
        private Vector2 m_ListScroll;
        private string m_Summary;
        private long m_AnalysisMs;

        private static string PrefsKey => "ZStudio.UniKit.AutoNineSlicer." + Application.dataPath + ".";

        [MenuItem("Tools/UniKit/Auto 9-Slicer", priority = 821)]
        private static void Open() {
            GetWindow<AutoNineSlicerWindow>("UI 九宫切割");
        }

        [MenuItem(k_ContextMenu, priority = 1)]
        private static void OpenSelection() {
            GetWindow<AutoNineSlicerWindow>("UI 九宫切割").AnalyzeSelection();
        }

        [MenuItem(k_ContextMenu, true)]
        private static bool HasTextureSelection() {
            return Selection.assetGUIDs.Any(guid =>
                AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) is TextureImporter);
        }

        private void OnEnable() {
            minSize = new Vector2(650, 430);
            var defaults = SliceOptions.Default;
            m_Options = new SliceOptions(EditorPrefs.GetInt(PrefsKey + "Tolerance", defaults.Tolerance),
                EditorPrefs.GetInt(PrefsKey + "Margin", defaults.Margin),
                EditorPrefs.GetInt(PrefsKey + "CenterSize", defaults.CenterSize));
            m_Summary = null;
        }

        private void OnSelectionChange() {
            Repaint();
        }

        private void OnGUI() {
            EditorGUI.BeginChangeCheck();
            var tolerance = EditorGUILayout.IntSlider(new GUIContent("像素容差", "RGBA 各通道允许的最大差值。"),
                m_Options.Tolerance, 0, 20);
            var margin = EditorGUILayout.IntSlider(new GUIContent("边缘缓冲（px）", "稳定区的每一侧保留多少像素作为边框。"),
                m_Options.Margin, 0, 10);
            var size = EditorGUILayout.IntSlider(new GUIContent("保留中心（px）", "每个可压缩方向保留的中心像素数。"),
                m_Options.CenterSize, 1, 5);

            if (EditorGUI.EndChangeCheck()) {
                m_Options = new SliceOptions(tolerance, margin, size);
                EditorPrefs.SetInt(PrefsKey + "Tolerance", tolerance);
                EditorPrefs.SetInt(PrefsKey + "Margin", margin);
                EditorPrefs.SetInt(PrefsKey + "CenterSize", size);
                m_Assets.Clear();
                m_Summary = "参数已更改，请重新分析选中的图片。";
            }

            using (new EditorGUI.DisabledScope(Selection.assetGUIDs.Length == 0)) {
                if (GUILayout.Button("分析 Project 中选中的资源")) {
                    AnalyzeSelection();
                    GUIUtility.ExitGUI();
                }
            }

            if (m_Assets.Count == 0) {
                EditorGUILayout.HelpBox(m_Summary ?? "在 Project 窗口选择一张或多张 UI 图片，可用右键「转换成9宫图」直接预览。",
                    MessageType.Info);
                return;
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField(m_Summary, EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope()) {
                DrawAssetList();
                DrawPreview(m_Assets[m_Selected]);
            }

            var count = m_Assets.Count(asset => asset.Included);

            using (new EditorGUI.DisabledScope(count == 0)) {
                if (GUILayout.Button($"应用到勾选的 {count} 张原图", GUILayout.Height(28)) &&
                    EditorUtility.DisplayDialog("确认转换成九宫图",
                        $"将原位覆盖 {count} 张 PNG，写入 Sprite 边距并重新导入。需要恢复原尺寸时，请使用原图备份或版本控制。",
                        "确认覆盖", "取消")) {
                    ApplySelection();
                    GUIUtility.ExitGUI();
                }
            }
        }

        private void AnalyzeSelection() {
            var paths = Selection.assetGUIDs.Select(guid => AssetDatabase.GUIDToAssetPath(guid)).Distinct().ToArray();
            m_Assets.Clear();
            m_Selected = 0;
            m_ListScroll = Vector2.zero;
            var timer = Stopwatch.StartNew();

            try {
                for (var i = 0; i < paths.Length; i++) {
                    if (EditorUtility.DisplayCancelableProgressBar("分析九宫稳定区", paths[i], (float)i / paths.Length)) {
                        m_Assets.Clear();
                        m_Summary = "已取消分析。";
                        return;
                    }

                    m_Assets.Add(NineSliceAsset.Analyze(paths[i], m_Options));
                }
            } finally {
                EditorUtility.ClearProgressBar();
                m_AnalysisMs = timer.ElapsedMilliseconds;
                Repaint();
            }

            var ready = m_Assets.FindIndex(asset => asset.Status == SliceStatus.Ready);
            m_Selected = Mathf.Max(0, ready);
            m_Summary = $"共 {paths.Length} 项，{m_Assets.Count(asset => asset.Included)} 张可转换";

            if (ready < 0 && paths.Length > 0) {
                LogResult(m_AnalysisMs);
            }
        }

        private void DrawAssetList() {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(position.width * 0.32f))) {
                m_ListScroll = EditorGUILayout.BeginScrollView(m_ListScroll);

                for (var i = 0; i < m_Assets.Count; i++) {
                    var asset = m_Assets[i];

                    using (new EditorGUILayout.HorizontalScope()) {
                        using (new EditorGUI.DisabledScope(asset.Status != SliceStatus.Ready)) {
                            asset.Included = EditorGUILayout.Toggle(asset.Included, GUILayout.Width(16));
                        }

                        var name = new GUIContent(Path.GetFileName(asset.Path), asset.Path + "\n" + asset.Message);

                        if (GUILayout.Toggle(i == m_Selected, name, EditorStyles.miniButton)) {
                            m_Selected = i;
                        }
                    }
                }

                EditorGUILayout.EndScrollView();
            }
        }

        private static void DrawPreview(NineSliceAsset asset) {
            using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true))) {
                EditorGUILayout.LabelField(asset.Path, EditorStyles.wordWrappedMiniLabel);

                if (asset.Status is SliceStatus.Skipped or SliceStatus.Failed) {
                    EditorGUILayout.HelpBox(asset.Message,
                        asset.Status == SliceStatus.Failed ? MessageType.Error : MessageType.Info);
                    return;
                }

                var layout = asset.Layout;
                var border = layout.Border;
                var direction = "双向拉伸";

                if (!layout.SlicesVertically) {
                    direction = "横向拉伸，保留原高";
                } else if (!layout.SlicesHorizontally) {
                    direction = "纵向拉伸，保留原宽";
                }

                EditorGUILayout.LabelField($"{layout.SourceSize.x} × {layout.SourceSize.y}  →  " +
                    $"{layout.OutputWidth} × {layout.OutputHeight} px    {direction}    {asset.Message}");
                EditorGUILayout.LabelField($"边距（px）    左 {border.x}    下 {border.y}    右 {border.z}    上 {border.w}");
                var area = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));

                if (Event.current.type != EventType.Repaint) {
                    return;
                }

                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(asset.Path);

                if (texture == null) {
                    return;
                }

                var size = asset.Status == SliceStatus.Applied
                    ? new Vector2Int(layout.OutputWidth, layout.OutputHeight) : layout.SourceSize;
                var scale = Mathf.Min(area.width / size.x, area.height / size.y);
                var rect = new Rect(0, 0, size.x * scale, size.y * scale) { center = area.center };
                EditorGUI.DrawTextureTransparent(rect, texture, ScaleMode.StretchToFill);

                // IMGUI 的 Y 轴向下，Sprite 的 Y 轴向上。
                var left = rect.xMin + border.x * scale;
                var right = rect.xMax - border.z * scale;
                var top = rect.yMin + border.w * scale;
                var bottom = rect.yMax - border.y * scale;
                var line = new Color(0.15f, 0.85f, 0.45f);
                EditorGUI.DrawRect(Rect.MinMaxRect(left, top, right, bottom), new Color(line.r, line.g, line.b, 0.2f));

                if (layout.SlicesHorizontally) {
                    EditorGUI.DrawRect(new Rect(left, rect.y, 1, rect.height), line);
                    EditorGUI.DrawRect(new Rect(right - 1, rect.y, 1, rect.height), line);
                }

                if (layout.SlicesVertically) {
                    EditorGUI.DrawRect(new Rect(rect.x, top, rect.width, 1), line);
                    EditorGUI.DrawRect(new Rect(rect.x, bottom - 1, rect.width, 1), line);
                }
            }
        }

        private void ApplySelection() {
            var timer = Stopwatch.StartNew();
            var cancelled = false;

            try {
                for (var i = 0; i < m_Assets.Count; i++) {
                    var asset = m_Assets[i];

                    if (asset.Status != SliceStatus.Ready) {
                        continue;
                    }

                    if (!asset.Included) {
                        asset.Skip("未勾选。");
                        continue;
                    }

                    cancelled = cancelled || EditorUtility.DisplayCancelableProgressBar("应用九宫切割",
                        asset.Path, (float)i / m_Assets.Count);

                    if (cancelled) {
                        asset.Skip("已取消后续转换。");
                    } else {
                        asset.Apply();
                    }
                }
            } finally {
                EditorUtility.ClearProgressBar();
            }

            LogResult(m_AnalysisMs + timer.ElapsedMilliseconds);
        }

        private void LogResult(long elapsedMs) {
            var applied = m_Assets.Count(asset => asset.Status == SliceStatus.Applied);
            var skipped = m_Assets.Count(asset => asset.Status == SliceStatus.Skipped);
            var failed = m_Assets.Count(asset => asset.Status == SliceStatus.Failed);
            m_Summary = $"共 {m_Assets.Count} 项，成功 {applied}，跳过 {skipped}，失败 {failed}，用时 {elapsedMs} ms";
            var log = new StringBuilder("[Auto 9-Slicer] ").Append(m_Summary);

            foreach (var asset in m_Assets) {
                log.AppendLine().Append(asset.Path).Append(" — ").Append(asset.Message);
            }

            if (failed > 0) {
                Debug.LogWarning(log.ToString());
            } else {
                Debug.Log(log.ToString());
            }
        }
    }
}
