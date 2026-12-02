using System.IO;
using AirSketch.UI;
using AirSketch.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AirSketch.Editor
{
    /// <summary>
    /// Programmatically builds Assets/Scenes/Gameplay.unity with the real
    /// neo-brutalist Gameplay HUD (EfficiencyGauge, segmented batteries, weather/wind,
    /// drone chips, delay slider, Undo/Clear/Launch/1x/2x/Skip).
    /// </summary>
    public static class CreateGameplayScene
    {
        private const string ScenePath = "Assets/Scenes/Gameplay.unity";
        [MenuItem("AirSketch/Create Gameplay Scene")]
        public static void Create()
        {
            if (CreateMainScene.AbortIfPlaying("Create Gameplay Scene"))
                return;

            CreateMainScene.ValidateRequiredAssets();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ThemeConfig theme = CreateMainScene.LoadThemeOrThrow();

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
            CreateMainScene.LoadScorerAssets(out ModelAsset scorerModel, out TextAsset scorerNormalization);
            bootstrap.ConfigureScorerAssets(scorerModel, scorerNormalization);

            // 5. Gameplay HUD Canvas
            theme = CreateMainScene.LoadThemeOrThrow();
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

            CreateMainScene.BuildGameplayHud(canvasGo.transform, theme,
                out GameplayHudView hud, out BrutalButton launchBtn, includeBackButton: false);

            var binder = canvasGo.AddComponent<GameplayHudBinder>();
            binder.Configure(bootstrap, hud, launchBtn);
        }
    }
}
