using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AirSketch.UI
{
    /// <summary>
    /// Neo-brutalist button with thick black outline, hard offset shadow, and a
    /// zero-allocation press animation where the face collapses onto the shadow.
    /// </summary>
    public sealed class BrutalButton : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerClickHandler
    {
        [SerializeField] private ThemeConfig _theme;
        [SerializeField] private RectTransform _bodyRect;
        [SerializeField] private RectTransform _shadowRect;
        [SerializeField] private Image _shadowImage;
        [SerializeField] private Image _borderImage;
        [SerializeField] private RectTransform _faceRect;
        [SerializeField] private Image _faceImage;
        [SerializeField] private Image _highlightImage;
        [SerializeField] private TMP_Text _label;
        [SerializeField] private float _pressDuration = 0.065f;

        private TweenTimer _posTween;
        private Vector2 _startPos;
        private Vector2 _targetPos;
        private Vector3 _startScale = Vector3.one;
        private Vector3 _targetScale = Vector3.one;
        private bool _interactable = true;
        private bool _isPressed;

        public event Action OnClicked;

        public void Configure(
            ThemeConfig theme,
            RectTransform bodyRect,
            RectTransform shadowRect,
            Image shadowImage,
            Image borderImage,
            RectTransform faceRect,
            Image faceImage,
            TMP_Text label,
            Image highlightImage = null)
        {
            _theme = theme;
            _bodyRect = bodyRect;
            _shadowRect = shadowRect;
            _shadowImage = shadowImage;
            _borderImage = borderImage;
            _faceRect = faceRect;
            _faceImage = faceImage;
            _highlightImage = highlightImage;
            _label = label;
            ApplyTheme(theme);
        }

        public void ApplyTheme(ThemeConfig theme, Color? faceColor = null, Color? textColor = null)
        {
            if (theme == null) throw new ArgumentNullException(nameof(theme));
            _theme = theme;

            if (_shadowImage != null) _shadowImage.color = theme.Ink;
            if (_borderImage != null) _borderImage.color = theme.Ink;
            if (_faceImage != null) _faceImage.color = faceColor ?? theme.Blue;
            if (_highlightImage != null) _highlightImage.color = new Color(1f, 1f, 1f, 0.24f);
            if (_shadowRect != null) _shadowRect.anchoredPosition = theme.ShadowOffset;

            if (_faceRect != null)
            {
                float t = theme.OutlineThickness;
                _faceRect.offsetMin = new Vector2(t, t);
                _faceRect.offsetMax = new Vector2(-t, -t);
            }

            if (_label != null)
            {
                ThemeConfig.ApplyFont(_label, theme.HeadingFont);
                _label.color = textColor ?? theme.Cream;
            }
        }

        public void SetText(string text)
        {
            if (_label != null) _label.text = text;
        }

        public void SetSingleLineAutoSize(float minSize = 14f, float maxSize = 28f)
        {
            if (_label == null) return;
            _label.textWrappingMode = TextWrappingModes.NoWrap;
            _label.enableAutoSizing = true;
            _label.fontSizeMin = minSize;
            _label.fontSizeMax = maxSize;
        }

        public void SetInteractable(bool interactable)
        {
            _interactable = interactable;
            if (!interactable && _isPressed)
                ReleaseVisual();

            if (_shadowImage != null)
                _shadowImage.enabled = interactable;

            if (_highlightImage != null)
                _highlightImage.enabled = interactable;

            if (_borderImage != null)
            {
                Color bc = _borderImage.color;
                bc.a = interactable ? 1f : 0.40f;
                _borderImage.color = bc;
            }

            if (_faceImage != null)
            {
                Color c = _faceImage.color;
                c.a = interactable ? 1f : 0.36f;
                _faceImage.color = c;
            }

            if (_label != null)
            {
                Color lc = _label.color;
                lc.a = interactable ? 1f : 0.45f;
                _label.color = lc;
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!_interactable) return;
            _isPressed = true;
            Vector2 shadow = _theme != null ? _theme.ShadowOffset : new Vector2(6f, -6f);
            if (_highlightImage != null) _highlightImage.color = new Color(1f, 1f, 1f, 0.08f);
            StartTween(shadow, new Vector3(0.97f, 0.97f, 1f));
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (_isPressed)
                ReleaseVisual();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (_isPressed)
                ReleaseVisual();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_interactable)
                OnClicked?.Invoke();
        }

        private void ReleaseVisual()
        {
            _isPressed = false;
            if (_highlightImage != null) _highlightImage.color = new Color(1f, 1f, 1f, 0.24f);
            StartTween(Vector2.zero, Vector3.one);
        }

        private void StartTween(Vector2 targetPos, Vector3 targetScale)
        {
            if (_bodyRect == null) return;
            _startPos = _bodyRect.anchoredPosition;
            _targetPos = targetPos;
            _startScale = _bodyRect.localScale;
            _targetScale = targetScale;
            _posTween.Start(_pressDuration, TweenTimer.EaseOutCubic);
        }

        private void Update()
        {
            if (!_posTween.IsActive || _bodyRect == null)
                return;

            _posTween.Step(Time.unscaledDeltaTime, out float t);
            _bodyRect.anchoredPosition = Vector2.LerpUnclamped(_startPos, _targetPos, t);
            _bodyRect.localScale = Vector3.LerpUnclamped(_startScale, _targetScale, t);
        }
    }
}
