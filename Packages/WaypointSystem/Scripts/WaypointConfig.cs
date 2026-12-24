using UnityEngine;

namespace WaypointSystem
{
    /// <summary>
    /// Designer-configurable settings asset controlling viewport edge padding,
    /// visibility distances, max simultaneous indicators, and label formatting.
    /// </summary>
    [CreateAssetMenu(fileName = "WaypointConfig", menuName = "Waypoint System/Waypoint Config")]
    public class WaypointConfig : ScriptableObject
    {
        [Header("Screen Framing")]
        [Tooltip("Normalized viewport padding from screen edges (0 to 0.45).")]
        [SerializeField] private Vector2 _edgePadding = new Vector2(0.06f, 0.08f);

        [Tooltip("Normalized vertical viewport offset added when a waypoint is visible on-screen.")]
        [SerializeField, Range(-0.25f, 0.25f)] private float _onScreenVerticalOffset = 0.055f;

        [Header("Distance & Visibility Limits")]
        [Tooltip("Maximum world distance at which off-screen targets with ConsiderShowDistance are displayed.")]
        [SerializeField, Min(0f)] private float _maxShowDistance = 120f;

        [Tooltip("Minimum world distance below which on-screen targets auto-hide to prevent HUD clutter.")]
        [SerializeField, Min(0f)] private float _minHideDistance = 2.5f;

        [Tooltip("Maximum simultaneous non-AlwaysShow indicators allowed on screen (sorted by Priority then nearest distance).")]
        [SerializeField, Min(1)] private int _maxVisibleWaypoints = 6;

        [Header("Presentation")]
        [Tooltip("Display live distance text below each indicator.")]
        [SerializeField] private bool _showDistanceLabel = true;

        [Tooltip("Unit suffix appended to formatted distances (e.g., \"m\").")]
        [SerializeField] private string _distanceUnitSuffix = "m";

        [Tooltip("Optional screen-space smoothing speed. Set to 0 for instant zero-lag tracking.")]
        [SerializeField, Min(0f)] private float _positionSmoothSpeed = 0f;

        public Vector2 EdgePadding => new Vector2(
            Mathf.Clamp(_edgePadding.x, 0.01f, 0.45f),
            Mathf.Clamp(_edgePadding.y, 0.01f, 0.45f));

        public float OnScreenVerticalOffset => _onScreenVerticalOffset;
        public float MaxShowDistance => _maxShowDistance;
        public float MinHideDistance => _minHideDistance;
        public int MaxVisibleWaypoints => Mathf.Max(1, _maxVisibleWaypoints);
        public bool ShowDistanceLabel => _showDistanceLabel;
        public string DistanceUnitSuffix => _distanceUnitSuffix ?? string.Empty;
        public float PositionSmoothSpeed => _positionSmoothSpeed;

        public void ConfigureRuntime(
            Vector2 edgePadding,
            float onScreenVerticalOffset,
            float maxShowDistance,
            float minHideDistance,
            int maxVisibleWaypoints,
            bool showDistanceLabel = true,
            string distanceUnitSuffix = "m",
            float positionSmoothSpeed = 0f)
        {
            _edgePadding = edgePadding;
            _onScreenVerticalOffset = onScreenVerticalOffset;
            _maxShowDistance = Mathf.Max(0f, maxShowDistance);
            _minHideDistance = Mathf.Max(0f, minHideDistance);
            _maxVisibleWaypoints = Mathf.Max(1, maxVisibleWaypoints);
            _showDistanceLabel = showDistanceLabel;
            _distanceUnitSuffix = distanceUnitSuffix ?? string.Empty;
            _positionSmoothSpeed = Mathf.Max(0f, positionSmoothSpeed);
        }

        public static WaypointConfig CreateRuntimeDefault()
        {
            var config = CreateInstance<WaypointConfig>();
            config.name = "RuntimeDefaultWaypointConfig";
            return config;
        }
    }
}
