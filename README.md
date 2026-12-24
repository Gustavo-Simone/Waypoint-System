# Unity Waypoint Indicator System

[![Unity 6](https://img.shields.io/badge/Unity-6000.6+-black.svg?style=flat&logo=unity)](https://unity.com/)
[![C#](https://img.shields.io/badge/C%23-UPM_%26_Data--Driven-blue.svg)](https://docs.microsoft.com/dotnet/csharp/)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

A **modular Unity 6 screen-space waypoint & off-screen indicator package** (extracted and generalized from production mobile work in *Island Scavenger*) featuring **Object Pooling**, **Priority & Distance Capping**, **Behind-Camera Edge Projection**, **Multi-Source Reference-Counted Hide Locks**, and **Rotation-Aware HUD Safe-Zone Clamping**.

<p align="center">
  <img src="Docs/Images/waypoint-demo.gif" alt="Unity Waypoint Indicator System live 3D 360-degree tracking, HUD safe-zone, and hide-lock demo" width="760">
  <br/><em>Play Mode demo: 360° camera sweep -> On-Screen / Off-Screen / Behind-Camera projection -> Top & Bottom HUD Safe-Zone clamping -> Dynamic pooled target spawn & Max Cap -> Multi-Source Hide Locks -> Resume.</em>
</p>

| 360° On-Screen & Off-Screen Tracking | Rotation-Aware HUD Safe-Zone Clamping | Multi-Source Hide Locks (`Locks: 2`) |
| :---: | :---: | :---: |
| ![360 Waypoint Tracking](Docs/Images/waypoint-overview.png) | ![HUD Safe-Zone Clamping](Docs/Images/waypoint-safezone.png) | ![Multi-Source Hide Locks](Docs/Images/waypoint-hidelocks.png) |

---

## Core Modules

### 1. Waypoint Tracking & Object Pooling (`WaypointManager`, `WaypointConfig`)
- **Camera-Synced `LateUpdate` (`[DefaultExecutionOrder(1000)]`)**: Projects every registered world target after camera movement completes, eliminating 1-frame UI jitter.
- **Zero-Churn Object Pooling**: Reuses `WaypointUI` instances from an internal `Stack<WaypointUI>` as targets enable, disable, spawn, or despawn dynamically.
- **Data-Driven Configuration (`WaypointConfig`)**: ScriptableObject controlling viewport edge padding, on-screen vertical offset, max show distance, min hide distance, max visible count, distance unit suffix, and optional smoothing.
- **Priority & Nearest-Distance Capping**: Zero-allocation reusable sort buffer ranks indicators by `AlwaysShow` -> `Priority` (desc) -> nearest distance (asc) before enforcing `MaxVisibleWaypoints`.
- **Smooth Edge & Behind-Camera Projection**: Ray-box viewport clamping glides off-screen indicators smoothly along screen edges and projects targets behind the camera onto the bottom/side edges so they never falsely snap to the top edge.

### 2. Multi-Source Hide Locks & Lifecycle Events (`WaypointManager`)
- **Reference-Counted Hiding**: Independent gameplay systems (combat arenas, cutscenes, dialogue modals) call `WaypointManager.Instance.RequestHide(this, true/false)`. Releasing one lock never reveals indicators while another source still holds a lock.
- **Typed C# Events**: Exposes `OnWaypointRegistered`, `OnWaypointUnregistered`, and `OnHiddenStateChanged` for clean decoupled HUD or audio hooks.

### 3. World Targets & Pooled Indicators (`WaypointTarget`, `WaypointUI`)
- **Safe Deferred Registration**: Targets whose icon sprite is assigned asynchronously wait safely for initialization and cancel pending coroutines in `OnDisable()` so disabled objects never register late.
- **Zero-Alloc Distance Formatting**: `WaypointUI` caches rounded integer distance values and only rebuilds the string when the displayed meter value changes.
- **Universal Canvas Support**: Uses `RectTransformUtility` projection math so indicators work identically across both `ScreenSpaceOverlay` and `ScreenSpaceCamera` canvases.

### 4. Rotation-Aware HUD Safe Zones (`WaypointHudSafeZone`)
- **Ordered Pre-Pass (`[DefaultExecutionOrder(900)]`)**: Measures active top and/or bottom protected `RectTransform` panels (e.g., Quest Banners, Action Bars) before `WaypointManager` runs.
- **Arrow Swing-Radius Margin**: `WaypointUI.GetUpperExtent()` and `GetLowerExtent()` reserve the directional arrow's full rotation radius so indicators clamped below a top HUD bar or above a bottom bar never overlap at any rotation angle.

---

## Architecture Overview

```mermaid
flowchart TD
    subgraph World Layer
        WT[WaypointTarget<br/>Priority / Tint / Offset / Deferred Sprite]
        CFG[WaypointConfig<br/>ScriptableObject]
    end

    subgraph HUD Safe-Zone Pre-Pass
        SZ[WaypointHudSafeZone<br/>Order 900: Top & Bottom Panels]
    end

    subgraph Core Manager
        WM[WaypointManager<br/>Order 1000: LateUpdate + Pool + Sort + Hide Locks]
        POOL[Stack&lt;WaypointUI&gt;<br/>Object Pool]
    end

    subgraph Screen UI Layer
        WUI[WaypointUI<br/>Badge + Rotating Arrow + Cached Distance]
    end

    WT -->|Register / Unregister| WM
    CFG --> WM
    SZ -->|ScreenTop / Bottom Boundary| WM
    WM <-->|Acquire / Release| POOL
    WM -->|Project, Clamp & Orient| WUI
    WUI -.->|GetUpperExtent / GetLowerExtent| WM
```

---

## Quick Start & Integration

### 1. Run the Playable Demo
1. Open the project in **Unity 6** (`6000.6+`).
2. Open [`Assets/Scenes/WaypointDemo.unity`](Assets/Scenes/WaypointDemo.unity) (or rebuild via **Tools > Waypoint System > Build Playable Demo Scene**).
3. Press **Play** to orbit the 3D exploration arena (`A`/`D` or **Auto-Orbit**), toggle the **Top Quest Safe-Zone**, stack **Combat + Cutscene Hide Locks**, change **Max Cap**, and spawn/despawn dynamic pooled targets.
4. Run **Tools > Waypoint System > Run Self Checks** to execute all **14 deterministic verification checks**.

### 2. In Code
```csharp
using WaypointSystem;

// Configure a dynamically spawned world target:
var target = spawnedObj.AddComponent<WaypointTarget>();
target.Configure(alwaysShow: true, considerShowDistance: false, showWhenInsideCamera: true, priority: 10);
target.SetTint(new Color(0.98f, 0.72f, 0.16f));
target.SetLabel("MAIN QUEST");
target.SetIcon(questIconSprite);

// Stack independent hide locks without clobbering other systems:
WaypointManager.Instance.RequestHide(this, true);   // e.g., entering combat arena
WaypointManager.Instance.RequestHide(this, false);  // releasing combat lock

// Subscribe to lifecycle events:
WaypointManager.Instance.OnWaypointRegistered += t => Debug.Log($"Tracking {t.name}");
WaypointManager.Instance.OnHiddenStateChanged += hidden => Debug.Log($"Waypoints hidden: {hidden}");
```

### 3. Install via Unity Package Manager
In Unity **Window > Package Manager > + > Add package from git URL...**:
```text
https://github.com/Gustavo-Simone/Waypoint-System.git?path=Packages/WaypointSystem
```

---

## Project Structure

```text
Packages/WaypointSystem/
├── package.json                                 # UPM manifest (com.gustavosimone.waypointsystem)
├── CHANGELOG.md
├── Scripts/
│   ├── GustavoSimone.WaypointSystem.asmdef
│   ├── WaypointConfig.cs                        # Designer ScriptableObject settings asset
│   ├── WaypointTarget.cs                        # World-space target + deferred registration + gizmos
│   ├── WaypointUI.cs                            # Pooled indicator + rotation-aware extent math
│   ├── WaypointManager.cs                       # LateUpdate projection, pooling, sorting & hide locks
│   └── WaypointHudSafeZone.cs                   # Generic top/bottom HUD panel boundary reporter
└── Editor/
    ├── GustavoSimone.WaypointSystem.Editor.asmdef
    └── WaypointSystemSelfChecks.cs              # 14 deterministic verification self-checks
Assets/
├── Editor/WaypointDemoBuilder.cs                # 1-click demo scene, sprite & prefab builder
├── Prefabs/
│   ├── WaypointConfig.asset                     # Default ScriptableObject configuration
│   └── UI/
│       ├── WaypointIndicator.prefab             # Reusable pooled indicator UI prefab
│       └── WaypointManager.prefab               # Pre-wired manager + safe-zone prefab
├── Scenes/WaypointDemo.unity                    # Playable 3D exploration sandbox scene
└── Scripts/Demo/WaypointDemoController.cs
```

---

## License
Released under the [MIT License](LICENSE).
