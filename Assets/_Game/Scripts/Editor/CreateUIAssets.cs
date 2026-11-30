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
        private const string SpriteDir = "Assets/_Game/UI/Sprites";
        private const string HeadingFontPath = "Assets/_Game/Fonts/LilitaOne-Regular SDF.asset";
        private const string BodyFontPath = "Assets/_Game/Fonts/Nunito-VariableFont_wght SDF.asset";

        [MenuItem("AirSketch/Create UI Theme and Prefabs")]
        public static void Create()
        {
            EnsureDir("Assets/_Game/UI");
            EnsureDir(PrefabDir);
            EnsureDir(SpriteDir);

            GenerateSprites();
            ThemeConfig theme = CreateOrUpdateTheme();
            CreatePanelPrefab(theme);
            CreateButtonPrefab(theme);
            CreateStickerPrefab(theme);
            CreateToastPrefab(theme);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Created ThemeConfig.asset, UI sprites, and prefabs in Assets/_Game/UI/");
        }

        private static void GenerateSprites()
        {
            WriteStarPng($"{SpriteDir}/StarFilled.png", filled: true);
            WriteStarPng($"{SpriteDir}/StarEmpty.png", filled: false);
            WriteGaugeArcPng($"{SpriteDir}/GaugeArc.png");
            WriteCirclePng($"{SpriteDir}/GaugeHub.png");
            WriteNeedlePng($"{SpriteDir}/GaugeNeedle.png");
            AssetDatabase.Refresh();

            ConfigureSpriteImporter($"{SpriteDir}/StarFilled.png");
            ConfigureSpriteImporter($"{SpriteDir}/StarEmpty.png");
            ConfigureSpriteImporter($"{SpriteDir}/GaugeArc.png");
            ConfigureSpriteImporter($"{SpriteDir}/GaugeHub.png");
            ConfigureSpriteImporter($"{SpriteDir}/GaugeNeedle.png", new Vector2(0.5f, 0.1f));
        }

        private static void ConfigureSpriteImporter(string path, Vector2? pivot = null)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            if (pivot.HasValue)
            {
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteAlignment = (int)SpriteAlignment.Custom;
                settings.spritePivot = pivot.Value;
                importer.SetTextureSettings(settings);
            }
            importer.SaveAndReimport();
        }

        private static void WriteStarPng(string path, bool filled)
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float cx = size * 0.5f;
            float cy = size * 0.5f;
            float rOuter = size * 0.44f;
            float rInner = size * 0.20f;

            var poly = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.PI * 0.5f + i * Mathf.PI / 5f;
                float r = (i % 2 == 0) ? rOuter : rInner;
                poly[i] = new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r);
            }

            Color ink = new Color32(0x11, 0x11, 0x11, 0xFF);
            Color fillCol = filled ? Color.white : new Color32(0xFF, 0xF6, 0xE5, 0xFF);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float sdf = SignedDistPolygon(new Vector2(x + 0.5f, y + 0.5f), poly);
                    if (sdf > 2.5f)
                        px[y * size + x] = Color.clear;
                    else if (sdf > -3.0f)
                        px[y * size + x] = ink;
                    else
                        px[y * size + x] = fillCol;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void WriteGaugeArcPng(string path)
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float cx = size * 0.5f;
            float cy = size * 0.5f;
            float rOuter = size * 0.48f;
            float rInner = size * 0.32f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - cx;
                    float dy = y + 0.5f - cy;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    px[y * size + x] = (r >= rInner && r <= rOuter) ? Color.white : Color.clear;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void WriteCirclePng(string path)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            float c = size * 0.5f;
            float r = size * 0.46f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - c;
                    float dy = y + 0.5f - c;
                    px[y * size + x] = (dx * dx + dy * dy <= r * r) ? Color.white : Color.clear;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void WriteNeedlePng(string path)
        {
            const int w = 32;
            const int h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color[w * h];
            float cx = w * 0.5f;

            for (int y = 0; y < h; y++)
            {
                float t = (float)y / (h - 1);
                float halfW = Mathf.Lerp(8f, 1.5f, t);
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Abs(x + 0.5f - cx);
                    px[y * w + x] = (dx <= halfW) ? Color.white : Color.clear;
                }
            }

            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static float SignedDistPolygon(Vector2 p, Vector2[] v)
        {
            float d = Vector2.SqrMagnitude(p - v[0]);
            bool inside = false;
            int n = v.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 e = v[j] - v[i];
                Vector2 w = p - v[i];
                float proj = Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                Vector2 b = w - e * proj;
                d = Mathf.Min(d, Vector2.Dot(b, b));

                if ((v[i].y > p.y) != (v[j].y > p.y) &&
                    p.x < (v[j].x - v[i].x) * (p.y - v[i].y) / (v[j].y - v[i].y) + v[i].x)
                {
                    inside = !inside;
                }
            }
            float dist = Mathf.Sqrt(d);
            return inside ? -dist : dist;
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

        public static EfficiencyGauge BuildEfficiencyGauge(Transform parent, ThemeConfig theme, Vector2 pos)
        {
            var go = new GameObject("EfficiencyGauge", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rootRect = go.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0.5f, 0.5f);
            rootRect.anchorMax = new Vector2(0.5f, 0.5f);
            rootRect.pivot = new Vector2(0.5f, 0.5f);
            rootRect.anchoredPosition = pos;
            rootRect.sizeDelta = new Vector2(300f, 180f);

            Sprite arcSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteDir}/GaugeArc.png");
            Sprite hubSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteDir}/GaugeHub.png");
            Sprite needleSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteDir}/GaugeNeedle.png");

            Vector2 arcSize = new Vector2(240f, 240f);
            Vector2 arcPos = new Vector2(0f, -30f);

            AddArcBand(go.transform, "BandRed", arcSprite, theme.Red, arcPos, arcSize, 0f, 0.20f);
            AddArcBand(go.transform, "BandAmber", arcSprite, theme.Amber, arcPos, arcSize, -72f, 0.125f);
            AddArcBand(go.transform, "BandGreen", arcSprite, theme.Green, arcPos, arcSize, -117f, 0.10f);
            AddArcBand(go.transform, "BandBlue", arcSprite, theme.Blue, arcPos, arcSize, -153f, 0.075f);

            var needleGo = new GameObject("Needle", typeof(RectTransform));
            needleGo.transform.SetParent(go.transform, false);
            var needleRect = needleGo.GetComponent<RectTransform>();
            needleRect.anchorMin = new Vector2(0.5f, 0.5f);
            needleRect.anchorMax = new Vector2(0.5f, 0.5f);
            needleRect.pivot = new Vector2(0.5f, 0.1f);
            needleRect.anchoredPosition = arcPos;
            needleRect.sizeDelta = new Vector2(22f, 96f);
            var needleImg = needleGo.AddComponent<Image>();
            needleImg.sprite = needleSprite;
            needleImg.color = theme.Ink;
            needleImg.raycastTarget = false;

            var hubGo = new GameObject("Hub", typeof(RectTransform));
            hubGo.transform.SetParent(go.transform, false);
            var hubRect = hubGo.GetComponent<RectTransform>();
            hubRect.anchorMin = new Vector2(0.5f, 0.5f);
            hubRect.anchorMax = new Vector2(0.5f, 0.5f);
            hubRect.anchoredPosition = arcPos;
            hubRect.sizeDelta = new Vector2(28f, 28f);
            var hubImg = hubGo.AddComponent<Image>();
            hubImg.sprite = hubSprite;
            hubImg.color = theme.Ink;
            hubImg.raycastTarget = false;

            TextMeshProUGUI valLabel = CreateLabel("EfficiencyLabel", go.transform, "0.0%", 34f, theme.HeadingFont);
            var valRect = valLabel.GetComponent<RectTransform>();
            valRect.anchorMin = new Vector2(0.5f, 0.5f);
            valRect.anchorMax = new Vector2(0.5f, 0.5f);
            valRect.anchoredPosition = new Vector2(0f, -74f);
            valRect.sizeDelta = new Vector2(220f, 44f);
            valLabel.color = theme.Ink;
            valLabel.extraPadding = true;

            var gauge = go.AddComponent<EfficiencyGauge>();
            gauge.Configure(needleRect, valLabel);
            return gauge;
        }

        private static void AddArcBand(
            Transform parent,
            string name,
            Sprite sprite,
            Color color,
            Vector2 pos,
            Vector2 size,
            float zRotDeg,
            float fillAmount)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
            rect.localRotation = Quaternion.Euler(0f, 0f, zRotDeg);

            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Radial360;
            img.fillOrigin = (int)Image.Origin360.Left;
            img.fillClockwise = true;
            img.fillAmount = fillAmount;
            img.raycastTarget = false;
        }
    }
}
