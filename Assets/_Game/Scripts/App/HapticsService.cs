using System;

namespace AirSketch.App
{
    public enum HapticEvent
    {
        Draw,
        Launch,
        NearMiss,
        Collision,
        Success,
        Fail
    }

    public sealed class HapticsService
    {
        private const long RateLimitMilliseconds = 80;

        private static readonly HapticPattern[] Patterns =
        {
            new HapticPattern(10, 48),
            new HapticPattern(15, 90),
            new HapticPattern(40, 145),
            new HapticPattern(200, 255),
            new HapticPattern(60, 190),
            new HapticPattern(200, 230)
        };

        private readonly Func<long> _clockMilliseconds;
        private readonly Action<int, int> _vibrate;
        private bool _hasLastEvent;
        private long _lastEventMilliseconds;
        private float _intensity = 1f;

        public bool Enabled { get; set; } = true;

        public float Intensity
        {
            get => _intensity;
            set
            {
                if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f || value > 1f)
                    throw new ArgumentOutOfRangeException(nameof(value), "Intensity must be between 0 and 1.");
                _intensity = value;
            }
        }

        public HapticsService(Func<long> clockMilliseconds, Action<int, int> vibrate)
        {
            _clockMilliseconds = clockMilliseconds ??
                throw new ArgumentNullException(nameof(clockMilliseconds));
            _vibrate = vibrate ?? throw new ArgumentNullException(nameof(vibrate));
        }

        public void Trigger(HapticEvent hapticEvent)
        {
            int eventIndex = (int)hapticEvent;
            if (eventIndex < 0 || eventIndex >= Patterns.Length)
                throw new ArgumentOutOfRangeException(nameof(hapticEvent));

            if (!Enabled || Intensity == 0f)
                return;

            long now = _clockMilliseconds();
            if (_hasLastEvent && now - _lastEventMilliseconds < RateLimitMilliseconds)
                return;

            HapticPattern pattern = Patterns[eventIndex];
            int amplitude = (int)Math.Round(
                pattern.Amplitude * Intensity, MidpointRounding.AwayFromZero);
            if (amplitude < 1)
                amplitude = 1;

            _vibrate(pattern.DurationMilliseconds, amplitude);
            _lastEventMilliseconds = now;
            _hasLastEvent = true;
        }

        private readonly struct HapticPattern
        {
            public readonly int DurationMilliseconds;
            public readonly int Amplitude;

            public HapticPattern(int durationMilliseconds, int amplitude)
            {
                DurationMilliseconds = durationMilliseconds;
                Amplitude = amplitude;
            }
        }
    }
}
