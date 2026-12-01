using TMPro;
using UnityEngine;
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine.UI;
#endif

namespace AirSketch.UI
{
    /// <summary>
    /// Semicircle efficiency gauge (bands: Red &lt;40, Amber 40-65, Green 65-85, Blue 85-100)
    /// with an <see cref="AnimationCurve"/> needle tween (small overshoot via EaseOutBack)
    /// and animated percentage count-up. Zero per-frame allocations.
    /// </summary>
    public sealed class EfficiencyGauge : MonoBehaviour
    {
        [SerializeField] private RectTransform _needleRect;
        [SerializeField] private TMP_Text _valueLabel;
        [SerializeField] private float _tweenDuration = 0.28f;

        private TweenTimer _needleTween;
        private TweenTimer _valueTween;
        private float _startAngle = 90f;
        private float _targetAngle = 90f;
        private float _currentAngle = 90f;
        private float _startEfficiency;
        private float _targetEfficiency;
        private float _displayedEfficiency;

        private void Awake()
        {
#if UNITY_EDITOR
            if (Application.isPlaying)
                LogEditorDiagnostics();
#endif
        }

        public void Configure(RectTransform needleRect, TMP_Text valueLabel)
        {
            _needleRect = needleRect;
            _valueLabel = valueLabel;
            SetEfficiencyImmediate(0f);
        }

        public void SetEfficiencyImmediate(float efficiency)
        {
            float clamped = Mathf.Clamp(efficiency, 0f, 100f);
            _needleTween = default;
            _valueTween = default;
            _startEfficiency = clamped;
            _targetEfficiency = clamped;
            _displayedEfficiency = clamped;
            _currentAngle = ValueToAngle(clamped);
            _targetAngle = _currentAngle;
            if (_needleRect != null)
                _needleRect.localRotation = Quaternion.Euler(0f, 0f, _currentAngle);
            UpdateLabel(clamped);
        }

        public void SetEfficiency(float efficiency)
        {
            float clamped = Mathf.Clamp(efficiency, 0f, 100f);
            _startEfficiency = _displayedEfficiency;
            _targetEfficiency = clamped;
            _startAngle = _currentAngle;
            _targetAngle = ValueToAngle(clamped);
            _needleTween.Start(_tweenDuration, TweenTimer.EaseOutBack);
            _valueTween.Start(_tweenDuration, TweenTimer.EaseOutCubic);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            if (_needleTween.IsActive)
            {
                _needleTween.Step(dt, out float needleT);
                _currentAngle = Mathf.LerpUnclamped(_startAngle, _targetAngle, needleT);
                if (_needleRect != null)
                    _needleRect.localRotation = Quaternion.Euler(0f, 0f, _currentAngle);
            }

            if (_valueTween.IsActive)
            {
                _valueTween.Step(dt, out float valueT);
                _displayedEfficiency = Mathf.Lerp(_startEfficiency, _targetEfficiency, valueT);
                UpdateLabel(_displayedEfficiency);
            }
        }

        private void UpdateLabel(float eff)
        {
            if (_valueLabel != null)
                _valueLabel.SetText("{0:0.0}%", eff);
        }

        private static float ValueToAngle(float eff)
            => Mathf.Lerp(90f, -90f, eff * 0.01f);

#if UNITY_EDITOR
        private void LogEditorDiagnostics()
        {
            Image[] images = GetComponentsInChildren<Image>(true);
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

            Debug.Log(
                $"[EfficiencyGaugeDiagnostic] Import asset={assetPath} textureType={importer.textureType} " +
                $"spriteMeshType={importer.spriteMeshType} spriteImportMode={importer.spriteImportMode} " +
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
                DestroyImmediate(texture);
            }
        }
#endif
    }
}
