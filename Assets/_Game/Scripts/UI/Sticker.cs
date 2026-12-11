using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AirSketch.UI
{
    /// <summary>
    /// Tilted neo-brutalist sticker label (-3 deg to +4 deg) with ink outline and hard shadow.
    /// </summary>
    public sealed class Sticker : MonoBehaviour
    {
        [SerializeField] private ThemeConfig _theme;
        [SerializeField] [Range(-3f, 4f)] private float _tiltDegrees = -2.5f;
        [SerializeField] private RectTransform _shadowRect;
        [SerializeField] private Image _shadowImage;
        [SerializeField] private Image _borderImage;
        [SerializeField] private RectTransform _faceRect;
        [SerializeField] private Image _faceImage;
        [SerializeField] private TMP_Text _label;

        public void Configure(
            ThemeConfig theme,
            RectTransform shadowRect,
            Image shadowImage,
            Image borderImage,
            RectTransform faceRect,
            Image faceImage,
            TMP_Text label,
            float tiltDegrees = -2.5f)
        {
            _theme = theme;
            _shadowRect = shadowRect;
            _shadowImage = shadowImage;
            _borderImage = borderImage;
            _faceRect = faceRect;
            _faceImage = faceImage;
            _label = label;
            SetTilt(tiltDegrees);
            ApplyTheme(theme);
        }

        public void SetTilt(float degrees)
        {
            _tiltDegrees = Mathf.Clamp(degrees, -3f, 4f);
            transform.localRotation = Quaternion.Euler(0f, 0f, _tiltDegrees);
        }

        public void SetText(string text, float? tiltDegrees = null)
        {
            if (_label != null) _label.text = text;
            if (tiltDegrees.HasValue) SetTilt(tiltDegrees.Value);
        }

        public void SetSingleLineAutoSize(float minSize = 12f, float maxSize = 24f)
        {
            if (_label == null) return;
            _label.textWrappingMode = TextWrappingModes.NoWrap;
            _label.enableAutoSizing = true;
            _label.fontSizeMin = minSize;
            _label.fontSizeMax = maxSize;
        }

        public void ApplyTheme(ThemeConfig theme, Color? fillColor = null, Color? textColor = null)
        {
            if (theme == null) throw new ArgumentNullException(nameof(theme));
            _theme = theme;

            if (_shadowImage != null) _shadowImage.color = theme.Ink;
            if (_borderImage != null) _borderImage.color = theme.Ink;
            if (_faceImage != null) _faceImage.color = fillColor ?? theme.Amber;
            if (_shadowRect != null) _shadowRect.anchoredPosition = theme.ShadowOffset * 0.65f;

            if (_faceRect != null)
            {
                float t = theme.OutlineThickness;
                _faceRect.offsetMin = new Vector2(t, t);
                _faceRect.offsetMax = new Vector2(-t, -t);
            }

            if (_label != null)
            {
                ThemeConfig.ApplyFont(_label, theme.HeadingFont);
                _label.color = textColor ?? theme.Ink;
            }
        }
    }
}
