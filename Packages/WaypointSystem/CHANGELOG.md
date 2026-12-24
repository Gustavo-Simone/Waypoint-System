# Changelog

All notable changes to `com.gustavosimone.waypointsystem` will be documented in this file.

## [1.0.0] - 2026-12-24
### Added
- `WaypointConfig` ScriptableObject for designer-driven edge padding, distance thresholds, max visible cap, smoothing, and distance unit formatting.
- `WaypointTarget` world-space component with deferred sprite registration, safe `OnDisable` coroutine cancellation, runtime `Configure(...)`, priority, tint, and Scene view gizmos.
- `WaypointManager` (`[DefaultExecutionOrder(1000)]`) with `LateUpdate` camera-synced projection, `Stack<WaypointUI>` object pooling, zero-allocation priority & nearest-distance sorting, behind-camera edge projection, reference-counted multi-source `RequestHide(source, hidden)`, and typed C# events.
- `WaypointUI` screen-space indicator with zero-allocation cached distance text, dynamic directional arrow rotation, and rotation-radius-aware `GetUpperExtent` / `GetLowerExtent` safe-zone math.
- `WaypointHudSafeZone` (`[DefaultExecutionOrder(900)]`) generic HUD boundary reporter supporting both top and bottom protected `RectTransform` panels in `ScreenSpaceOverlay` and `ScreenSpaceCamera` canvases.
- 14 deterministic Editor Self-Checks (`Tools > Waypoint System > Run Self Checks`).
