using System;
using System.Collections.Generic;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;

namespace AirSketch.Sim.City
{
    /// <summary>
    /// Procedural city generator (Blueprint §6.1).
    /// Supports Bangalore (organic_grid_parks), Mumbai (peninsula_coast),
    /// Delhi (radial_axis), Paris (radial_star), London (irregular_river),
    /// and New York (manhattan_grid_park).
    /// </summary>
    public static class CityGenerator
    {
        public const string ArchetypeOrganicGridParks  = "organic_grid_parks";
        public const string ArchetypePeninsulaCoast    = "peninsula_coast";
        public const string ArchetypeRadialAxis        = "radial_axis";
        public const string ArchetypeRadialStar        = "radial_star";
        public const string ArchetypeIrregularRiver    = "irregular_river";
        public const string ArchetypeManhattanGridPark = "manhattan_grid_park";

        /// <summary>
        /// Generates a validated, deterministic <see cref="CityData"/> for <paramref name="genParams"/>
        /// and <paramref name="seed"/>. Re-rolls the sub-seed via <see cref="Rng.Fork(int)"/> up to
        /// <see cref="GenParams.MaxRetries"/> times if A* validation fails, then throws.
        /// </summary>
        public static CityData Generate(GenParams genParams, int seed, PhysicsConfig physics = null)
        {
            if (genParams == null) throw new ArgumentNullException(nameof(genParams));
            if (!TryResolveArchetype(genParams.ArchetypeId, out LandmarkOverlay overlay, out float minStep, out float maxStep))
                throw new ArgumentException($"Unsupported archetype '{genParams.ArchetypeId}'.", nameof(genParams));

            if (physics == null)
                physics = new PhysicsConfig();

            var rootRng = new Rng(seed);
            int retries = genParams.MaxRetries > 0 ? genParams.MaxRetries : 1;

            for (int attempt = 0; attempt < retries; attempt++)
            {
                Rng attemptRng = rootRng.Fork(attempt);
                CityData candidate = TryGenerateCity(genParams, overlay, minStep, maxStep, attemptRng);
                if (candidate != null && ValidateCity(candidate, genParams, physics))
                    return candidate;
            }

            throw new InvalidOperationException(
                $"CityGenerator failed to generate a solvable city for '{genParams.ArchetypeId}' " +
                $"after {retries} attempts (seed {seed}).");
        }

        private static bool TryResolveArchetype(
            string archetypeId,
            out LandmarkOverlay overlay,
            out float minStreetStep,
            out float maxStreetStep)
        {
            switch (archetypeId)
            {
                case ArchetypeOrganicGridParks:
                    overlay = LandmarkOverlay.Bangalore;
                    minStreetStep = 7f;
                    maxStreetStep = 11f;
                    return true;
                case ArchetypePeninsulaCoast:
                    overlay = LandmarkOverlay.Mumbai;
                    minStreetStep = 6.5f;
                    maxStreetStep = 9.5f;
                    return true;
                case ArchetypeRadialAxis:
                    overlay = LandmarkOverlay.Delhi;
                    minStreetStep = 7.5f;
                    maxStreetStep = 11.5f;
                    return true;
                case ArchetypeRadialStar:
                    overlay = LandmarkOverlay.Paris;
                    minStreetStep = 7f;
                    maxStreetStep = 10.5f;
                    return true;
                case ArchetypeIrregularRiver:
                    overlay = LandmarkOverlay.London;
                    minStreetStep = 7f;
                    maxStreetStep = 12f;
                    return true;
                case ArchetypeManhattanGridPark:
                    overlay = LandmarkOverlay.NewYork;
                    minStreetStep = 7f;
                    maxStreetStep = 9f;
                    return true;
                default:
                    overlay = null;
                    minStreetStep = 0f;
                    maxStreetStep = 0f;
                    return false;
            }
        }

        private static CityData TryGenerateCity(
            GenParams genParams,
            LandmarkOverlay overlay,
            float minStreetStep,
            float maxStreetStep,
            Rng rng)
        {
            int width = genParams.MapSize.X;
            int height = genParams.MapSize.Y;
            if (width < 12 || height < 12)
                return null;

            // 1. Street skeleton & 2. Blocks (filtered by archetype landmark overlay)
            List<RectF> blocks;
            if (genParams.ArchetypeId == ArchetypeManhattanGridPark)
            {
                blocks = BuildRotatedManhattanBlocks(width, height, minStreetStep, overlay);
            }
            else
            {
                List<float> xStreets = BuildStreetLines(2f, width - 2f, minStreetStep, maxStreetStep, rng.Fork(1));
                List<float> yStreets = BuildStreetLines(2f, height - 2f, minStreetStep, maxStreetStep, rng.Fork(2));
                blocks = BuildBlocks(xStreets, yStreets, width, height, overlay);
            }

            // 3. 1–4 building rects per block according to density
            List<RectF> buildings = PopulateBuildings(blocks, genParams.BuildingDensity, rng.Fork(3));

            // 4. No-fly zones
            List<NoFlyZone> zones = PlaceNoFlyZones(width, height, genParams.NoFlyZones, rng.Fork(4));

            // 5. Start/goal pads with min route length & pad separation
            var prelimCity = new CityData(
                genParams.MapSize,
                buildings,
                zones,
                new List<DroneSpec>(genParams.Drones),
                genParams.WindDirection,
                genParams.WindStrength);
            var prelimGrid = new HazardGrid(prelimCity);

            List<DroneSpec> drones = PlaceDronePads(
                width, height, genParams.Drones, genParams.MinRouteLength,
                genParams.SafetyMargin, prelimGrid, rng.Fork(5));

            if (drones == null)
                return null;

            return new CityData(
                genParams.MapSize,
                buildings,
                zones,
                drones,
                genParams.WindDirection,
                genParams.WindStrength);
        }

        private static List<float> BuildStreetLines(
            float start,
            float end,
            float minStep,
            float maxStep,
            Rng rng)
        {
            var lines = new List<float> { start };
            float pos = start;
            while (pos < end - minStep)
            {
                float step = rng.NextFloat(minStep, maxStep);
                pos += step;
                if (pos < end - 4f)
                    lines.Add(pos);
            }
            lines.Add(end);
            return lines;
        }

        private static List<RectF> BuildBlocks(
            List<float> xStreets,
            List<float> yStreets,
            int width,
            int height,
            LandmarkOverlay overlay)
        {
            const float streetHalfWidth = 1.1f;
            var blocks = new List<RectF>();

            for (int ix = 0; ix < xStreets.Count - 1; ix++)
            {
                float x0 = xStreets[ix] + streetHalfWidth;
                float x1 = xStreets[ix + 1] - streetHalfWidth;
                if (x1 - x0 < 3f) continue;

                for (int iy = 0; iy < yStreets.Count - 1; iy++)
                {
                    float y0 = yStreets[iy] + streetHalfWidth;
                    float y1 = yStreets[iy + 1] - streetHalfWidth;
                    if (y1 - y0 < 3f) continue;

                    var block = new RectF(new Vec2(x0, y0), new Vec2(x1, y1));
                    if (!OverlapsOverlay(block, width, height, overlay))
                        blocks.Add(block);
                }
            }

            return blocks;
        }

        private static List<RectF> BuildRotatedManhattanBlocks(
            int width,
            int height,
            float gridStep,
            LandmarkOverlay overlay)
        {
            const float angleRad = 29f * MathF.PI / 180f;
            float cos = MathF.Cos(angleRad);
            float sin = MathF.Sin(angleRad);
            float cx = width * 0.5f;
            float cy = height * 0.5f;
            float halfW = gridStep * 0.34f;
            float maxExtent = MathF.Sqrt(width * width + height * height) * 0.55f;

            var blocks = new List<RectF>();
            for (float u = -maxExtent; u <= maxExtent; u += gridStep)
            {
                for (float v = -maxExtent; v <= maxExtent; v += gridStep * 1.25f)
                {
                    float wx = cx + u * cos - v * sin;
                    float wy = cy + u * sin + v * cos;

                    if (wx - halfW < 2.5f || wx + halfW > width - 2.5f ||
                        wy - halfW < 2.5f || wy + halfW > height - 2.5f)
                        continue;

                    var block = new RectF(
                        new Vec2(wx - halfW, wy - halfW),
                        new Vec2(wx + halfW, wy + halfW));

                    if (!OverlapsOverlay(block, width, height, overlay))
                        blocks.Add(block);
                }
            }

            return blocks;
        }

        private static bool OverlapsOverlay(RectF block, int width, int height, LandmarkOverlay overlay)
        {
            if (overlay?.KeepOutRectsNormalized == null)
                return false;

            for (int i = 0; i < overlay.KeepOutRectsNormalized.Length; i++)
            {
                RectF norm = overlay.KeepOutRectsNormalized[i];
                float minX = norm.Min.X * width;
                float minY = norm.Min.Y * height;
                float maxX = norm.Max.X * width;
                float maxY = norm.Max.Y * height;

                if (block.Max.X > minX && block.Min.X < maxX &&
                    block.Max.Y > minY && block.Min.Y < maxY)
                    return true;
            }

            return false;
        }

        private static List<RectF> PopulateBuildings(List<RectF> blocks, float density, Rng rng)
        {
            var buildings = new List<RectF>();
            if (blocks.Count == 0 || density <= 0f)
                return buildings;

            for (int i = 0; i < blocks.Count; i++)
            {
                if (!rng.NextBool(density))
                    continue;

                AddBlockBuildings(blocks[i], rng, buildings);
            }

            // Ensure at least one block has buildings when density > 0.
            if (buildings.Count == 0 && blocks.Count > 0)
                AddBlockBuildings(blocks[rng.NextInt(0, blocks.Count)], rng, buildings);

            return buildings;
        }

        private static void AddBlockBuildings(RectF block, Rng rng, List<RectF> output)
        {
            const float alley = 0.75f;
            float w = block.Max.X - block.Min.X;
            float h = block.Max.Y - block.Min.Y;
            int count = rng.NextInt(1, 5); // 1 to 4 buildings

            if (count == 1 || (w < 5f && h < 5f))
            {
                TryAddRect(block.Min.X, block.Min.Y, block.Max.X, block.Max.Y, output);
                return;
            }

            if (count == 2)
            {
                if (w >= h)
                {
                    float midX = (block.Min.X + block.Max.X) * 0.5f;
                    TryAddRect(block.Min.X, block.Min.Y, midX - alley * 0.5f, block.Max.Y, output);
                    TryAddRect(midX + alley * 0.5f, block.Min.Y, block.Max.X, block.Max.Y, output);
                }
                else
                {
                    float midY = (block.Min.Y + block.Max.Y) * 0.5f;
                    TryAddRect(block.Min.X, block.Min.Y, block.Max.X, midY - alley * 0.5f, output);
                    TryAddRect(block.Min.X, midY + alley * 0.5f, block.Max.X, block.Max.Y, output);
                }
                return;
            }

            float mx = (block.Min.X + block.Max.X) * 0.5f;
            float my = (block.Min.Y + block.Max.Y) * 0.5f;
            TryAddRect(block.Min.X, block.Min.Y, mx - alley * 0.5f, my - alley * 0.5f, output);
            TryAddRect(mx + alley * 0.5f, block.Min.Y, block.Max.X, my - alley * 0.5f, output);
            if (count == 3)
            {
                TryAddRect(block.Min.X, my + alley * 0.5f, block.Max.X, block.Max.Y, output);
            }
            else
            {
                TryAddRect(block.Min.X, my + alley * 0.5f, mx - alley * 0.5f, block.Max.Y, output);
                TryAddRect(mx + alley * 0.5f, my + alley * 0.5f, block.Max.X, block.Max.Y, output);
            }
        }

        private static void TryAddRect(float x0, float y0, float x1, float y1, List<RectF> output)
        {
            if (x1 - x0 >= 1.5f && y1 - y0 >= 1.5f)
                output.Add(new RectF(new Vec2(x0, y0), new Vec2(x1, y1)));
        }

        private static List<NoFlyZone> PlaceNoFlyZones(int width, int height, int count, Rng rng)
        {
            var zones = new List<NoFlyZone>(count);
            for (int i = 0; i < count; i++)
            {
                int typeId = rng.NextInt(0, 4);
                bool isCircle = rng.NextBool(0.6f);
                if (isCircle)
                {
                    float r = rng.NextFloat(2.0f, 3.2f);
                    float cx = rng.NextFloat(5f + r, width - 5f - r);
                    float cy = rng.NextFloat(5f + r, height - 5f - r);
                    zones.Add(new NoFlyZone(new Vec2(cx, cy), r, typeId));
                }
                else
                {
                    float zw = rng.NextFloat(3.0f, 5.0f);
                    float zh = rng.NextFloat(3.0f, 5.0f);
                    float x0 = rng.NextFloat(5f, width - 5f - zw);
                    float y0 = rng.NextFloat(5f, height - 5f - zh);
                    zones.Add(new NoFlyZone(new RectF(new Vec2(x0, y0), new Vec2(x0 + zw, y0 + zh)), typeId));
                }
            }
            return zones;
        }

        private static List<DroneSpec> PlaceDronePads(
            int width,
            int height,
            int droneCount,
            float minRouteLength,
            float safetyMargin,
            HazardGrid grid,
            Rng rng)
        {
            const float edgeMargin = 2.5f;
            const float minPadSeparation = 4.0f;
            float minEuclidean = minRouteLength * 0.75f;

            var placedCenters = new List<Vec2>(droneCount * 2);
            var drones = new List<DroneSpec>(droneCount);

            for (int d = 0; d < droneCount; d++)
            {
                bool found = false;
                for (int tries = 0; tries < 100; tries++)
                {
                    var start = new Vec2(
                        rng.NextFloat(edgeMargin, width - edgeMargin),
                        rng.NextFloat(edgeMargin, height - edgeMargin));
                    if (grid.IsBlocked(start, safetyMargin) || TooCloseToPads(start, placedCenters, minPadSeparation))
                        continue;

                    var goal = new Vec2(
                        rng.NextFloat(edgeMargin, width - edgeMargin),
                        rng.NextFloat(edgeMargin, height - edgeMargin));
                    if (grid.IsBlocked(goal, safetyMargin) || TooCloseToPads(goal, placedCenters, minPadSeparation))
                        continue;

                    float dist = Vec2.Distance(start, goal);
                    if (dist < minPadSeparation || dist < minEuclidean)
                        continue;

                    placedCenters.Add(start);
                    placedCenters.Add(goal);
                    drones.Add(new DroneSpec(new Pad(start), new Pad(goal)));
                    found = true;
                    break;
                }

                if (!found)
                    return null;
            }

            return drones;
        }

        private static bool TooCloseToPads(Vec2 candidate, List<Vec2> existing, float minSep)
        {
            float minSepSq = minSep * minSep;
            for (int i = 0; i < existing.Count; i++)
            {
                if ((candidate - existing[i]).LengthSq < minSepSq)
                    return true;
            }
            return false;
        }

        private static bool ValidateCity(CityData city, GenParams genParams, PhysicsConfig physics)
        {
            var grid = new HazardGrid(city);
            for (int i = 0; i < city.Drones.Count; i++)
            {
                DroneSpec spec = city.Drones[i];
                List<Vec2> path = AStar.FindPath(
                    city, grid, spec.Start.Center, spec.Goal.Center,
                    physics, genParams.SafetyMargin);
                if (path == null)
                    return false;

                PathMetrics metrics = PathMetrics.Measure(path, physics, city.WindDirection, 0f, 1f);
                if (metrics.Length < genParams.MinRouteLength)
                    return false;
            }

            return true;
        }
    }
}
