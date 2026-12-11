using System.IO;
using AirSketch.View;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirSketch.Editor
{
    /// <summary>
    /// Creates one material per real-city mesh group (Buildings, Roads, Parks, Water, Ground)
    /// using AirSketch/CityVertexColor, adds the shader to Always Included Shaders,
    /// and syncs real-map JSONs into Resources/RealMaps/ for runtime loading.
    /// </summary>
    public static class CreateRealCityMaterials
    {
        public const string ShaderName = "AirSketch/CityVertexColor";
        public const string MaterialsDir = "Assets/_Game/Resources/RealCity/Materials";
        public const string RealMapsResourcesDir = "Assets/_Game/Resources/RealMaps";

        private static readonly string[] GroupNames =
        {
            "Buildings",
            "Roads",
            "Parks",
            "Water",
            "Ground"
        };

        [MenuItem("AirSketch/Create Real City Materials")]
        public static void Create()
        {
            EnsureFolder("Assets/_Game/Resources");
            EnsureFolder("Assets/_Game/Resources/RealCity");
            EnsureFolder(MaterialsDir);
            EnsureFolder(RealMapsResourcesDir);

            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError($"Shader '{ShaderName}' not found.");
                return;
            }

            EnsureShaderAlwaysIncluded(shader);

            MapTheme theme = MapTheme.LightTheme;
            for (int i = 0; i < GroupNames.Length; i++)
            {
                string matPath = $"{MaterialsDir}/{GroupNames[i]}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(shader) { name = GroupNames[i] };
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else
                {
                    mat.shader = shader;
                }

                mat.SetColor("_AmbientColor", theme.AmbientColor);
                mat.SetFloat("_LightIntensity", theme.LightIntensity);
                EditorUtility.SetDirty(mat);
            }

            SyncRealMapJsons();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"Created RealCity materials in {MaterialsDir}/ and synced {RealMapsResourcesDir}/");
        }

        private static void SyncRealMapJsons()
        {
            string[] slugs = { "electronic-city", "hsr-layout" };
            for (int i = 0; i < slugs.Length; i++)
            {
                string src = $"Assets/_Game/Levels/Real/{slugs[i]}.json";
                string dst = $"{RealMapsResourcesDir}/{slugs[i]}.json";
                if (File.Exists(src))
                    File.Copy(src, dst, overwrite: true);
            }
        }

        private static void EnsureShaderAlwaysIncluded(Shader shader)
        {
            Object graphicsSettings = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
            if (graphicsSettings == null) return;

            var so = new SerializedObject(graphicsSettings);
            SerializedProperty prop = so.FindProperty("m_AlwaysIncludedShaders");
            if (prop == null || !prop.isArray) return;

            for (int i = 0; i < prop.arraySize; i++)
            {
                if (prop.GetArrayElementAtIndex(i).objectReferenceValue == shader)
                    return;
            }

            int idx = prop.arraySize;
            prop.InsertArrayElementAtIndex(idx);
            prop.GetArrayElementAtIndex(idx).objectReferenceValue = shader;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        private static void EnsureFolder(string dir)
        {
            if (!AssetDatabase.IsValidFolder(dir))
            {
                string parent = Path.GetDirectoryName(dir)?.Replace("\\", "/");
                string leaf = Path.GetFileName(dir);
                if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(leaf))
                    AssetDatabase.CreateFolder(parent, leaf);
            }
        }
    }
}
