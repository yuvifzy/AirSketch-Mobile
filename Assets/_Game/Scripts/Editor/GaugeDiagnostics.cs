using System.IO;
using AirSketch.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AirSketch.Editor
{
    public static class GaugeDiagnostics
    {
        [MenuItem("AirSketch/Diagnose Gauge")]
        private static void DiagnoseGauge()
        {
            EfficiencyGauge[] gauges = Object.FindObjectsByType<EfficiencyGauge>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            if (gauges.Length == 0)
            {
                Debug.LogError("[EfficiencyGaugeDiagnostic] No EfficiencyGauge components found.");
                return;
            }

            for (int i = 0; i < gauges.Length; i++)
                LogEditorDiagnostics(gauges[i]);
        }

        private static void LogEditorDiagnostics(EfficiencyGauge gauge)
        {
            Image[] images = gauge.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                Image image = images[i];
                Sprite sprite = image.sprite;
                Vector3[] corners = new Vector3[4];
                image.rectTransform.GetWorldCorners(corners);
                string spriteName = sprite != null ? sprite.name : "NULL";
                string spriteRect = sprite != null ? sprite.rect.ToString("F1") : "NULL";
                string worldCorners =
                    $"{corners[0]:F2} | {corners[1]:F2} | {corners[2]:F2} | {corners[3]:F2}";

                Debug.Log(
                    $"[EfficiencyGaugeDiagnostic] Image path={GetHierarchyPath(image.transform)} " +
                    $"enabled={image.enabled} sprite={spriteName} spriteRect={spriteRect} " +
                    $"type={image.type} fillMethod={image.fillMethod} fillAmount={image.fillAmount:F3} " +
                    $"color={image.color} worldCorners=[{worldCorners}] " +
                    $"canvasRenderer.cull={image.canvasRenderer.cull} " +
                    $"lossyScale={image.transform.lossyScale} siblingIndex={image.transform.GetSiblingIndex()}",
                    image);
            }

            LogTextureDiagnostics("GaugeArc.png");
            LogTextureDiagnostics("GaugeNeedle.png");
        }

        private static string GetHierarchyPath(Transform target)
        {
            string path = target.name;
            Transform parent = target.parent;
            while (parent != null)
            {
                path = $"{parent.name}/{path}";
                parent = parent.parent;
            }

            return path;
        }

        private static void LogTextureDiagnostics(string fileName)
        {
            string assetPath = $"Assets/_Game/Resources/Visuals/{fileName}";
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogError($"[EfficiencyGaugeDiagnostic] No TextureImporter found for '{assetPath}'.");
                return;
            }

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            Debug.Log(
                $"[EfficiencyGaugeDiagnostic] Import asset={assetPath} textureType={importer.textureType} " +
                $"spriteMeshType={settings.spriteMeshType} spriteImportMode={importer.spriteImportMode} " +
                $"isReadable={importer.isReadable}");

            string absolutePath = Path.Combine(
                Application.dataPath, "_Game", "Resources", "Visuals", fileName);
            if (!File.Exists(absolutePath))
            {
                Debug.LogError($"[EfficiencyGaugeDiagnostic] Texture file is missing at '{absolutePath}'.");
                return;
            }

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(texture, File.ReadAllBytes(absolutePath), false))
                {
                    Debug.LogError($"[EfficiencyGaugeDiagnostic] Could not decode '{assetPath}'.");
                    return;
                }

                Color32[] pixels = texture.GetPixels32();
                int visiblePixels = 0;
                for (int i = 0; i < pixels.Length; i++)
                {
                    if (pixels[i].a > 127)
                        visiblePixels++;
                }

                Debug.Log(
                    $"[EfficiencyGaugeDiagnostic] Texture asset={assetPath} " +
                    $"size={texture.width}x{texture.height} alpha>0.5={visiblePixels}/{pixels.Length}");
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }
    }
}
