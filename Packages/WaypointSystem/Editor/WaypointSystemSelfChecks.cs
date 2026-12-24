using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace WaypointSystem.Editor
{
    /// <summary>
    /// Deterministic verification suite for <c>com.gustavosimone.waypointsystem</c>.
    /// Runs without requiring Play Mode via menu item or batchmode <c>-executeMethod</c>.
    /// </summary>
    public static class WaypointSystemSelfChecks
    {
        [MenuItem("Tools/Waypoint System/Run Self Checks")]
        public static void RunMenu()
        {
            string summary = Run();
            Debug.Log($"[WaypointSystemSelfChecks] {summary}");
        }

        public static void RunBatch()
        {
            try
            {
                string summary = Run();
                Debug.Log($"[WaypointSystemSelfChecks] {summary}");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[WaypointSystemSelfChecks] FAILED: {ex}");
                EditorApplication.Exit(1);
            }
        }

        public static string Run()
        {
            var failures = new List<string>();
            int passed = 0;

            void Check(string name, Action body)
            {
                try
                {
                    body();
                    passed++;
                }
                catch (Exception ex)
                {
                    failures.Add($"{name}: {ex.Message}");
                }
            }

            using (var harness = new TestHarness())
            {
                Check("RegisterAndPoolReuse", () =>
                {
                    WaypointTarget t = harness.CreateTarget("PoolTarget", new Vector3(0f, 0f, 20f));
                    harness.Manager.RegisterWaypoint(t);
                    Assert(harness.Manager.RegisteredCount == 1, "Expected 1 registered target.");
                    Assert(harness.Manager.TryGetWaypointUI(t, out WaypointUI firstUI), "Expected bound WaypointUI.");

                    harness.Manager.UnregisterWaypoint(t);
                    Assert(harness.Manager.RegisteredCount == 0, "Expected 0 registered after unregister.");
                    Assert(harness.Manager.PooledCount == 1, $"Expected PooledCount 1, got {harness.Manager.PooledCount}.");

                    harness.Manager.RegisterWaypoint(t);
                    Assert(harness.Manager.PooledCount == 0, "Expected pooled instance to be reused.");
                    Assert(harness.Manager.TryGetWaypointUI(t, out WaypointUI secondUI) && ReferenceEquals(firstUI, secondUI),
                        "Expected exact pooled WaypointUI reference to be reused.");

                    harness.DestroyTarget(t);
                });

                Check("TypedLifecycleEvents", () =>
                {
                    int regCount = 0, unregCount = 0;
                    bool? lastHidden = null;
                    Action<WaypointTarget> onReg = _ => regCount++;
                    Action<WaypointTarget> onUnreg = _ => unregCount++;
                    Action<bool> onHid = h => lastHidden = h;

                    harness.Manager.OnWaypointRegistered += onReg;
                    harness.Manager.OnWaypointUnregistered += onUnreg;
                    harness.Manager.OnHiddenStateChanged += onHid;

                    try
                    {
                        WaypointTarget t = harness.CreateTarget("EventTarget", new Vector3(0f, 0f, 20f));
                        harness.Manager.RegisterWaypoint(t);
                        harness.Manager.RequestHide("Combat", true);
                        harness.Manager.RequestHide("Combat", false);
                        harness.DestroyTarget(t);

                        Assert(regCount == 1, $"Expected 1 register event, got {regCount}.");
                        Assert(unregCount == 1, $"Expected 1 unregister event, got {unregCount}.");
                        Assert(lastHidden.HasValue && !lastHidden.Value, "Expected OnHiddenStateChanged to return to false.");
                    }
                    finally
                    {
                        harness.Manager.OnWaypointRegistered -= onReg;
                        harness.Manager.OnWaypointUnregistered -= onUnreg;
                        harness.Manager.OnHiddenStateChanged -= onHid;
                    }
                });

                Check("OnScreenProjectionAndDistanceText", () =>
                {
                    WaypointTarget t = harness.CreateTarget("FrontTarget", new Vector3(0f, 0f, 20f));
                    harness.Manager.RegisterWaypoint(t);
                    harness.Manager.ForceUpdateNow();

                    Assert(harness.Manager.VisibleCount == 1, "Expected 1 visible indicator.");
                    Assert(harness.Manager.TryGetWaypointUI(t, out WaypointUI ui) && ui.gameObject.activeSelf,
                        "Expected active UI for on-screen target.");
                    Assert(Mathf.Abs(ui.RectTransform.anchoredPosition.x) < 10f,
                        $"Expected near-center X, got {ui.RectTransform.anchoredPosition.x:F1}.");
                    Text dist = ui.GetComponentInChildren<Text>(true);
                    Assert(dist != null && dist.text == "20m", $"Expected distance '20m', got '{dist?.text}'.");

                    harness.DestroyTarget(t);
                });

                Check("OffScreenEdgeClampingAndArrowRight", () =>
                {
                    WaypointTarget t = harness.CreateTarget("RightOffscreen", new Vector3(80f, 0f, 10f));
                    harness.Manager.RegisterWaypoint(t);
                    harness.Manager.ForceUpdateNow();

                    Assert(harness.Manager.TryGetWaypointUI(t, out WaypointUI ui) && ui.gameObject.activeSelf,
                        "Expected active UI for off-screen target.");
                    Assert(ui.RectTransform.anchoredPosition.x > 200f,
                        $"Expected clamped right-edge X > 200, got {ui.RectTransform.anchoredPosition.x:F1}.");
                    Vector3 up = ui.RotateIndicator.up;
                    Assert(up.x > 0.85f, $"Expected arrow pointing right (up.x > 0.85), got {up}.");

                    harness.DestroyTarget(t);
                });

                Check("BehindCameraProjectsToBottomSide", () =>
                {
                    WaypointTarget t = harness.CreateTarget("BehindTarget", new Vector3(0f, 0f, -25f));
                    harness.Manager.RegisterWaypoint(t);
                    harness.Manager.ForceUpdateNow();

                    Assert(harness.Manager.TryGetWaypointUI(t, out WaypointUI ui) && ui.gameObject.activeSelf,
                        "Expected active UI for behind-camera target.");
                    Assert(ui.RectTransform.anchoredPosition.y < -150f,
                        $"Expected behind-camera indicator near bottom edge (y < -150), got {ui.RectTransform.anchoredPosition.y:F1}.");
                    Assert(ui.RotateIndicator.up.y < -0.8f,
                        $"Expected arrow pointing down for target directly behind, got {ui.RotateIndicator.up}.");

                    harness.DestroyTarget(t);
                });

                Check("MinHideDistanceHidesCloseOnScreenTarget", () =>
                {
                    WaypointTarget t = harness.CreateTarget("TooClose", new Vector3(0f, 0f, 1.2f));
                    harness.Manager.RegisterWaypoint(t);
                    harness.Manager.ForceUpdateNow();

                    Assert(harness.Manager.VisibleCount == 0, "Expected indicator closer than MinHideDistance to hide.");
                    harness.DestroyTarget(t);
                });

                Check("MaxShowDistanceHonorsConsiderShowDistance", () =>
                {
                    WaypointTarget farRespect = harness.CreateTarget("FarRespect", new Vector3(250f, 0f, 10f));
                    farRespect.Configure(alwaysShow: false, considerShowDistance: true, showWhenInsideCamera: true);

                    WaypointTarget farIgnore = harness.CreateTarget("FarIgnore", new Vector3(-250f, 0f, 10f));
                    farIgnore.Configure(alwaysShow: false, considerShowDistance: false, showWhenInsideCamera: true);

                    harness.Manager.RegisterWaypoint(farRespect);
                    harness.Manager.RegisterWaypoint(farIgnore);
                    harness.Manager.ForceUpdateNow();

                    Assert(harness.Manager.TryGetWaypointUI(farRespect, out WaypointUI uiRespect) && !uiRespect.gameObject.activeSelf,
                        "Expected far target with ConsiderShowDistance=true to hide.");
                    Assert(harness.Manager.TryGetWaypointUI(farIgnore, out WaypointUI uiIgnore) && uiIgnore.gameObject.activeSelf,
                        "Expected far target with ConsiderShowDistance=false to remain visible.");

                    harness.DestroyTarget(farRespect);
                    harness.DestroyTarget(farIgnore);
                });

                Check("ShowWhenInsideCameraFalse", () =>
                {
                    WaypointTarget t = harness.CreateTarget("OffscreenOnly", new Vector3(0f, 0f, 20f));
                    t.Configure(alwaysShow: false, considerShowDistance: false, showWhenInsideCamera: false);
                    harness.Manager.RegisterWaypoint(t);
                    harness.Manager.ForceUpdateNow();
                    Assert(harness.Manager.VisibleCount == 0, "Expected on-screen target with ShowWhenInsideCamera=false to hide.");

                    t.transform.position = new Vector3(80f, 0f, 10f);
                    harness.Manager.ForceUpdateNow();
                    Assert(harness.Manager.VisibleCount == 1, "Expected same target to appear once off-screen.");

                    harness.DestroyTarget(t);
                });

                Check("PrioritySortingAndMaxVisibleCap", () =>
                {
                    harness.Config.ConfigureRuntime(new Vector2(0.06f, 0.08f), 0.05f, 150f, 2f, maxVisibleWaypoints: 2);

                    WaypointTarget p1 = harness.CreateTarget("P1", new Vector3(-4f, 0f, 20f), priority: 1);
                    WaypointTarget p5 = harness.CreateTarget("P5", new Vector3(-1f, 0f, 20f), priority: 5);
                    WaypointTarget p10 = harness.CreateTarget("P10", new Vector3(2f, 0f, 20f), priority: 10);
                    WaypointTarget p2 = harness.CreateTarget("P2", new Vector3(5f, 0f, 20f), priority: 2);

                    harness.Manager.RegisterWaypoint(p1);
                    harness.Manager.RegisterWaypoint(p5);
                    harness.Manager.RegisterWaypoint(p10);
                    harness.Manager.RegisterWaypoint(p2);
                    harness.Manager.ForceUpdateNow();

                    Assert(harness.Manager.VisibleCount == 2, $"Expected exactly 2 visible under cap, got {harness.Manager.VisibleCount}.");
                    Assert(harness.IsVisible(p10) && harness.IsVisible(p5), "Expected highest-priority targets (10 and 5) to win slots.");
                    Assert(!harness.IsVisible(p1) && !harness.IsVisible(p2), "Expected lower-priority targets to be culled.");

                    harness.DestroyTarget(p1);
                    harness.DestroyTarget(p5);
                    harness.DestroyTarget(p10);
                    harness.DestroyTarget(p2);
                    harness.ResetDefaultConfig();
                });

                Check("AlwaysShowBypassesVisibleCap", () =>
                {
                    harness.Config.ConfigureRuntime(new Vector2(0.06f, 0.08f), 0.05f, 150f, 2f, maxVisibleWaypoints: 1);

                    WaypointTarget normal1 = harness.CreateTarget("N1", new Vector3(-2f, 0f, 20f), priority: 5);
                    WaypointTarget normal2 = harness.CreateTarget("N2", new Vector3(2f, 0f, 20f), priority: 1);
                    WaypointTarget quest = harness.CreateTarget("Quest", new Vector3(0f, 0f, 30f), priority: 0, alwaysShow: true);

                    harness.Manager.RegisterWaypoint(normal1);
                    harness.Manager.RegisterWaypoint(normal2);
                    harness.Manager.RegisterWaypoint(quest);
                    harness.Manager.ForceUpdateNow();

                    Assert(harness.IsVisible(quest) && harness.IsVisible(normal1), "Expected AlwaysShow + 1 regular target visible.");
                    Assert(!harness.IsVisible(normal2), "Expected second regular target capped out.");

                    harness.DestroyTarget(normal1);
                    harness.DestroyTarget(normal2);
                    harness.DestroyTarget(quest);
                    harness.ResetDefaultConfig();
                });

                Check("MultiSourceReferenceCountedHideLocks", () =>
                {
                    WaypointTarget t = harness.CreateTarget("HideTarget", new Vector3(0f, 0f, 20f));
                    harness.Manager.RegisterWaypoint(t);
                    harness.Manager.ForceUpdateNow();
                    Assert(harness.IsVisible(t), "Expected visible before hide locks.");

                    object combatLock = new object();
                    object cutsceneLock = new object();
                    harness.Manager.RequestHide(combatLock, true);
                    harness.Manager.RequestHide(cutsceneLock, true);
                    harness.Manager.ForceUpdateNow();
                    Assert(harness.Manager.IsHidden && harness.Manager.ActiveHideLockCount == 2 && !harness.IsVisible(t),
                        "Expected hidden with 2 active locks.");

                    harness.Manager.RequestHide(combatLock, false);
                    harness.Manager.ForceUpdateNow();
                    Assert(harness.Manager.IsHidden && harness.Manager.ActiveHideLockCount == 1 && !harness.IsVisible(t),
                        "Expected still hidden while second lock remains held.");

                    harness.Manager.RequestHide(cutsceneLock, false);
                    harness.Manager.ForceUpdateNow();
                    Assert(!harness.Manager.IsHidden && harness.Manager.ActiveHideLockCount == 0 && harness.IsVisible(t),
                        "Expected visible once all hide locks are released.");

                    harness.DestroyTarget(t);
                });

                Check("TopHudSafeZoneClampingWithArrowExtent", () =>
                {
                    WaypointTarget highTarget = harness.CreateTarget("HighTarget", new Vector3(0f, 80f, 20f));
                    harness.Manager.RegisterWaypoint(highTarget);

                    float boundary = 500f;
                    harness.Manager.ScreenTopBoundary = boundary;
                    harness.Manager.ForceUpdateNow();

                    Assert(harness.Manager.TryGetWaypointUI(highTarget, out WaypointUI ui), "Expected UI.");
                    float upperExtent = ui.GetUpperExtent(null);
                    float screenY = RectTransformUtility.WorldToScreenPoint(null, ui.RectTransform.position).y;
                    Assert(upperExtent > 20f, $"Expected rotation-aware upper extent > 20px, got {upperExtent:F1}.");
                    Assert(screenY + upperExtent <= boundary + 1.5f,
                        $"Expected top edge ({screenY + upperExtent:F1}) <= safe boundary ({boundary:F1}).");

                    harness.Manager.ScreenTopBoundary = null;
                    harness.DestroyTarget(highTarget);
                });

                Check("BottomHudSafeZoneClamping", () =>
                {
                    WaypointTarget lowTarget = harness.CreateTarget("LowTarget", new Vector3(0f, -80f, 20f));
                    harness.Manager.RegisterWaypoint(lowTarget);

                    float boundary = 180f;
                    harness.Manager.ScreenBottomBoundary = boundary;
                    harness.Manager.ForceUpdateNow();

                    Assert(harness.Manager.TryGetWaypointUI(lowTarget, out WaypointUI ui), "Expected UI.");
                    float lowerExtent = ui.GetLowerExtent(null);
                    float screenY = RectTransformUtility.WorldToScreenPoint(null, ui.RectTransform.position).y;
                    Assert(screenY - lowerExtent >= boundary - 1.5f,
                        $"Expected bottom edge ({screenY - lowerExtent:F1}) >= safe boundary ({boundary:F1}).");

                    harness.Manager.ScreenBottomBoundary = null;
                    harness.DestroyTarget(lowTarget);
                });

                Check("RuntimeVisualRefreshWithoutReinstantiation", () =>
                {
                    WaypointTarget t = harness.CreateTarget("DynamicTarget", new Vector3(0f, 0f, 20f));
                    harness.Manager.RegisterWaypoint(t);
                    Assert(harness.Manager.TryGetWaypointUI(t, out WaypointUI beforeUI), "Expected bound UI.");

                    t.SetLabel("EXTRACTION");
                    t.SetTint(Color.cyan);
                    Assert(harness.Manager.TryGetWaypointUI(t, out WaypointUI afterUI) && ReferenceEquals(beforeUI, afterUI),
                        "Expected UI reference to remain identical on visual refresh.");

                    Text[] texts = afterUI.GetComponentsInChildren<Text>(true);
                    bool foundLabel = false;
                    foreach (Text tx in texts)
                    {
                        if (tx.text == "EXTRACTION") foundLabel = true;
                    }
                    Assert(foundLabel, "Expected updated label 'EXTRACTION' on active WaypointUI.");

                    harness.DestroyTarget(t);
                });
            }

            if (failures.Count > 0)
            {
                throw new Exception($"{passed} passed, {failures.Count} failed:\n - " + string.Join("\n - ", failures));
            }

            return $"ALL {passed}/{passed} SELF-CHECKS PASSED.";
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private sealed class TestHarness : IDisposable
        {
            public readonly GameObject Root;
            public readonly Camera Cam;
            public readonly Transform Player;
            public readonly WaypointConfig Config;
            public readonly WaypointManager Manager;
            private readonly WaypointUI _prefab;
            private readonly Sprite _dummySprite;
            private readonly RenderTexture _rt;

            public TestHarness()
            {
                Root = new GameObject("__WaypointSelfCheckRoot");

                GameObject camObj = new GameObject("TestCamera");
                camObj.transform.SetParent(Root.transform, false);
                camObj.transform.position = Vector3.zero;
                camObj.transform.rotation = Quaternion.identity;
                Cam = camObj.AddComponent<Camera>();
                Cam.fieldOfView = 60f;
                Cam.nearClipPlane = 0.3f;
                Cam.farClipPlane = 500f;
                _rt = new RenderTexture(1280, 720, 16);
                Cam.targetTexture = _rt;

                GameObject playerObj = new GameObject("TestPlayer");
                playerObj.transform.SetParent(Root.transform, false);
                playerObj.transform.position = Vector3.zero;
                Player = playerObj.transform;

                GameObject canvasObj = new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas));
                canvasObj.transform.SetParent(Root.transform, false);
                Canvas canvas = canvasObj.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                RectTransform canvasRt = canvasObj.GetComponent<RectTransform>();
                canvasRt.sizeDelta = new Vector2(1280f, 720f);
                canvasRt.position = new Vector3(640f, 360f, 0f);

                GameObject containerObj = new GameObject("Container", typeof(RectTransform));
                containerObj.transform.SetParent(canvasObj.transform, false);
                RectTransform containerRt = containerObj.GetComponent<RectTransform>();
                containerRt.anchorMin = Vector2.zero;
                containerRt.anchorMax = Vector2.one;
                containerRt.offsetMin = Vector2.zero;
                containerRt.offsetMax = Vector2.zero;
                containerRt.sizeDelta = new Vector2(1280f, 720f);
                containerRt.position = new Vector3(640f, 360f, 0f);

                Texture2D tex = new Texture2D(16, 16);
                _dummySprite = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f));

                _prefab = CreateIndicatorPrefab(Root.transform);
                _prefab.gameObject.SetActive(false);

                Config = WaypointConfig.CreateRuntimeDefault();
                ResetDefaultConfig();

                Manager = containerObj.AddComponent<WaypointManager>();
                Manager.WireReferences(_prefab, Config, containerRt, Cam, Player);
            }

            public void ResetDefaultConfig()
            {
                Config.ConfigureRuntime(new Vector2(0.06f, 0.08f), 0.05f, 120f, 2.5f, 6, true, "m", 0f);
            }

            public WaypointTarget CreateTarget(string name, Vector3 pos, int priority = 0, bool alwaysShow = false)
            {
                GameObject go = new GameObject(name);
                go.transform.SetParent(Root.transform, false);
                go.transform.position = pos;
                WaypointTarget target = go.AddComponent<WaypointTarget>();
                target.SetIcon(_dummySprite);
                target.Configure(alwaysShow, considerShowDistance: true, showWhenInsideCamera: true, priority: priority, worldOffset: Vector3.zero);
                return target;
            }

            public bool IsVisible(WaypointTarget target)
            {
                return Manager.TryGetWaypointUI(target, out WaypointUI ui) && ui != null && ui.gameObject.activeSelf;
            }

            public void DestroyTarget(WaypointTarget target)
            {
                if (target == null) return;
                Manager.UnregisterWaypoint(target);
                UnityEngine.Object.DestroyImmediate(target.gameObject);
            }

            private static WaypointUI CreateIndicatorPrefab(Transform parent)
            {
                Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                GameObject root = new GameObject("WaypointUI_Prefab", typeof(RectTransform));
                root.transform.SetParent(parent, false);
                RectTransform rootRt = root.GetComponent<RectTransform>();
                rootRt.sizeDelta = new Vector2(56f, 56f);

                GameObject bgObj = new GameObject("BG", typeof(RectTransform), typeof(Image));
                bgObj.transform.SetParent(root.transform, false);
                RectTransform bgRt = bgObj.GetComponent<RectTransform>();
                bgRt.sizeDelta = new Vector2(48f, 48f);

                GameObject iconObj = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconObj.transform.SetParent(root.transform, false);
                iconObj.GetComponent<RectTransform>().sizeDelta = new Vector2(28f, 28f);

                GameObject rotObj = new GameObject("RotatePivot", typeof(RectTransform));
                rotObj.transform.SetParent(root.transform, false);
                RectTransform rotRt = rotObj.GetComponent<RectTransform>();
                rotRt.sizeDelta = Vector2.zero;

                GameObject arrowObj = new GameObject("Arrow", typeof(RectTransform), typeof(Image));
                arrowObj.transform.SetParent(rotObj.transform, false);
                RectTransform arrowRt = arrowObj.GetComponent<RectTransform>();
                arrowRt.sizeDelta = new Vector2(18f, 18f);
                arrowRt.anchoredPosition = new Vector2(0f, 34f);

                GameObject distObj = new GameObject("DistanceText", typeof(RectTransform), typeof(Text));
                distObj.transform.SetParent(root.transform, false);
                Text distText = distObj.GetComponent<Text>();
                distText.font = font;
                distText.fontSize = 13;
                distText.alignment = TextAnchor.MiddleCenter;
                distText.rectTransform.sizeDelta = new Vector2(80f, 20f);
                distText.rectTransform.anchoredPosition = new Vector2(0f, -34f);

                GameObject labelObj = new GameObject("LabelText", typeof(RectTransform), typeof(Text));
                labelObj.transform.SetParent(root.transform, false);
                Text labelText = labelObj.GetComponent<Text>();
                labelText.font = font;
                labelText.fontSize = 11;
                labelText.alignment = TextAnchor.MiddleCenter;
                labelText.rectTransform.sizeDelta = new Vector2(110f, 18f);
                labelText.rectTransform.anchoredPosition = new Vector2(0f, -49f);

                WaypointUI ui = root.AddComponent<WaypointUI>();
                ui.WireReferences(
                    rotRt,
                    iconObj.GetComponent<Image>(),
                    bgObj.GetComponent<Image>(),
                    arrowObj.GetComponent<Image>(),
                    distText,
                    labelText);
                return ui;
            }

            public void Dispose()
            {
                if (Cam != null) Cam.targetTexture = null;
                if (_rt != null)
                {
                    _rt.Release();
                    UnityEngine.Object.DestroyImmediate(_rt);
                }
                if (Config != null) UnityEngine.Object.DestroyImmediate(Config);
                if (_dummySprite != null)
                {
                    if (_dummySprite.texture != null) UnityEngine.Object.DestroyImmediate(_dummySprite.texture);
                    UnityEngine.Object.DestroyImmediate(_dummySprite);
                }
                if (Root != null) UnityEngine.Object.DestroyImmediate(Root);
            }
        }
    }
}
