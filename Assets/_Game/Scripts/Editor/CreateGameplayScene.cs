using System.IO;
using AirSketch.UI;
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
    /// Programmatically builds Assets/Scenes/Gameplay.unity with the real
    /// neo-brutalist Gameplay HUD (EfficiencyGauge, battery bars, weather/wind,
    /// drone chips, delay slider, Undo/Clear/Launch/1x/2x/Skip).
    /// </summary>
    public static class CreateGameplayScene
    {
        private const string ScenePath = "Assets/Scenes/Gameplay.unity";
        private const string ThemePath = "Assets/_Game/UI/ThemeConfig.asset";
        private const string PrefabDir = "Assets/_Game/UI/Prefabs";

        private static readonly Color[] DroneChipColors =
        {
            new Color32(59, 108, 255, 255),
            new Color32(46, 212, 122, 255),
            new Color32(255, 176, 32, 255),
        };

        [MenuItem("AirSketch/Create Gameplay Scene")]
        public static void Create()
        {
            ThemeConfig theme = AssetDatabase.LoadAssetAtPath<ThemeConfig>(ThemePath);
            if (theme == null)
            {
                CreateUIAssets.Create();
                theme = AssetDatabase.LoadAssetAtPath<ThemeConfig>(ThemePath);
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Top-down orthographic camera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = theme.Cream;
            cam.orthographic = true;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<TopDownCameraFitter>();

            // 2. Directional light
            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.0f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            // 3. EventSystem
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();

            // 4. GameRoot
            var rootGo = new GameObject("GameRoot");
            rootGo.AddComponent<CityView>();
            var pointer = rootGo.AddComponent<Map2DPointer>();
            pointer.Initialize(cam, rootGo.transform);
            rootGo.AddComponent<PathDrawingController>();
            rootGo.AddComponent<SimulationPlayback>();
            var bootstrap = rootGo.AddComponent<GameplayBootstrap>();

            // 5. Gameplay HUD Canvas
            BuildHudCanvas(theme, bootstrap);

            string dir = Path.GetDirectoryName(ScenePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"Created Gameplay scene at {ScenePath}");
        }

        private static void BuildHudCanvas(ThemeConfig theme, GameplayBootstrap bootstrap)
        {
            var canvasGo = new GameObject("HudCanvas", typeof(RectTransform));
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var hud = canvasGo.AddComponent<GameplayHudView>();

            // Top bar: EfficiencyGauge + Weather Sticker + Wind Arrow
            EfficiencyGauge gauge = BuildEfficiencyGauge(canvasGo.transform, theme, new Vector2(-260f, 790f));

            var weatherSticker = InstantiateUi<Sticker>($"{PrefabDir}/Sticker.prefab", canvasGo.transform);
            SetRect(weatherSticker.GetComponent<RectTransform>(), new Vector2(240f, 820f), new Vector2(280f, 60f));
            weatherSticker.SetText("CLEAR", -2.5f);
            weatherSticker.ApplyTheme(theme, theme.Amber);

            var windGo = new GameObject("WindArrow", typeof(RectTransform));
            windGo.transform.SetParent(canvasGo.transform, false);
            var windRect = windGo.GetComponent<RectTransform>();
            SetRect(windRect, new Vector2(430f, 820f), new Vector2(64f, 24f));
            var windImg = windGo.AddComponent<Image>();
            windImg.color = theme.Ink;

            // Battery bars (up to 3 drones)
            var batteryRoots = new GameObject[3];
            var batteryFills = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                var bgGo = new GameObject($"BatteryBar_{i}", typeof(RectTransform));
                bgGo.transform.SetParent(canvasGo.transform, false);
                SetRect(bgGo.GetComponent<RectTransform>(), new Vector2(260f, 735f - i * 32f), new Vector2(320f, 20f));
                var bgImg = bgGo.AddComponent<Image>();
                bgImg.color = theme.Ink;

                var fillGo = new GameObject("Fill", typeof(RectTransform));
                fillGo.transform.SetParent(bgGo.transform, false);
                var fillRect = fillGo.GetComponent<RectTransform>();
                fillRect.anchorMin = Vector2.zero;
                fillRect.anchorMax = Vector2.one;
                fillRect.offsetMin = new Vector2(3f, 3f);
                fillRect.offsetMax = new Vector2(-3f, -3f);
                var fillImg = fillGo.AddComponent<Image>();
                fillImg.color = DroneChipColors[i];
                fillImg.type = Image.Type.Filled;
                fillImg.fillMethod = Image.FillMethod.Horizontal;
                fillImg.fillAmount = 1f;

                batteryRoots[i] = bgGo;
                batteryFills[i] = fillImg;
            }

            // Bottom bar: Drone chips + Delay slider + Undo/Clear/Launch + 1x/2x/Skip
            var chips = new BrutalButton[3];
            for (int i = 0; i < 3; i++)
            {
                chips[i] = CreateButton(canvasGo.transform, theme, $"D{i + 1}", DroneChipColors[i], theme.Cream,
                    new Vector2(-280f + i * 160f, -640f), new Vector2(140f, 68f));
            }

            var delayPanel = new GameObject("DelayPanel", typeof(RectTransform));
            delayPanel.transform.SetParent(canvasGo.transform, false);
            SetRect(delayPanel.GetComponent<RectTransform>(), new Vector2(220f, -640f), new Vector2(380f, 80f));
            TMP_Text delayLabel = CreateText("DelayLabel", delayPanel.transform, "Delay D1: 0.0s", 24f, theme.BodyFont, theme.Ink,
                new Vector2(0f, 22f), new Vector2(360f, 32f));
            Slider delaySlider = CreateDelaySlider(delayPanel.transform, theme, new Vector2(0f, -16f), new Vector2(340f, 30f));

            BrutalButton undoBtn = CreateButton(canvasGo.transform, theme, "UNDO", theme.Cream, theme.Ink,
                new Vector2(-320f, -800f), new Vector2(220f, 92f));
            BrutalButton clearBtn = CreateButton(canvasGo.transform, theme, "CLEAR", theme.Amber, theme.Ink,
                new Vector2(-70f, -800f), new Vector2(220f, 92f));
            BrutalButton launchBtn = CreateButton(canvasGo.transform, theme, "LAUNCH", theme.Green, theme.Ink,
                new Vector2(240f, -800f), new Vector2(340f, 100f));

            BrutalButton s1x = CreateButton(canvasGo.transform, theme, "1X", theme.Blue, theme.Cream,
                new Vector2(-260f, -920f), new Vector2(180f, 74f));
            BrutalButton s2x = CreateButton(canvasGo.transform, theme, "2X", theme.Blue, theme.Cream,
                new Vector2(-40f, -920f), new Vector2(180f, 74f));
            BrutalButton skipBtn = CreateButton(canvasGo.transform, theme, "SKIP", theme.Amber, theme.Ink,
                new Vector2(220f, -920f), new Vector2(240f, 74f));

            hud.Configure(theme, gauge, weatherSticker, windRect,
                batteryFills, batteryRoots, chips, delayPanel, delaySlider, delayLabel,
                null, undoBtn, clearBtn, launchBtn, s1x, s2x, skipBtn);

            var binder = canvasGo.AddComponent<GameplayHudBinder>();
            binder.Configure(bootstrap, hud, launchBtn);
        }

        private static EfficiencyGauge BuildEfficiencyGauge(Transform parent, ThemeConfig theme, Vector2 pos)
        {
            CreateUIAssets.EnsureSprites();
            var arcSprite = AssetDatabase.LoadAssetAtPath<Sprite>(CreateUIAssets.SemiCircleArcPath);

            var go = new GameObject("EfficiencyGauge", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            SetRect(go.GetComponent<RectTransform>(), pos, new Vector2(300f, 190f));

            // 4 radial-filled semicircle bands (Red <40, Amber 40-65, Green 65-85, Blue 85-100)
            var arcCenter = new Vector2(0f, -24f);
            var arcSize = new Vector2(240f, 240f);
            AddArcBand(go.transform, "BandBlue", arcSprite, theme.Blue, 0.50f, arcCenter, arcSize);
            AddArcBand(go.transform, "BandGreen", arcSprite, theme.Green, 0.425f, arcCenter, arcSize);
            AddArcBand(go.transform, "BandAmber", arcSprite, theme.Amber, 0.325f, arcCenter, arcSize);
            AddArcBand(go.transform, "BandRed", arcSprite, theme.Red, 0.20f, arcCenter, arcSize);

            var needleGo = new GameObject("Needle", typeof(RectTransform));
            needleGo.transform.SetParent(go.transform, false);
            var needleRect = needleGo.GetComponent<RectTransform>();
            needleRect.anchorMin = new Vector2(0.5f, 0.5f);
            needleRect.anchorMax = new Vector2(0.5f, 0.5f);
            needleRect.pivot = new Vector2(0.5f, 0f);
            needleRect.anchoredPosition = arcCenter;
            needleRect.sizeDelta = new Vector2(8f, 92f);
            var needleImg = needleGo.AddComponent<Image>();
            needleImg.color = theme.Ink;

            var hubGo = new GameObject("Hub", typeof(RectTransform));
            hubGo.transform.SetParent(go.transform, false);
            SetRect(hubGo.GetComponent<RectTransform>(), arcCenter, new Vector2(18f, 18f));
            hubGo.AddComponent<Image>().color = theme.Ink;

            TMP_Text valLabel = CreateText("EfficiencyLabel", go.transform, "0.0%", 36f, theme.HeadingFont, theme.Ink,
                new Vector2(0f, -68f), new Vector2(220f, 48f));

            var gauge = go.AddComponent<EfficiencyGauge>();
            gauge.Configure(needleRect, valLabel);
            return gauge;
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

        private static Slider CreateDelaySlider(Transform parent, ThemeConfig theme, Vector2 pos, Vector2 size)
        {
            var go = new GameObject("DelaySlider", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            SetRect(go.GetComponent<RectTransform>(), pos, size);
            go.AddComponent<Image>().color = theme.Ink;

            var handleGo = new GameObject("Handle", typeof(RectTransform));
            handleGo.transform.SetParent(go.transform, false);
            SetRect(handleGo.GetComponent<RectTransform>(), Vector2.zero, new Vector2(32f, 32f));
            var handleImg = handleGo.AddComponent<Image>();
            handleImg.color = theme.Amber;

            var slider = go.AddComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 5f;
            slider.value = 0f;
            slider.handleRect = handleGo.GetComponent<RectTransform>();
            slider.targetGraphic = handleImg;
            return slider;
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
