using UnityEngine;
using UnityEngine.UI;
using WaypointSystem;

/// <summary>
/// Interactive controller for the playable 3D Waypoint Indicator sandbox scene.
/// Supports camera yaw sweeping, dynamic moving targets, HUD safe-zone toggling,
/// multi-source hide locks, max-visible cap switching, and dynamic target spawning.
/// </summary>
public class WaypointDemoController : MonoBehaviour
{
    [Header("World References")]
    [SerializeField] private Transform _cameraRig;
    [SerializeField] private Transform _movingRelicBeacon;
    [SerializeField] private Transform _playerBeacon;
    [SerializeField] private WaypointManager _waypointManager;
    [SerializeField] private WaypointHudSafeZone _safeZone;
    [SerializeField] private WaypointConfig _config;
    [SerializeField] private Sprite _dynamicTargetIcon;

    [Header("HUD References")]
    [SerializeField] private GameObject _topQuestBanner;
    [SerializeField] private Text _telemetryText;
    [SerializeField] private Text _statusText;
    [SerializeField] private Text _orbitBtnLabel;
    [SerializeField] private Text _safeZoneBtnLabel;
    [SerializeField] private Text _combatLockBtnLabel;
    [SerializeField] private Text _cutsceneLockBtnLabel;
    [SerializeField] private Text _capBtnLabel;
    [SerializeField] private Text _spawnBtnLabel;
    [SerializeField] private Button _orbitBtn;
    [SerializeField] private Button _safeZoneBtn;
    [SerializeField] private Button _combatLockBtn;
    [SerializeField] private Button _cutsceneLockBtn;
    [SerializeField] private Button _capBtn;
    [SerializeField] private Button _spawnBtn;

    private readonly object _combatLockToken = new object();
    private readonly object _cutsceneLockToken = new object();

    private bool _autoOrbit = true;
    private bool _combatLocked;
    private bool _cutsceneLocked;
    private int _currentCap = 6;
    private float _cameraYaw = -12f;
    private float _relicAngle = 0.6f;
    private GameObject _dynamicSpawnedBeacon;

    public float CameraYaw
    {
        get => _cameraYaw;
        set
        {
            _cameraYaw = value;
            ApplyCameraTransform();
        }
    }

    public bool AutoOrbit
    {
        get => _autoOrbit;
        set
        {
            _autoOrbit = value;
            RefreshButtonLabels();
        }
    }

    public void WireReferences(
        Transform cameraRig,
        Transform movingRelicBeacon,
        Transform playerBeacon,
        WaypointManager waypointManager,
        WaypointHudSafeZone safeZone,
        WaypointConfig config,
        Sprite dynamicTargetIcon,
        GameObject topQuestBanner,
        Text telemetryText,
        Text statusText,
        Button orbitBtn,
        Button safeZoneBtn,
        Button combatLockBtn,
        Button cutsceneLockBtn,
        Button capBtn,
        Button spawnBtn)
    {
        _cameraRig = cameraRig;
        _movingRelicBeacon = movingRelicBeacon;
        _playerBeacon = playerBeacon;
        _waypointManager = waypointManager;
        _safeZone = safeZone;
        _config = config;
        _dynamicTargetIcon = dynamicTargetIcon;
        _topQuestBanner = topQuestBanner;
        _telemetryText = telemetryText;
        _statusText = statusText;
        _orbitBtn = orbitBtn;
        _safeZoneBtn = safeZoneBtn;
        _combatLockBtn = combatLockBtn;
        _cutsceneLockBtn = cutsceneLockBtn;
        _capBtn = capBtn;
        _spawnBtn = spawnBtn;

        _orbitBtnLabel = orbitBtn.GetComponentInChildren<Text>();
        _safeZoneBtnLabel = safeZoneBtn.GetComponentInChildren<Text>();
        _combatLockBtnLabel = combatLockBtn.GetComponentInChildren<Text>();
        _cutsceneLockBtnLabel = cutsceneLockBtn.GetComponentInChildren<Text>();
        _capBtnLabel = capBtn.GetComponentInChildren<Text>();
        _spawnBtnLabel = spawnBtn.GetComponentInChildren<Text>();
    }

    private void Start()
    {
        if (_orbitBtn != null) _orbitBtn.onClick.AddListener(ToggleAutoOrbit);
        if (_safeZoneBtn != null) _safeZoneBtn.onClick.AddListener(ToggleSafeZoneBanner);
        if (_combatLockBtn != null) _combatLockBtn.onClick.AddListener(ToggleCombatLock);
        if (_cutsceneLockBtn != null) _cutsceneLockBtn.onClick.AddListener(ToggleCutsceneLock);
        if (_capBtn != null) _capBtn.onClick.AddListener(ToggleMaxCap);
        if (_spawnBtn != null) _spawnBtn.onClick.AddListener(ToggleDynamicBeacon);

        ApplyCameraTransform();
        UpdateMovingRelic(0f);
        RefreshButtonLabels();
        SetStatus("360° Waypoint Tracking Active — Use A/D to rotate camera or click controls below.");
    }

    private void Update()
    {
        float input = 0f;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) input -= 1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) input += 1f;

        if (Mathf.Abs(input) > 0.01f)
        {
            _autoOrbit = false;
            _cameraYaw += input * 58f * Time.deltaTime;
            RefreshButtonLabels();
        }
        else if (_autoOrbit)
        {
            _cameraYaw += 26f * Time.deltaTime;
        }

        if (Input.GetKeyDown(KeyCode.H)) ToggleCombatLock();
        if (Input.GetKeyDown(KeyCode.Q)) ToggleSafeZoneBanner();

        ApplyCameraTransform();
        UpdateMovingRelic(Time.deltaTime);
        RefreshTelemetry();
    }

    public void StepSimulation(float yawDelta, float relicDeltaTime)
    {
        _cameraYaw += yawDelta;
        ApplyCameraTransform();
        UpdateMovingRelic(relicDeltaTime);
        RefreshTelemetry();
    }

    public void ToggleAutoOrbit()
    {
        _autoOrbit = !_autoOrbit;
        RefreshButtonLabels();
        SetStatus(_autoOrbit ? "Auto-Orbit camera sweep enabled." : "Manual camera mode (use A / D keys).");
    }

    public void ToggleSafeZoneBanner()
    {
        if (_topQuestBanner == null) return;
        bool next = !_topQuestBanner.activeSelf;
        _topQuestBanner.SetActive(next);
        if (_safeZone != null) _safeZone.UpdateBoundariesNow();
        RefreshButtonLabels();
        SetStatus(next
            ? "Top Quest Banner ACTIVE — WaypointHudSafeZone clamps upper indicators cleanly below banner."
            : "Top Quest Banner HIDDEN — Waypoints reclaim full top viewport height.");
    }

    public void SetCombatLock(bool locked)
    {
        _combatLocked = locked;
        if (_waypointManager != null) _waypointManager.RequestHide(_combatLockToken, _combatLocked);
        RefreshButtonLabels();
        RefreshTelemetry();
        SetStatus(_combatLocked
            ? "Combat Zone Lock ACQUIRED — All waypoints hidden via reference-counted RequestHide()."
            : "Combat Zone Lock RELEASED.");
    }

    public void ToggleCombatLock() => SetCombatLock(!_combatLocked);

    public void SetCutsceneLock(bool locked)
    {
        _cutsceneLocked = locked;
        if (_waypointManager != null) _waypointManager.RequestHide(_cutsceneLockToken, _cutsceneLocked);
        RefreshButtonLabels();
        RefreshTelemetry();
        SetStatus(_cutsceneLocked
            ? "Cutscene Lock ACQUIRED — Indicators stay hidden until ALL locks release."
            : "Cutscene Lock RELEASED.");
    }

    public void ToggleCutsceneLock() => SetCutsceneLock(!_cutsceneLocked);

    public void ToggleMaxCap()
    {
        _currentCap = _currentCap == 6 ? 2 : 6;
        if (_config != null)
        {
            _config.ConfigureRuntime(
                _config.EdgePadding,
                _config.OnScreenVerticalOffset,
                _config.MaxShowDistance,
                _config.MinHideDistance,
                _currentCap,
                _config.ShowDistanceLabel,
                _config.DistanceUnitSuffix,
                _config.PositionSmoothSpeed);
        }
        RefreshButtonLabels();
        RefreshTelemetry();
        SetStatus($"MaxVisibleWaypoints set to {_currentCap} (sorted by AlwaysShow -> Priority -> Nearest Distance).");
    }

    public void ToggleDynamicBeacon()
    {
        if (_dynamicSpawnedBeacon != null)
        {
            Destroy(_dynamicSpawnedBeacon);
            _dynamicSpawnedBeacon = null;
            RefreshButtonLabels();
            RefreshTelemetry();
            SetStatus("Dynamic Supply Drop despawned — WaypointUI returned to Object Pool (zero Destroy).");
            return;
        }

        _dynamicSpawnedBeacon = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _dynamicSpawnedBeacon.name = "DynamicSupplyDrop";
        _dynamicSpawnedBeacon.transform.position = new Vector3(-9f, 2.6f, 18f);
        _dynamicSpawnedBeacon.transform.rotation = Quaternion.Euler(45f, 35f, 45f);
        _dynamicSpawnedBeacon.transform.localScale = new Vector3(1.4f, 1.4f, 1.4f);
        Renderer r = _dynamicSpawnedBeacon.GetComponent<Renderer>();
        if (r != null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material m = new Material(sh) { color = new Color(1f, 0.42f, 0.78f) };
            r.material = m;
        }

        WaypointTarget wt = _dynamicSpawnedBeacon.AddComponent<WaypointTarget>();
        wt.Configure(alwaysShow: false, considerShowDistance: true, showWhenInsideCamera: true, priority: 9, worldOffset: new Vector3(0f, 1.8f, 0f));
        wt.SetTint(new Color(1f, 0.36f, 0.74f));
        wt.SetLabel("AIRDROP");
        wt.SetIcon(_dynamicTargetIcon);

        RefreshButtonLabels();
        RefreshTelemetry();
        SetStatus("Dynamic Supply Drop spawned — Reused pooled WaypointUI with Priority 9.");
    }

    public void RefreshTelemetry()
    {
        if (_telemetryText == null || _waypointManager == null) return;
        string state = _waypointManager.IsHidden
            ? $"HIDDEN (Locks: {_waypointManager.ActiveHideLockCount})"
            : "TRACKING";
        string safeState = (_topQuestBanner != null && _topQuestBanner.activeSelf) ? "ON" : "OFF";
        float normYaw = Mathf.Repeat(_cameraYaw, 360f);
        _telemetryText.text =
            $"State: {state}   |   Visible: {_waypointManager.VisibleCount}/{_waypointManager.RegisteredCount} (Cap {_currentCap})   |   Pool Ready: {_waypointManager.PooledCount}   |   Safe-Zone: {safeState}   |   Yaw: {normYaw:000}°";
    }

    private void ApplyCameraTransform()
    {
        if (_cameraRig != null)
        {
            _cameraRig.rotation = Quaternion.Euler(0f, _cameraYaw, 0f);
        }
        if (_playerBeacon != null)
        {
            _playerBeacon.rotation = Quaternion.Euler(0f, _cameraYaw, 0f);
        }
    }

    private void UpdateMovingRelic(float dt)
    {
        if (_movingRelicBeacon == null) return;
        _relicAngle += dt * 0.65f;
        float radius = 22f;
        _movingRelicBeacon.position = new Vector3(
            Mathf.Cos(_relicAngle) * radius,
            1.6f + Mathf.Sin(_relicAngle * 2.2f) * 0.55f,
            Mathf.Sin(_relicAngle) * radius);
        _movingRelicBeacon.Rotate(Vector3.up, 70f * dt, Space.World);
    }

    private void RefreshButtonLabels()
    {
        if (_orbitBtnLabel != null) _orbitBtnLabel.text = _autoOrbit ? "Auto-Orbit: ON" : "Auto-Orbit: OFF";
        if (_safeZoneBtnLabel != null)
        {
            bool on = _topQuestBanner != null && _topQuestBanner.activeSelf;
            _safeZoneBtnLabel.text = on ? "Safe-Zone: ON" : "Safe-Zone: OFF";
        }
        if (_combatLockBtnLabel != null) _combatLockBtnLabel.text = _combatLocked ? "Combat Lock: ON" : "Combat Lock: OFF";
        if (_cutsceneLockBtnLabel != null) _cutsceneLockBtnLabel.text = _cutsceneLocked ? "Cutscene Lock: ON" : "Cutscene Lock: OFF";
        if (_capBtnLabel != null) _capBtnLabel.text = $"Max Cap: {_currentCap}";
        if (_spawnBtnLabel != null) _spawnBtnLabel.text = _dynamicSpawnedBeacon != null ? "Despawn Drop" : "Spawn Drop";
    }

    private void SetStatus(string msg)
    {
        if (_statusText != null) _statusText.text = msg;
    }
}
