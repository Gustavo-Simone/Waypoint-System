using UnityEngine;
using UnityEngine.UI;

namespace WaypointSystem
{
    /// <summary>
    /// Pooled screen-space UI element rendered for an active <see cref="WaypointTarget"/>.
    /// Computes rotation-radius-aware upper and lower screen extents so clamped indicators
    /// never overlap protected HUD safe zones.
    /// </summary>
    [DisallowMultipleComponent]
    public class WaypointUI : MonoBehaviour
    {
        [Header("Hierarchy References")]
        [SerializeField] private RectTransform _rotateIndicator;
        [SerializeField] private Image _iconImage;
        [SerializeField] private Image _backgroundImage;
        [SerializeField] private Image _arrowImage;
        [SerializeField] private Text _distanceText;
        [SerializeField] private Text _labelText;

        private RectTransform _rectTransform;
        private Graphic[] _graphics;
        private readonly Vector3[] _corners = new Vector3[4];
        private int _lastRoundedDistance = int.MinValue;
        private string _lastUnitSuffix;

        public RectTransform RectTransform
        {
            get
            {
                if (_rectTransform == null) _rectTransform = transform as RectTransform;
                return _rectTransform;
            }
        }

        public RectTransform RotateIndicator => _rotateIndicator;

        public void WireReferences(
            RectTransform rotateIndicator,
            Image iconImage,
            Image backgroundImage,
            Image arrowImage,
            Text distanceText,
            Text labelText)
        {
            _rotateIndicator = rotateIndicator;
            _iconImage = iconImage;
            _backgroundImage = backgroundImage;
            _arrowImage = arrowImage;
            _distanceText = distanceText;
            _labelText = labelText;
            CacheGraphics();
        }

        internal void Bind(WaypointTarget target)
        {
            CacheGraphics();
            _lastRoundedDistance = int.MinValue;
            _lastUnitSuffix = null;
            RefreshVisuals(target);
        }

        internal void RefreshVisuals(WaypointTarget target)
        {
            if (target == null) return;

            if (_iconImage != null)
            {
                _iconImage.sprite = target.Icon;
                _iconImage.color = Color.white;
                _iconImage.enabled = target.Icon != null;
            }

            if (_backgroundImage != null)
            {
                Color bg = target.Tint;
                bg.a = _backgroundImage.color.a > 0.01f ? _backgroundImage.color.a : 0.92f;
                _backgroundImage.color = bg;
            }

            if (_arrowImage != null)
            {
                _arrowImage.color = target.Tint;
            }

            if (_labelText != null)
            {
                bool hasLabel = !string.IsNullOrEmpty(target.Label);
                _labelText.gameObject.SetActive(hasLabel);
                if (hasLabel)
                {
                    _labelText.text = target.Label;
                }
            }
        }

        internal void UpdateDistance(float distance, bool showDistance, string unitSuffix)
        {
            if (_distanceText == null) return;

            if (_distanceText.gameObject.activeSelf != showDistance)
            {
                _distanceText.gameObject.SetActive(showDistance);
            }

            if (!showDistance) return;

            int rounded = Mathf.RoundToInt(Mathf.Max(0f, distance));
            if (rounded != _lastRoundedDistance || !string.Equals(_lastUnitSuffix, unitSuffix))
            {
                _lastRoundedDistance = rounded;
                _lastUnitSuffix = unitSuffix;
                _distanceText.text = string.IsNullOrEmpty(unitSuffix)
                    ? rounded.ToString()
                    : $"{rounded}{unitSuffix}";
            }
        }

        internal void UpdateArrow(bool isOffScreen, Vector2 pointerDirection)
        {
            if (_rotateIndicator == null) return;

            if (_arrowImage != null)
            {
                _arrowImage.enabled = isOffScreen;
            }

            if (isOffScreen && pointerDirection.sqrMagnitude > 0.0001f)
            {
                float angle = Mathf.Atan2(pointerDirection.y, pointerDirection.x) * Mathf.Rad2Deg - 90f;
                _rotateIndicator.localRotation = Quaternion.Euler(0f, 0f, angle);
            }
            else
            {
                _rotateIndicator.localRotation = Quaternion.Euler(0f, 0f, 180f);
            }
        }

        /// <summary>
        /// Computes the maximum screen-pixel height above this indicator's pivot,
        /// reserving the rotating arrow's full swing radius so top HUD clamping never overlaps.
        /// Works for both ScreenSpaceOverlay and ScreenSpaceCamera canvases.
        /// </summary>
        public float GetUpperExtent(Camera uiCamera)
        {
            CacheGraphics();
            Vector2 pivotScreen = RectTransformUtility.WorldToScreenPoint(uiCamera, RectTransform.position);
            Vector2 rotatePivotScreen = _rotateIndicator != null
                ? RectTransformUtility.WorldToScreenPoint(uiCamera, _rotateIndicator.position)
                : pivotScreen;

            float top = pivotScreen.y;
            for (int i = 0; i < _graphics.Length; i++)
            {
                Graphic graphic = _graphics[i];
                if (graphic == null || !graphic.gameObject.activeInHierarchy) continue;

                graphic.rectTransform.GetWorldCorners(_corners);
                bool rotates = _rotateIndicator != null && graphic.transform.IsChildOf(_rotateIndicator);
                for (int c = 0; c < 4; c++)
                {
                    Vector2 cornerScreen = RectTransformUtility.WorldToScreenPoint(uiCamera, _corners[c]);
                    float cornerTop = rotates
                        ? rotatePivotScreen.y + Vector2.Distance(cornerScreen, rotatePivotScreen)
                        : cornerScreen.y;
                    if (cornerTop > top) top = cornerTop;
                }
            }

            return Mathf.Max(0f, top - pivotScreen.y);
        }

        /// <summary>
        /// Computes the maximum screen-pixel depth below this indicator's pivot,
        /// reserving the rotating arrow's full swing radius for bottom HUD safe-zone clamping.
        /// </summary>
        public float GetLowerExtent(Camera uiCamera)
        {
            CacheGraphics();
            Vector2 pivotScreen = RectTransformUtility.WorldToScreenPoint(uiCamera, RectTransform.position);
            Vector2 rotatePivotScreen = _rotateIndicator != null
                ? RectTransformUtility.WorldToScreenPoint(uiCamera, _rotateIndicator.position)
                : pivotScreen;

            float bottom = pivotScreen.y;
            for (int i = 0; i < _graphics.Length; i++)
            {
                Graphic graphic = _graphics[i];
                if (graphic == null || !graphic.gameObject.activeInHierarchy) continue;

                graphic.rectTransform.GetWorldCorners(_corners);
                bool rotates = _rotateIndicator != null && graphic.transform.IsChildOf(_rotateIndicator);
                for (int c = 0; c < 4; c++)
                {
                    Vector2 cornerScreen = RectTransformUtility.WorldToScreenPoint(uiCamera, _corners[c]);
                    float cornerBottom = rotates
                        ? rotatePivotScreen.y - Vector2.Distance(cornerScreen, rotatePivotScreen)
                        : cornerScreen.y;
                    if (cornerBottom < bottom) bottom = cornerBottom;
                }
            }

            return Mathf.Max(0f, pivotScreen.y - bottom);
        }

        private void CacheGraphics()
        {
            if (_graphics == null || _graphics.Length == 0)
            {
                _graphics = GetComponentsInChildren<Graphic>(true);
            }
        }
    }
}
