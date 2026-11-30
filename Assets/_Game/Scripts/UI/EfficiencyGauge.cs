using TMPro;
using UnityEngine;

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
        private float _startAngle = 90f;
        private float _targetAngle = 90f;
        private float _currentAngle = 90f;
        private float _startEfficiency;
        private float _targetEfficiency;
        private float _displayedEfficiency;

        public void Configure(RectTransform needleRect, TMP_Text valueLabel)
        {
            _needleRect = needleRect;
            _valueLabel = valueLabel;
            SetEfficiencyImmediate(0f);
        }

        public void SetEfficiencyImmediate(float efficiency)
        {
            float clamped = Mathf.Clamp(efficiency, 0f, 100f);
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
        }

        private void Update()
        {
            if (!_needleTween.IsActive)
                return;

            _needleTween.Step(Time.unscaledDeltaTime, out float t);
            _currentAngle = Mathf.LerpUnclamped(_startAngle, _targetAngle, t);
            if (_needleRect != null)
                _needleRect.localRotation = Quaternion.Euler(0f, 0f, _currentAngle);

            _displayedEfficiency = Mathf.Clamp(Mathf.Lerp(_startEfficiency, _targetEfficiency, Mathf.Clamp01(t)), 0f, 100f);
            UpdateLabel(_displayedEfficiency);
        }

        private void UpdateLabel(float eff)
        {
            if (_valueLabel != null)
                _valueLabel.SetText("{0:0.0}%", eff);
        }

        private static float ValueToAngle(float eff)
            => Mathf.Lerp(90f, -90f, eff * 0.01f);
    }
}
