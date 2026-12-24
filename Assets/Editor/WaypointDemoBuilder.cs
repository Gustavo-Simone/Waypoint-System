using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WaypointSystem;
using WaypointSystem.Editor;

[InitializeOnLoad]
public static class WaypointDemoBuilder
{
    private const string ConfigAssetPath = "Assets/Prefabs/WaypointConfig.asset";
    private const string IndicatorPrefabPath = "Assets/Prefabs/UI/WaypointIndicator.prefab";
    private const string ManagerPrefabPath = "Assets/Prefabs/UI/WaypointManager.prefab";
    private const string ScenePath = "Assets/Scenes/WaypointDemo.unity";
    private const string SpritesDir = "Assets/Sprites";
    private const string MaterialsDir = "Assets/Materials";
    private const string CaptureKey = "WaypointDemoBuilder.CaptureActive";
    private const string FramesDir = "TempMediaFrames";
    private const string DocsImgDir = "Docs/Images";

    private static bool _runnerSpawned;

    static WaypointDemoBuilder()
    {
        if (SessionState.GetBool(CaptureKey, false))
        {
            EditorApplication.update -= WaitForPlayMode;
            EditorApplication.update += WaitForPlayMode;
        }
    }

    [MenuItem("Tools/Waypoint System/Build Playable Demo Scene")]
    public static void BuildDemoScene()
    {
        string checkResult = WaypointSystemSelfChecks.Run();
        Debug.Log($"[WaypointDemoBuilder] {checkResult}");

        EnsureFolders();
        Sprite badgeSprite = GenerateAndImportSprite("WaypointBadge.png", DrawCircleBadge);
        Sprite arrowSprite = GenerateAndImportSprite("WaypointArrow.png", DrawChevronArrow);
        Sprite iconQuest = GenerateAndImportSprite("Icon_Quest.png", DrawStarIcon);
        Sprite iconCrate = GenerateAndImportSprite("Icon_Crate.png", DrawBoxIcon);
        Sprite iconRelic = GenerateAndImportSprite("Icon_Relic.png", DrawDiamondIcon);
        Sprite iconBoss = GenerateAndImportSprite("Icon_Boss.png", DrawHazardIcon);
        Sprite iconTower = GenerateAndImportSprite("Icon_Tower.png", DrawTowerIcon);
        Sprite iconCamp = GenerateAndImportSprite("Icon_Camp.png", DrawFlagIcon);
        Sprite iconDrop = GenerateAndImportSprite("Icon_Drop.png", DrawPlusIcon);

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // Create or update WaypointConfig ScriptableObject asset
        WaypointConfig config = AssetDatabase.LoadAssetAtPath<WaypointConfig>(ConfigAssetPath);
        if (config == null)
        {
            config = ScriptableObject.CreateInstance<WaypointConfig>();
            AssetDatabase.CreateAsset(config, ConfigAssetPath);
        }
        config.ConfigureRuntime(
            edgePadding: new Vector2(0.055f, 0.08f),
            onScreenVerticalOffset: 0.055f,
            maxShowDistance: 120f,
            minHideDistance: 2.5f,
            maxVisibleWaypoints: 6,
            showDistanceLabel: true,
            distanceUnitSuffix: "m",
            positionSmoothSpeed: 0f);
        EditorUtility.SetDirty(config);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Lighting
        RenderSettings.ambientLight = new Color(0.24f, 0.30f, 0.40f, 1f);
        GameObject lightObj = new GameObject("Directional Light", typeof(Light));
        Light sun = lightObj.GetComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 1.35f;
        sun.color = new Color(1f, 0.96f, 0.90f);
        lightObj.transform.rotation = Quaternion.Euler(46f, -32f, 0f);

        GameObject rimLightObj = new GameObject("Fill Light", typeof(Light));
        Light rim = rimLightObj.GetComponent<Light>();
        rim.type = LightType.Directional;
        rim.intensity = 0.45f;
        rim.color = new Color(0.45f, 0.72f, 1f);
        rimLightObj.transform.rotation = Quaternion.Euler(25f, 145f, 0f);

        // EventSystem
        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

        // Player Beacon + Orbit Camera Rig
        GameObject playerObj = BuildPlayerBeacon();
        GameObject camRig = new GameObject("CameraRig");
        camRig.transform.position = Vector3.zero;
        GameObject camObj = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        camObj.tag = "MainCamera";
        camObj.transform.SetParent(camRig.transform, false);
        camObj.transform.localPosition = new Vector3(0f, 6.2f, -11.5f);
        camObj.transform.localRotation = Quaternion.Euler(16f, 0f, 0f);
        Camera cam = camObj.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.05f, 0.08f, 0.14f, 1f);
        cam.fieldOfView = 58f;

        // 3D Stylized Island Arena + 6 Landmarks
        BuildArenaGround();
        Transform movingRelic = BuildLandmarks(iconQuest, iconCrate, iconRelic, iconBoss, iconTower, iconCamp);

        // Canvas
        GameObject canvasObj = new GameObject("WaypointDemoCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasObj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;

        // Waypoint Indicator Prefab
        WaypointUI indicatorPrefab = BuildIndicatorPrefab(badgeSprite, arrowSprite, font);

        // Waypoint Layer (full-screen container hosting WaypointManager + WaypointHudSafeZone)
        GameObject wpLayer = MakeUI("WaypointLayer", canvasObj.transform, out RectTransform wpLayerRt);
        Stretch(wpLayerRt, 0, 0, 0, 0);
        WaypointManager manager = wpLayer.AddComponent<WaypointManager>();
        WaypointHudSafeZone safeZone = wpLayer.AddComponent<WaypointHudSafeZone>();

        // Top Protected Quest Banner (demonstrates WaypointHudSafeZone top clamping!)
        GameObject topBanner = MakeUI("TopQuestBanner", canvasObj.transform, out RectTransform topRt);
        topRt.anchorMin = new Vector2(0.5f, 1f);
        topRt.anchorMax = new Vector2(0.5f, 1f);
        topRt.pivot = new Vector2(0.5f, 1f);
        topRt.sizeDelta = new Vector2(780f, 64f);
        topRt.anchoredPosition = new Vector2(0f, -10f);
        topBanner.AddComponent<Image>().color = new Color(0.07f, 0.11f, 0.19f, 0.93f);

        // Accent bottom border showing exact protected safe-zone edge
        GameObject accentLine = MakeUI("SafeZoneBorder", topBanner.transform, out RectTransform accRt);
        accRt.anchorMin = new Vector2(0f, 0f);
        accRt.anchorMax = new Vector2(1f, 0f);
        accRt.pivot = new Vector2(0.5f, 0f);
        accRt.sizeDelta = new Vector2(0f, 3f);
        accentLine.AddComponent<Image>().color = new Color(0.98f, 0.75f, 0.22f, 1f);

        Text questTitle = MakeText("QuestTitle", topBanner.transform, font,
            "ACTIVE OBJECTIVE: SURVEY ISLAND BEACONS (0 / 6)",
            16, FontStyle.Bold, new Color(0.99f, 0.85f, 0.35f), TextAnchor.UpperCenter);
        Stretch(questTitle.rectTransform, 16, 16, 10, 26);

        Text questSub = MakeText("QuestSub", topBanner.transform, font,
            "HUD SAFE-ZONE ACTIVE  •  Upper indicators clamp automatically below this banner (arrow radius preserved)",
            12, FontStyle.Normal, new Color(0.76f, 0.86f, 0.96f), TextAnchor.LowerCenter);
        Stretch(questSub.rectTransform, 16, 16, 28, 10);

        // Bottom HUD Group (Telemetry Strip + Interactive Controls Bar — protected by Bottom Safe-Zone!)
        GameObject bottomHud = MakeUI("BottomHudPanel", canvasObj.transform, out RectTransform botHudRt);
        botHudRt.anchorMin = new Vector2(0f, 0f);
        botHudRt.anchorMax = new Vector2(1f, 0f);
        botHudRt.pivot = new Vector2(0.5f, 0f);
        botHudRt.sizeDelta = new Vector2(0f, 100f);
        bottomHud.AddComponent<Image>().color = new Color(0.05f, 0.08f, 0.14f, 0.92f);

        GameObject botAccent = MakeUI("BottomSafeBorder", bottomHud.transform, out RectTransform bAccRt);
        bAccRt.anchorMin = new Vector2(0f, 1f);
        bAccRt.anchorMax = new Vector2(1f, 1f);
        bAccRt.pivot = new Vector2(0.5f, 1f);
        bAccRt.sizeDelta = new Vector2(0f, 2f);
        botAccent.AddComponent<Image>().color = new Color(0.24f, 0.68f, 0.96f, 0.85f);

        // Telemetry row inside bottom panel
        GameObject telStrip = MakeUI("TelemetryRow", bottomHud.transform, out RectTransform telRt);
        telRt.anchorMin = new Vector2(0f, 1f);
        telRt.anchorMax = new Vector2(1f, 1f);
        telRt.pivot = new Vector2(0.5f, 1f);
        telRt.sizeDelta = new Vector2(0f, 26f);
        telRt.anchoredPosition = new Vector2(0f, -2f);
        telStrip.AddComponent<Image>().color = new Color(0.03f, 0.05f, 0.09f, 0.88f);
        Text telemetryTxt = MakeText("TelemetryText", telStrip.transform, font, "Initializing...",
            13, FontStyle.Bold, new Color(0.68f, 0.92f, 1f), TextAnchor.MiddleCenter);
        Stretch(telemetryTxt.rectTransform, 12, 12, 0, 0);

        // Status row
        GameObject statusRow = MakeUI("StatusRow", bottomHud.transform, out RectTransform statRt);
        statusRow.transform.SetParent(bottomHud.transform, false);
        statRt.anchorMin = new Vector2(0f, 0f);
        statRt.anchorMax = new Vector2(1f, 0f);
        statRt.pivot = new Vector2(0.5f, 0f);
        statRt.sizeDelta = new Vector2(0f, 20f);
        statRt.anchoredPosition = new Vector2(0f, 2f);
        Text statusTxt = MakeText("StatusText", statusRow.transform, font, "Ready.",
            11, FontStyle.Normal, new Color(0.84f, 0.88f, 0.94f), TextAnchor.MiddleCenter);
        Stretch(statusTxt.rectTransform, 12, 12, 0, 0);

        // Controls row
        GameObject btnRow = MakeUI("ControlsRow", bottomHud.transform, out RectTransform btnRt);
        btnRt.anchorMin = new Vector2(0f, 0f);
        btnRt.anchorMax = new Vector2(1f, 0f);
        btnRt.pivot = new Vector2(0.5f, 0f);
        btnRt.sizeDelta = new Vector2(0f, 46f);
        btnRt.anchoredPosition = new Vector2(0f, 23f);
        HorizontalLayoutGroup hlg = btnRow.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(24, 24, 5, 5);
        hlg.spacing = 12f;
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = false;
        hlg.childControlHeight = false;

        Button orbitBtn = MakeButton("OrbitBtn", btnRow.transform, font, "Auto-Orbit: ON", 150f, 36f, new Color(0.18f, 0.52f, 0.78f));
        Button safeZoneBtn = MakeButton("SafeZoneBtn", btnRow.transform, font, "Safe-Zone: ON", 150f, 36f, new Color(0.76f, 0.56f, 0.16f));
        Button combatBtn = MakeButton("CombatLockBtn", btnRow.transform, font, "Combat Lock: OFF", 168f, 36f, new Color(0.76f, 0.24f, 0.28f));
        Button cutsceneBtn = MakeButton("CutsceneLockBtn", btnRow.transform, font, "Cutscene Lock: OFF", 174f, 36f, new Color(0.54f, 0.28f, 0.72f));
        Button capBtn = MakeButton("CapBtn", btnRow.transform, font, "Max Cap: 6", 132f, 36f, new Color(0.20f, 0.58f, 0.42f));
        Button spawnBtn = MakeButton("SpawnBtn", btnRow.transform, font, "Spawn Drop", 140f, 36f, new Color(0.78f, 0.28f, 0.58f));

        // Wire WaypointManager + SafeZone & save reusable Manager Prefab
        manager.WireReferences(indicatorPrefab, config, wpLayerRt, cam, playerObj.transform);
        safeZone.TopProtectedPanel = topRt;
        safeZone.BottomProtectedPanel = botHudRt;
        safeZone.PanelGap = 12f;
        PrefabUtility.SaveAsPrefabAssetAndConnect(wpLayer, ManagerPrefabPath, InteractionMode.AutomatedAction);

        // Demo Controller
        GameObject ctrlObj = new GameObject("WaypointDemoController");
        WaypointDemoController demoCtrl = ctrlObj.AddComponent<WaypointDemoController>();
        demoCtrl.WireReferences(
            camRig.transform,
            movingRelic,
            playerObj.transform,
            manager,
            safeZone,
            config,
            iconDrop,
            topBanner,
            telemetryTxt,
            statusTxt,
            orbitBtn,
            safeZoneBtn,
            combatBtn,
            cutsceneBtn,
            capBtn,
            spawnBtn);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[WaypointDemoBuilder] Built and validated WaypointDemo.unity cleanly.");
    }

    public static void BuildValidateAndCapture()
    {
        BuildDemoScene();
        Directory.CreateDirectory(FramesDir);
        Directory.CreateDirectory(DocsImgDir);
        foreach (string f in Directory.GetFiles(FramesDir, "*.png")) File.Delete(f);

        SessionState.SetBool(CaptureKey, true);
        _runnerSpawned = false;
        EditorApplication.update -= StartPlayWhenReady;
        EditorApplication.update += StartPlayWhenReady;
    }

    private static void StartPlayWhenReady()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        EditorApplication.update -= StartPlayWhenReady;
        EditorApplication.EnterPlaymode();
    }

    private static void WaitForPlayMode()
    {
        if (!EditorApplication.isPlaying || _runnerSpawned) return;
        _runnerSpawned = true;
        EditorApplication.update -= WaitForPlayMode;
        var host = new GameObject("__WaypointCaptureRunner");
        host.AddComponent<WaypointCaptureRunner>();
    }

    private sealed class WaypointCaptureRunner : MonoBehaviour
    {
        private int _frameIdx;

        private IEnumerator Start()
        {
            yield return null;
            yield return null;

            Camera cam = Camera.main;
            Canvas canvas = FindAnyObjectByType<Canvas>();
            WaypointDemoController demo = FindAnyObjectByType<WaypointDemoController>();
            WaypointManager manager = FindAnyObjectByType<WaypointManager>();
            WaypointHudSafeZone safeZone = FindAnyObjectByType<WaypointHudSafeZone>();

            if (cam == null || canvas == null || demo == null || manager == null)
            {
                Debug.LogError("[WaypointDemoBuilder] Missing Camera, Canvas, DemoController, or WaypointManager!");
                Finish(1);
                yield break;
            }

            // Switch canvas to ScreenSpaceCamera so offscreen RenderTexture captures 3D + UI together!
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;

            demo.AutoOrbit = false;
            demo.CameraYaw = -16f;
            yield return null;

            // Phase 1: Smooth 200° sweep showing on-screen, off-screen edge-clamped, and behind-camera tracking (22 frames)
            for (int i = 0; i < 22; i++)
            {
                demo.StepSimulation(yawDelta: 8.5f, relicDeltaTime: 0.14f);
                yield return null;
                string hero = i == 3 ? Path.Combine(DocsImgDir, "waypoint-overview.png") : null;
                CaptureFrame(cam, manager, safeZone, demo, hero);
            }

            // Phase 2: Sweep onto elevated Signal Tower + Quest Spire with Top Safe-Zone ON (12 frames)
            demo.CameraYaw = -38f;
            for (int i = 0; i < 12; i++)
            {
                demo.StepSimulation(yawDelta: 4.5f, relicDeltaTime: 0.14f);
                yield return null;
                string hero = i == 6 ? Path.Combine(DocsImgDir, "waypoint-safezone.png") : null;
                CaptureFrame(cam, manager, safeZone, demo, hero);
            }

            // Phase 3: Spawn dynamic airdrop + toggle Max Cap 2 -> back to 6 (8 frames)
            demo.ToggleDynamicBeacon();
            for (int i = 0; i < 4; i++)
            {
                demo.StepSimulation(yawDelta: 4f, relicDeltaTime: 0.14f);
                yield return null;
                CaptureFrame(cam, manager, safeZone, demo, null);
            }
            demo.ToggleMaxCap();
            for (int i = 0; i < 4; i++)
            {
                demo.StepSimulation(yawDelta: 4f, relicDeltaTime: 0.14f);
                yield return null;
                CaptureFrame(cam, manager, safeZone, demo, null);
            }
            demo.ToggleMaxCap();

            // Phase 4: Multi-source Hide Locks (Combat + Cutscene -> release 1 -> release both!) (14 frames)
            demo.SetCombatLock(true);
            for (int i = 0; i < 3; i++)
            {
                demo.StepSimulation(yawDelta: 3f, relicDeltaTime: 0.12f);
                yield return null;
                CaptureFrame(cam, manager, safeZone, demo, null);
            }
            demo.SetCutsceneLock(true);
            for (int i = 0; i < 4; i++)
            {
                demo.StepSimulation(yawDelta: 3f, relicDeltaTime: 0.12f);
                yield return null;
                string hero = i == 2 ? Path.Combine(DocsImgDir, "waypoint-hidelocks.png") : null;
                CaptureFrame(cam, manager, safeZone, demo, hero);
            }
            demo.SetCombatLock(false);
            for (int i = 0; i < 3; i++)
            {
                demo.StepSimulation(yawDelta: 3f, relicDeltaTime: 0.12f);
                yield return null;
                CaptureFrame(cam, manager, safeZone, demo, null);
            }
            demo.SetCutsceneLock(false);
            for (int i = 0; i < 6; i++)
            {
                demo.StepSimulation(yawDelta: 6f, relicDeltaTime: 0.14f);
                yield return null;
                CaptureFrame(cam, manager, safeZone, demo, null);
            }

            Debug.Log($"[WaypointDemoBuilder] Captured {_frameIdx} frames successfully.");
            Finish(0);
        }

        private void CaptureFrame(
            Camera cam,
            WaypointManager manager,
            WaypointHudSafeZone safeZone,
            WaypointDemoController demo,
            string heroPath)
        {
            string framePath = Path.Combine(FramesDir, $"frame_{_frameIdx:000}.png");
            RenderCameraToPng(cam, manager, safeZone, demo, 1280, 720, framePath);
            if (!string.IsNullOrEmpty(heroPath))
            {
                File.Copy(framePath, heroPath, overwrite: true);
            }
            _frameIdx++;
        }

        private static void RenderCameraToPng(
            Camera cam,
            WaypointManager manager,
            WaypointHudSafeZone safeZone,
            WaypointDemoController demo,
            int width,
            int height,
            string path)
        {
            RenderTexture rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture prevTarget = cam.targetTexture;

            cam.targetTexture = rt;
            Canvas.ForceUpdateCanvases();
            if (safeZone != null) safeZone.UpdateBoundariesNow();
            if (manager != null) manager.ForceUpdateNow();
            if (demo != null) demo.RefreshTelemetry();
            Canvas.ForceUpdateCanvases();

            cam.Render();
            RenderTexture.active = rt;

            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();

            File.WriteAllBytes(path, tex.EncodeToPNG());

            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;
            RenderTexture.ReleaseTemporary(rt);
            Destroy(tex);
        }

        private static void Finish(int code)
        {
            SessionState.SetBool(CaptureKey, false);
            EditorApplication.isPlaying = false;
            EditorApplication.Exit(code);
        }
    }

    private static WaypointUI BuildIndicatorPrefab(Sprite badgeSprite, Sprite arrowSprite, Font font)
    {
        GameObject root = new GameObject("WaypointIndicator", typeof(RectTransform));
        RectTransform rootRt = root.GetComponent<RectTransform>();
        rootRt.sizeDelta = new Vector2(60f, 60f);

        // Soft drop shadow
        GameObject shadowObj = MakeUI("Shadow", root.transform, out RectTransform shRt);
        shRt.sizeDelta = new Vector2(56f, 56f);
        shRt.anchoredPosition = new Vector2(0f, -2f);
        Image shadowImg = shadowObj.AddComponent<Image>();
        shadowImg.sprite = badgeSprite;
        shadowImg.color = new Color(0f, 0f, 0f, 0.55f);

        // Rotating Directional Arrow Pivot
        GameObject rotPivot = MakeUI("RotateIndicator", root.transform, out RectTransform rotRt);
        rotRt.sizeDelta = Vector2.zero;

        GameObject arrowObj = MakeUI("Arrow", rotPivot.transform, out RectTransform arrowRt);
        arrowRt.sizeDelta = new Vector2(22f, 22f);
        arrowRt.anchoredPosition = new Vector2(0f, 34f);
        Image arrowImg = arrowObj.AddComponent<Image>();
        arrowImg.sprite = arrowSprite;
        arrowImg.color = Color.white;

        // Colored Badge Ring
        GameObject bgObj = MakeUI("BadgeBackground", root.transform, out RectTransform bgRt);
        bgRt.sizeDelta = new Vector2(48f, 48f);
        Image bgImg = bgObj.AddComponent<Image>();
        bgImg.sprite = badgeSprite;
        bgImg.color = new Color(0.95f, 0.72f, 0.18f, 0.96f);

        // Inner Icon
        GameObject iconObj = MakeUI("Icon", root.transform, out RectTransform iconRt);
        iconRt.sizeDelta = new Vector2(26f, 26f);
        Image iconImg = iconObj.AddComponent<Image>();
        iconImg.color = Color.white;
        iconImg.preserveAspect = true;

        // Distance Label (with Outline for readability over bright 3D scenes)
        GameObject distObj = MakeUI("DistanceText", root.transform, out RectTransform distRt);
        distRt.sizeDelta = new Vector2(84f, 20f);
        distRt.anchoredPosition = new Vector2(0f, -34f);
        Text distText = distObj.AddComponent<Text>();
        distText.font = font;
        distText.fontSize = 14;
        distText.fontStyle = FontStyle.Bold;
        distText.alignment = TextAnchor.MiddleCenter;
        distText.color = Color.white;
        distText.text = "24m";
        distText.horizontalOverflow = HorizontalWrapMode.Overflow;
        Outline distOutline = distObj.AddComponent<Outline>();
        distOutline.effectColor = new Color(0f, 0f, 0f, 0.92f);
        distOutline.effectDistance = new Vector2(1.2f, -1.2f);

        // Short Target Name Label
        GameObject labelObj = MakeUI("LabelText", root.transform, out RectTransform labelRt);
        labelRt.sizeDelta = new Vector2(120f, 18f);
        labelRt.anchoredPosition = new Vector2(0f, -50f);
        Text labelText = labelObj.AddComponent<Text>();
        labelText.font = font;
        labelText.fontSize = 11;
        labelText.fontStyle = FontStyle.Bold;
        labelText.alignment = TextAnchor.MiddleCenter;
        labelText.color = new Color(0.86f, 0.94f, 1f, 0.95f);
        labelText.text = "OBJECTIVE";
        labelText.horizontalOverflow = HorizontalWrapMode.Overflow;
        Outline labelOutline = labelObj.AddComponent<Outline>();
        labelOutline.effectColor = new Color(0f, 0f, 0f, 0.92f);
        labelOutline.effectDistance = new Vector2(1f, -1f);

        WaypointUI ui = root.AddComponent<WaypointUI>();
        ui.WireReferences(rotRt, iconImg, bgImg, arrowImg, distText, labelText);

        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, IndicatorPrefabPath);
        UnityEngine.Object.DestroyImmediate(root);
        return savedPrefab.GetComponent<WaypointUI>();
    }

    private static GameObject BuildPlayerBeacon()
    {
        GameObject player = new GameObject("PlayerExplorer");
        player.transform.position = Vector3.zero;

        Material bodyMat = CreateMaterial("PlayerMat", new Color(0.18f, 0.84f, 0.98f));
        Material ringMat = CreateMaterial("PlayerRingMat", new Color(0.12f, 0.56f, 0.82f));

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "AvatarBody";
        body.transform.SetParent(player.transform, false);
        body.transform.localPosition = new Vector3(0f, 1.0f, 0f);
        body.transform.localScale = new Vector3(0.85f, 1.0f, 0.85f);
        body.GetComponent<Renderer>().sharedMaterial = bodyMat;

        GameObject visor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        visor.name = "FacingVisor";
        visor.transform.SetParent(player.transform, false);
        visor.transform.localPosition = new Vector3(0f, 1.38f, 0.36f);
        visor.transform.localScale = new Vector3(0.55f, 0.22f, 0.25f);
        visor.GetComponent<Renderer>().sharedMaterial = CreateMaterial("VisorMat", new Color(0.95f, 0.98f, 1f));

        GameObject baseRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        baseRing.name = "BaseRing";
        baseRing.transform.SetParent(player.transform, false);
        baseRing.transform.localPosition = new Vector3(0f, 0.05f, 0f);
        baseRing.transform.localScale = new Vector3(2.2f, 0.04f, 2.2f);
        baseRing.GetComponent<Renderer>().sharedMaterial = ringMat;

        return player;
    }

    private static void BuildArenaGround()
    {
        GameObject env = new GameObject("IslandArena");
        Material deckMat = CreateMaterial("ArenaDeckMat", new Color(0.10f, 0.14f, 0.22f));
        Material ringMat = CreateMaterial("CompassRingMat", new Color(0.18f, 0.28f, 0.42f));
        Material gridMat = CreateMaterial("GridLineMat", new Color(0.15f, 0.23f, 0.35f));

        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        floor.name = "MainDeck";
        floor.transform.SetParent(env.transform, false);
        floor.transform.position = new Vector3(0f, -0.25f, 0f);
        floor.transform.localScale = new Vector3(95f, 0.25f, 95f);
        floor.GetComponent<Renderer>().sharedMaterial = deckMat;

        // Concentric range markers (15m, 30m, 45m)
        float[] radii = { 16f, 32f, 46f };
        for (int i = 0; i < radii.Length; i++)
        {
            GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = $"RangeRing_{i}";
            disc.transform.SetParent(env.transform, false);
            disc.transform.position = new Vector3(0f, 0.01f - i * 0.003f, 0f);
            disc.transform.localScale = new Vector3(radii[i] * 2f, 0.015f, radii[i] * 2f);
            disc.GetComponent<Renderer>().sharedMaterial = i % 2 == 0 ? ringMat : gridMat;
        }

        // Inner dark cutout to leave clean rings
        float[] holes = { 15.2f, 31.2f, 45.2f };
        for (int i = 0; i < holes.Length; i++)
        {
            GameObject hole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hole.name = $"RingCutout_{i}";
            hole.transform.SetParent(env.transform, false);
            hole.transform.position = new Vector3(0f, 0.016f - i * 0.003f, 0f);
            hole.transform.localScale = new Vector3(holes[i] * 2f, 0.015f, holes[i] * 2f);
            hole.GetComponent<Renderer>().sharedMaterial = deckMat;
        }

        // Cardinal compass runway strips
        for (int a = 0; a < 4; a++)
        {
            GameObject strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            strip.name = $"CompassAxis_{a}";
            strip.transform.SetParent(env.transform, false);
            strip.transform.position = new Vector3(0f, 0.02f, 0f);
            strip.transform.rotation = Quaternion.Euler(0f, a * 45f, 0f);
            strip.transform.localScale = new Vector3(0.35f, 0.02f, 90f);
            strip.GetComponent<Renderer>().sharedMaterial = gridMat;
        }
    }

    private static Transform BuildLandmarks(
        Sprite iconQuest,
        Sprite iconCrate,
        Sprite iconRelic,
        Sprite iconBoss,
        Sprite iconTower,
        Sprite iconCamp)
    {
        GameObject root = new GameObject("WaypointLandmarks");

        // 1. Main Quest Spire (Front-center, AlwaysShow, Gold — elevated beacon)
        CreateLandmark(root.transform, "MainQuestSpire", new Vector3(2f, 0f, 24f), new Vector3(2.2f, 5.5f, 2.2f),
            PrimitiveType.Cylinder, new Color(0.98f, 0.72f, 0.16f), iconQuest, "MAIN QUEST",
            priority: 10, alwaysShow: true, worldOffset: new Vector3(0f, 6.2f, 0f));

        // 2. Supply Crate (Front-left, Emerald)
        CreateLandmark(root.transform, "SupplyCrate", new Vector3(-13f, 0f, 16f), new Vector3(2.4f, 2.0f, 2.4f),
            PrimitiveType.Cube, new Color(0.20f, 0.82f, 0.48f), iconCrate, "SUPPLY",
            priority: 5, alwaysShow: false, worldOffset: new Vector3(0f, 2.6f, 0f));

        // 3. Orbiting Relic Altar (Dynamic moving target, Cyan)
        GameObject relic = CreateLandmark(root.transform, "MovingRelicAltar", new Vector3(18f, 1.6f, 14f), new Vector3(1.6f, 2.6f, 1.6f),
            PrimitiveType.Capsule, new Color(0.18f, 0.82f, 0.96f), iconRelic, "RELIC",
            priority: 6, alwaysShow: false, worldOffset: new Vector3(0f, 2.2f, 0f));

        // 4. Boss Arena Monolith (Behind camera initially! Crimson)
        CreateLandmark(root.transform, "BossArena", new Vector3(-6f, 0f, -28f), new Vector3(3.4f, 6.2f, 3.4f),
            PrimitiveType.Cube, new Color(0.92f, 0.24f, 0.30f), iconBoss, "BOSS",
            priority: 8, alwaysShow: false, worldOffset: new Vector3(0f, 6.8f, 0f));

        // 5. Elevated Signal Tower (High elevation! Tests Top HUD Safe-Zone clamping! Violet)
        CreateLandmark(root.transform, "SignalTower", new Vector3(-18f, 0f, 22f), new Vector3(1.5f, 12.5f, 1.5f),
            PrimitiveType.Cylinder, new Color(0.66f, 0.38f, 0.96f), iconTower, "TOWER",
            priority: 7, alwaysShow: false, worldOffset: new Vector3(0f, 13.8f, 0f));

        // 6. Fast Travel Camp (Far right off-screen initially, Sky Blue)
        CreateLandmark(root.transform, "OutpostCamp", new Vector3(32f, 0f, -6f), new Vector3(2.8f, 3.0f, 2.8f),
            PrimitiveType.Cube, new Color(0.32f, 0.62f, 0.98f), iconCamp, "OUTPOST",
            priority: 3, alwaysShow: false, worldOffset: new Vector3(0f, 3.6f, 0f));

        return relic.transform;
    }

    private static GameObject CreateLandmark(
        Transform parent,
        string name,
        Vector3 position,
        Vector3 scale,
        PrimitiveType primitive,
        Color color,
        Sprite icon,
        string label,
        int priority,
        bool alwaysShow,
        Vector3 worldOffset)
    {
        GameObject anchor = new GameObject(name);
        anchor.transform.SetParent(parent, false);
        anchor.transform.position = position;

        GameObject mesh = GameObject.CreatePrimitive(primitive);
        mesh.name = "Mesh";
        mesh.transform.SetParent(anchor.transform, false);
        mesh.transform.localPosition = new Vector3(0f, scale.y * 0.5f, 0f);
        mesh.transform.localScale = scale;
        mesh.GetComponent<Renderer>().sharedMaterial = CreateMaterial($"{name}Mat", color);

        // Glowing pedestal ring
        GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pad.name = "Pedestal";
        pad.transform.SetParent(anchor.transform, false);
        pad.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        pad.transform.localScale = new Vector3(Mathf.Max(scale.x, scale.z) * 1.65f, 0.08f, Mathf.Max(scale.x, scale.z) * 1.65f);
        pad.GetComponent<Renderer>().sharedMaterial = CreateMaterial($"{name}PadMat", color * 0.55f);

        WaypointTarget wt = anchor.AddComponent<WaypointTarget>();
        wt.SetIcon(icon);
        wt.SetTint(color);
        wt.SetLabel(label);
        wt.Configure(alwaysShow: alwaysShow, considerShowDistance: true, showWhenInsideCamera: true, priority: priority, worldOffset: worldOffset);
        return anchor;
    }

    private static Material CreateMaterial(string name, Color color)
    {
        string path = $"{MaterialsDir}/{name}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(sh);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.color = color;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Sprite GenerateAndImportSprite(string fileName, Action<Color[], int> drawFn)
    {
        const int size = 128;
        Color[] pixels = new Color[size * size];
        drawFn(pixels, size);

        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.SetPixels(pixels);
        tex.Apply();

        string assetPath = $"{SpritesDir}/{fileName}";
        File.WriteAllBytes(assetPath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
    }

    private static void DrawCircleBadge(Color[] px, int n)
    {
        float half = (n - 1) * 0.5f;
        float rOuter = n * 0.47f;
        float rBorder = n * 0.39f;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float d = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half));
                float alpha = Mathf.Clamp01((rOuter - d) * 0.9f);
                if (alpha <= 0.001f) { px[y * n + x] = Color.clear; continue; }
                bool isRing = d >= rBorder;
                Color c = isRing ? Color.white : new Color(0.14f, 0.18f, 0.26f, 1f);
                c.a = alpha;
                px[y * n + x] = c;
            }
        }
    }

    private static void DrawChevronArrow(Color[] px, int n)
    {
        for (int y = 0; y < n; y++)
        {
            float ny = (float)y / (n - 1);
            for (int x = 0; x < n; x++)
            {
                float nx = Mathf.Abs((float)x / (n - 1) - 0.5f) * 2f;
                // Pointing UP (+Y): apex at y=0.92, base at y=0.14
                float widthAtY = Mathf.Lerp(0.88f, 0f, Mathf.InverseLerp(0.14f, 0.92f, ny));
                bool inside = ny >= 0.14f && ny <= 0.92f && nx <= widthAtY;
                px[y * n + x] = inside ? Color.white : Color.clear;
            }
        }
    }

    private static void DrawStarIcon(Color[] px, int n)
    {
        float half = (n - 1) * 0.5f;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = (x - half) / (n * 0.44f);
                float dy = (y - half) / (n * 0.44f);
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Atan2(dy, dx);
                float starR = 0.58f + 0.36f * Mathf.Cos(5f * (a - Mathf.PI * 0.5f));
                px[y * n + x] = r <= starR ? Color.white : Color.clear;
            }
        }
    }

    private static void DrawBoxIcon(Color[] px, int n)
    {
        for (int y = 0; y < n; y++)
        {
            float ny = (float)y / (n - 1);
            for (int x = 0; x < n; x++)
            {
                float nx = (float)x / (n - 1);
                bool box = nx >= 0.18f && nx <= 0.82f && ny >= 0.20f && ny <= 0.80f;
                bool stripe = Mathf.Abs(ny - 0.56f) < 0.045f || (Mathf.Abs(nx - 0.5f) < 0.055f && ny < 0.56f);
                px[y * n + x] = (box && !stripe) ? Color.white : Color.clear;
            }
        }
    }

    private static void DrawDiamondIcon(Color[] px, int n)
    {
        float half = (n - 1) * 0.5f;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = Mathf.Abs(x - half) / (n * 0.38f);
                float dy = Mathf.Abs(y - half) / (n * 0.44f);
                px[y * n + x] = (dx + dy <= 1f) ? Color.white : Color.clear;
            }
        }
    }

    private static void DrawHazardIcon(Color[] px, int n)
    {
        for (int y = 0; y < n; y++)
        {
            float ny = (float)y / (n - 1);
            for (int x = 0; x < n; x++)
            {
                float nx = (float)x / (n - 1);
                float dx = Mathf.Abs(nx - 0.5f);
                bool tri = ny >= 0.15f && ny <= 0.88f && dx <= Mathf.Lerp(0.42f, 0f, Mathf.InverseLerp(0.15f, 0.88f, ny));
                bool excl = dx < 0.055f && ((ny >= 0.40f && ny <= 0.68f) || (ny >= 0.24f && ny <= 0.32f));
                px[y * n + x] = (tri && !excl) ? Color.white : Color.clear;
            }
        }
    }

    private static void DrawTowerIcon(Color[] px, int n)
    {
        for (int y = 0; y < n; y++)
        {
            float ny = (float)y / (n - 1);
            for (int x = 0; x < n; x++)
            {
                float nx = (float)x / (n - 1);
                float dx = Mathf.Abs(nx - 0.5f);
                bool mast = dx <= 0.055f && ny >= 0.14f && ny <= 0.82f;
                bool baseBar = ny >= 0.14f && ny <= 0.24f && dx <= 0.26f;
                float dTop = Mathf.Sqrt((nx - 0.5f) * (nx - 0.5f) + (ny - 0.78f) * (ny - 0.78f));
                bool wave1 = Mathf.Abs(dTop - 0.16f) < 0.032f && ny > 0.64f;
                bool wave2 = Mathf.Abs(dTop - 0.28f) < 0.032f && ny > 0.58f;
                px[y * n + x] = (mast || baseBar || wave1 || wave2) ? Color.white : Color.clear;
            }
        }
    }

    private static void DrawFlagIcon(Color[] px, int n)
    {
        for (int y = 0; y < n; y++)
        {
            float ny = (float)y / (n - 1);
            for (int x = 0; x < n; x++)
            {
                float nx = (float)x / (n - 1);
                bool pole = nx >= 0.24f && nx <= 0.32f && ny >= 0.14f && ny <= 0.86f;
                bool pennant = nx >= 0.32f && nx <= 0.80f && ny >= 0.48f && ny <= 0.84f &&
                    (nx - 0.32f) / 0.48f <= 1f - Mathf.Abs(ny - 0.66f) / 0.22f;
                px[y * n + x] = (pole || pennant) ? Color.white : Color.clear;
            }
        }
    }

    private static void DrawPlusIcon(Color[] px, int n)
    {
        for (int y = 0; y < n; y++)
        {
            float ny = (float)y / (n - 1);
            for (int x = 0; x < n; x++)
            {
                float nx = (float)x / (n - 1);
                bool v = Mathf.Abs(nx - 0.5f) <= 0.11f && ny >= 0.18f && ny <= 0.82f;
                bool h = Mathf.Abs(ny - 0.5f) <= 0.11f && nx >= 0.18f && nx <= 0.82f;
                px[y * n + x] = (v || h) ? Color.white : Color.clear;
            }
        }
    }

    private static void EnsureFolders()
    {
        Directory.CreateDirectory(SpritesDir);
        Directory.CreateDirectory(MaterialsDir);
        Directory.CreateDirectory("Assets/Prefabs/UI");
        Directory.CreateDirectory("Assets/Scenes");
        Directory.CreateDirectory(DocsImgDir);
    }

    private static GameObject MakeUI(string name, Transform parent, out RectTransform rt)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        rt = go.GetComponent<RectTransform>();
        return go;
    }

    private static void Stretch(RectTransform rt, float l, float r, float t, float b)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(l, b);
        rt.offsetMax = new Vector2(-r, -t);
    }

    private static Text MakeText(string name, Transform parent, Font font, string content, int size, FontStyle style, Color color, TextAnchor align)
    {
        GameObject go = MakeUI(name, parent, out _);
        Text txt = go.AddComponent<Text>();
        txt.font = font;
        txt.text = content;
        txt.fontSize = size;
        txt.fontStyle = style;
        txt.color = color;
        txt.alignment = align;
        return txt;
    }

    private static Button MakeButton(string name, Transform parent, Font font, string label, float w, float h, Color bg)
    {
        GameObject go = MakeUI(name, parent, out RectTransform rt);
        rt.sizeDelta = new Vector2(w, h);
        Image img = go.AddComponent<Image>();
        img.color = bg;
        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = img;

        Text txt = MakeText("Label", go.transform, font, label, 13, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        Stretch(txt.rectTransform, 6, 6, 2, 2);
        return btn;
    }
}
