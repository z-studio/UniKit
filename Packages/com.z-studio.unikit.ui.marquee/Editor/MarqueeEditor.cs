using UnityEditor;
using UnityEngine;

namespace ZStudio.UniKit.UI.Marquee.Editor {
    [CustomEditor(typeof(Marquee))]
    [CanEditMultipleObjects]
    public class MarqueeEditor : UnityEditor.Editor {
        private SerializedProperty m_Viewport;
        private SerializedProperty m_ContentTemplate;
        private SerializedProperty m_Items;

        private SerializedProperty m_ScrollMode;
        private SerializedProperty m_Direction;
        private SerializedProperty m_PlayMode;

        private SerializedProperty m_ContentStartOffset;
        private SerializedProperty m_CenterWhenFit;
        private SerializedProperty m_CenterDisplayDuration;
        private SerializedProperty m_DelayBeforeScroll;
        private SerializedProperty m_ScrollSpeed;
        private SerializedProperty m_ItemSpacing;
        private SerializedProperty m_SegmentSpacing;
        private SerializedProperty m_ScrollEase;
        private SerializedProperty m_CustomScrollCurve;

        private SerializedProperty m_PlayOnStart;
        private SerializedProperty m_IgnoreTimeScale;

        private void OnEnable() {
            m_Viewport = serializedObject.FindProperty(nameof(Marquee.viewport));
            m_ContentTemplate = serializedObject.FindProperty(nameof(Marquee.contentTemplate));
            m_Items = serializedObject.FindProperty(nameof(Marquee.items));

            m_ScrollMode = serializedObject.FindProperty(nameof(Marquee.scrollMode));
            m_Direction = serializedObject.FindProperty(nameof(Marquee.direction));
            m_PlayMode = serializedObject.FindProperty(nameof(Marquee.playMode));

            m_ContentStartOffset = serializedObject.FindProperty(nameof(Marquee.contentStartOffset));
            m_CenterWhenFit = serializedObject.FindProperty(nameof(Marquee.centerWhenFit));
            m_CenterDisplayDuration = serializedObject.FindProperty(nameof(Marquee.centerDisplayDuration));
            m_DelayBeforeScroll = serializedObject.FindProperty(nameof(Marquee.delayBeforeScroll));
            m_ScrollSpeed = serializedObject.FindProperty(nameof(Marquee.scrollSpeed));
            m_ItemSpacing = serializedObject.FindProperty(nameof(Marquee.itemSpacing));
            m_SegmentSpacing = serializedObject.FindProperty(nameof(Marquee.segmentSpacing));
            m_ScrollEase = serializedObject.FindProperty(nameof(Marquee.scrollEase));
            m_CustomScrollCurve = serializedObject.FindProperty(nameof(Marquee.customScrollCurve));

            m_PlayOnStart = serializedObject.FindProperty(nameof(Marquee.playOnStart));
            m_IgnoreTimeScale = serializedObject.FindProperty(nameof(Marquee.ignoreTimeScale));
        }

        public override void OnInspectorGUI() {
            serializedObject.Update();

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox)) {
                DrawReferences();
            }
            
            EditorGUILayout.Space();
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox)) {
                DrawMode();
            }
            
            EditorGUILayout.Space();
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox)) {
                DrawLayout();
            }

            if (m_ScrollMode.enumValueIndex == (int)MarqueeScrollMode.Sequential) {
                EditorGUILayout.Space();
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox)) {
                    DrawTiming();
                }
            }
            
            EditorGUILayout.Space();
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox)) {
                DrawPlayback();
            }
            
            EditorGUILayout.Space();
            DrawItems();
            DrawValidation();

            serializedObject.ApplyModifiedProperties();

            if (Application.isPlaying) {
                DrawRuntimeControls();
            }
        }

        // 按实际字宽给标签留位。窄窗口中将标签放到控件上方，避免挤掉单位或下拉选项。
        private static void DrawField(SerializedProperty property, string title) {
            var label = new GUIContent(title, property.tooltip);
            float previous = EditorGUIUtility.labelWidth;
            float width = Mathf.Max(previous, EditorStyles.label.CalcSize(label).x + 8f);
            float controlWidth = property.propertyType == SerializedPropertyType.Enum ? 120f : 72f;
            
            if (EditorGUIUtility.currentViewWidth < width + controlWidth + 64f) {
                GUILayout.Label(label, EditorStyles.wordWrappedLabel);
                EditorGUILayout.PropertyField(property, GUIContent.none);
                return;
            }

            try {
                EditorGUIUtility.labelWidth = width;
                EditorGUILayout.PropertyField(property, label);
            } finally {
                EditorGUIUtility.labelWidth = previous;
            }
        }

        private void DrawReferences() {
            EditorGUILayout.LabelField("显示设置", EditorStyles.boldLabel);
            DrawField(m_Viewport, "可视区域");
            DrawField(m_ContentTemplate, "内容样式模板");
        }

        private void DrawMode() {
            EditorGUILayout.LabelField("滚动设置", EditorStyles.boldLabel);
            DrawField(m_ScrollMode, "滚动方式");
            DrawField(m_Direction, "滚动方向");
            bool sequential = m_ScrollMode.enumValueIndex == (int)MarqueeScrollMode.Sequential;
            
            if (sequential) {
                DrawField(m_PlayMode, "列表播放方式");
            }

            DrawField(m_ScrollSpeed, "滚动速度（像素/秒）");
            
            if (sequential) {
                DrawField(m_ScrollEase, "滚动缓动方式");
                
                if (m_ScrollEase.enumValueIndex == (int)MarqueeEase.Custom) {
                    DrawField(m_CustomScrollCurve, "自定义滚动曲线");
                }
            }
        }

        private void DrawLayout() {
            EditorGUILayout.LabelField("内容布局", EditorStyles.boldLabel);
            
            if (m_ScrollMode.enumValueIndex == (int)MarqueeScrollMode.Continuous) {
                DrawField(m_ItemSpacing, "两条内容之间的间距（像素）");
            } else {
                string offsetLabel = m_Direction.hasMultipleDifferentValues
                    ? "内容起始位置距边缘（像素）"
                    : ((MarqueeDirection)m_Direction.enumValueIndex) switch {
                        MarqueeDirection.Left => "内容起始位置距左侧（像素）",
                        MarqueeDirection.Right => "内容起始位置距右侧（像素）",
                        MarqueeDirection.Up => "内容起始位置距顶部（像素）",
                        _ => "内容起始位置距底部（像素）"
                    };
                DrawField(m_ContentStartOffset, offsetLabel);
            }

            DrawField(m_SegmentSpacing, "同一条内容内的片段间距（像素）");
        }

        private void DrawTiming() {
            EditorGUILayout.LabelField("停留设置", EditorStyles.boldLabel);
            DrawField(m_DelayBeforeScroll, "滚动前停留时长（秒）");
            DrawField(m_CenterWhenFit, "内容放得下时居中静止");
            using (new EditorGUI.DisabledScope(!m_CenterWhenFit.boolValue && !m_CenterWhenFit.hasMultipleDifferentValues)) {
                DrawField(m_CenterDisplayDuration, "居中显示时长（秒）");
            }
        }

        private void DrawPlayback() {
            EditorGUILayout.LabelField("播放设置", EditorStyles.boldLabel);
            DrawField(m_PlayOnStart, "启动时自动播放");
            DrawField(m_IgnoreTimeScale, "忽略游戏时间缩放");
        }

        private void DrawItems() {
            EditorGUILayout.PropertyField(m_Items, new GUIContent("播放列表", m_Items.tooltip), true);
        }

        private void DrawValidation() {
            if (m_Viewport.objectReferenceValue == null) {
                EditorGUILayout.HelpBox("未指定可视区域，运行时将使用自身的 RectTransform。建议添加 RectMask2D 裁剪超出范围的内容。", MessageType.Info);
            }

            if (m_ContentTemplate.objectReferenceValue == null) {
                EditorGUILayout.HelpBox("未指定内容样式模板，运行时将尝试使用可视区域下的第一个子节点。显示图片需要 Image，显示文字需要 TextMeshProUGUI。", MessageType.Warning);
            }

            if (m_Items.arraySize == 0) {
                EditorGUILayout.HelpBox("播放列表为空。请在列表中添加内容，或在运行时调用 SetItems 或 AddItem。", MessageType.Info);
            }
        }

        private void DrawRuntimeControls() {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("运行控制", EditorStyles.boldLabel);

            var marquee = (Marquee)target;
            string state = marquee.IsPaused ? "已暂停" : marquee.IsPlaying ? "播放中" : "已停止";
            GUILayout.Label(marquee.CurrentIndex >= 0 ? $"{state} · 第 {marquee.CurrentIndex + 1} 条" : state,
                EditorStyles.wordWrappedLabel);

            using (new EditorGUILayout.HorizontalScope()) {
                if (GUILayout.Button("播放")) {
                    marquee.Play();
                }

                if (GUILayout.Button(marquee.IsPaused ? "继续" : "暂停")) {
                    if (marquee.IsPaused) {
                        marquee.Unpause();
                    } else {
                        marquee.Pause();
                    }
                }

                if (GUILayout.Button("停止")) {
                    marquee.Stop();
                }
            }

            Repaint();
        }
    }
}
