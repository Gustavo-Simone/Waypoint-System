using System.Collections;
using UnityEngine;

namespace WaypointSystem
{
    /// <summary>
    /// Attach to any world-space GameObject to track it via <see cref="WaypointManager"/>.
    /// Supports deferred sprite assignment, priority ranking, distance rules, and runtime reconfiguration.
    /// </summary>
    [DisallowMultipleComponent]
    public class WaypointTarget : MonoBehaviour
    {
        [Header("Visuals")]
        [SerializeField] private Sprite _icon;
        [SerializeField] private Color _tint = Color.white;
        [SerializeField] private string _label = string.Empty;

        [Header("Tracking Rules")]
        [Tooltip("Higher priority waypoints win visible slots first when MaxVisibleWaypoints is capped.")]
        [SerializeField] private int _priority = 0;
        [SerializeField] private bool _alwaysShow = false;
        [SerializeField] private bool _considerShowDistance = true;
        [SerializeField] private bool _showWhenInsideCamera = true;
        [SerializeField] private Vector3 _worldOffset = new Vector3(0f, 1.8f, 0f);

        private Coroutine _deferredRegistrationRoutine;
        private bool _isRegistered;

        public Sprite Icon => _icon;
        public Color Tint => _tint;
        public string Label => _label;
        public int Priority => _priority;
        public bool AlwaysShow => _alwaysShow;
        public bool ConsiderShowDistance => _considerShowDistance;
        public bool ShowWhenInsideCamera => _showWhenInsideCamera;
        public Vector3 WorldOffset => _worldOffset;
        public Vector3 WorldPosition => transform.position + _worldOffset;
        public bool IsRegistered => _isRegistered;

        private void OnEnable()
        {
            TryRegisterOrDefer();
        }

        private void OnDisable()
        {
            // Cancel any pending deferred registration so a disabled target never registers late.
            if (_deferredRegistrationRoutine != null)
            {
                StopCoroutine(_deferredRegistrationRoutine);
                _deferredRegistrationRoutine = null;
            }

            if (_isRegistered && WaypointManager.HasInstance)
            {
                WaypointManager.Instance.UnregisterWaypoint(this);
            }

            _isRegistered = false;
        }

        private void TryRegisterOrDefer()
        {
            if (_isRegistered) return;

            if (_icon != null && WaypointManager.HasInstance)
            {
                WaypointManager.Instance.RegisterWaypoint(this);
                return;
            }

            if (Application.isPlaying && _deferredRegistrationRoutine == null)
            {
                _deferredRegistrationRoutine = StartCoroutine(RegisterWhenReadyRoutine());
            }
        }

        private IEnumerator RegisterWhenReadyRoutine()
        {
            yield return new WaitUntil(() => _icon != null && WaypointManager.Instance != null);
            _deferredRegistrationRoutine = null;

            if (isActiveAndEnabled && !_isRegistered)
            {
                WaypointManager.Instance.RegisterWaypoint(this);
            }
        }

        internal void MarkRegistered(bool registered)
        {
            _isRegistered = registered;
        }

        /// <summary>Updates the icon sprite at runtime and registers immediately if previously waiting.</summary>
        public void SetIcon(Sprite icon)
        {
            _icon = icon;
            if (_isRegistered && WaypointManager.HasInstance)
            {
                WaypointManager.Instance.RefreshWaypointVisuals(this);
            }
            else if (isActiveAndEnabled && _icon != null && WaypointManager.HasInstance)
            {
                if (_deferredRegistrationRoutine != null)
                {
                    StopCoroutine(_deferredRegistrationRoutine);
                    _deferredRegistrationRoutine = null;
                }
                WaypointManager.Instance.RegisterWaypoint(this);
            }
        }

        /// <summary>Updates the indicator accent tint at runtime.</summary>
        public void SetTint(Color tint)
        {
            _tint = tint;
            if (_isRegistered && WaypointManager.HasInstance)
            {
                WaypointManager.Instance.RefreshWaypointVisuals(this);
            }
        }

        /// <summary>Updates the optional short label displayed on the indicator.</summary>
        public void SetLabel(string label)
        {
            _label = label ?? string.Empty;
            if (_isRegistered && WaypointManager.HasInstance)
            {
                WaypointManager.Instance.RefreshWaypointVisuals(this);
            }
        }

        /// <summary>Configures tracking behavior dynamically from code.</summary>
        public void Configure(
            bool alwaysShow,
            bool considerShowDistance,
            bool showWhenInsideCamera,
            int priority = 0,
            Vector3? worldOffset = null)
        {
            _alwaysShow = alwaysShow;
            _considerShowDistance = considerShowDistance;
            _showWhenInsideCamera = showWhenInsideCamera;
            _priority = priority;
            if (worldOffset.HasValue)
            {
                _worldOffset = worldOffset.Value;
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = _tint;
            Gizmos.DrawLine(transform.position, WorldPosition);
            Gizmos.DrawWireSphere(WorldPosition, 0.35f);
        }
#endif
    }
}
