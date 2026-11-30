using System;
using TMPro;
using UnityEngine;

namespace AirSketch.UI
{
    /// <summary>
    /// Animated neo-brutalist toast banner driven by <see cref="TweenTimer"/>
    /// (zero allocations per frame).
    /// </summary>
    public sealed class Toast : MonoBehaviour
    {
        [SerializeField] private ThemeConfig _theme;
        [SerializeField] private BrutalPanel _panel;
        [SerializeField] private TMP_Text _label;
        [SerializeField] private RectTransform _rect;
        [SerializeField] private Vector2 _hiddenOffset = new Vector2(0f, 140f);
        [SerializeField] private Vector2 _shownOffset = new Vector2(0f, -32f);
        [SerializeField] private float _animDuration = 0.18f;

        private enum Phase { Hidden, Showing, Holding, Hiding }

        private Phase _phase = Phase.Hidden;
        private TweenTimer _tween;
        private float _holdRemaining;
        private Vector2 _startPos;
        private Vector2 _endPos;
        private Vector3 _startScale;
        private Vector3 _endScale;

        public void Configure(ThemeConfig theme, BrutalPanel panel, TMP_Text label, RectTransform rect)
        {
            if (theme == null) throw new ArgumentNullException(nameof(theme));
            _theme = theme;
            _panel = panel;
            _label = label;
            _rect = rect;
            if (_panel != null)
                _panel.ApplyTheme(_theme, _theme.Cream);
            if (_label != null)
            {
                ThemeConfig.ApplyFont(_label, _theme.BodyFont);
                _label.color = _theme.Ink;
            }
            if (_rect != null)
                _rect.anchoredPosition = _hiddenOffset;
            gameObject.SetActive(false);
        }

        public void Show(string message, Color? accentFill = null, float holdSeconds = 2.0f)
        {
            if (_label != null) _label.text = message;
            if (_panel != null && _theme != null)
                _panel.ApplyTheme(_theme, accentFill ?? _theme.Amber);

            gameObject.SetActive(true);
            _holdRemaining = holdSeconds;
            _phase = Phase.Showing;
            _startPos = _hiddenOffset;
            _endPos = _shownOffset;
            _startScale = new Vector3(0.92f, 0.92f, 1f);
            _endScale = Vector3.one;
            if (_rect != null)
            {
                _rect.anchoredPosition = _startPos;
                _rect.localScale = _startScale;
            }
            _tween.Start(_animDuration, TweenTimer.EaseOutBack);
        }

        private void Update()
        {
            if (_phase == Phase.Hidden) return;

            float dt = Time.unscaledDeltaTime;
            if (_phase == Phase.Showing)
            {
                _tween.Step(dt, out float t);
                ApplyPose(t);
                if (!_tween.IsActive)
                    _phase = Phase.Holding;
            }
            else if (_phase == Phase.Holding)
            {
                _holdRemaining -= dt;
                if (_holdRemaining <= 0f)
                {
                    _phase = Phase.Hiding;
                    _startPos = _shownOffset;
                    _endPos = _hiddenOffset;
                    _startScale = Vector3.one;
                    _endScale = new Vector3(0.92f, 0.92f, 1f);
                    _tween.Start(_animDuration, TweenTimer.EaseOutCubic);
                }
            }
            else if (_phase == Phase.Hiding)
            {
                _tween.Step(dt, out float t);
                ApplyPose(t);
                if (!_tween.IsActive)
                {
                    _phase = Phase.Hidden;
                    gameObject.SetActive(false);
                }
            }
        }

        private void ApplyPose(float t)
        {
            if (_rect == null) return;
            _rect.anchoredPosition = Vector2.LerpUnclamped(_startPos, _endPos, t);
            _rect.localScale = Vector3.LerpUnclamped(_startScale, _endScale, t);
        }
    }
}
