using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AirSketch.UI
{
    /// <summary>
    /// Segmented battery cell indicator with bolt icon and drone label (D1/D2/D3).
    /// Turns red and blinks under 25%. Zero per-frame allocations.
    /// </summary>
    public sealed class SegmentedBatteryRow : MonoBehaviour
    {
        [SerializeField] private ThemeConfig _theme;
        [SerializeField] private Image _boltIcon;
        [SerializeField] private TMP_Text _label;
        [SerializeField] private Image[] _cells;
        [SerializeField] private Color _accentColor;

        private float _fraction = 1f;
        private bool _isLow;

        public void Configure(
            ThemeConfig theme,
            Image boltIcon,
            TMP_Text label,
            Image[] cells,
            Color accentColor)
        {
            _theme = theme;
            _boltIcon = boltIcon;
            _label = label;
            _cells = cells;
            _accentColor = accentColor;

            if (_boltIcon != null) _boltIcon.color = accentColor;
            if (_label != null) _label.color = accentColor;
            SetFraction(1f);
        }

        public void SetFraction(float fraction)
        {
            _fraction = Mathf.Clamp01(fraction);
            _isLow = _fraction < 0.25f;
            ApplyCells(visible: true);
        }

        private void Update()
        {
            if (!_isLow) return;
            bool blinkOn = Mathf.PingPong(Time.unscaledTime * 5.5f, 1f) > 0.35f;
            ApplyCells(blinkOn);
        }

        private void ApplyCells(bool visible)
        {
            if (_cells == null || _cells.Length == 0) return;

            Color red = _theme != null ? _theme.Red : new Color32(0xFF, 0x4D, 0x4D, 0xFF);
            Color activeCol = _isLow ? red : _accentColor;
            Color emptyCol = _theme != null ? _theme.Ink : new Color32(0x11, 0x11, 0x11, 0xFF);
            emptyCol.a = 0.16f;

            int filled = Mathf.Clamp(Mathf.CeilToInt(_fraction * _cells.Length), 0, _cells.Length);
            if (_fraction <= 0.001f) filled = 0;

            for (int i = 0; i < _cells.Length; i++)
            {
                if (_cells[i] == null) continue;
                if (i < filled)
                {
                    Color c = activeCol;
                    c.a = visible ? 1f : 0.25f;
                    _cells[i].color = c;
                }
                else
                {
                    _cells[i].color = emptyCol;
                }
            }

            if (_boltIcon != null)
            {
                Color bc = _isLow ? red : _accentColor;
                bc.a = (_isLow && !visible) ? 0.35f : 1f;
                _boltIcon.color = bc;
            }
        }
    }
}
