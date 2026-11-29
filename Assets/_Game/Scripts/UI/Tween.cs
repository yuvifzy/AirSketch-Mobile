using UnityEngine;

namespace AirSketch.UI
{
    /// <summary>
    /// Zero-allocation, AnimationCurve-driven tween timer for Update()-based
    /// scale, position, and colour transitions (no DOTween, no coroutines).
    /// </summary>
    public struct TweenTimer
    {
        public static readonly AnimationCurve EaseOutCubic = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        public static readonly AnimationCurve EaseOutBack = new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 2.5f),
            new Keyframe(0.75f, 1.05f, 0.2f, 0.2f),
            new Keyframe(1f, 1f, 0f, 0f));

        private float _elapsed;
        private float _duration;
        private AnimationCurve _curve;

        public bool IsActive { get; private set; }

        public void Start(float duration, AnimationCurve curve = null)
        {
            _elapsed = 0f;
            _duration = duration > 1e-4f ? duration : 1e-4f;
            _curve = curve ?? EaseOutCubic;
            IsActive = true;
        }

        public bool Step(float dt, out float easedT)
        {
            if (!IsActive)
            {
                easedT = 1f;
                return false;
            }

            _elapsed += dt;
            float u = _elapsed / _duration;
            if (u >= 1f)
            {
                u = 1f;
                IsActive = false;
            }

            easedT = _curve != null ? _curve.Evaluate(u) : u;
            return true;
        }
    }
}
