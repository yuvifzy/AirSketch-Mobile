using System.IO;
using AirSketch.App;
using AirSketch.UI;
using AirSketch.UI.Screens;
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

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Camera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = theme.Cream;
            cam.orthographic = true;
            camGo.AddComponent<AudioListener>();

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

            var roots = new GameObject[6];
            roots[(int)ScreenId.Splash] = BuildSplash(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.Home] = BuildHome(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.LevelSelect] = BuildLevelSelect(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.Briefing] = BuildBriefing(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.Settings] = BuildSettings(canvasGo.transform, theme, manager);
            roots[(int)ScreenId.Learn] = BuildLearn(canvasGo.transform, theme, manager);

            var toast = InstantiateUi<Toast>($"{PrefabDir}/Toast.prefab", canvasGo.transform);
            manager.Configure(theme, toast, roots);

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
