using System.IO;
using AirSketch.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AirSketch.Editor
{
    /// <summary>
    /// Creates ThemeConfig.asset and neo-brutalist UI prefabs (BrutalButton, Sticker,
    /// BrutalPanel, Toast) under Assets/_Game/UI/.
    /// </summary>
    public static class CreateUIAssets
    {
        private const string ThemePath = "Assets/_Game/UI/ThemeConfig.asset";
        private const string PrefabDir = "Assets/_Game/UI/Prefabs";
        public const string SpriteDir = "Assets/_Game/UI/Sprites";
        public const string StarFilledPath = SpriteDir + "/StarFilled.png";
        public const string StarEmptyPath = SpriteDir + "/StarEmpty.png";
        public const string SemiCircleArcPath = SpriteDir + "/SemiCircleArc.png";
        private const string HeadingFontPath = "Assets/_Game/Fonts/LilitaOne-Regular SDF.asset";
        private const string BodyFontPath = "Assets/_Game/Fonts/Nunito-VariableFont_wght SDF.asset";

        [MenuItem("AirSketch/Create UI Theme and Prefabs")]
        public static void Create()
        {
            EnsureDir("Assets/_Game/UI");
            EnsureDir(PrefabDir);
            EnsureDir(SpriteDir);

            EnsureSprites();
            ThemeConfig theme = CreateOrUpdateTheme();
            CreatePanelPrefab(theme);
            CreateButtonPrefab(theme);
            CreateStickerPrefab(theme);
            CreateToastPrefab(theme);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Created ThemeConfig.asset and UI prefabs in Assets/_Game/UI/Prefabs/");
        }

        private static ThemeConfig CreateOrUpdateTheme()
        {
            var theme = AssetDatabase.LoadAssetAtPath<ThemeConfig>(ThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<ThemeConfig>();
                AssetDatabase.CreateAsset(theme, ThemePath);
            }

            theme.HeadingFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(HeadingFontPath);
            theme.BodyFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontPath);
            EditorUtility.SetDirty(theme);
            return theme;
        }

        private static void CreatePanelPrefab(ThemeConfig theme)
        {
            var root = CreateRect("BrutalPanel", new Vector2(360f, 220f));
            BuildLayeredBox(root, out RectTransform shadowRect, out Image shadowImg,
                out Image borderImg, out RectTransform faceRect, out Image faceImg, false);

            var panel = root.AddComponent<BrutalPanel>();
            panel.Configure(theme, shadowRect, shadowImg, borderImg, faceRect, faceImg);
            SavePrefab(root, $"{PrefabDir}/BrutalPanel.prefab");
        }

        private static void CreateButtonPrefab(ThemeConfig theme)
        {
            var root = CreateRect("BrutalButton", new Vector2(280f, 76f));
            var hitImg = root.AddComponent<Image>();
            hitImg.color = new Color(0f, 0f, 0f, 0f);
            hitImg.raycastTarget = true;

            var shadowGo = CreateChildRect("Shadow", root.transform);
            Stretch(shadowGo.GetComponent<RectTransform>());
            var shadowImg = shadowGo.AddComponent<Image>();
            shadowImg.raycastTarget = false;

            var bodyGo = CreateChildRect("Body", root.transform);
            var bodyRect = bodyGo.GetComponent<RectTransform>();
            Stretch(bodyRect);

            var borderImg = bodyGo.AddComponent<Image>();
            borderImg.raycastTarget = false;

            var faceGo = CreateChildRect("Face", bodyGo.transform);
            var faceRect = faceGo.GetComponent<RectTransform>();
            Stretch(faceRect);
            var faceImg = faceGo.AddComponent<Image>();
            faceImg.raycastTarget = false;

            var label = CreateLabel("Label", faceGo.transform, "BUTTON", 30f, theme.HeadingFont);
            var btn = root.AddComponent<BrutalButton>();
            btn.Configure(theme, bodyRect, shadowGo.GetComponent<RectTransform>(),
                shadowImg, borderImg, faceRect, faceImg, label);

            SavePrefab(root, $"{PrefabDir}/BrutalButton.prefab");
        }

        private static void CreateStickerPrefab(ThemeConfig theme)
        {
            var root = CreateRect("Sticker", new Vector2(180f, 48f));
            BuildLayeredBox(root, out RectTransform shadowRect, out Image shadowImg,
                out Image borderImg, out RectTransform faceRect, out Image faceImg, false);

            var label = CreateLabel("Label", faceRect, "LEVEL 1", 22f, theme.HeadingFont);
            var sticker = root.AddComponent<Sticker>();
            sticker.Configure(theme, shadowRect, shadowImg, borderImg, faceRect, faceImg, label, -2.5f);

            SavePrefab(root, $"{PrefabDir}/Sticker.prefab");
        }

        private static void CreateToastPrefab(ThemeConfig theme)
        {
            var root = CreateRect("Toast", new Vector2(420f, 72f));
            var rootRect = root.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0.5f, 1f);
            rootRect.anchorMax = new Vector2(0.5f, 1f);
            rootRect.pivot = new Vector2(0.5f, 1f);

            BuildLayeredBox(root, out RectTransform shadowRect, out Image shadowImg,
                out Image borderImg, out RectTransform faceRect, out Image faceImg, false);

            var panel = root.AddComponent<BrutalPanel>();
            panel.Configure(theme, shadowRect, shadowImg, borderImg, faceRect, faceImg);

            var label = CreateLabel("Label", faceRect, "Toast Message", 22f, theme.BodyFont);
            var toast = root.AddComponent<Toast>();
            toast.Configure(theme, panel, label, rootRect);

            SavePrefab(root, $"{PrefabDir}/Toast.prefab");
        }

        private static void BuildLayeredBox(
            GameObject root,
            out RectTransform shadowRect,
            out Image shadowImg,
            out Image borderImg,
            out RectTransform faceRect,
            out Image faceImg,
            bool raycast)
        {
            var shadowGo = CreateChildRect("Shadow", root.transform);
            shadowRect = shadowGo.GetComponent<RectTransform>();
            Stretch(shadowRect);
            shadowImg = shadowGo.AddComponent<Image>();
            shadowImg.raycastTarget = false;

            var borderGo = CreateChildRect("Border", root.transform);
            Stretch(borderGo.GetComponent<RectTransform>());
            borderImg = borderGo.AddComponent<Image>();
            borderImg.raycastTarget = raycast;

            var faceGo = CreateChildRect("Face", borderGo.transform);
            faceRect = faceGo.GetComponent<RectTransform>();
            Stretch(faceRect);
            faceImg = faceGo.AddComponent<Image>();
            faceImg.raycastTarget = false;
        }

        private static TextMeshProUGUI CreateLabel(
            string name, Transform parent, string text, float fontSize, TMP_FontAsset font)
        {
            var go = CreateChildRect(name, parent);
            var rect = go.GetComponent<RectTransform>();
            Stretch(rect);
            rect.offsetMin = new Vector2(12f, 6f);
            rect.offsetMax = new Vector2(-12f, -6f);

            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            tmp.extraPadding = true;
            if (font != null) tmp.font = font;
            return tmp;
        }

        private static GameObject CreateRect(string name, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.GetComponent<RectTransform>().sizeDelta = size;
            return go;
        }

        private static GameObject CreateChildRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void SavePrefab(GameObject root, string path)
        {
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
        }

        private static void EnsureDir(string dir)
        {
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);
        }

        public static void EnsureSprites()
        {
            EnsureDir(SpriteDir);
            WriteStarPng(StarFilledPath, filled: true);
            WriteStarPng(StarEmptyPath, filled: false);
            WriteSemiCircleArcPng(SemiCircleArcPath);
            AssetDatabase.Refresh();
            ConfigureSpriteImporter(StarFilledPath);
            ConfigureSpriteImporter(StarEmptyPath);
            ConfigureSpriteImporter(SemiCircleArcPath);
        }

        private static void ConfigureSpriteImporter(string path)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;
            if (importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
        }

        private static void WriteStarPng(string path, bool filled)
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            float cx = size * 0.5f;
            float cy = size * 0.5f;
            float outerR = size * 0.44f;
            float innerR = size * 0.20f;

            // Build 10-vertex star polygon (outer/inner alternating)
            var poly = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float angle = Mathf.PI * 0.5f + i * Mathf.PI / 5f;
                float r = (i % 2 == 0) ? outerR : innerR;
                poly[i] = new Vector2(cx + Mathf.Cos(angle) * r, cy + Mathf.Sin(angle) * r);
            }

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    bool inside = PointInPolygon(p, poly);
                    if (!inside)
                    {
                        px[y * size + x] = new Color32(0, 0, 0, 0);
                    }
                    else if (filled)
                    {
                        px[y * size + x] = new Color32(255, 255, 255, 255);
                    }
                    else
                    {
                        float edgeDist = MinDistToPolygonEdges(p, poly);
                        px[y * size + x] = edgeDist <= 6.5f
                            ? new Color32(255, 255, 255, 255)
                            : new Color32(0, 0, 0, 0);
                    }
                }
            }

            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void WriteSemiCircleArcPng(string path)
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            float cx = size * 0.5f;
            float cy = size * 0.5f;
            float outerR = size * 0.46f;
            float innerR = size * 0.28f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - cx;
                    float dy = (y + 0.5f) - cy;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    // Top semicircle (dy >= 0) ring between innerR and outerR
                    bool onArc = dy >= 0f && r >= innerR && r <= outerR;
                    px[y * size + x] = onArc
                        ? new Color32(255, 255, 255, 255)
                        : new Color32(0, 0, 0, 0);
                }
            }

            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static bool PointInPolygon(Vector2 p, Vector2[] poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if (((poly[i].y > p.y) != (poly[j].y > p.y)) &&
                    (p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x))
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        private static float MinDistToPolygonEdges(Vector2 p, Vector2[] poly)
        {
            float best = float.MaxValue;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                Vector2 a = poly[j];
                Vector2 b = poly[i];
                Vector2 ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                float d = Vector2.Distance(p, a + ab * t);
                if (d < best) best = d;
            }
            return best;
        }
    }
}
