using System.Collections.Generic;
using AirSketch.Sim.Core;

namespace AirSketch.Sim.Scoring
{
    /// <summary>
    /// All physics simulation constants and weather presets.
    /// Defaults match PRD_v2 §5–6 / Blueprint §7.
    ///
    /// Instances are plain C# objects; JSON serialisation lives in the App layer.
    /// Never hardcode these values elsewhere — always read from a PhysicsConfig instance.
    /// </summary>
    public sealed class PhysicsConfig
    {
        // ── Drone flight constants ────────────────────────────────────────────

        /// <summary>Fixed cruise speed (cells/s). Wind does NOT change this (PRD_v2 §6).</summary>
        public float CruiseSpeed { get; set; } = 4f;

        /// <summary>Time cost per turn vertex in seconds (t_turn).</summary>
        public float TurnTimeCost { get; set; } = 0.25f;

        /// <summary>Drone collision radius in cells (r_d). Collision when centres &lt; 2×r_d.</summary>
        public float DroneRadius { get; set; } = 0.4f;

        /// <summary>Near-miss margin around static hazards in cells (m_safe).</summary>
        public float NearMissSafeMargin { get; set; } = 0.6f;

        /// <summary>Drone–drone near-miss distance in cells (d_sep).</summary>
        public float DroneSeparation { get; set; } = 2.0f;

        // ── Energy constants ──────────────────────────────────────────────────

        /// <summary>Base energy per cell flown (e_d).</summary>
        public float EnergyPerCell { get; set; } = 1.0f;

        /// <summary>Energy per 90° of turning (e_t).</summary>
        public float EnergyPerTurn90 { get; set; } = 1.5f;

        // ── Path geometry thresholds ──────────────────────────────────────────

        /// <summary>Minimum turn angle (degrees) for a vertex to count as a turn.</summary>
        public float TurnThresholdDeg { get; set; } = 25f;

        // ── Congestion thresholds ─────────────────────────────────────────────

        /// <summary>Block size in cells for density-based congestion check.</summary>
        public int CongestionBlockSize { get; set; } = 8;

        /// <summary>Minimum drones in one block to count as congested.</summary>
        public int CongestionDroneCount { get; set; } = 2;

        /// <summary>Distance threshold (cells) for path-proximity congestion.</summary>
        public float CongestionPathProximity { get; set; } = 1.5f;

        /// <summary>Minimum run length (cells) of path proximity to count as congested.</summary>
        public float CongestionRunLength { get; set; } = 5f;

        // ── Wind energy factor ────────────────────────────────────────────────

        /// <summary>Maximum wind influence on energy factor (the 0.35 coefficient).</summary>
        public float WindEnergyCoefficient { get; set; } = 0.35f;

        /// <summary>Proportional path correction gain for lateral wind drift (1/s).</summary>
        public float WindPathCorrectionGain { get; set; } = 2f;

        /// <summary>Lower clamp for the wind energy factor.</summary>
        public float WindFactorMin { get; set; } = 0.5f;

        /// <summary>Upper clamp for the wind energy factor.</summary>
        public float WindFactorMax { get; set; } = 1.6f;

        public const float CalmWindMargin = 0f;
        public const float BreezyWindMargin = 0.098f;
        public const float WindyWindMargin = 0.191f;
        public const float RainWindMargin = 0.146f;
        public const float StormWindMargin = 0.337f;

        /// <summary>Returns the calibrated obstacle margin for a weather preset.</summary>
        public static float WindMargin(WeatherPreset weather) => weather.ReferenceWindMargin;

        /// <summary>
        /// Compute the wind energy factor for a segment.
        /// τ = tailwind component ∈ [-1, +1] (+1 = pure tailwind, -1 = pure headwind).
        /// W = wind strength ∈ [0, 1].
        /// </summary>
        public float WindFactor(float windStrength, float tailwindComponent)
        {
            float f = 1f - WindEnergyCoefficient * windStrength * tailwindComponent;
            return f < WindFactorMin ? WindFactorMin : f > WindFactorMax ? WindFactorMax : f;
        }

        /// <summary>
        /// Compute the energy cost for one straight segment.
        /// </summary>
        public float SegmentEnergy(float distance, float windStrength,
                                   float tailwindComponent, float weatherMultiplier)
            => EnergyPerCell * distance
             * WindFactor(windStrength, tailwindComponent)
             * weatherMultiplier;

        /// <summary>
        /// Compute the energy cost for one turn vertex (angle in degrees).
        /// </summary>
        public float TurnEnergy(float angleDeg)
            => EnergyPerTurn90 * (angleDeg / 90f);

        // ── Weather presets ───────────────────────────────────────────────────

        /// <summary>
        /// Immutable weather preset data (energy and deterministic drift parameters).
        /// </summary>
        public readonly struct WeatherPreset
        {
            /// <summary>Wind strength [0, 1] (W).</summary>
            public readonly float WindStrength;

            /// <summary>Energy multiplier applied to every segment (m_weather).</summary>
            public readonly float EnergyMultiplier;

            /// <summary>Wind speed for lateral drift (cells/s).</summary>
            public readonly float WindSpeed;

            /// <summary>Unit vector pointing in the direction of drift wind.</summary>
            public readonly Vec2 WindDirection;

            /// <summary>Peak additive gust speed (cells/s).</summary>
            public readonly float GustAmplitude;

            /// <summary>Duration of one deterministic gust cycle (seconds).</summary>
            public readonly float GustPeriod;

            internal readonly float ReferenceWindMargin;

            public WeatherPreset(
                float windStrength,
                float energyMultiplier,
                float windSpeed = 0f,
                Vec2 windDirection = default,
                float gustAmplitude = 0f,
                float gustPeriod = 0f,
                float referenceWindMargin = 0f)
            {
                WindStrength      = windStrength;
                EnergyMultiplier  = energyMultiplier;
                WindSpeed = windSpeed;
                WindDirection = windDirection;
                GustAmplitude = gustAmplitude;
                GustPeriod = gustPeriod;
                ReferenceWindMargin = referenceWindMargin;
            }
        }

        /// <summary>
        /// All weather presets keyed by name. Exact values from PRD_v2 §6 / Blueprint §7.4.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, WeatherPreset> WeatherPresets
            = new Dictionary<string, WeatherPreset>(System.StringComparer.OrdinalIgnoreCase)
        {
            { "calm",   new WeatherPreset(0.00f, 1.00f, referenceWindMargin: CalmWindMargin) },
            { "clear",  new WeatherPreset(0.00f, 1.00f, referenceWindMargin: CalmWindMargin) },
            { "breezy", new WeatherPreset(0.25f, 1.00f, 0.15f, Vec2.Up, 0.04f, 4f, BreezyWindMargin) },
            { "breeze", new WeatherPreset(0.25f, 1.00f, 0.15f, Vec2.Up, 0.04f, 4f, BreezyWindMargin) },
            { "windy",  new WeatherPreset(0.50f, 1.05f, 0.30f, Vec2.Up, 0.08f, 2.8f, WindyWindMargin) },
            { "wind",   new WeatherPreset(0.50f, 1.05f, 0.30f, Vec2.Up, 0.08f, 2.8f, WindyWindMargin) },
            { "rain",   new WeatherPreset(0.30f, 1.15f, 0.22f, Vec2.Up, 0.07f, 3.2f, RainWindMargin) },
            { "storm",  new WeatherPreset(0.80f, 1.30f, 0.55f, Vec2.Up, 0.15f, 1.8f, StormWindMargin) },
        };

        /// <summary>
        /// Look up a preset by name (case-insensitive). Throws KeyNotFoundException if unknown.
        /// </summary>
        public static WeatherPreset GetPreset(string name) => WeatherPresets[name];
    }
}
