using System.IO;
using AirSketch.App;
using AirSketch.UI;
using AirSketch.UI.Screens;
using AirSketch.View;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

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
            ThemeConfig theme = AssetDatabase.LoadAssetAtPath<ThemeConfig>(ThemePath);
            if (theme == null)
            {
                CreateUIAssets.Create();
                theme = AssetDatabase.LoadAssetAtPath<ThemeConfig>(ThemePath);
            }
            CreateUIAssets.EnsureSprites();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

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

            // 1b. Gameplay World Root (CityView + Pointer + Drawer + Playback)
            var worldGo = new GameObject("GameplayWorld");
            var cityView = worldGo.AddComponent<CityView>();
            var pointer = worldGo.AddComponent<Map2DPointer>();
            pointer.Initialize(cam, worldGo.transform);
            var drawer = worldGo.AddComponent<PathDrawingController>();
            var playback = worldGo.AddComponent<SimulationPlayback>();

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

            var roots = new GameObject[9];
            roots[(int)ScreenId.Splash] = BuildSplash(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.Home] = BuildHome(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.LevelSelect] = BuildLevelSelect(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.Briefing] = BuildBriefing(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.Gameplay] = BuildGameplayHud(canvasGo.transform, theme, out GameplayHudView hud, out BrutalButton launchBtn);
            roots[(int)ScreenId.Settings] = BuildSettings(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.Learn] = BuildLearn(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.Results] = BuildResults(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.Compare] = BuildCompare(canvasGo.transform, theme, manager);

            var toast = InstantiateUi<Toast>($"{PrefabDir}/Toast.prefab", canvasGo.transform);
            manager.Configure(theme, toast, roots);

            var session = canvasGo.AddComponent<GameplaySessionController>();
            session.Configure(manager, worldGo, cityView, camFitter, pointer, drawer, playback, hud, launchBtn);

            string dir = Path.GetDirectoryName(ScenePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"Created Main scene at {ScenePath}");
        }

        private static GameObject BuildSplash(Transform parent, ThemeConfig theme, ScreenManager manager)
        {
            GameObject root = CreateScreenRoot("SplashScreen", parent, theme.Cream);
            var splash = root.AddComponent<SplashScreen>();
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
            levelCount = 10;
#endif
            var nodes = new LevelSelectScreen.LevelNodeWidgets[levelCount];
            for (int i = 0; i < levelCount; i++)
            {
                int id = i + 1;
                float y = 600f - i * 130f;
                float x = (i % 2 == 0) ? -90f : 90f; // route-map zig-zag
                BrutalButton btn = CreateButton(root.transform, theme, $"Level {id}", theme.Blue, theme.Cream,
                    new Vector2(x, y), new Vector2(640f, 76f));
                TMP_Text meta = CreateText($"Meta_{id}", root.transform, "", 24f, theme.BodyFont, theme.Ink,
                    new Vector2(x, y - 52f), new Vector2(640f, 34f));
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

        private static GameObject BuildBriefing(Transform parent, ThemeConfig theme, ScreenManager manager)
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

            screen.Configure(manager, title, rawImg, weather, battery, mode2D, modeAr, arNote, start, back);
            return root;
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

            TMP_Text hapticsVal = CreateText("HapticsValue", root.transform, "Haptics Intensity: 100%", 28f, theme.BodyFont, theme.Ink,
                new Vector2(0f, 130f), new Vector2(720f, 44f));
            Slider slider = CreateSlider(root.transform, theme, new Vector2(0f, 65f), new Vector2(680f, 44f));

            BrutalButton sound = CreateButton(root.transform, theme, "SOUND: ON", theme.Blue, theme.Cream,
                new Vector2(0f, -80f), new Vector2(720f, 96f));
            BrutalButton reset = CreateButton(root.transform, theme, "RESET PROGRESS", theme.Red, theme.Cream,
                new Vector2(0f, -260f), new Vector2(720f, 96f));

            screen.Configure(manager, defaultMode, haptics, slider, hapticsVal, sound, reset, back);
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

            TMP_Text eff = CreateText("Efficiency", root.transform, "0.0%", 110f, theme.HeadingFont, theme.Ink,
                new Vector2(0f, 680f), new Vector2(600f, 140f));

            var newBest = InstantiateUi<Sticker>($"{PrefabDir}/Sticker.prefab", root.transform);
            SetRect(newBest.GetComponent<RectTransform>(), new Vector2(240f, 770f), new Vector2(220f, 56f));
            newBest.SetText("NEW BEST!", 3.0f);
            newBest.ApplyTheme(theme, theme.Green);

            var starFilled = AssetDatabase.LoadAssetAtPath<Sprite>(CreateUIAssets.StarFilledPath);
            var starEmpty = AssetDatabase.LoadAssetAtPath<Sprite>(CreateUIAssets.StarEmptyPath);
            var starImgs = new Image[3];
            var starRects = new RectTransform[3];
            for (int i = 0; i < 3; i++)
            {
                var sGo = new GameObject($"Star_{i}", typeof(RectTransform));
                sGo.transform.SetParent(root.transform, false);
                starRects[i] = sGo.GetComponent<RectTransform>();
                SetRect(starRects[i], new Vector2(-130f + i * 130f, 520f), new Vector2(90f, 90f));
                starImgs[i] = sGo.AddComponent<Image>();
                starImgs[i].sprite = starEmpty;
                starImgs[i].preserveAspect = true;
                starImgs[i].color = theme.Ink;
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
                    new Vector2(-60f, y + 34f), new Vector2(560f, 32f));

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
                new Vector2(-170f, -420f), new Vector2(300f, 96f));
            BrutalButton home = CreateButton(root.transform, theme, "HOME", theme.Cream, theme.Ink,
                new Vector2(170f, -420f), new Vector2(300f, 96f));
            BrutalButton retry = CreateButton(root.transform, theme, "RETRY", theme.Amber, theme.Ink,
                new Vector2(-210f, -560f), new Vector2(340f, 100f));
            BrutalButton next = CreateButton(root.transform, theme, "NEXT", theme.Green, theme.Ink,
                new Vector2(210f, -560f), new Vector2(340f, 100f));

            screen.Configure(manager, eff, newBest, starImgs, starRects, starFilled, starEmpty, bars, hint, retry, next, compare, home);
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

        private static GameObject BuildGameplayHud(
            Transform parent,
            ThemeConfig theme,
            out GameplayHudView hud,
            out BrutalButton launchBtn)
        {
            var root = new GameObject("GameplayScreen", typeof(RectTransform));
            root.transform.SetParent(parent, false);
            var rootRect = root.GetComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;

            hud = root.AddComponent<GameplayHudView>();

            // Top bar anchored to top edge so it stays visible in any aspect ratio
            var topBar = new GameObject("TopBar", typeof(RectTransform));
            topBar.transform.SetParent(root.transform, false);
            var topRect = topBar.GetComponent<RectTransform>();
            topRect.anchorMin = new Vector2(0f, 1f);
            topRect.anchorMax = new Vector2(1f, 1f);
            topRect.pivot = new Vector2(0.5f, 1f);
            topRect.anchoredPosition = new Vector2(0f, -12f);
            topRect.sizeDelta = new Vector2(0f, 200f);

            BrutalButton backBtn = CreateButton(topBar.transform, theme, "BACK", theme.Cream, theme.Ink,
                new Vector2(-400f, -44f), new Vector2(160f, 68f));

            // Efficiency Gauge (semicircle arc with 4 radial-filled bands + needle)
            var arcSprite = AssetDatabase.LoadAssetAtPath<Sprite>(CreateUIAssets.SemiCircleArcPath);
            var gaugeGo = new GameObject("EfficiencyGauge", typeof(RectTransform));
            gaugeGo.transform.SetParent(topBar.transform, false);
            SetRect(gaugeGo.GetComponent<RectTransform>(), new Vector2(-120f, -92f), new Vector2(260f, 170f));

            var arcCenter = new Vector2(0f, -24f);
            var arcSize = new Vector2(220f, 220f);
            AddArcBand(gaugeGo.transform, "BandBlue", arcSprite, theme.Blue, 0.50f, arcCenter, arcSize);
            AddArcBand(gaugeGo.transform, "BandGreen", arcSprite, theme.Green, 0.425f, arcCenter, arcSize);
            AddArcBand(gaugeGo.transform, "BandAmber", arcSprite, theme.Amber, 0.325f, arcCenter, arcSize);
            AddArcBand(gaugeGo.transform, "BandRed", arcSprite, theme.Red, 0.20f, arcCenter, arcSize);

            var needleGo = new GameObject("Needle", typeof(RectTransform));
            needleGo.transform.SetParent(gaugeGo.transform, false);
            var needleRect = needleGo.GetComponent<RectTransform>();
            needleRect.anchorMin = new Vector2(0.5f, 0.5f);
            needleRect.anchorMax = new Vector2(0.5f, 0.5f);
            needleRect.pivot = new Vector2(0.5f, 0f);
            needleRect.anchoredPosition = arcCenter;
            needleRect.sizeDelta = new Vector2(8f, 86f);
            needleGo.AddComponent<Image>().color = theme.Ink;

            var hubGo = new GameObject("Hub", typeof(RectTransform));
            hubGo.transform.SetParent(gaugeGo.transform, false);
            SetRect(hubGo.GetComponent<RectTransform>(), arcCenter, new Vector2(18f, 18f));
            hubGo.AddComponent<Image>().color = theme.Ink;

            TMP_Text effVal = CreateText("EfficiencyLabel", gaugeGo.transform, "0.0%", 34f, theme.HeadingFont, theme.Ink,
                new Vector2(0f, -62f), new Vector2(200f, 44f));
            var gauge = gaugeGo.AddComponent<EfficiencyGauge>();
            gauge.Configure(needleRect, effVal);

            // Weather & Wind
            var weatherSticker = InstantiateUi<Sticker>($"{PrefabDir}/Sticker.prefab", topBar.transform);
            SetRect(weatherSticker.GetComponent<RectTransform>(), new Vector2(230f, -44f), new Vector2(260f, 56f));
            weatherSticker.SetText("CLEAR", -2.5f);
            weatherSticker.ApplyTheme(theme, theme.Amber);

            var windGo = new GameObject("WindArrow", typeof(RectTransform));
            windGo.transform.SetParent(topBar.transform, false);
            var windRect = windGo.GetComponent<RectTransform>();
            SetRect(windRect, new Vector2(410f, -44f), new Vector2(60f, 22f));
            windGo.AddComponent<Image>().color = theme.Ink;

            // Battery bars
            Color[] droneCols = { theme.Blue, theme.Green, theme.Amber };
            var batteryRoots = new GameObject[3];
            var batteryFills = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                var bgGo = new GameObject($"BatteryBar_{i}", typeof(RectTransform));
                bgGo.transform.SetParent(topBar.transform, false);
                SetRect(bgGo.GetComponent<RectTransform>(), new Vector2(250f, -104f - i * 28f), new Vector2(300f, 18f));
                bgGo.AddComponent<Image>().color = theme.Ink;

                var fillGo = new GameObject("Fill", typeof(RectTransform));
                fillGo.transform.SetParent(bgGo.transform, false);
                var fillRect = fillGo.GetComponent<RectTransform>();
                fillRect.anchorMin = Vector2.zero;
                fillRect.anchorMax = Vector2.one;
                fillRect.offsetMin = new Vector2(3f, 3f);
                fillRect.offsetMax = new Vector2(-3f, -3f);
                var fillImg = fillGo.AddComponent<Image>();
                fillImg.color = droneCols[i];
                fillImg.type = Image.Type.Filled;
                fillImg.fillMethod = Image.FillMethod.Horizontal;
                fillImg.fillAmount = 1f;

                batteryRoots[i] = bgGo;
                batteryFills[i] = fillImg;
            }

            // Bottom bar anchored to bottom edge so it stays visible in any aspect ratio
            var bottomBar = new GameObject("BottomBar", typeof(RectTransform));
            bottomBar.transform.SetParent(root.transform, false);
            var botRect = bottomBar.GetComponent<RectTransform>();
            botRect.anchorMin = new Vector2(0f, 0f);
            botRect.anchorMax = new Vector2(1f, 0f);
            botRect.pivot = new Vector2(0.5f, 0f);
            botRect.anchoredPosition = new Vector2(0f, 16f);
            botRect.sizeDelta = new Vector2(0f, 270f);

            // Drone chips + Delay slider + Action buttons
            var chips = new BrutalButton[3];
            for (int i = 0; i < 3; i++)
            {
                chips[i] = CreateButton(bottomBar.transform, theme, $"D{i + 1}", droneCols[i], theme.Cream,
                    new Vector2(-280f + i * 160f, 224f), new Vector2(140f, 64f));
            }

            var delayPanel = new GameObject("DelayPanel", typeof(RectTransform));
            delayPanel.transform.SetParent(bottomBar.transform, false);
            SetRect(delayPanel.GetComponent<RectTransform>(), new Vector2(220f, 224f), new Vector2(380f, 76f));
            TMP_Text delayLabel = CreateText("DelayLabel", delayPanel.transform, "Delay D1: 0.0s", 24f, theme.BodyFont, theme.Ink,
                new Vector2(0f, 20f), new Vector2(360f, 30f));
            Slider delaySlider = CreateSlider(delayPanel.transform, theme, new Vector2(0f, -14f), new Vector2(340f, 28f));
            delaySlider.maxValue = 5f;
            delaySlider.value = 0f;

            BrutalButton undoBtn = CreateButton(bottomBar.transform, theme, "UNDO", theme.Cream, theme.Ink,
                new Vector2(-320f, 126f), new Vector2(220f, 88f));
            BrutalButton clearBtn = CreateButton(bottomBar.transform, theme, "CLEAR", theme.Amber, theme.Ink,
                new Vector2(-70f, 126f), new Vector2(220f, 88f));
            launchBtn = CreateButton(bottomBar.transform, theme, "LAUNCH", theme.Green, theme.Ink,
                new Vector2(240f, 126f), new Vector2(340f, 94f));

            BrutalButton s1x = CreateButton(bottomBar.transform, theme, "1X", theme.Blue, theme.Cream,
                new Vector2(-260f, 40f), new Vector2(180f, 68f));
            BrutalButton s2x = CreateButton(bottomBar.transform, theme, "2X", theme.Blue, theme.Cream,
                new Vector2(-40f, 40f), new Vector2(180f, 68f));
            BrutalButton skipBtn = CreateButton(bottomBar.transform, theme, "SKIP", theme.Amber, theme.Ink,
                new Vector2(220f, 40f), new Vector2(240f, 68f));

            hud.Configure(theme, gauge, weatherSticker, windRect,
                batteryFills, batteryRoots, chips, delayPanel, delaySlider, delayLabel,
                backBtn, undoBtn, clearBtn, launchBtn, s1x, s2x, skipBtn);

            return root;
        }

        private static void AddArcBand(
            Transform parent, string name, Sprite arcSprite, Color col, float fillAmount, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            SetRect(go.GetComponent<RectTransform>(), pos, size);
            var img = go.AddComponent<Image>();
            img.sprite = arcSprite;
            img.color = col;
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Radial360;
            img.fillOrigin = (int)Image.Origin360.Left;
            img.fillClockwise = true;
            img.fillAmount = fillAmount;
            img.raycastTarget = false;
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
            tmp.extraPadding = true;
            tmp.raycastTarget = false;
            if (font != null) tmp.font = font;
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
            slider.value = 1f;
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
}
