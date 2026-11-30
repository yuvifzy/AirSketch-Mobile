using UnityEngine;
using UnityEngine.UI;

namespace AirSketch.UI
{
    /// <summary>
    /// Neo-brutalist panel with a thick ink outline and hard offset shadow.
    /// </summary>
    public sealed class BrutalPanel : MonoBehaviour
    {
        [SerializeField] private ThemeConfig _theme;
        [SerializeField] private RectTransform _shadowRect;
        [SerializeField] private Image _shadowImage;
        [SerializeField] private Image _borderImage;
        [SerializeField] private RectTransform _faceRect;
        [SerializeField] private Image _faceImage;
        [SerializeField] private Image _innerBorderImage;
        [SerializeField] private Image[] _cornerNotches;

        public void Configure(
            ThemeConfig theme,
            RectTransform shadowRect,
            Image shadowImage,
            Image borderImage,
            RectTransform faceRect,
            Image faceImage,
            Image innerBorderImage = null,
            Image[] cornerNotches = null)
        {
            _theme = theme;
            _shadowRect = shadowRect;
            _shadowImage = shadowImage;
            _borderImage = borderImage;
            _faceRect = faceRect;
            _faceImage = faceImage;
            _innerBorderImage = innerBorderImage;
            _cornerNotches = cornerNotches;
            ApplyTheme(theme);
        }

        public void ApplyTheme(ThemeConfig theme, Color? fillColor = null)
        {
            if (theme == null) return;
            _theme = theme;

            if (_shadowImage != null) _shadowImage.color = theme.Ink;
            if (_borderImage != null) _borderImage.color = theme.Ink;
            if (_faceImage != null) _faceImage.color = fillColor ?? theme.Cream;

            if (_innerBorderImage != null)
            {
                Color ib = theme.Ink;
                ib.a = 0.16f;
                _innerBorderImage.color = ib;
            }

            if (_cornerNotches != null)
            {
                Color nc = theme.Ink;
                nc.a = 0.45f;
                for (int i = 0; i < _cornerNotches.Length; i++)
                    if (_cornerNotches[i] != null) _cornerNotches[i].color = nc;
            }

            if (_shadowRect != null)
                _shadowRect.anchoredPosition = theme.ShadowOffset;

            if (_faceRect != null)
            {
                float t = theme.OutlineThickness;
                _faceRect.offsetMin = new Vector2(t, t);
                _faceRect.offsetMax = new Vector2(-t, -t);
            }
        }

        public void SetFillColor(Color color)
        {
            if (_faceImage != null)
                _faceImage.color = color;
        }
    }
}
