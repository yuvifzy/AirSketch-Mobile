using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;

namespace AirSketch.Sim.Scoring
{
    /// <summary>
    /// Extracts the 8 normalised ML input features for a drawn path set (Blueprint §8.3).
    /// Must match the Python training pipeline in Tools/ml (verified via golden_vectors.json).
    ///
    /// Feature order (indices 0..7):
    ///   0: n_L                 - mean path length ratio (L / L_ref)
    ///   1: n_N                 - mean turn ratio ((N + 1) / (N_ref + 1))
    ///   2: n_T                 - mean airborne flight time ratio (T / T_ref)
    ///   3: n_E                 - mean battery used ratio (E / (batteryMargin * E_ref))
    ///   4: closestHazardDist   - minimum distance (cells) from any path sample to nearest hazard
    ///   5: predictedNearMisses - static hazard near-miss entry count across all drones
    ///   6: congestionIndex     - estimated congestion index in [0, 1] (0 for 1-drone levels)
    ///   7: windAlignment       - length-weighted mean tailwind component tau in [-1, +1]
    /// </summary>
    public static class FeatureExtractor
    {
        public const int FeatureCount = 8;

        public static readonly string[] FeatureNames =
        {
            "n_L",
            "n_N",
            "n_T",
            "n_E",
            "closest_hazard_dist",
            "predicted_near_misses",
            "congestion_index",
            "wind_alignment",
        };

        public static float[] Extract(
            CityData city,
            HazardGrid grid,
            IReadOnlyList<IReadOnlyList<Vec2>> paths,
            ReferenceMetrics refs,
            float batteryMargin,
            PhysicsConfig physics,
            PhysicsConfig.WeatherPreset weather)
        {
            var features = new float[FeatureCount];
            Extract(city, grid, paths, refs, batteryMargin, physics, weather, features);
            return features;
        }

        public static void Extract(
            CityData city,
            HazardGrid grid,
            IReadOnlyList<IReadOnlyList<Vec2>> paths,
            ReferenceMetrics refs,
            float batteryMargin,
            PhysicsConfig physics,
            PhysicsConfig.WeatherPreset weather,
            float[] outputFeatures)
        {
            if (city == null) throw new ArgumentNullException(nameof(city));
            if (grid == null) throw new ArgumentNullException(nameof(grid));
            if (paths == null) throw new ArgumentNullException(nameof(paths));
            if (refs == null) throw new ArgumentNullException(nameof(refs));
            if (physics == null) throw new ArgumentNullException(nameof(physics));
            if (outputFeatures == null || outputFeatures.Length < FeatureCount)
                throw new ArgumentException($"outputFeatures must have length >= {FeatureCount}.", nameof(outputFeatures));

            int count = paths.Count;
            if (count == 0 || refs.Count != count)
                throw new ArgumentException("paths count must be non-zero and match ReferenceMetrics count.", nameof(paths));

            Vec2 windUnit = city.WindDirection.LengthSq > 1e-10f
                ? city.WindDirection.Normalized
                : Vec2.Zero;
            bool hasWind = weather.WindStrength > 0f && windUnit.LengthSq > 0f;
            float nearRange = physics.DroneRadius + physics.NearMissSafeMargin;

            float sumNL = 0f;
            float sumNN = 0f;
            float sumNT = 0f;
            float sumBatteryUsed = 0f;
            float minHazardDist = float.PositiveInfinity;
            int nearMissEntries = 0;
            float totalLength = 0f;
            float weightedTailwind = 0f;

            for (int d = 0; d < count; d++)
            {
                IReadOnlyList<Vec2> poly = paths[d];
                DroneReferenceMetrics r = refs[d];
                PathMetrics m = PathMetrics.Measure(poly, physics, city.WindDirection, weather);

                sumNL += r.Length > 0f ? m.Length / r.Length : 1f;
                sumNN += (m.Turns + 1f) / (r.Turns + 1f);
                sumNT += r.Time > 0f ? m.Time / r.Time : 1f;

                float capacity = batteryMargin * r.Energy;
                sumBatteryUsed += capacity > 0f ? m.Energy / capacity : 1f;

                if (poly != null && poly.Count >= 2)
                {
                    bool inNearMiss = false;
                    for (int i = 0; i < poly.Count - 1; i++)
                    {
                        Vec2 a = poly[i];
                        Vec2 b = poly[i + 1];
                        Vec2 delta = b - a;
                        float segLen = delta.Length;
                        if (segLen < 1e-6f) continue;

                        if (hasWind)
                        {
                            Vec2 dir = delta / segLen;
                            weightedTailwind += Vec2.Dot(dir, windUnit) * segLen;
                        }
                        totalLength += segLen;

                        int samples = (int)MathF.Ceiling(segLen / 0.5f);
                        if (samples < 1) samples = 1;
                        for (int s = 0; s <= samples; s++)
                        {
                            Vec2 pt = a + delta * ((float)s / samples);
                            float dist = grid.DistanceToNearestHazard(pt);
                            if (dist < minHazardDist) minHazardDist = dist;

                            bool near = dist < nearRange;
                            if (near && !inNearMiss)
                            {
                                nearMissEntries++;
                                inNearMiss = true;
                            }
                            else if (!near)
                            {
                                inNearMiss = false;
                            }
                        }
                    }
                }
            }

            if (float.IsPositiveInfinity(minHazardDist))
                minHazardDist = 0f;

            float congestion = count >= 2 ? EstimatePathCongestion(paths, physics) : 0f;
            float windAlign = (hasWind && totalLength > 1e-6f) ? weightedTailwind / totalLength : 0f;

            outputFeatures[0] = sumNL / count;
            outputFeatures[1] = sumNN / count;
            outputFeatures[2] = sumNT / count;
            outputFeatures[3] = sumBatteryUsed / count;
            outputFeatures[4] = minHazardDist;
            outputFeatures[5] = nearMissEntries;
            outputFeatures[6] = congestion;
            outputFeatures[7] = windAlign;
        }

        private static float EstimatePathCongestion(IReadOnlyList<IReadOnlyList<Vec2>> paths, PhysicsConfig physics)
        {
            float proxSq = physics.CongestionPathProximity * physics.CongestionPathProximity;
            int totalSamples = 0;
            int closeSamples = 0;

            for (int i = 0; i < paths.Count; i++)
            {
                IReadOnlyList<Vec2> p = paths[i];
                if (p == null || p.Count < 2) continue;

                for (int s = 0; s < p.Count - 1; s++)
                {
                    Vec2 mid = (p[s] + p[s + 1]) * 0.5f;
                    totalSamples++;
                    bool close = false;
                    for (int j = 0; j < paths.Count && !close; j++)
                    {
                        if (i == j || paths[j] == null) continue;
                        IReadOnlyList<Vec2> q = paths[j];
                        for (int k = 0; k < q.Count; k++)
                        {
                            if ((mid - q[k]).LengthSq <= proxSq)
                            {
                                close = true;
                                break;
                            }
                        }
                    }
                    if (close) closeSamples++;
                }
            }

            return totalSamples > 0 ? (float)closeSamples / totalSamples : 0f;
        }
    }
}
