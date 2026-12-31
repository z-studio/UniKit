using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace ZStudio.UniKit.UI.Marquee {
    [RequireComponent(typeof(RectTransform))]
    public partial class Marquee : MonoBehaviour {
        [Tooltip("决定显示范围。留空时使用自身的 RectTransform，建议添加 RectMask2D 裁剪超出范围的内容。")]
        public RectTransform viewport;

        [Tooltip("运行时隐藏模板，复制其中的 TextMeshProUGUI 显示文字，复制 Image 显示图片。留空时使用可视区域下的第一个子节点。")]
        public RectTransform contentTemplate;

        [Tooltip("跑马灯条目：可混排文本、图片与扩展片段")]
        public List<MarqueeItemData> items = new();

        [Tooltip("逐条播放时，一条结束后再显示下一条。无缝连续滚动时，多条内容首尾相接，匀速循环。")]
        public MarqueeScrollMode scrollMode = MarqueeScrollMode.Sequential;

        [Tooltip("滚动方向")]
        public MarqueeDirection direction = MarqueeDirection.Left;

        [Tooltip("循环播放会反复遍历列表，跳过已达展示上限的内容。仅播放一轮时，每条最多显示一次。")]
        public MarqueePlayMode playMode = MarqueePlayMode.Loop;

        [FormerlySerializedAs("edgeMargin")]
        [Tooltip("控制每条内容开始滚动前的显示位置。设为 0 时贴边显示，数值越大，内容越靠视口内部。短内容居中显示时忽略此值。")]
        [Min(0f)]
        public float contentStartOffset = 10f;

        [Tooltip("沿滚动方向能完整显示时，勾选后居中静止，到时切换下一条。取消勾选后，即使放得下也会滚动。")]
        public bool centerWhenFit = true;

        [FormerlySerializedAs("displayDurationWhenFit")]
        [Tooltip("内容居中静止显示多少秒后切换到下一条。")]
        [Min(0.1f)]
        public float centerDisplayDuration = 3f;

        [FormerlySerializedAs("displayDurationBeforeScroll")]
        [Tooltip("每条需要滚动的内容在起始位置停留多少秒。设为 0 时立即滚动。")]
        [Min(0f)]
        public float delayBeforeScroll = 1f;

        [Tooltip("每秒移动的像素数。使用缓动时按此速度计算总时长，实际速度随曲线变化。")]
        [Min(1f)]
        public float scrollSpeed = 100f;

        [FormerlySerializedAs("ease")]
        [Tooltip("控制滚动时的加速和减速。选择自定义曲线可自行设置移动过程。")]
        public MarqueeEase scrollEase = MarqueeEase.Linear;

        [FormerlySerializedAs("customCurve")]
        [Tooltip("横轴为已用时间比例，纵轴为移动距离比例。通常从 (0, 0) 开始，到 (1, 1) 结束。")]
        public AnimationCurve customScrollCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

        [FormerlySerializedAs("spacing")]
        [Tooltip("连续滚动时，上一条内容末尾与下一条内容开头的距离。")]
        [Min(0f)]
        public float itemSpacing = 40f;

        [Tooltip("同一条内容里相邻文字、图片或动画之间的水平距离。")]
        [Min(0f)]
        public float segmentSpacing = 4f;

        [Tooltip("组件首次启动时，如果播放列表不为空，自动开始播放。")]
        public bool playOnStart = true;

        [Tooltip("勾选后，滚动和停留计时不受游戏时间缩放影响。即使 Time.timeScale 为 0 也会继续播放。")]
        public bool ignoreTimeScale = false;

        // ---- 事件回调 ----
        /// <summary>开始展示某条目时触发（item, index）。Continuous 模式下不触发。</summary>
        public event Action<MarqueeItemData, int> OnItemStart;

        /// <summary>某条目展示/滚动完成时触发（item, index）。Continuous 模式下不触发。</summary>
        public event Action<MarqueeItemData, int> OnItemComplete;

        /// <summary>完成一轮（遍历完全部条目）时触发。仅 Sequential + Loop 有意义。</summary>
        public event Action OnLoopComplete;

        /// <summary>所有条目播放结束（Once 模式或无可播放条目）时触发。</summary>
        public event Action OnAllComplete;

        /// <summary>条目被点击时触发（item, index）。需内容 raycastTarget 开启且场景含 GraphicRaycaster。</summary>
        public event Action<MarqueeItemData, int> OnItemClicked;

        // ---- 内部状态 ----
        private MarqueeContentLayout m_Content;
        private MarqueeContentLayout.Unit m_SeqUnit;
        private readonly List<MarqueeContentLayout.Unit> m_ActiveUnits = new();
        private readonly List<MarqueeItemData> m_Ring = new();
        private readonly List<int> m_RingSource = new();
        private readonly MarqueeRingLayout m_RingLayout = new();
        private readonly List<MarqueeRingLayout.Placement> m_Placements = new();
        private readonly Dictionary<long, MarqueeContentLayout.Unit> m_VisibleUnits = new();

        private List<MarqueeItemData> m_Items;
        private readonly List<int> m_Remaining = new(); // 剩余出现次数副本，避免污染用户数据

        private readonly MarqueePlayback m_Playback = new();
        private int RunId => m_Playback.Version;
        private bool m_TemplateWasActive;
        private bool m_ContentInitialized;
        private bool m_IsOneShot;
        private bool m_ResumeOnEnable;
        private int m_ResumeIndex;
        private bool m_ResumePaused;
        private bool m_RaycasterChecked;

        // 本次 Sequential 播放是否强制 Once 语义（忽略 playMode=Loop）；PlaySequenceOnceAsync 使用
        private bool m_ForceOnce;

        public bool IsPlaying => m_Playback.IsRunning;

        public bool IsPaused {
            get => m_Playback.IsPaused;
            private set => m_Playback.IsPaused = value;
        }

        /// <summary>当前正在展示的条目索引（Sequential 模式有效）。</summary>
        public int CurrentIndex { get; private set; } = -1;

        private void Awake() {
            if (viewport == null) {
                viewport = GetComponent<RectTransform>();
            }

            if (contentTemplate == null && viewport != null && viewport.childCount > 0) {
                contentTemplate = viewport.GetChild(0) as RectTransform;
            }

            if (contentTemplate == null) {
                Debug.LogError("Marquee: contentTemplate 未设置，且 viewport 下无子节点。", this);
                return;
            }

            SetupContent();
        }

        private void Start() {
            if (contentTemplate == null) {
                return;
            }

            // 仅当尚未被外部 SetItems 初始化时，才从 Inspector 的 items 字段初始化，
            // 避免覆盖用户在 Start 之前通过 API 设置的数据。
            if (m_Items == null) {
                SetItemsInternal(items is { Count: > 0 } ? new List<MarqueeItemData>(items)
                    : new List<MarqueeItemData>());
            }

            if (playOnStart && !IsPlaying && m_Items.Count > 0) {
                Play();
            }
        }

        private void OnEnable() {
            if (m_ResumeOnEnable) {
                m_ResumeOnEnable = false;
                ResumePlayback();
            }
        }

        private void OnDisable() {
            // 仅持续播放（非一次性）才记录恢复点；禁用 GameObject 时 Unity 会自动停协程，
            // 但仅禁用组件(enabled=false)时不会，因此必须显式 CancelRun 以保证两种路径都停止。
            if (IsPlaying && !m_IsOneShot) {
                m_ResumeOnEnable = true;
                m_ResumeIndex = CurrentIndex;
                m_ResumePaused = IsPaused;
            }

            CancelRun();
        }

        private void OnDestroy() {
            CancelRun();
            m_Content?.Dispose();

            if (m_ContentInitialized && contentTemplate != null) {
                contentTemplate.gameObject.SetActive(m_TemplateWasActive);
            }
        }

        private void Update() {
            m_Content?.SetTimeMode(ignoreTimeScale);

            // CancellationToken 可以从任意线程取消，只在 Unity 主线程操作协程和视图。
            if (m_Playback.CancellationRequested) {
                Stop();
            }
        }

        private void SetupContent() {
            if (viewport == null || contentTemplate == null) {
                return;
            }

            var renderers = new List<IMarqueeSegmentRenderer>();
            var image = contentTemplate.GetComponentInChildren<Image>(true);
            var text = contentTemplate.GetComponentInChildren<TextMeshProUGUI>(true);

            if (image != null) {
                renderers.Add(new BuiltinImageRenderer(image.rectTransform));
            }

            if (text != null) {
                renderers.Add(new BuiltinTextRenderer(text.rectTransform));
            }

            m_TemplateWasActive = contentTemplate.gameObject.activeSelf;
            m_ContentInitialized = true;
            contentTemplate.gameObject.SetActive(false);
            m_Content = new MarqueeContentLayout(this, viewport, renderers);
            m_SeqUnit = m_Content.SequentialUnit;
        }

        // ----------------------------------------------------------------
        // 公共 API
        // ----------------------------------------------------------------

        /// <summary>开始播放（从 startIndex 开始，仅 Sequential 模式生效）。</summary>
        public void Play(int startIndex = 0) {
            if (!ValidateForPlay()) {
                return;
            }

            WarnIfNoRaycaster();
            int runId = BeginRun();

            if (runId != RunId) {
                return;
            }

            m_IsOneShot = false;
            m_ForceOnce = false;

            ResetRemaining();
            CurrentIndex = Mathf.Clamp(startIndex, 0, m_Items.Count - 1) - 1;
            StartPlayback(RunConfigured(runId), runId);
        }

        /// <summary>停止播放并返回当前索引。</summary>
        public int Stop() {
            int index = CurrentIndex;
            m_ResumeOnEnable = false;
            CancelRun();
            return index;
        }

        /// <summary>暂停停留计时与滚动；片段动画继续播放。</summary>
        public void Pause() {
            if (!IsPlaying || IsPaused) {
                return;
            }

            IsPaused = true;
        }

        /// <summary>取消暂停。</summary>
        public void Unpause() {
            if (!IsPlaying || !IsPaused) {
                return;
            }

            IsPaused = false;
        }

        /// <summary>请求重建布局，保留剩余次数；一次性播放在后续布局更新中应用配置。</summary>
        public void Refresh() {
            m_LayoutDirty = true;
        }

        private bool m_LayoutDirty;

        private void ResumePlayback() {
            int runId = BeginRun();

            if (runId != RunId) {
                return;
            }

            IsPaused = m_ResumePaused;
            m_IsOneShot = false;
            m_ForceOnce = false;
            int index = Mathf.Max(0, m_ResumeIndex);

            if (scrollMode == MarqueeScrollMode.Sequential && index < m_Remaining.Count
                                                           && m_Items[index]?.maxDisplayCount > 0) {
                m_Remaining[index]++;
            }

            CurrentIndex = index - 1;
            StartPlayback(RunConfigured(runId), runId);
        }

        /// <summary>设置条目并可选是否立即开始播放。</summary>
        public void SetItems(List<MarqueeItemData> newItems, bool startPlay = true) {
            int expectedId = RunId + 1;
            Stop();

            if (RunId != expectedId) {
                return; // 取消回调中的新请求优先。
            }

            m_Content?.ClearUnit(m_SeqUnit);
            m_SeqUnit?.root.gameObject.SetActive(false);
            ReleaseAllActiveUnits();
            m_Ring.Clear();
            CurrentIndex = -1;
            SetItemsInternal(newItems != null ? new List<MarqueeItemData>(newItems) : new List<MarqueeItemData>());

            if (startPlay && m_Items.Count > 0) {
                Play();
            }
        }

        /// <summary>在当前基础上追加新数据（不会打断正在进行的播放）。</summary>
        public void AddItem(MarqueeItemData newItem) {
            EnsureItemBuffers();

            if (newItem != null) {
                m_Items.Add(newItem);
                m_Remaining.Add(newItem.maxDisplayCount);
                m_LayoutDirty = true;
            }
        }

        /// <summary>在当前基础上追加新数据（不会打断正在进行的播放）。</summary>
        public void AddItems(List<MarqueeItemData> newItems) {
            EnsureItemBuffers();

            if (newItems is { Count: > 0 }) {
                foreach (MarqueeItemData item in newItems) {
                    m_Items.Add(item);
                    m_Remaining.Add(item?.maxDisplayCount ?? 0);
                    m_LayoutDirty = true;
                }
            }
        }

        /// <summary>播放单条文字（一次性），正常完成时回调 onComplete（被打断不回调）。</summary>
        public void PlayOnce(string text, Action onComplete = null) {
            PlayOnce(MarqueeItemData.Text(text), onComplete);
        }

        /// <summary>播放单条内容（一次性），完成时回调 onComplete（被新的播放/停止打断则不回调）。</summary>
        public void PlayOnce(MarqueeItemData item, Action onComplete = null) {
            if (item == null || !ValidateForPlay(requireItems: false)) {
                return;
            }

            WarnIfNoRaycaster();
            int runId = BeginRun();

            if (runId != RunId) {
                return;
            }

            m_IsOneShot = true;
            m_ForceOnce = false;

            ReleaseContinuousUnits();
            m_SeqUnit.root.gameObject.SetActive(true);
            StartPlayback(RunOnce(runId, item, onComplete), runId);
        }

        /// <summary>播放单条文字（一次性）的 async 版本：await 直到播放完成。语义同 <see cref="PlayOnceAsync(MarqueeItemData, CancellationToken)"/>。</summary>
        public Awaitable PlayOnceAsync(string text, CancellationToken cancellationToken = default) {
            return PlayOnceAsync(MarqueeItemData.Text(text), cancellationToken);
        }

        /// <summary>
        /// 播放单条内容（一次性）的 async 版本：await 直到该条播放完成。
        /// 被新的播放 / <see cref="Stop"/> / 组件禁用或销毁打断，或 <paramref name="cancellationToken"/> 取消时，
        /// await 处会抛出 <see cref="OperationCanceledException"/>（可用 try/catch 处理）。
        /// </summary>
        /// <example><code>await marquee.PlayOnceAsync(item); DoNext();</code></example>
        public Awaitable PlayOnceAsync(MarqueeItemData item, CancellationToken cancellationToken = default) {
            if (item == null || !ValidateForPlay(requireItems: false) || cancellationToken.IsCancellationRequested) {
                return CanceledAwaitable();
            }

            WarnIfNoRaycaster();
            int runId = BeginRun();

            if (runId != RunId) {
                return CanceledAwaitable();
            }

            m_IsOneShot = true;
            m_ForceOnce = false;
            var acs = new AwaitableCompletionSource();
            Awaitable result = acs.Awaitable;
            RegisterPendingOnce(acs, cancellationToken); // 须在 BeginRun 之后：BeginRun 已取消上一个挂起的 await

            ReleaseContinuousUnits();
            m_SeqUnit.root.gameObject.SetActive(true);
            StartPlayback(RunOnce(runId, item, null), runId);
            return result;
        }

        /// <summary>
        /// 以 Once 语义播放整个条目序列（忽略 <see cref="playMode"/> 的 Loop）的 async 版本：
        /// await 直到全部条目播放完毕（等价于等待 <see cref="OnAllComplete"/>）。仅 Sequential 模式有意义。
        /// 被打断或 <paramref name="cancellationToken"/> 取消时，await 处抛出 <see cref="OperationCanceledException"/>。
        /// </summary>
        public Awaitable PlaySequenceOnceAsync(int startIndex = 0, CancellationToken cancellationToken = default) {
            if (scrollMode == MarqueeScrollMode.Continuous) {
                Debug.LogWarning("Marquee: PlaySequenceOnceAsync 仅适用于 Sequential 模式，Continuous 无自然终点。已忽略。", this);
                return CompletedAwaitable();
            }

            if (!ValidateForPlay() || cancellationToken.IsCancellationRequested) {
                return CanceledAwaitable();
            }

            WarnIfNoRaycaster();
            int runId = BeginRun();

            if (runId != RunId) {
                return CanceledAwaitable();
            }

            m_IsOneShot = true; // 一次性序列，被禁用打断后不自动恢复
            m_ForceOnce = true; // 强制 Once：即使 playMode 为 Loop 也会自然结束
            var acs = new AwaitableCompletionSource();
            Awaitable result = acs.Awaitable;
            RegisterPendingOnce(acs, cancellationToken);

            ResetRemaining();
            CurrentIndex = Mathf.Clamp(startIndex, 0, m_Items.Count - 1) - 1;
            StartPlayback(RunSequential(runId), runId);
            return result;
        }

        // 立即完成 / 立即取消的 Awaitable 工厂（先取 Awaitable 引用再置状态，避免持有已完成的池化对象）。
        private static Awaitable CompletedAwaitable() {
            var acs = new AwaitableCompletionSource();
            Awaitable awaitable = acs.Awaitable;
            acs.SetResult();
            return awaitable;
        }

        private static Awaitable CanceledAwaitable() {
            var acs = new AwaitableCompletionSource();
            Awaitable awaitable = acs.Awaitable;
            acs.SetCanceled();
            return awaitable;
        }

        // 由 MarqueeClickRelay 调用
        internal void NotifyItemClicked(MarqueeItemData item, int index) {
            OnItemClicked?.Invoke(item, index);
        }

        // ----------------------------------------------------------------
        // 运行控制
        // ----------------------------------------------------------------

        private bool ValidateForPlay(bool requireItems = true) {
            if (!isActiveAndEnabled) {
                Debug.LogWarning("Marquee: 组件未激活，无法开始播放。", this);
                return false;
            }

            if (viewport == null || m_SeqUnit == null) {
                Debug.LogError("Marquee: viewport 或 content 未设置。", this);
                return false;
            }

            if (requireItems && (m_Items == null || m_Items.Count == 0)) {
                Debug.LogError("Marquee: 条目列表为空。", this);
                return false;
            }

            return true;
        }

        private int BeginRun() => m_Playback.Begin();

        private void StartPlayback(IEnumerator routine, int runId) {
            m_Playback.Start(this, routine, runId, () => {
                m_Content?.ClearUnit(m_SeqUnit);
                ReleaseAllActiveUnits();
            });
        }

        private void CancelRun() => m_Playback.Cancel(this);

        private void RegisterPendingOnce(AwaitableCompletionSource completion, CancellationToken token) {
            m_Playback.Register(completion, token);
        }

        private void FinishRun(int runId, Action onComplete = null) => m_Playback.Finish(runId, onComplete);

        private float DeltaTime() {
            return ignoreTimeScale ? Time.unscaledDeltaTime : Time.deltaTime;
        }

        private void SetItemsInternal(List<MarqueeItemData> newItems) {
            m_Items = newItems;
            ResetRemaining();
        }

        private void EnsureItemBuffers() {
            m_Items ??= new List<MarqueeItemData>();

            if (m_Remaining.Count != m_Items.Count) {
                ResetRemaining();
            }
        }

        private void ResetRemaining() {
            m_Remaining.Clear();

            if (m_Items == null) {
                return;
            }

            foreach (MarqueeItemData item in m_Items) {
                m_Remaining.Add(item?.maxDisplayCount ?? 0);
            }
        }

        private void WarnIfNoRaycaster() {
            if (m_RaycasterChecked) {
                return;
            }

            m_RaycasterChecked = true;

            if (OnItemClicked != null && GetComponentInParent<GraphicRaycaster>() == null) {
                Debug.LogWarning("Marquee: 已订阅 OnItemClicked，但所在 Canvas 未找到 GraphicRaycaster，点击事件不会触发。", this);
            }
        }

        // ----------------------------------------------------------------
        // Sequential 逐条轮播
        // ----------------------------------------------------------------

        private IEnumerator RunConfigured(int runId) {
            while (runId == RunId && m_Playback.IsRunning) {
                yield return scrollMode == MarqueeScrollMode.Continuous
                    ? RunContinuous(runId) : RunSequential(runId);
            }
        }

        private IEnumerator RunSequential(int runId) {
            ReleaseContinuousUnits();
            m_SeqUnit?.root.gameObject.SetActive(true);
            bool naturalEnd = false;

            while (runId == RunId) {
                if (IsPaused) {
                    yield return null;
                    continue;
                }

                if (!m_IsOneShot && scrollMode != MarqueeScrollMode.Sequential) {
                    yield break;
                }

                bool loop = !m_ForceOnce && playMode == MarqueePlayMode.Loop;
                int next = MarqueeMath.GetNextPlayableIndex(m_Remaining, CurrentIndex, loop, out bool loopCompleted);

                if (next < 0) {
                    naturalEnd = true;
                    break;
                }

                if (loopCompleted) {
                    OnLoopComplete?.Invoke();

                    if (runId != RunId) {
                        yield break;
                    }
                }

                CurrentIndex = next;
                MarqueeItemData item = m_Items[next];

                if (m_Remaining[next] > 0) {
                    m_Remaining[next]--;
                }

                Vector2 size = m_Content.Bind(m_SeqUnit, item, next, segmentSpacing, ignoreTimeScale);

                if (size.x <= 0f && size.y <= 0f) {
                    m_Remaining[next] = 0; // 无有效内容，标记跳过
                    yield return null;
                    continue;
                }

                OnItemStart?.Invoke(item, next);

                if (runId != RunId) {
                    yield break;
                }

                yield return MoveSequentialItem(size);

                if (runId != RunId || (!m_IsOneShot && scrollMode != MarqueeScrollMode.Sequential)) {
                    yield break;
                }

                OnItemComplete?.Invoke(item, next);

                // 零停留、零尺寸等极端配置也不能在同一帧无限遍历循环列表。
                yield return null;
            }

            FinishRun(runId, naturalEnd ? () => OnAllComplete?.Invoke() : null);
        }

        private IEnumerator RunOnce(int runId, MarqueeItemData item, Action onComplete) {
            Vector2 size = m_Content.Bind(m_SeqUnit, item, 0, segmentSpacing, ignoreTimeScale);

            if (size.x > 0f || size.y > 0f) {
                yield return MoveSequentialItem(size);
            }

            FinishRun(runId, onComplete);
        }

        private IEnumerator MoveSequentialItem(Vector2 contentSize) {
            yield return EnsureViewportReady();
            var holdElapsed = 0f;
            var progress = 0f;
            float tempSegmentSpacing = segmentSpacing;
            m_LayoutDirty = false;

            while (true) {
                if (!m_IsOneShot && scrollMode != MarqueeScrollMode.Sequential) {
                    yield break;
                }

                if (m_LayoutDirty || !Mathf.Approximately(tempSegmentSpacing, segmentSpacing)) {
                    m_LayoutDirty = false;
                    contentSize = m_Content.Bind(m_SeqUnit, m_SeqUnit.item, m_SeqUnit.sourceIndex, segmentSpacing,
                        ignoreTimeScale);
                    tempSegmentSpacing = segmentSpacing;
                }

                Vector2 viewportSize = viewport.rect.size;
                bool fit = centerWhenFit && !MarqueeMath.IsOverflow(direction, viewportSize, contentSize);
                MarqueeMath.ComputeScrollPositions(direction, viewportSize, contentSize, contentStartOffset,
                    out Vector2 start, out Vector2 end);
                float holdDuration = fit ? centerDisplayDuration : delayBeforeScroll;
                float duration = Vector2.Distance(start, end) / Mathf.Max(1f, scrollSpeed);

                if (!IsPaused) {
                    if (holdElapsed < Mathf.Max(0f, holdDuration)) {
                        holdElapsed += DeltaTime();
                    } else if (fit) {
                        yield break;
                    } else {
                        progress = duration > 0f ? Mathf.Min(1f, progress + DeltaTime() / duration) : 1f;
                    }
                }

                float eased = scrollEase == MarqueeEase.Custom && customScrollCurve != null
                    ? customScrollCurve.Evaluate(progress) : MarqueeMath.Evaluate(scrollEase, progress);
                m_SeqUnit.root.anchoredPosition = fit ? Vector2.zero : Vector2.LerpUnclamped(start, end, eased);

                if (!fit && progress >= 1f) {
                    m_SeqUnit.root.anchoredPosition = end;
                    yield break;
                }

                yield return null;
            }
        }

        // ----------------------------------------------------------------
        // Continuous 的逻辑进度独立于显示单元：跨过未实例化的条目也不会丢失位移。
        // 布局只返回可见范围及入口待命单元，视图按 occurrence 复用，避免每帧重新绑定动画。
        // ----------------------------------------------------------------

        private IEnumerator RunContinuous(int runId) {
            m_SeqUnit?.root.gameObject.SetActive(false);
            yield return EnsureViewportReady();

            if (!BuildRing()) {
                FinishRun(runId, () => OnAllComplete?.Invoke());
                yield break;
            }

            MarqueeDirection marqueeDirection = direction;
            float tempSpacing = itemSpacing;
            float tempSegmentSpacing = segmentSpacing;
            m_LayoutDirty = false;

            while (runId == RunId) {
                if (scrollMode != MarqueeScrollMode.Continuous) {
                    yield break;
                }

                if (m_LayoutDirty || marqueeDirection != direction || !Mathf.Approximately(tempSpacing, itemSpacing)
                    || !Mathf.Approximately(tempSegmentSpacing, segmentSpacing)) {
                    m_LayoutDirty = false;

                    if (!BuildRing()) {
                        FinishRun(runId, () => OnAllComplete?.Invoke());
                        yield break;
                    }

                    marqueeDirection = direction;
                    tempSpacing = itemSpacing;
                    tempSegmentSpacing = segmentSpacing;
                }

                if (!IsPaused) {
                    m_RingLayout.Advance(DeltaTime() * Mathf.Max(1f, scrollSpeed));
                }

                LayoutRing(MarqueeMath.AxisSize(direction, viewport.rect.size));
                yield return null;
            }
        }

        private bool BuildRing() {
            ReleaseAllActiveUnits();
            m_Ring.Clear();
            m_RingSource.Clear();
            var lengths = new List<float>();

            for (var i = 0; i < m_Items.Count; i++) {
                MarqueeItemData item = m_Items[i];

                if (item == null || item.maxDisplayCount == 0) {
                    continue;
                }

                Vector2 size = m_Content.Measure(item, segmentSpacing, ignoreTimeScale);
                float axis = MarqueeMath.AxisSize(direction, size);

                if (axis <= 0f) {
                    continue;
                }

                m_Ring.Add(item);
                m_RingSource.Add(i);
                lengths.Add(axis);
            }

            m_RingLayout.Reset(lengths, itemSpacing);
            return lengths.Count > 0;
        }

        private void LayoutRing(float viewportAxis) {
            m_RingLayout.GetPlacements(viewportAxis, m_Placements);

            // 回收已经不在窗口中的 occurrence；相同数据可以在一屏中出现多次。
            for (int i = m_ActiveUnits.Count - 1; i >= 0; i--) {
                var unit = m_ActiveUnits[i];
                bool keep = m_Placements.Count > 0 && unit.occurrence >= m_Placements[0].occurrence
                                                   && unit.occurrence <= m_Placements[^1].occurrence;

                if (keep) {
                    continue;
                }

                m_VisibleUnits.Remove(unit.occurrence);
                m_ActiveUnits.RemoveAt(i);
                m_Content.ReleaseUnit(unit);
            }

            float flow = MarqueeMath.FlowSign(direction);
            bool horizontal = MarqueeMath.IsHorizontal(direction);

            foreach (var placement in m_Placements) {
                if (!m_VisibleUnits.TryGetValue(placement.occurrence, out var unit)) {
                    unit = m_Content.AcquireUnit();

                    // 先登记所有权，再调用扩展代码；失败由播放会话统一清理。
                    unit.occurrence = placement.occurrence;
                    m_ActiveUnits.Add(unit);
                    m_VisibleUnits.Add(unit.occurrence, unit);
                    m_Content.Bind(unit, m_Ring[placement.index], m_RingSource[placement.index],
                        segmentSpacing, ignoreTimeScale);
                }

                float center = flow * placement.center;
                unit.root.anchoredPosition = horizontal ? new Vector2(center, 0f) : new Vector2(0f, center);
            }
        }

        private void ReleaseAllActiveUnits() {
            foreach (var unit in m_ActiveUnits) {
                m_Content.ReleaseUnit(unit);
            }

            m_ActiveUnits.Clear();
            m_VisibleUnits.Clear();
        }

        // 切换到逐条播放时只回收单元，轨道容器由内容布局对象统一持有。
        private void ReleaseContinuousUnits() => ReleaseAllActiveUnits();

        private IEnumerator EnsureViewportReady() {
            const int k_MaxFrames = 120;
            var frames = 0;

            // 等待滚动方向对应的视口轴向尺寸完成布局（Left/Right 看宽、Up/Down 看高），
            // 避免首条在该轴尺寸尚为 0 时按未就绪尺寸计算滚动/居中布局。
            while (viewport != null
                   && MarqueeMath.AxisSize(direction, viewport.rect.size) <= 0f
                   && frames < k_MaxFrames) {
                frames++;
                yield return null;
            }
        }
    }
}