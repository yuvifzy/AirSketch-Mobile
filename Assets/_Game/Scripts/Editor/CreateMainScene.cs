using System;
using System.IO;
using AirSketch.App;
using AirSketch.Platform;
using AirSketch.UI;
using AirSketch.UI.Screens;
using AirSketch.View;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Unity.XR.CoreUtils;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Management;

namespace AirSketch.Editor
{
    /// <summary>
    /// Programmatically builds Assets/Scenes/Main.unity with one-scene neo-brutalist
    /// screen navigation (Splash, Home, LevelSelect, Briefing, Settings, Learn).
    /// </summary>
    public static class CreateMainScene
    {
        private const string ScenePath = "Assets/Scenes/Main.unity";
        private const string ThemePath = "Assets/_Game/UI/ThemeConfig.asset";
        private const string PrefabDir = "Assets/_Game/UI/Prefabs";

        [MenuItem("AirSketch/Create Main Scene")]
        public static void Create()
        {
            if (AbortIfPlaying("Create Main Scene"))
                return;

            ValidateRequiredAssets();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ThemeConfig theme = LoadThemeOrThrow();

            // 1. Camera & Light
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = theme.Cream;
            cam.orthographic = true;
            camGo.AddComponent<AudioListener>();
            var camFitter = camGo.AddComponent<TopDownCameraFitter>();

            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.0f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            // 1b. Gameplay World Root (CityView + RealCityView + Pointers + Drawer + Playback)
            var worldGo = new GameObject("GameplayWorld");
            var cityGo = new GameObject("CityView");
            cityGo.transform.SetParent(worldGo.transform, false);
            var cityView = cityGo.AddComponent<CityView>();

            var realCityGo = new GameObject("RealCityView");
            realCityGo.transform.SetParent(worldGo.transform, false);
            var realCityView = realCityGo.AddComponent<RealCityView>();
            realCityGo.SetActive(false);

            var pointer = worldGo.AddComponent<Map2DPointer>();
            pointer.Initialize(cam, cityGo.transform);
            var realMapPointer = worldGo.AddComponent<RealMapPointer>();
            var realMapCamController = worldGo.AddComponent<RealMapCameraController>();
            var arPointer = worldGo.AddComponent<ARPointerToMap>();

            var drawerGo = new GameObject("PathDrawer");
            drawerGo.transform.SetParent(worldGo.transform, false);
            var drawer = drawerGo.AddComponent<PathDrawingController>();

            var playbackGo = new GameObject("SimulationPlayback");
            playbackGo.transform.SetParent(worldGo.transform, false);
            var playback = playbackGo.AddComponent<SimulationPlayback>();
            BuildArRig(cam, theme, out ARBootstrap arBootstrap, out Camera arCamera,
                out ARPlaneManager arPlaneManager, out ARRaycastManager arRaycastManager);

            // 2. EventSystem (Input System)
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();

            // 3. Canvas (1080x1920 portrait)
            var canvasGo = new GameObject("Canvas", typeof(RectTransform));
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var manager = canvasGo.AddComponent<ScreenManager>();

            theme = LoadThemeOrThrow();
            var roots = new GameObject[9];
            roots[(int)ScreenId.Splash] = BuildSplash(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.Home] = BuildHome(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.LevelSelect] = BuildLevelSelect(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.Briefing] = BuildBriefing(canvasGo.transform, theme, manager, arBootstrap);
            roots[(int)ScreenId.Gameplay] = BuildGameplayHud(canvasGo.transform, theme, out GameplayHudView hud, out BrutalButton launchBtn);
            ARPlacementController arPlacement = BuildArPlacementOverlay(
                roots[(int)ScreenId.Gameplay].transform,
                theme,
                arBootstrap,
                arRaycastManager,
                arPlaneManager,
                worldGo.transform);
            roots[(int)ScreenId.Settings] = BuildSettings(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.Learn] = BuildLearn(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.Results] = BuildResults(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.Compare] = BuildCompare(canvasGo.transform, theme, manager);

            var toast = InstantiateUi<Toast>($"{PrefabDir}/Toast.prefab", canvasGo.transform);
            manager.Configure(theme, toast, roots);

            var session = canvasGo.AddComponent<GameplaySessionController>();
            LoadScorerAssets(out ModelAsset scorerModel, out TextAsset scorerNormalization);
            session.Configure(
                manager,
                worldGo,
                cityView,
                camFitter,
                pointer,
                drawer,
                playback,
                hud,
                launchBtn,
                scorerModel,
                scorerNormalization,
                arPointer,
                arBootstrap,
                arPlacement,
                realCityView,
                realMapPointer,
                realMapCamController);

            string dir = Path.GetDirectoryName(ScenePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"Created Main scene at {ScenePath}");
        }

        [MenuItem("AirSketch/Rebuild Gameplay HUD")]
        public static void RebuildGameplayHud()
        {
            if (AbortIfPlaying("Rebuild Gameplay HUD"))
                return;

            GenerateVisualAssets.Generate();
            CreateUIAssets.Create();
            Create();
            CreateGameplayScene.Create();
        }

        [MenuItem("AirSketch/Rebuild Everything")]
        public static void RebuildEverything()
        {
            if (AbortIfPlaying("Rebuild Everything"))
                return;

            GenerateVisualAssets.Generate();
            CreateRealCityMaterials.Create();
            CreateUIAssets.Create();
            Create();
            CreateGameplayScene.Create();
            ConfigureARProject.Apply();
            ValidateRebuildArtifacts();
        }

        [MenuItem("AirSketch/Create AR Gameplay Scene")]
        public static void CreateArGameplayScene()
        {
            if (AbortIfPlaying("Create AR Gameplay Scene"))
                return;

            Create();
            Debug.Log("AR Gameplay is integrated into Assets/Scenes/Main.unity.");
        }

        internal static bool AbortIfPlaying(string action)
        {
            if (!EditorApplication.isPlaying)
                return false;

            EditorUtility.DisplayDialog(
                $"Cannot {action}",
                "Exit Play Mode before generating AirSketch assets or scenes.",
                "OK");
            return true;
        }

        internal static void ValidateRequiredAssets()
        {
            ThemeConfig theme = LoadThemeOrThrow();
            if (theme.HeadingFont == null)
                throw new InvalidOperationException($"ThemeConfig at '{ThemePath}' has no heading font assigned.");
            if (theme.BodyFont == null)
                throw new InvalidOperationException($"ThemeConfig at '{ThemePath}' has no body font assigned.");

            RequireAsset<GameObject>($"{PrefabDir}/BrutalButton.prefab");
            RequireAsset<GameObject>($"{PrefabDir}/BrutalPanel.prefab");
            RequireAsset<GameObject>($"{PrefabDir}/Sticker.prefab");
            RequireAsset<GameObject>($"{PrefabDir}/Toast.prefab");

            RequireAsset<Sprite>("Assets/_Game/UI/Sprites/StarFilled.png");
            RequireAsset<Sprite>("Assets/_Game/UI/Sprites/StarEmpty.png");
            RequireAsset<Sprite>($"{GenerateVisualAssets.OutputDir}/StatusOkIcon.png");
            RequireAsset<Sprite>($"{GenerateVisualAssets.OutputDir}/StatusWarnIcon.png");
            RequireAsset<Sprite>($"{GenerateVisualAssets.OutputDir}/BoltIcon.png");
            RequireAsset<Sprite>($"{GenerateVisualAssets.OutputDir}/GaugeArc.png");
            RequireAsset<Sprite>($"{GenerateVisualAssets.OutputDir}/GaugeHub.png");
            RequireAsset<Sprite>($"{GenerateVisualAssets.OutputDir}/GaugeNeedle.png");
        }

        internal static void LoadScorerAssets(out ModelAsset model, out TextAsset normalization)
        {
            const string modelPath = "Assets/_Game/ML/scorer.onnx";
            const string normalizationPath = "Assets/_Game/ML/norm.json";

            AssetDatabase.ImportAsset(modelPath, ImportAssetOptions.ForceUpdate);
            model = AssetDatabase.LoadAssetAtPath<ModelAsset>(modelPath);
            normalization = AssetDatabase.LoadAssetAtPath<TextAsset>(normalizationPath);
            if (model == null || normalization == null)
                Debug.LogWarning(
                    "[ScorerService] scorer.onnx or norm.json could not be loaded as ModelAsset/TextAsset. " +
                    "Gameplay will use the exact Sim scorer.");
        }

        internal static ThemeConfig LoadThemeOrThrow()
        {
            ThemeConfig theme = AssetDatabase.LoadAssetAtPath<ThemeConfig>(ThemePath);
            if (theme == null)
                throw new InvalidOperationException(
                    $"Required ThemeConfig is missing or invalid at '{ThemePath}'. Run AirSketch/Rebuild Everything.");
            return theme;
        }

        private static void ValidateRebuildArtifacts()
        {
            ValidateRequiredAssets();
            RequireAsset<SceneAsset>(ScenePath);
            RequireAsset<SceneAsset>("Assets/Scenes/Gameplay.unity");
            Debug.Log("Validated AirSketch visual assets, UI assets, and generated scenes.");
        }

        private static void RequireAsset<T>(string assetPath) where T : UnityEngine.Object
        {
            if (AssetDatabase.LoadAssetAtPath<T>(assetPath) == null)
                throw new InvalidOperationException(
                    $"Required {typeof(T).Name} asset is missing or invalid at '{assetPath}'. Run AirSketch/Rebuild Everything.");
        }

        private static GameObject BuildSplash(Transform parent, ThemeConfig theme, ScreenManager manager)
        {
            GameObject root = CreateScreenRoot("SplashScreen", parent, theme.Cream);
            var splash = root.AddComponent<AirSketch.UI.Screens.SplashScreen>();
            splash.Configure(manager);

            CreateText("Title", root.transform, "AIR SKETCH", 88f, theme.HeadingFont, theme.Ink,
                new Vector2(0f, 80f), new Vector2(820f, 140f));

            var sticker = InstantiateUi<Sticker>($"{PrefabDir}/Sticker.prefab", root.transform);
            SetRect(sticker.GetComponent<RectTransform>(), new Vector2(0f, -40f), new Vector2(360f, 68f));
            sticker.SetText("DRONE TRAFFIC SIM", -2.5f);
            sticker.ApplyTheme(theme, theme.Amber);

            return root;
        }

        private static GameObject BuildHome(Transform parent, ThemeConfig theme, ScreenManager manager)
        {
            GameObject root = CreateScreenRoot("HomeScreen", parent, theme.Cream);
            var home = root.AddComponent<HomeScreen>();

            CreateText("Heading", root.transform, "AIR SKETCH", 84f, theme.HeadingFont, theme.Ink,
                new Vector2(0f, 480f), new Vector2(860f, 130f));

            var tag = InstantiateUi<Sticker>($"{PrefabDir}/Sticker.prefab", root.transform);
            SetRect(tag.GetComponent<RectTransform>(), new Vector2(0f, 360f), new Vector2(320f, 60f));
            tag.SetText("DRAW. FLY. SCORE.", 2.5f);
            tag.ApplyTheme(theme, theme.Green);

            BrutalButton play = CreateButton(root.transform, theme, "PLAY", theme.Blue, theme.Cream, new Vector2(0f, 100f), new Vector2(560f, 120f));
            BrutalButton learn = CreateButton(root.transform, theme, "LEARN", theme.Amber, theme.Ink, new Vector2(0f, -60f), new Vector2(560f, 104f));
            BrutalButton settings = CreateButton(root.transform, theme, "SETTINGS", theme.Cream, theme.Ink, new Vector2(0f, -200f), new Vector2(560f, 104f));

            home.Configure(manager, play, learn, settings);
            return root;
        }

        private static GameObject BuildLevelSelect(Transform parent, ThemeConfig theme, ScreenManager manager)
        {
            GameObject root = CreateScreenRoot("LevelSelectScreen", parent, theme.Cream);
            var screen = root.AddComponent<LevelSelectScreen>();

            CreateText("Heading", root.transform, "SELECT CITY", 64f, theme.HeadingFont, theme.Ink,
                new Vector2(0f, 780f), new Vector2(800f, 100f));

            BrutalButton back = CreateButton(root.transform, theme, "BACK", theme.Cream, theme.Ink,
                new Vector2(-340f, 780f), new Vector2(200f, 72f));

            int levelCount = 5;
#if !FIVE_LEVEL_CUT
            levelCount = 12;
#endif
            var nodes = new LevelSelectScreen.LevelNodeWidgets[levelCount];
            for (int i = 0; i < levelCount; i++)
            {
                int id = i + 1;
                float y = 640f - i * 116f;
                float x = (i % 2 == 0) ? -90f : 90f; // route-map zig-zag
                BrutalButton btn = CreateButton(root.transform, theme, $"Level {id}", theme.Blue, theme.Cream,
                    new Vector2(x, y), new Vector2(640f, 68f));
                TMP_Text meta = CreateText($"Meta_{id}", root.transform, "", 22f, theme.BodyFont, theme.Ink,
                    new Vector2(x, y - 46f), new Vector2(640f, 30f));
                nodes[i] = new LevelSelectScreen.LevelNodeWidgets
                {
                    LevelId = id,
                    Button = btn,
                    MetaLabel = meta
                };
            }

            screen.Configure(manager, back, nodes);
            return root;
        }

        private static GameObject BuildBriefing(
            Transform parent,
            ThemeConfig theme,
            ScreenManager manager,
            ARBootstrap arBootstrap)
        {
            GameObject root = CreateScreenRoot("BriefingScreen", parent, theme.Cream);
            var screen = root.AddComponent<BriefingScreen>();

            BrutalButton back = CreateButton(root.transform, theme, "BACK", theme.Cream, theme.Ink,
                new Vector2(-340f, 780f), new Vector2(200f, 72f));
            TMP_Text title = CreateText("Title", root.transform, "1. Bangalore", 58f, theme.HeadingFont, theme.Ink,
                new Vector2(0f, 660f), new Vector2(880f, 90f));

            var mapPanel = InstantiateUi<BrutalPanel>($"{PrefabDir}/BrutalPanel.prefab", root.transform);
            SetRect(mapPanel.GetComponent<RectTransform>(), new Vector2(0f, 240f), new Vector2(560f, 560f));
            mapPanel.ApplyTheme(theme, theme.Cream);

            var rawGo = new GameObject("MiniMap", typeof(RectTransform));
            rawGo.transform.SetParent(mapPanel.transform, false);
            SetRect(rawGo.GetComponent<RectTransform>(), Vector2.zero, new Vector2(512f, 512f));
            var rawImg = rawGo.AddComponent<RawImage>();

            var weather = InstantiateUi<Sticker>($"{PrefabDir}/Sticker.prefab", root.transform);
            SetRect(weather.GetComponent<RectTransform>(), new Vector2(-210f, -120f), new Vector2(360f, 68f));
            weather.SetText("WEATHER: CLEAR", -2.5f);
            weather.ApplyTheme(theme, theme.Amber);

            var battery = InstantiateUi<Sticker>($"{PrefabDir}/Sticker.prefab", root.transform);
            SetRect(battery.GetComponent<RectTransform>(), new Vector2(210f, -120f), new Vector2(360f, 68f));
            battery.SetText("BATTERY: 2.0x", 2.0f);
            battery.ApplyTheme(theme, theme.Green);

            BrutalButton mode2D = CreateButton(root.transform, theme, "2D MODE", theme.Blue, theme.Cream,
                new Vector2(-200f, -260f), new Vector2(340f, 88f));
            BrutalButton modeAr = CreateButton(root.transform, theme, "AR MODE", theme.Cream, theme.Ink,
                new Vector2(200f, -260f), new Vector2(340f, 88f));
            TMP_Text arNote = CreateText("ArNote", root.transform, "", 24f, theme.BodyFont, theme.Red,
                new Vector2(0f, -345f), new Vector2(860f, 50f));

            BrutalButton start = CreateButton(root.transform, theme, "START PLANNING", theme.Green, theme.Ink,
                new Vector2(0f, -500f), new Vector2(640f, 116f));

            screen.Configure(
                manager, title, rawImg, weather, battery, mode2D, modeAr, arNote, start, back, arBootstrap);
            return root;
        }

        private static void BuildArRig(
            Camera fallbackCamera,
            ThemeConfig theme,
            out ARBootstrap bootstrap,
            out Camera arCamera,
            out ARPlaneManager planeManager,
            out ARRaycastManager raycastManager)
        {
            var sessionGo = new GameObject("AR Session");
            var session = sessionGo.AddComponent<ARSession>();
            session.attemptUpdate = false;
            session.enabled = false;

            var originGo = new GameObject("XR Origin");
            var origin = originGo.AddComponent<XROrigin>();
            origin.Origin = originGo;

            var cameraOffsetGo = new GameObject("Camera Offset");
            cameraOffsetGo.transform.SetParent(originGo.transform, false);
            origin.CameraFloorOffsetObject = cameraOffsetGo;

            var cameraGo = new GameObject("AR Camera");
            cameraGo.transform.SetParent(cameraOffsetGo.transform, false);
            cameraGo.tag = "Untagged";
            arCamera = cameraGo.AddComponent<Camera>();
            arCamera.clearFlags = CameraClearFlags.SolidColor;
            arCamera.backgroundColor = Color.clear;
            arCamera.nearClipPlane = 0.01f;
            arCamera.farClipPlane = 100f;
            arCamera.enabled = false;
            cameraGo.AddComponent<ARCameraManager>();
            var cameraBackground = cameraGo.AddComponent<ARCameraBackground>();
            cameraBackground.useCustomMaterial = false;
            origin.Camera = arCamera;

            planeManager = originGo.AddComponent<ARPlaneManager>();
            planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal;
            raycastManager = originGo.AddComponent<ARRaycastManager>();

            var bootstrapGo = new GameObject("AR Bootstrap");
            bootstrap = bootstrapGo.AddComponent<ARBootstrap>();
            bootstrap.Configure(
                session,
                originGo,
                arCamera,
                fallbackCamera,
                planeManager,
                raycastManager,
                theme.Blue);
        }

        private static ARPlacementController BuildArPlacementOverlay(
            Transform gameplayRoot,
            ThemeConfig theme,
            ARBootstrap bootstrap,
            ARRaycastManager raycastManager,
            ARPlaneManager planeManager,
            Transform cityRoot)
        {
            var overlay = new GameObject("ARPlacementOverlay", typeof(RectTransform), typeof(Image));
            overlay.transform.SetParent(gameplayRoot, false);
            var overlayRect = overlay.GetComponent<RectTransform>();
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = Vector2.zero;
            overlayRect.offsetMax = Vector2.zero;
            var overlayImage = overlay.GetComponent<Image>();
            overlayImage.color = new Color(theme.Ink.r, theme.Ink.g, theme.Ink.b, 0.12f);
            overlayImage.raycastTarget = false;

            TMP_Text prompt = CreateText(
                "PlacementPrompt",
                overlay.transform,
                "MOVE YOUR PHONE SLOWLY",
                58f,
                theme.HeadingFont,
                theme.Cream,
                new Vector2(0f, 160f),
                new Vector2(880f, 180f));
            CreateText(
                "PlacementInstructions",
                overlay.transform,
                "SCAN A FLAT TABLE - TAP TO PLACE - PINCH TO SCALE - TWIST TO ROTATE",
                24f,
                theme.BodyFont,
                theme.Cream,
                new Vector2(0f, 40f),
                new Vector2(900f, 100f));

            BrutalButton confirm = CreateButton(
                overlay.transform, theme, "CONFIRM", theme.Green, theme.Ink,
                new Vector2(0f, -300f), new Vector2(460f, 100f));
            BrutalButton switchTo2D = CreateButton(
                overlay.transform, theme, "SWITCH TO 2D", theme.Cream, theme.Ink,
                new Vector2(0f, -430f), new Vector2(460f, 88f));
            overlay.SetActive(false);

            ARPlacementController controller = gameplayRoot.gameObject.AddComponent<ARPlacementController>();
            controller.Configure(
                overlay,
                prompt,
                confirm,
                switchTo2D,
                bootstrap,
                raycastManager,
                planeManager,
                cityRoot);
            return controller;
        }

        private static GameObject BuildSettings(Transform parent, ThemeConfig theme, ScreenManager manager)
        {
            GameObject root = CreateScreenRoot("SettingsScreen", parent, theme.Cream);
            var screen = root.AddComponent<SettingsScreen>();

            BrutalButton back = CreateButton(root.transform, theme, "BACK", theme.Cream, theme.Ink,
                new Vector2(-340f, 780f), new Vector2(200f, 72f));
            CreateText("Heading", root.transform, "SETTINGS", 64f, theme.HeadingFont, theme.Ink,
                new Vector2(0f, 660f), new Vector2(700f, 90f));

            BrutalButton defaultMode = CreateButton(root.transform, theme, "DEFAULT MODE: 2D", theme.Cream, theme.Ink,
                new Vector2(0f, 400f), new Vector2(720f, 96f));
            BrutalButton haptics = CreateButton(root.transform, theme, "HAPTICS: ON", theme.Blue, theme.Cream,
                new Vector2(0f, 250f), new Vector2(720f, 96f));
            BrutalButton scorerMode = CreateButton(root.transform, theme, "SCORER: ML", theme.Blue, theme.Cream,
                new Vector2(0f, -80f), new Vector2(720f, 96f));

            TMP_Text hapticsVal = CreateText("HapticsValue", root.transform, "Haptics Intensity: 70%", 28f, theme.BodyFont, theme.Ink,
                new Vector2(0f, 125f), new Vector2(720f, 44f));
            Slider slider = CreateSlider(root.transform, theme, new Vector2(0f, 60f), new Vector2(680f, 44f));

            BrutalButton sound = CreateButton(root.transform, theme, "SOUND: ON", theme.Blue, theme.Cream,
                new Vector2(0f, -230f), new Vector2(720f, 96f));
            BrutalButton reset = CreateButton(root.transform, theme, "RESET PROGRESS", theme.Red, theme.Cream,
                new Vector2(0f, -380f), new Vector2(720f, 96f));

            screen.Configure(manager, defaultMode, haptics, slider, hapticsVal, sound, reset, back, scorerMode);
            return root;
        }

        private static GameObject BuildLearn(Transform parent, ThemeConfig theme, ScreenManager manager)
        {
            GameObject root = CreateScreenRoot("LearnScreen", parent, theme.Cream);
            var screen = root.AddComponent<LearnScreen>();

            BrutalButton back = CreateButton(root.transform, theme, "BACK", theme.Cream, theme.Ink,
                new Vector2(-340f, 780f), new Vector2(200f, 72f));
            CreateText("Heading", root.transform, "LEARN CARDS", 64f, theme.HeadingFont, theme.Ink,
                new Vector2(0f, 660f), new Vector2(700f, 90f));

            var panel = InstantiateUi<BrutalPanel>($"{PrefabDir}/BrutalPanel.prefab", root.transform);
            SetRect(panel.GetComponent<RectTransform>(), new Vector2(0f, 80f), new Vector2(820f, 320f));
            panel.ApplyTheme(theme, theme.Cream);

            TMP_Text empty = CreateText("EmptyLabel", panel.transform, "", 32f, theme.BodyFont, theme.Ink,
                Vector2.zero, new Vector2(740f, 220f));

            screen.Configure(manager, empty, back);
            return root;
        }

        private static GameObject BuildResults(Transform parent, ThemeConfig theme, ScreenManager manager)
        {
            GameObject root = CreateScreenRoot("ResultsScreen", parent, theme.Cream);
            var screen = root.AddComponent<ResultsScreen>();

            var mapPanel = InstantiateUi<BrutalPanel>($"{PrefabDir}/BrutalPanel.prefab", root.transform);
            SetRect(mapPanel.GetComponent<RectTransform>(), new Vector2(-270f, 680f), new Vector2(220f, 220f));
            mapPanel.ApplyTheme(theme, theme.Cream);

            var miniGo = new GameObject("ResultsMiniMap", typeof(RectTransform));
            miniGo.transform.SetParent(mapPanel.transform, false);
            SetRect(miniGo.GetComponent<RectTransform>(), Vector2.zero, new Vector2(196f, 196f));
            var miniMapImg = miniGo.AddComponent<RawImage>();

            TMP_Text eff = CreateText("Efficiency", root.transform, "0.0%", 104f, theme.HeadingFont, theme.Ink,
                new Vector2(130f, 680f), new Vector2(460f, 140f));

            var newBest = InstantiateUi<Sticker>($"{PrefabDir}/Sticker.prefab", root.transform);
            SetRect(newBest.GetComponent<RectTransform>(), new Vector2(280f, 775f), new Vector2(220f, 56f));
            newBest.SetText("NEW BEST!", 3.0f);
            newBest.ApplyTheme(theme, theme.Green);

            Sprite starFilled = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/UI/Sprites/StarFilled.png");
            Sprite starEmpty = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/UI/Sprites/StarEmpty.png");

            var starImgs = new Image[3];
            var starRects = new RectTransform[3];
            for (int i = 0; i < 3; i++)
            {
                var sGo = new GameObject($"Star_{i}", typeof(RectTransform));
                sGo.transform.SetParent(root.transform, false);
                starRects[i] = sGo.GetComponent<RectTransform>();
                SetRect(starRects[i], new Vector2(-130f + i * 130f, 520f), new Vector2(96f, 96f));
                starImgs[i] = sGo.AddComponent<Image>();
                starImgs[i].sprite = starEmpty;
                starImgs[i].color = Color.white;
                starImgs[i].raycastTarget = false;
            }

            var bars = new ResultsScreen.BreakdownBarRow[5];
            for (int i = 0; i < 5; i++)
            {
                float y = 340f - i * 100f;
                var bgGo = new GameObject($"BarBg_{i}", typeof(RectTransform));
                bgGo.transform.SetParent(root.transform, false);
                SetRect(bgGo.GetComponent<RectTransform>(), new Vector2(-60f, y), new Vector2(560f, 36f));
                bgGo.AddComponent<Image>().color = theme.Ink;

                var fillGo = new GameObject("Fill", typeof(RectTransform));
                fillGo.transform.SetParent(bgGo.transform, false);
                var fillRect = fillGo.GetComponent<RectTransform>();
                fillRect.anchorMin = Vector2.zero;
                fillRect.anchorMax = Vector2.one;
                fillRect.offsetMin = new Vector2(4f, 4f);
                fillRect.offsetMax = new Vector2(-4f, -4f);
                var fillImg = fillGo.AddComponent<Image>();
                fillImg.color = theme.Blue;
                fillImg.type = Image.Type.Filled;
                fillImg.fillMethod = Image.FillMethod.Horizontal;

                TMP_Text val = CreateText($"BarLabel_{i}", root.transform, "TERM: 100%", 24f, theme.BodyFont, theme.Ink,
                    new Vector2(-60f, y + 38f), new Vector2(560f, 34f));

                var wSticker = InstantiateUi<Sticker>($"{PrefabDir}/Sticker.prefab", root.transform);
                SetRect(wSticker.GetComponent<RectTransform>(), new Vector2(320f, y), new Vector2(150f, 48f));
                wSticker.SetText("W:25%", i % 2 == 0 ? -2f : 2f);
                wSticker.ApplyTheme(theme, theme.Amber);

                bars[i] = new ResultsScreen.BreakdownBarRow
                {
                    FillImage = fillImg,
                    ValueLabel = val,
                    WeightSticker = wSticker
                };
            }

            TMP_Text hint = CreateText("Hint", root.transform, "", 28f, theme.BodyFont, theme.Ink,
                new Vector2(0f, -240f), new Vector2(860f, 120f));

            BrutalButton compare = CreateButton(root.transform, theme, "COMPARE", theme.Blue, theme.Cream,
                new Vector2(0f, -420f), new Vector2(600f, 96f));
            BrutalButton retry = CreateButton(root.transform, theme, "RETRY", theme.Cream, theme.Ink,
                new Vector2(-210f, -560f), new Vector2(340f, 100f));
            BrutalButton next = CreateButton(root.transform, theme, "NEXT", theme.Green, theme.Ink,
                new Vector2(210f, -560f), new Vector2(340f, 100f));

            screen.Configure(manager, eff, newBest, starImgs, starRects, starFilled, starEmpty, bars, hint, retry, next, compare, miniMapImg);
            return root;
        }

        private static GameObject BuildCompare(Transform parent, ThemeConfig theme, ScreenManager manager)
        {
            GameObject root = CreateScreenRoot("CompareScreen", parent, theme.Cream);
            var screen = root.AddComponent<CompareScreen>();

            BrutalButton back = CreateButton(root.transform, theme, "BACK", theme.Cream, theme.Ink,
                new Vector2(-340f, 780f), new Vector2(200f, 72f));
            CreateText("Heading", root.transform, "COMPARE ROUTES", 56f, theme.HeadingFont, theme.Ink,
                new Vector2(80f, 780f), new Vector2(600f, 80f));

            var mapPanel = InstantiateUi<BrutalPanel>($"{PrefabDir}/BrutalPanel.prefab", root.transform);
            SetRect(mapPanel.GetComponent<RectTransform>(), new Vector2(0f, 360f), new Vector2(560f, 560f));
            mapPanel.ApplyTheme(theme, theme.Cream);

            var rawGo = new GameObject("OverlayMap", typeof(RectTransform));
            rawGo.transform.SetParent(mapPanel.transform, false);
            SetRect(rawGo.GetComponent<RectTransform>(), Vector2.zero, new Vector2(512f, 512f));
            var rawImg = rawGo.AddComponent<RawImage>();

            BrutalButton toggleYou = CreateButton(root.transform, theme, "YOU: ON", theme.Blue, theme.Cream,
                new Vector2(-200f, 10f), new Vector2(340f, 80f));
            BrutalButton toggleRef = CreateButton(root.transform, theme, "A*: ON", theme.Green, theme.Ink,
                new Vector2(200f, 10f), new Vector2(340f, 80f));

            var rows = new CompareScreen.MetricRowWidgets[4];
            for (int i = 0; i < 4; i++)
            {
                float y = -140f - i * 110f;
                TMP_Text pLbl = CreateText($"Player_{i}", root.transform, "L: 0", 30f, theme.BodyFont, theme.Ink,
                    new Vector2(-270f, y), new Vector2(240f, 50f));
                TMP_Text rLbl = CreateText($"Ref_{i}", root.transform, "L*: 0", 30f, theme.BodyFont, theme.Ink,
                    new Vector2(-20f, y), new Vector2(240f, 50f));

                var chipGo = new GameObject($"DeltaChip_{i}", typeof(RectTransform));
                chipGo.transform.SetParent(root.transform, false);
                SetRect(chipGo.GetComponent<RectTransform>(), new Vector2(260f, y), new Vector2(220f, 56f));
                var chipImg = chipGo.AddComponent<Image>();
                chipImg.color = theme.Green;
                TMP_Text chipLbl = CreateText("Delta", chipGo.transform, "0.0", 28f, theme.HeadingFont, theme.Ink,
                    Vector2.zero, new Vector2(200f, 48f));

                rows[i] = new CompareScreen.MetricRowWidgets
                {
                    PlayerLabel = pLbl,
                    RefLabel = rLbl,
                    DeltaChipBg = chipImg,
                    DeltaChipLabel = chipLbl
                };
            }

            screen.Configure(manager, rawImg, toggleYou, toggleRef, rows, back);
            return root;
        }

        internal static GameObject BuildGameplayHud(
            Transform parent,
            ThemeConfig theme,
            out GameplayHudView hud,
            out BrutalButton launchBtn,
            bool includeBackButton = true)
        {
            var root = new GameObject("GameplayScreen", typeof(RectTransform));
            root.transform.SetParent(parent, false);
            var rootRect = root.GetComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;

            hud = root.AddComponent<GameplayHudView>();

            const float mapMargin = 12f;
            const float topPanelTopOffset = 12f;
            const float topPanelHeight = 126f;
            const float dockBottomOffset = 14f;
            const float dockHeight = 112f;

            var translucentBg = new Color(theme.Cream.r, theme.Cream.g, theme.Cream.b, 0.45f);

            var mapViewportGo = new GameObject("MapViewport", typeof(RectTransform));
            mapViewportGo.transform.SetParent(root.transform, false);
            var mapViewport = mapViewportGo.GetComponent<RectTransform>();
            mapViewport.anchorMin = Vector2.zero;
            mapViewport.anchorMax = Vector2.one;
            mapViewport.offsetMin = new Vector2(mapMargin, dockBottomOffset + dockHeight + mapMargin);
            mapViewport.offsetMax = new Vector2(-mapMargin, -topPanelTopOffset - topPanelHeight - mapMargin);

            // 1. Compact Top Panel (55% transparent, Back + Title + Gauge chip + Weather/Battery)
            var topPanel = InstantiateUi<BrutalPanel>($"{PrefabDir}/BrutalPanel.prefab", root.transform);
            var topRect = topPanel.GetComponent<RectTransform>();
            topRect.anchorMin = new Vector2(0f, 1f);
            topRect.anchorMax = new Vector2(1f, 1f);
            topRect.pivot = new Vector2(0.5f, 1f);
            topRect.anchoredPosition = new Vector2(0f, -topPanelTopOffset);
            topRect.sizeDelta = new Vector2(-28f, topPanelHeight);
            topPanel.ApplyTheme(theme, translucentBg);

            BrutalButton backBtn = null;
            if (includeBackButton)
            {
                backBtn = CreateButton(topPanel.transform, theme, "BACK", theme.Cream, theme.Ink,
                    Vector2.zero, new Vector2(124f, 54f));
                backBtn.SetSingleLineAutoSize(14f, 26f);
                var backRect = backBtn.GetComponent<RectTransform>();
                backRect.anchorMin = new Vector2(0f, 1f);
                backRect.anchorMax = new Vector2(0f, 1f);
                backRect.pivot = new Vector2(0f, 1f);
                backRect.anchoredPosition = new Vector2(14f, -14f);
            }

            TMP_Text levelName = CreateText("LevelName", topPanel.transform, "1. BANGALORE", 26f, theme.HeadingFont, theme.Ink,
                Vector2.zero, new Vector2(280f, 44f));
            var lnRect = levelName.GetComponent<RectTransform>();
            lnRect.anchorMin = new Vector2(0f, 1f);
            lnRect.anchorMax = new Vector2(0f, 1f);
            lnRect.pivot = new Vector2(0f, 1f);
            lnRect.anchoredPosition = new Vector2(148f, -18f);
            levelName.alignment = TextAlignmentOptions.Left;
            levelName.textWrappingMode = TextWrappingModes.NoWrap;

            // Compact circular gauge chip
            EfficiencyGauge gauge = CreateUIAssets.BuildEfficiencyGauge(topPanel.transform, theme, Vector2.zero);
            var gRect = gauge.GetComponent<RectTransform>();
            gRect.anchorMin = new Vector2(0.5f, 0.5f);
            gRect.anchorMax = new Vector2(0.5f, 0.5f);
            gRect.pivot = new Vector2(0.5f, 0.5f);
            gRect.anchoredPosition = new Vector2(60f, 4f);
            gRect.localScale = new Vector3(0.46f, 0.46f, 1f);

            var weatherSticker = InstantiateUi<Sticker>($"{PrefabDir}/Sticker.prefab", topPanel.transform);
            var wRect = weatherSticker.GetComponent<RectTransform>();
            wRect.anchorMin = new Vector2(1f, 1f);
            wRect.anchorMax = new Vector2(1f, 1f);
            wRect.pivot = new Vector2(1f, 1f);
            wRect.anchoredPosition = new Vector2(-56f, -14f);
            wRect.sizeDelta = new Vector2(196f, 42f);
            weatherSticker.SetText("CLEAR", -1.5f);
            weatherSticker.SetSingleLineAutoSize(12f, 22f);
            weatherSticker.ApplyTheme(theme, theme.Amber);

            var windGo = new GameObject("WindArrow", typeof(RectTransform));
            windGo.transform.SetParent(topPanel.transform, false);
            var windRect = windGo.GetComponent<RectTransform>();
            windRect.anchorMin = new Vector2(1f, 1f);
            windRect.anchorMax = new Vector2(1f, 1f);
            windRect.pivot = new Vector2(1f, 1f);
            windRect.anchoredPosition = new Vector2(-14f, -26f);
            windRect.sizeDelta = new Vector2(34f, 14f);
            windGo.AddComponent<Image>().color = theme.Ink;

            var gaugeCard = topPanel;
            var cardRect = topRect;

            TMP_Text scorerModeLabel = CreateText(
                "ScorerModeLabel", gaugeCard.transform, "SCORER: ML", 15f, theme.BodyFont, theme.Blue,
                new Vector2(-240f, -34f), new Vector2(200f, 24f));
            TMP_Text failureRiskLabel = CreateText(
                "FailureRiskLabel", gaugeCard.transform, "RISK: --", 15f, theme.BodyFont, theme.Ink,
                new Vector2(-240f, -54f), new Vector2(200f, 24f));

            // Status sticker + icon (right bottom of TopPanel)
            var statusSticker = InstantiateUi<Sticker>($"{PrefabDir}/Sticker.prefab", gaugeCard.transform);
            var stRect = statusSticker.GetComponent<RectTransform>();
            stRect.anchorMin = new Vector2(1f, 0f);
            stRect.anchorMax = new Vector2(1f, 0f);
            stRect.pivot = new Vector2(1f, 0f);
            stRect.anchoredPosition = new Vector2(-14f, 12f);
            stRect.sizeDelta = new Vector2(224f, 40f);
            statusSticker.SetText("PATH CLEAR", 1.5f);
            statusSticker.SetSingleLineAutoSize(12f, 20f);
            statusSticker.ApplyTheme(theme, theme.Green, theme.Ink);

            Sprite okSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Resources/Visuals/StatusOkIcon.png");
            Sprite warnSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Resources/Visuals/StatusWarnIcon.png");
            Sprite boltSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Resources/Visuals/BoltIcon.png");

            var stIconGo = new GameObject("StatusIcon", typeof(RectTransform));
            stIconGo.transform.SetParent(statusSticker.transform, false);
            var stIconRect = stIconGo.GetComponent<RectTransform>();
            stIconRect.anchorMin = new Vector2(0f, 0.5f);
            stIconRect.anchorMax = new Vector2(0f, 0.5f);
            stIconRect.pivot = new Vector2(0f, 0.5f);
            stIconRect.anchoredPosition = new Vector2(14f, 0f);
            stIconRect.sizeDelta = new Vector2(28f, 28f);
            var statusIcon = stIconGo.AddComponent<Image>();
            statusIcon.sprite = okSprite;
            statusIcon.color = theme.Ink;
            statusIcon.raycastTarget = false;

            // Segmented battery rows (right bottom of GaugeCard)
            Color[] droneCols = { theme.Blue, theme.Green, theme.Amber };
            var batteryRoots = new GameObject[3];
            var batteryRows = new SegmentedBatteryRow[3];
            const int cellCount = 6;
            for (int i = 0; i < 3; i++)
            {
                var rowGo = new GameObject($"BatteryRow_{i}", typeof(RectTransform));
                rowGo.transform.SetParent(gaugeCard.transform, false);
                var rRect = rowGo.GetComponent<RectTransform>();
                rRect.anchorMin = new Vector2(0f, 0f);
                rRect.anchorMax = new Vector2(0f, 0f);
                rRect.pivot = new Vector2(0f, 0f);
                rRect.anchoredPosition = new Vector2(134f, 44f - i * 16f);
                rRect.sizeDelta = new Vector2(260f, 16f);

                var boltGo = new GameObject("Bolt", typeof(RectTransform));
                boltGo.transform.SetParent(rowGo.transform, false);
                var bRect = boltGo.GetComponent<RectTransform>();
                bRect.anchorMin = new Vector2(0f, 0.5f);
                bRect.anchorMax = new Vector2(0f, 0.5f);
                bRect.pivot = new Vector2(0f, 0.5f);
                bRect.anchoredPosition = Vector2.zero;
                bRect.sizeDelta = new Vector2(22f, 22f);
                var boltImg = boltGo.AddComponent<Image>();
                boltImg.sprite = boltSprite;
                boltImg.color = droneCols[i];
                boltImg.raycastTarget = false;

                TMP_Text dLbl = CreateText($"D{i + 1}", rowGo.transform, $"D{i + 1}", 22f, theme.HeadingFont, droneCols[i],
                    Vector2.zero, new Vector2(40f, 26f));
                var dlRect = dLbl.GetComponent<RectTransform>();
                dlRect.anchorMin = new Vector2(0f, 0.5f);
                dlRect.anchorMax = new Vector2(0f, 0.5f);
                dlRect.pivot = new Vector2(0f, 0.5f);
                dlRect.anchoredPosition = new Vector2(24f, 0f);

                var frameGo = new GameObject("CellsFrame", typeof(RectTransform));
                frameGo.transform.SetParent(rowGo.transform, false);
                var fRect = frameGo.GetComponent<RectTransform>();
                fRect.anchorMin = new Vector2(0f, 0.5f);
                fRect.anchorMax = new Vector2(0f, 0.5f);
                fRect.pivot = new Vector2(0f, 0.5f);
                fRect.anchoredPosition = new Vector2(70f, 0f);
                fRect.sizeDelta = new Vector2(288f, 22f);
                frameGo.AddComponent<Image>().color = theme.Ink;

                var cells = new Image[cellCount];
                float cellW = (288f - 6f - (cellCount - 1) * 4f) / cellCount;
                for (int c = 0; c < cellCount; c++)
                {
                    var cGo = new GameObject($"Cell_{c}", typeof(RectTransform));
                    cGo.transform.SetParent(frameGo.transform, false);
                    var cRect = cGo.GetComponent<RectTransform>();
                    cRect.anchorMin = new Vector2(0f, 0.5f);
                    cRect.anchorMax = new Vector2(0f, 0.5f);
                    cRect.pivot = new Vector2(0f, 0.5f);
                    cRect.anchoredPosition = new Vector2(3f + c * (cellW + 4f), 0f);
                    cRect.sizeDelta = new Vector2(cellW, 16f);
                    cells[c] = cGo.AddComponent<Image>();
                    cells[c].color = droneCols[i];
                    cells[c].raycastTarget = false;
                }

                var rowComp = rowGo.AddComponent<SegmentedBatteryRow>();
                rowComp.Configure(theme, boltImg, dLbl, cells, droneCols[i]);
                batteryRoots[i] = rowGo;
                batteryRows[i] = rowComp;
            }

            // 3. Compact Bottom Control Dock (one short row, 55% transparent, no empty space above)
            var dockPanel = InstantiateUi<BrutalPanel>($"{PrefabDir}/BrutalPanel.prefab", root.transform);
            var dockRect = dockPanel.GetComponent<RectTransform>();
            dockRect.anchorMin = new Vector2(0f, 0f);
            dockRect.anchorMax = new Vector2(1f, 0f);
            dockRect.pivot = new Vector2(0.5f, 0f);
            dockRect.anchoredPosition = new Vector2(0f, dockBottomOffset);
            dockRect.sizeDelta = new Vector2(-28f, dockHeight);
            dockPanel.ApplyTheme(theme, translucentBg);

            // Multi-drone chips (inline compact row when > 1 drone)
            var chips = new BrutalButton[3];
            for (int i = 0; i < 3; i++)
            {
                chips[i] = CreateButton(dockPanel.transform, theme, $"D{i + 1}", droneCols[i], theme.Cream,
                    Vector2.zero, new Vector2(74f, 62f));
                var cRect = chips[i].GetComponent<RectTransform>();
                cRect.anchorMin = new Vector2(0.5f, 0.5f);
                cRect.anchorMax = new Vector2(0.5f, 0.5f);
                cRect.pivot = new Vector2(0.5f, 0.5f);
                cRect.anchoredPosition = new Vector2(-120f + i * 82f, 0f);
            }

            var delayPanel = new GameObject("DelayPanel", typeof(RectTransform));
            delayPanel.transform.SetParent(dockPanel.transform, false);
            var dpRect = delayPanel.GetComponent<RectTransform>();
            dpRect.anchorMin = new Vector2(0.5f, 1f);
            dpRect.anchorMax = new Vector2(0.5f, 1f);
            dpRect.pivot = new Vector2(0.5f, 0f);
            dpRect.anchoredPosition = new Vector2(0f, 8f);
            dpRect.sizeDelta = new Vector2(340f, 54f);

            TMP_Text delayLabel = CreateText("DelayLabel", delayPanel.transform, "Delay D1: 0.0s", 20f, theme.BodyFont, theme.Ink,
                new Vector2(0f, 14f), new Vector2(320f, 24f));
            Slider delaySlider = CreateSlider(delayPanel.transform, theme, new Vector2(0f, -12f), new Vector2(300f, 22f));
            delaySlider.maxValue = 5f;
            delaySlider.value = 0f;

            // Planning dock group (Undo/Clear grouped left, Launch larger right)
            var planningGroup = new GameObject("PlanningDockGroup", typeof(RectTransform));
            planningGroup.transform.SetParent(dockPanel.transform, false);
            var pgRect = planningGroup.GetComponent<RectTransform>();
            pgRect.anchorMin = new Vector2(0f, 0.5f);
            pgRect.anchorMax = new Vector2(1f, 0.5f);
            pgRect.pivot = new Vector2(0.5f, 0.5f);
            pgRect.anchoredPosition = Vector2.zero;
            pgRect.sizeDelta = new Vector2(-32f, 88f);

            BrutalButton undoBtn = CreateButton(planningGroup.transform, theme, "UNDO", theme.Cream, theme.Ink,
                Vector2.zero, new Vector2(146f, 78f));
            var uRect = undoBtn.GetComponent<RectTransform>();
            uRect.anchorMin = new Vector2(0f, 0.5f);
            uRect.anchorMax = new Vector2(0f, 0.5f);
            uRect.pivot = new Vector2(0f, 0.5f);
            uRect.anchoredPosition = Vector2.zero;

            BrutalButton clearBtn = CreateButton(planningGroup.transform, theme, "CLEAR", theme.Amber, theme.Ink,
                Vector2.zero, new Vector2(146f, 78f));
            var clRect = clearBtn.GetComponent<RectTransform>();
            clRect.anchorMin = new Vector2(0f, 0.5f);
            clRect.anchorMax = new Vector2(0f, 0.5f);
            clRect.pivot = new Vector2(0f, 0.5f);
            clRect.anchoredPosition = new Vector2(158f, 0f);

            launchBtn = CreateButton(planningGroup.transform, theme, "LAUNCH", theme.Green, theme.Ink,
                Vector2.zero, new Vector2(280f, 84f));
            var lRect = launchBtn.GetComponent<RectTransform>();
            lRect.anchorMin = new Vector2(1f, 0.5f);
            lRect.anchorMax = new Vector2(1f, 0.5f);
            lRect.pivot = new Vector2(1f, 0.5f);
            lRect.anchoredPosition = Vector2.zero;

            // Playback segmented control (only shown during simulation)
            var playbackGroup = new GameObject("PlaybackSegmentedGroup", typeof(RectTransform));
            playbackGroup.transform.SetParent(dockPanel.transform, false);
            var pbRect = playbackGroup.GetComponent<RectTransform>();
            pbRect.anchorMin = new Vector2(0.5f, 0.5f);
            pbRect.anchorMax = new Vector2(0.5f, 0.5f);
            pbRect.pivot = new Vector2(0.5f, 0.5f);
            pbRect.anchoredPosition = Vector2.zero;
            pbRect.sizeDelta = new Vector2(680f, 84f);

            BrutalButton s1x = CreateButton(playbackGroup.transform, theme, "1X", theme.Blue, theme.Cream,
                new Vector2(-210f, 0f), new Vector2(180f, 76f));
            BrutalButton s2x = CreateButton(playbackGroup.transform, theme, "2X", theme.Blue, theme.Cream,
                new Vector2(0f, 0f), new Vector2(180f, 76f));
            BrutalButton skipBtn = CreateButton(playbackGroup.transform, theme, "SKIP", theme.Amber, theme.Ink,
                new Vector2(220f, 0f), new Vector2(220f, 76f));
            playbackGroup.SetActive(false);

            BrutalButton viewResultsBtn = CreateButton(dockPanel.transform, theme, "VIEW RESULTS", theme.Green, theme.Ink,
                Vector2.zero, new Vector2(460f, 82f));
            var vrRect = viewResultsBtn.GetComponent<RectTransform>();
            vrRect.anchorMin = new Vector2(0.5f, 0.5f);
            vrRect.anchorMax = new Vector2(0.5f, 0.5f);
            vrRect.pivot = new Vector2(0.5f, 0.5f);
            vrRect.anchoredPosition = Vector2.zero;
            viewResultsBtn.gameObject.SetActive(false);

            hud.Configure(theme, mapViewport, gauge, weatherSticker, windRect,
                null, batteryRoots, chips, delayPanel, delaySlider, delayLabel,
                undoBtn, clearBtn, launchBtn, s1x, s2x, skipBtn,
                backBtn, levelName, statusSticker, statusIcon, okSprite, warnSprite,
                batteryRows, planningGroup, playbackGroup, viewResultsBtn,
                scorerModeLabel, failureRiskLabel, topRect, dockRect);

            return root;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static GameObject CreateScreenRoot(string name, Transform parent, Color bgColor)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var img = go.AddComponent<Image>();
            img.color = bgColor;
            return go;
        }

        private static BrutalButton CreateButton(
            Transform parent, ThemeConfig theme, string text, Color face, Color textCol, Vector2 pos, Vector2 size)
        {
            var btn = InstantiateUi<BrutalButton>($"{PrefabDir}/BrutalButton.prefab", parent);
            SetRect(btn.GetComponent<RectTransform>(), pos, size);
            btn.SetText(text);
            btn.ApplyTheme(theme, face, textCol);
            return btn;
        }

        private static TMP_Text CreateText(
            string name, Transform parent, string text, float size, TMP_FontAsset font, Color color, Vector2 pos, Vector2 boxSize)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            SetRect(go.GetComponent<RectTransform>(), pos, boxSize);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.extraPadding = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            ThemeConfig.ApplyFont(tmp, font);
            return tmp;
        }

        private static Slider CreateSlider(Transform parent, ThemeConfig theme, Vector2 pos, Vector2 size)
        {
            var go = new GameObject("HapticsSlider", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            SetRect(go.GetComponent<RectTransform>(), pos, size);

            var bg = go.AddComponent<Image>();
            bg.color = theme.Ink;

            var handleGo = new GameObject("Handle", typeof(RectTransform));
            handleGo.transform.SetParent(go.transform, false);
            SetRect(handleGo.GetComponent<RectTransform>(), Vector2.zero, new Vector2(44f, 44f));
            var handleImg = handleGo.AddComponent<Image>();
            handleImg.color = theme.Amber;

            var slider = go.AddComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 0.7f;
            slider.handleRect = handleGo.GetComponent<RectTransform>();
            slider.targetGraphic = handleImg;
            return slider;
        }

        private static T InstantiateUi<T>(string prefabPath, Transform parent) where T : Component
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            return instance.GetComponent<T>();
        }

        private static void SetRect(RectTransform rect, Vector2 pos, Vector2 size)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
        }
    }

    public static class ConfigureARProject
    {
        private const string XRSettingsPath = "Assets/XR/Settings/XRGeneralSettingsPerBuildTarget.asset";
        private const string MainScenePath = "Assets/Scenes/Main.unity";
        private const string GameplayScenePath = "Assets/Scenes/Gameplay.unity";
        private const string AndroidPluginsPath = "Assets/Plugins/Android";
        private const string ArCoreLoaderType = "UnityEngine.XR.ARCore.ARCoreLoader";

        [MenuItem("AirSketch/Configure AR Project")]
        public static void Apply()
        {
            if (CreateMainScene.AbortIfPlaying("Configure AR Project"))
                return;

            EditorBuildSettingsScene[] scenes = GetGameplayScenes();
            ConfigureAndroidPlayerSettings();
            ConfigureAndroidPermissionsLibrary();
            ConfigureAndroidLoader();
            EnsureARBackgroundRendererFeatures();
            ConfigureBuildScenes(scenes);
            AssetDatabase.SaveAssets();
            Debug.Log("Configured ARCore Android settings, URP camera background, and gameplay build scenes.");
        }

        private static void ConfigureAndroidPlayerSettings()
        {
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(
                BuildTarget.Android,
                new[] { GraphicsDeviceType.OpenGLES3, GraphicsDeviceType.Vulkan });
            PlayerSettings.Android.forceInternetPermission = false;
        }

        private static void ConfigureAndroidPermissionsLibrary()
        {
            AndroidPermissionsLibraryGenerator.Generate(AndroidPluginsPath);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        private static void ConfigureAndroidLoader()
        {
            XRGeneralSettingsPerBuildTarget settingsStore = FindOrCreateXRSettingsStore();
            if (!settingsStore.HasSettingsForBuildTarget(BuildTargetGroup.Android))
                settingsStore.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
            if (!settingsStore.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                settingsStore.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);

            XRGeneralSettings settings = settingsStore.SettingsForBuildTarget(BuildTargetGroup.Android);
            XRManagerSettings manager = settings.Manager;
            settings.InitManagerOnStart = true;

            bool loaderAssigned = false;
            foreach (XRLoader loader in manager.activeLoaders)
            {
                if (loader != null && loader.GetType().FullName == ArCoreLoaderType)
                {
                    loaderAssigned = true;
                    break;
                }
            }

            if (!loaderAssigned &&
                !XRPackageMetadataStore.AssignLoader(manager, ArCoreLoaderType, BuildTargetGroup.Android))
            {
                throw new InvalidOperationException(
                    "Could not assign ARCoreLoader. Verify that AR Foundation and ARCore 6.3.5 are installed.");
            }

            EditorUtility.SetDirty(settings);
            EditorUtility.SetDirty(manager);
            EditorUtility.SetDirty(settingsStore);
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, settingsStore, true);
        }

        private static XRGeneralSettingsPerBuildTarget FindOrCreateXRSettingsStore()
        {
            if (EditorBuildSettings.TryGetConfigObject(
                    XRGeneralSettings.k_SettingsKey,
                    out XRGeneralSettingsPerBuildTarget configured) &&
                configured != null)
                return configured;

            string[] guids = AssetDatabase.FindAssets("t:XRGeneralSettingsPerBuildTarget");
            if (guids.Length > 0)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[0]);
                XRGeneralSettingsPerBuildTarget existing =
                    AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(path);
                if (existing != null)
                    return existing;
            }

            string directory = Path.GetDirectoryName(XRSettingsPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            var created = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(created, XRSettingsPath);
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, created, true);
            return created;
        }

        public static void EnsureARBackgroundRendererFeatures()
        {
            var pipelines = new System.Collections.Generic.HashSet<UniversalRenderPipelineAsset>();

            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset defaultPipeline)
                pipelines.Add(defaultPipeline);
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset currentPipeline)
                pipelines.Add(currentPipeline);

            for (int i = 0; i < QualitySettings.count; i++)
            {
                if (QualitySettings.GetRenderPipelineAssetAt(i) is UniversalRenderPipelineAsset qualityPipeline)
                    pipelines.Add(qualityPipeline);
            }

            if (pipelines.Count == 0)
                throw new InvalidOperationException("No Universal Render Pipeline assets are configured in Graphics or Quality settings.");

            var processedRenderers = new System.Collections.Generic.HashSet<ScriptableRendererData>();
            foreach (UniversalRenderPipelineAsset pipeline in pipelines)
            {
                ScriptableRendererData[] renderers = pipeline.rendererDataList;
                if (renderers == null || renderers.Length == 0)
                    throw new InvalidOperationException($"URP asset '{pipeline.name}' has no renderer data.");

                bool anyRenderer = false;
                for (int i = 0; i < renderers.Length; i++)
                {
                    ScriptableRendererData rendererData = renderers[i];
                    if (rendererData == null)
                        continue;

                    anyRenderer = true;
                    if (processedRenderers.Add(rendererData))
                        EnsureARBackgroundRendererFeature(rendererData);
                }

                if (!anyRenderer)
                    throw new InvalidOperationException($"URP asset '{pipeline.name}' has no assigned renderer data.");

                EditorUtility.SetDirty(pipeline);
            }
        }

        public static void EnsureARBackgroundRendererFeature(ScriptableRendererData rendererData)
        {
            if (rendererData == null)
                throw new ArgumentNullException(nameof(rendererData));

            int existingCount = 0;
            for (int i = 0; i < rendererData.rendererFeatures.Count; i++)
            {
                if (rendererData.rendererFeatures[i] is ARBackgroundRendererFeature)
                    existingCount++;
            }

            if (existingCount == 0)
            {
                var feature = ScriptableObject.CreateInstance<ARBackgroundRendererFeature>();
                feature.name = "AR Background Renderer Feature";
                feature.SetActive(true);
                feature.Create();
                if (AssetDatabase.Contains(rendererData))
                    AssetDatabase.AddObjectToAsset(feature, rendererData);
                rendererData.rendererFeatures.Add(feature);
            }

            var rendererSerialized = new SerializedObject(rendererData);
            SerializedProperty depthPriming = rendererSerialized.FindProperty("m_DepthPrimingMode");
            if (depthPriming != null)
            {
                depthPriming.enumValueIndex = 0;
                rendererSerialized.ApplyModifiedProperties();
            }

            rendererData.SetDirty();
            EditorUtility.SetDirty(rendererData);
        }

        private static EditorBuildSettingsScene[] GetGameplayScenes()
        {
            var paths = new[] { MainScenePath, GameplayScenePath };
            var scenes = new EditorBuildSettingsScene[paths.Length];
            for (int i = 0; i < paths.Length; i++)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(paths[i]) == null)
                    throw new InvalidOperationException(
                        $"Required scene '{paths[i]}' is missing. Run AirSketch/Rebuild Everything first.");
                scenes[i] = new EditorBuildSettingsScene(paths[i], true);
            }

            return scenes;
        }

        private static void ConfigureBuildScenes(EditorBuildSettingsScene[] scenes)
        {
            EditorBuildSettings.scenes = scenes;

            BuildProfile profile = BuildProfile.GetActiveBuildProfile();
            if (profile == null)
            {
                Debug.Log("No custom Build Profile is active; configured the global scene list used by platform profiles.");
                return;
            }

            profile.overrideGlobalScenes = true;
            profile.scenes = scenes;
            EditorUtility.SetDirty(profile);
        }
    }

    [InitializeOnLoad]
    internal static class PlayFromMainScene
    {
        private const string MenuPath = "AirSketch/Toggle Play From Main";
        private const string PreferenceKey = "AirSketch.PlayFromMain";
        private const string MainScenePath = "Assets/Scenes/Main.unity";

        static PlayFromMainScene()
        {
            EditorApplication.delayCall += ApplySetting;
            EditorApplication.projectChanged += ApplySetting;
        }

        [MenuItem(MenuPath, false, 500)]
        private static void Toggle()
        {
            EditorPrefs.SetBool(PreferenceKey, !IsEnabled);
            ApplySetting();
        }

        [MenuItem(MenuPath, true)]
        private static bool UpdateCheckedState()
        {
            Menu.SetChecked(MenuPath, IsEnabled);
            return true;
        }

        private static bool IsEnabled => EditorPrefs.GetBool(PreferenceKey, true);

        private static void ApplySetting()
        {
            if (!IsEnabled)
            {
                EditorSceneManager.playModeStartScene = null;
                return;
            }

            SceneAsset mainScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MainScenePath);
            if (mainScene == null)
            {
                EditorSceneManager.playModeStartScene = null;
                Debug.LogError($"[PlayFromMain] Main scene is missing at '{MainScenePath}'.");
                return;
            }

            EditorSceneManager.playModeStartScene = mainScene;
        }
    }
}
