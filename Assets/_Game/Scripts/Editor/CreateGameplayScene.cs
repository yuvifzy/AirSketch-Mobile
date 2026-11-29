using System.IO;
using AirSketch.View;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AirSketch.Editor
{
    /// <summary>
    /// Programmatically builds the Gameplay scene and saves it to Assets/Scenes/Gameplay.unity.
    /// </summary>
    public static class CreateGameplayScene
    {
        private const string ScenePath = "Assets/Scenes/Gameplay.unity";

        [MenuItem("AirSketch/Create Gameplay Scene")]
        public static void Create()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Top-down orthographic camera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(255, 246, 229, 255); // #FFF6E5 warm cream
            cam.orthographic = true;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<TopDownCameraFitter>();

            // 2. Directional light
            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.0f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            // 3. GameRoot with CityView, Map2DPointer, PathDrawingController, SimulationPlayback, and GameplayBootstrap
            var rootGo = new GameObject("GameRoot");
            rootGo.AddComponent<CityView>();
            var pointer = rootGo.AddComponent<Map2DPointer>();
            pointer.Initialize(cam, rootGo.transform);
            rootGo.AddComponent<PathDrawingController>();
            rootGo.AddComponent<SimulationPlayback>();
            rootGo.AddComponent<GameplayBootstrap>();

            string dir = Path.GetDirectoryName(ScenePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.Refresh();
            Debug.Log($"Created Gameplay scene at {ScenePath}");
        }
    }
}
