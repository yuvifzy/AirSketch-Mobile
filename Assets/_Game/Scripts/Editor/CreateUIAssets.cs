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
        private const string HeadingFontPath = "Assets/_Game/Fonts/LilitaOne-Regular SDF.asset";
        private const string BodyFontPath = "Assets/_Game/Fonts/Nunito-VariableFont_wght SDF.asset";

        [MenuItem("AirSketch/Create UI Theme and Prefabs")]
        public static void Create()
        {
            EnsureDir("Assets/_Game/UI");
            EnsureDir(PrefabDir);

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
    }
}
