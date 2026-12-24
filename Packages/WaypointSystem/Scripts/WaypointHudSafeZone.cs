using UnityEngine;

namespace WaypointSystem
{
    /// <summary>
    /// Measures active top and/or bottom HUD panels each frame before <see cref="WaypointManager"/>
    /// executes and updates <see cref="WaypointManager.ScreenTopBoundary"/> and
    /// <see cref="WaypointManager.ScreenBottomBoundary"/> so clamped indicators never overlap HUD bars.
    /// </summary>
    [DefaultExecutionOrder(900)]
    [RequireComponent(typeof(WaypointManager))]
    public class WaypointHudSafeZone : MonoBehaviour
    {
        [Tooltip("Optional top HUD panel (e.g., Quest Banner or Compass) that waypoints must stay below.")]
        [SerializeField] private RectTransform _topProtectedPanel;

        [Tooltip("Optional bottom HUD panel (e.g., Action Bar) that waypoints must stay above.")]
        [SerializeField] private RectTransform _bottomProtectedPanel;

        [Tooltip("Extra screen gap (in reference canvas pixels) maintained between indicators and protected panels.")]
        [SerializeField, Min(0f)] private float _panelGap = 12f;

        private WaypointManager _waypointManager;
        private readonly Vector3[] _corners = new Vector3[4];

        public RectTransform TopProtectedPanel
        {
            get => _topProtectedPanel;
            set => _topProtectedPanel = value;
        }

        public RectTransform BottomProtectedPanel
        {
            get => _bottomProtectedPanel;
            set => _bottomProtectedPanel = value;
        }

        public float PanelGap
        {
            get => _panelGap;
            set => _panelGap = Mathf.Max(0f, value);
        }

        private void Awake()
        {
            _waypointManager = GetComponent<WaypointManager>();
        }

        private void LateUpdate()
        {
            UpdateBoundariesNow();
        }

        /// <summary>Computes and applies protected top/bottom screen boundaries immediately.</summary>
        public void UpdateBoundariesNow()
        {
            if (_waypointManager == null) _waypointManager = GetComponent<WaypointManager>();
            if (_waypointManager == null) return;

            _waypointManager.ScreenTopBoundary = ComputeBottomEdgeScreenY(_topProtectedPanel, out float topScale)
                is float topBottomY
                ? topBottomY - _panelGap * topScale
                : (float?)null;

            _waypointManager.ScreenBottomBoundary = ComputeTopEdgeScreenY(_bottomProtectedPanel, out float botScale)
                is float botTopY
                ? botTopY + _panelGap * botScale
                : (float?)null;
        }

        private void OnDisable()
        {
            if (_waypointManager != null)
            {
                _waypointManager.ScreenTopBoundary = null;
                _waypointManager.ScreenBottomBoundary = null;
            }
        }

        private float? ComputeBottomEdgeScreenY(RectTransform panel, out float scaleFactor)
        {
            scaleFactor = 1f;
            if (!TryGetPanelCanvas(panel, out Canvas rootCanvas, out Camera uiCamera)) return null;

            scaleFactor = rootCanvas.scaleFactor;
            panel.GetWorldCorners(_corners);
            float bottom = float.PositiveInfinity;
            for (int i = 0; i < 4; i++)
            {
                float y = RectTransformUtility.WorldToScreenPoint(uiCamera, _corners[i]).y;
                if (y < bottom) bottom = y;
            }
            return bottom;
        }

        private float? ComputeTopEdgeScreenY(RectTransform panel, out float scaleFactor)
        {
            scaleFactor = 1f;
            if (!TryGetPanelCanvas(panel, out Canvas rootCanvas, out Camera uiCamera)) return null;

            scaleFactor = rootCanvas.scaleFactor;
            panel.GetWorldCorners(_corners);
            float top = float.NegativeInfinity;
            for (int i = 0; i < 4; i++)
            {
                float y = RectTransformUtility.WorldToScreenPoint(uiCamera, _corners[i]).y;
                if (y > top) top = y;
            }
            return top;
        }

        private static bool TryGetPanelCanvas(RectTransform panel, out Canvas rootCanvas, out Camera uiCamera)
        {
            rootCanvas = null;
            uiCamera = null;
            if (panel == null || !panel.gameObject.activeInHierarchy) return false;

            Canvas canvas = panel.GetComponentInParent<Canvas>();
            if (canvas == null || !canvas.isActiveAndEnabled) return false;

            rootCanvas = canvas.rootCanvas;
            uiCamera = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : rootCanvas.worldCamera;
            return true;
        }
    }
}
