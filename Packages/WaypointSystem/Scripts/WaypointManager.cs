using System;
using System.Collections.Generic;
using UnityEngine;

namespace WaypointSystem
{
    /// <summary>
    /// Coordinates pooled screen-space waypoint indicators in <c>LateUpdate</c> after camera movement
    /// and HUD safe-zone measurement. Supports priority + nearest-distance capping, behind-camera
    /// edge projection, multi-source reference-counted hiding, and typed lifecycle events.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public class WaypointManager : MonoBehaviour
    {
        private static WaypointManager _instance;

        public static bool HasInstance => _instance != null;

        public static WaypointManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<WaypointManager>();
                }
                return _instance;
            }
        }

        [Header("Dependencies")]
        [SerializeField] private WaypointUI _waypointPrefab;
        [SerializeField] private WaypointConfig _config;
        [SerializeField] private RectTransform _indicatorContainer;
        [SerializeField] private Camera _targetCamera;
        [SerializeField] private Transform _player;

        [Header("Pooling")]
        [SerializeField, Min(0)] private int _initialPoolSize = 8;

        private readonly Dictionary<WaypointTarget, WaypointUI> _activeWaypoints = new Dictionary<WaypointTarget, WaypointUI>();
        private readonly Stack<WaypointUI> _pool = new Stack<WaypointUI>();
        private readonly List<WaypointTarget> _sortBuffer = new List<WaypointTarget>(16);
        private readonly HashSet<object> _hideLocks = new HashSet<object>();

        private Canvas _rootCanvas;
        private WaypointConfig _runtimeFallbackConfig;
        private bool _manualHidden;
        private bool _lastEffectiveHidden;

        /// <summary>Reference transform used for distance calculations (falls back to TargetCamera if null).</summary>
        public Transform Player
        {
            get => _player;
            set => _player = value;
        }

        /// <summary>Camera used to project world targets into viewport/screen space.</summary>
        public Camera TargetCamera
        {
            get
            {
                if (_targetCamera == null) _targetCamera = Camera.main;
                return _targetCamera;
            }
            set => _targetCamera = value;
        }

        /// <summary>Active configuration asset (or runtime default if unassigned).</summary>
        public WaypointConfig Config
        {
            get
            {
                if (_config != null) return _config;
                if (_runtimeFallbackConfig == null) _runtimeFallbackConfig = WaypointConfig.CreateRuntimeDefault();
                return _runtimeFallbackConfig;
            }
            set => _config = value;
        }

        /// <summary>Optional screen-pixel upper ceiling set by <see cref="WaypointHudSafeZone"/>.</summary>
        public float? ScreenTopBoundary { get; set; }

        /// <summary>Optional screen-pixel lower floor set by <see cref="WaypointHudSafeZone"/>.</summary>
        public float? ScreenBottomBoundary { get; set; }

        /// <summary>Manual hide toggle. Combines with multi-source <see cref="RequestHide"/> locks.</summary>
        public bool Hidden
        {
            get => IsHidden;
            set
            {
                _manualHidden = value;
                EvaluateHiddenStateChanged();
            }
        }

        /// <summary>True when either <see cref="Hidden"/> is set or at least one hide lock is active.</summary>
        public bool IsHidden => _manualHidden || _hideLocks.Count > 0;

        /// <summary>Number of independent systems currently holding a hide lock.</summary>
        public int ActiveHideLockCount => _hideLocks.Count;

        /// <summary>Total currently registered waypoint targets.</summary>
        public int RegisteredCount => _activeWaypoints.Count;

        /// <summary>Number of currently visible waypoint indicators on screen.</summary>
        public int VisibleCount { get; private set; }

        /// <summary>Number of inactive indicator instances waiting in the object pool.</summary>
        public int PooledCount => _pool.Count;

        public event Action<WaypointTarget> OnWaypointRegistered;
        public event Action<WaypointTarget> OnWaypointUnregistered;
        public event Action<bool> OnHiddenStateChanged;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            ResolveContainerAndCanvas();
            PrewarmPool(_initialPoolSize);
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }

            if (_runtimeFallbackConfig != null)
            {
                Destroy(_runtimeFallbackConfig);
                _runtimeFallbackConfig = null;
            }
        }

        /// <summary>Wires inspector references programmatically (used by prefab/scene builders and tests).</summary>
        public void WireReferences(
            WaypointUI prefab,
            WaypointConfig config,
            RectTransform container,
            Camera targetCamera,
            Transform player)
        {
            _waypointPrefab = prefab;
            _config = config;
            _indicatorContainer = container;
            _targetCamera = targetCamera;
            _player = player;
            ResolveContainerAndCanvas();
        }

        /// <summary>
        /// Reference-counted hide lock for independent gameplay systems (combat arenas, cutscenes, modals).
        /// Releasing one source will not reveal indicators while another source still holds a lock.
        /// </summary>
        public void RequestHide(object source, bool hidden)
        {
            if (source == null) return;

            if (hidden)
            {
                _hideLocks.Add(source);
            }
            else
            {
                _hideLocks.Remove(source);
            }

            EvaluateHiddenStateChanged();
        }

        /// <summary>Clears all reference-counted hide locks and resets the manual hide flag.</summary>
        public void ClearAllHideLocks()
        {
            _hideLocks.Clear();
            _manualHidden = false;
            EvaluateHiddenStateChanged();
        }

        /// <summary>Registers a world target and assigns it a pooled <see cref="WaypointUI"/>.</summary>
        public void RegisterWaypoint(WaypointTarget target)
        {
            if (target == null || _activeWaypoints.ContainsKey(target)) return;
            if (_instance == null) _instance = this;

            WaypointUI ui = AcquireUI();
            if (ui == null) return;

            ui.Bind(target);
            ui.gameObject.SetActive(false);
            _activeWaypoints.Add(target, ui);
            target.MarkRegistered(true);
            OnWaypointRegistered?.Invoke(target);
        }

        /// <summary>Unregisters a world target and returns its <see cref="WaypointUI"/> to the object pool.</summary>
        public void UnregisterWaypoint(WaypointTarget target)
        {
            if (target == null) return;

            if (_activeWaypoints.TryGetValue(target, out WaypointUI ui))
            {
                _activeWaypoints.Remove(target);
                target.MarkRegistered(false);
                ReleaseUI(ui);
                OnWaypointUnregistered?.Invoke(target);
            }
        }

        /// <summary>Refreshes icon, tint, and label on an already registered target's indicator.</summary>
        public void RefreshWaypointVisuals(WaypointTarget target)
        {
            if (target != null && _activeWaypoints.TryGetValue(target, out WaypointUI ui) && ui != null)
            {
                ui.RefreshVisuals(target);
            }
        }

        /// <summary>Attempts to retrieve the pooled UI element currently bound to a target.</summary>
        public bool TryGetWaypointUI(WaypointTarget target, out WaypointUI ui)
        {
            if (target == null)
            {
                ui = null;
                return false;
            }
            return _activeWaypoints.TryGetValue(target, out ui);
        }

        private void LateUpdate()
        {
            ForceUpdateNow();
        }

        /// <summary>
        /// Executes a full projection, priority-sorting, safe-zone clamping, and arrow-orientation pass.
        /// Invoked automatically in <c>LateUpdate</c> and exposed for deterministic Editor verification.
        /// </summary>
        public void ForceUpdateNow()
        {
            VisibleCount = 0;

            if (_activeWaypoints.Count == 0) return;

            if (IsHidden)
            {
                HideAllActiveIndicators();
                return;
            }

            Camera cam = TargetCamera;
            if (cam == null) return;

            ResolveContainerAndCanvas();
            if (_indicatorContainer == null) return;

            WaypointConfig cfg = Config;
            Transform refTransform = _player != null ? _player : cam.transform;
            Vector3 refPos = refTransform.position;

            // Reuse buffer to avoid per-frame allocations.
            _sortBuffer.Clear();
            foreach (var kvp in _activeWaypoints)
            {
                if (kvp.Key != null && kvp.Value != null)
                {
                    _sortBuffer.Add(kvp.Key);
                }
            }

            _sortBuffer.Sort((a, b) => CompareTargets(a, b, refPos));

            Vector2 pad = cfg.EdgePadding;
            Vector2 halfBounds = new Vector2(0.5f - pad.x, 0.5f - pad.y);
            Camera uiCamera = (_rootCanvas != null && _rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? _rootCanvas.worldCamera
                : null;

            int cappedCount = 0;
            float smooth = cfg.PositionSmoothSpeed;

            for (int i = 0; i < _sortBuffer.Count; i++)
            {
                WaypointTarget target = _sortBuffer[i];
                WaypointUI ui = _activeWaypoints[target];

                Vector3 worldPos = target.WorldPosition;
                float distance = Vector3.Distance(worldPos, refPos);

                Vector3 vp = cam.WorldToViewportPoint(worldPos);
                bool behindCamera = vp.z < 0f;
                bool insideViewport = !behindCamera &&
                    vp.x >= pad.x && vp.x <= 1f - pad.x &&
                    vp.y >= pad.y && vp.y <= 1f - pad.y;
                bool isOffScreen = !insideViewport;

                // Visibility rules
                bool shouldShow;
                if (isOffScreen)
                {
                    bool withinRange = !target.ConsiderShowDistance || distance <= cfg.MaxShowDistance;
                    shouldShow = withinRange && (target.AlwaysShow || cappedCount < cfg.MaxVisibleWaypoints);
                }
                else
                {
                    if (!target.ShowWhenInsideCamera)
                    {
                        shouldShow = false;
                    }
                    else
                    {
                        bool farEnough = distance >= cfg.MinHideDistance;
                        shouldShow = farEnough && (target.AlwaysShow || cappedCount < cfg.MaxVisibleWaypoints);
                    }
                }

                if (!shouldShow)
                {
                    if (ui.gameObject.activeSelf) ui.gameObject.SetActive(false);
                    continue;
                }

                if (!target.AlwaysShow) cappedCount++;
                VisibleCount++;

                if (!ui.gameObject.activeSelf) ui.gameObject.SetActive(true);

                // Compute projected screen position and directional arrow vector
                Vector2 targetScreenPos = cam.ViewportToScreenPoint(vp);
                Vector2 clampedVp;
                Vector2 pointerDir;

                if (isOffScreen)
                {
                    Vector2 dir;
                    if (behindCamera)
                    {
                        Vector3 camLocal = cam.transform.InverseTransformPoint(worldPos);
                        // Push behind-camera targets toward the bottom/side edges rather than top edge.
                        dir = new Vector2(camLocal.x, Mathf.Min(camLocal.y, -Mathf.Max(0.25f, Mathf.Abs(camLocal.z) * 0.35f)));
                        if (dir.sqrMagnitude < 0.0001f) dir = Vector2.down;
                    }
                    else
                    {
                        dir = new Vector2(vp.x - 0.5f, vp.y - 0.5f);
                        if (dir.sqrMagnitude < 0.0001f) dir = Vector2.up;
                    }

                    float tX = Mathf.Abs(dir.x) > 0.0001f ? halfBounds.x / Mathf.Abs(dir.x) : float.PositiveInfinity;
                    float tY = Mathf.Abs(dir.y) > 0.0001f ? halfBounds.y / Mathf.Abs(dir.y) : float.PositiveInfinity;
                    float t = Mathf.Min(tX, tY);

                    clampedVp = new Vector2(
                        Mathf.Clamp(0.5f + dir.x * t, pad.x, 1f - pad.x),
                        Mathf.Clamp(0.5f + dir.y * t, pad.y, 1f - pad.y));
                    pointerDir = dir.normalized;
                }
                else
                {
                    clampedVp = new Vector2(vp.x, Mathf.Clamp(vp.y + cfg.OnScreenVerticalOffset, pad.y, 1f - pad.y));
                    pointerDir = Vector2.down;
                }

                Vector2 indicatorScreenPos = cam.ViewportToScreenPoint(new Vector3(clampedVp.x, clampedVp.y, 0f));

                // Safe-zone vertical clamping (accounting for rotating arrow swing radius)
                if (ScreenTopBoundary.HasValue)
                {
                    float upperExtent = ui.GetUpperExtent(uiCamera);
                    float maxY = ScreenTopBoundary.Value - upperExtent;
                    if (indicatorScreenPos.y > maxY) indicatorScreenPos.y = maxY;
                }

                if (ScreenBottomBoundary.HasValue)
                {
                    float lowerExtent = ui.GetLowerExtent(uiCamera);
                    float minY = ScreenBottomBoundary.Value + lowerExtent;
                    if (indicatorScreenPos.y < minY) indicatorScreenPos.y = minY;
                }

                if (isOffScreen && !behindCamera)
                {
                    Vector2 delta = targetScreenPos - indicatorScreenPos;
                    if (delta.sqrMagnitude > 0.01f) pointerDir = delta.normalized;
                }

                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _indicatorContainer, indicatorScreenPos, uiCamera, out Vector2 localPos))
                {
                    if (smooth > 0f && Application.isPlaying)
                    {
                        ui.RectTransform.anchoredPosition = Vector2.Lerp(
                            ui.RectTransform.anchoredPosition,
                            localPos,
                            1f - Mathf.Exp(-smooth * Time.unscaledDeltaTime));
                    }
                    else
                    {
                        ui.RectTransform.anchoredPosition = localPos;
                    }
                }

                ui.UpdateArrow(isOffScreen, pointerDir);
                ui.UpdateDistance(distance, cfg.ShowDistanceLabel, cfg.DistanceUnitSuffix);
            }
        }

        private static int CompareTargets(WaypointTarget a, WaypointTarget b, Vector3 refPos)
        {
            // 1. AlwaysShow targets first
            if (a.AlwaysShow != b.AlwaysShow) return a.AlwaysShow ? -1 : 1;

            // 2. Higher priority first
            int priorityCmp = b.Priority.CompareTo(a.Priority);
            if (priorityCmp != 0) return priorityCmp;

            // 3. Nearest distance first
            float sqrA = (a.WorldPosition - refPos).sqrMagnitude;
            float sqrB = (b.WorldPosition - refPos).sqrMagnitude;
            return sqrA.CompareTo(sqrB);
        }

        private void HideAllActiveIndicators()
        {
            foreach (var kvp in _activeWaypoints)
            {
                if (kvp.Value != null && kvp.Value.gameObject.activeSelf)
                {
                    kvp.Value.gameObject.SetActive(false);
                }
            }
        }

        private void EvaluateHiddenStateChanged()
        {
            bool effective = IsHidden;
            if (effective != _lastEffectiveHidden)
            {
                _lastEffectiveHidden = effective;
                if (effective) HideAllActiveIndicators();
                OnHiddenStateChanged?.Invoke(effective);
            }
        }

        private void PrewarmPool(int count)
        {
            if (_waypointPrefab == null || count <= 0) return;
            ResolveContainerAndCanvas();

            for (int i = 0; i < count; i++)
            {
                WaypointUI ui = Instantiate(_waypointPrefab, _indicatorContainer);
                ui.gameObject.SetActive(false);
                _pool.Push(ui);
            }
        }

        private WaypointUI AcquireUI()
        {
            ResolveContainerAndCanvas();

            while (_pool.Count > 0)
            {
                WaypointUI pooled = _pool.Pop();
                if (pooled != null) return pooled;
            }

            if (_waypointPrefab == null)
            {
                Debug.LogWarning("[WaypointManager] Cannot create waypoint indicator: WaypointPrefab is not assigned.");
                return null;
            }

            return Instantiate(_waypointPrefab, _indicatorContainer);
        }

        private void ReleaseUI(WaypointUI ui)
        {
            if (ui == null) return;
            ui.gameObject.SetActive(false);
            _pool.Push(ui);
        }

        private void ResolveContainerAndCanvas()
        {
            if (_indicatorContainer == null)
            {
                _indicatorContainer = transform as RectTransform;
            }

            if (_rootCanvas == null && _indicatorContainer != null)
            {
                Canvas parentCanvas = _indicatorContainer.GetComponentInParent<Canvas>();
                if (parentCanvas != null)
                {
                    _rootCanvas = parentCanvas.rootCanvas;
                }
            }
        }
    }
}
