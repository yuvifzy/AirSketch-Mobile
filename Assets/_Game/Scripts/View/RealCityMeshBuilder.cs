using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirSketch.View
{
    public readonly struct RealCityMeshStats
    {
        public readonly int BuildingCount;
        public readonly int SkippedBuildingCount;
        public readonly int BuildingTriangles;
        public readonly int RoadTriangles;
        public readonly int ParkTriangles;
        public readonly int WaterTriangles;
        public readonly int GroundTriangles;
        public readonly int TotalVertices;

        public RealCityMeshStats(
            int buildingCount,
            int skippedBuildingCount,
            int buildingTriangles,
            int roadTriangles,
            int parkTriangles,
            int waterTriangles,
            int groundTriangles,
            int totalVertices)
        {
            BuildingCount = buildingCount;
            SkippedBuildingCount = skippedBuildingCount;
            BuildingTriangles = buildingTriangles;
            RoadTriangles = roadTriangles;
            ParkTriangles = parkTriangles;
            WaterTriangles = waterTriangles;
            GroundTriangles = groundTriangles;
            TotalVertices = totalVertices;
        }
    }

    public sealed class RealCityMeshResult
    {
        public readonly Mesh Buildings;
        public readonly Mesh Roads;
        public readonly Mesh Parks;
        public readonly Mesh Water;
        public readonly Mesh Ground;
        public readonly RealCityMeshStats Stats;

        public RealCityMeshResult(
            Mesh buildings,
            Mesh roads,
            Mesh parks,
            Mesh water,
            Mesh ground,
            RealCityMeshStats stats)
        {
            Buildings = buildings;
            Roads = roads;
            Parks = parks;
            Water = water;
            Ground = ground;
            Stats = stats;
        }
    }

    /// <summary>
    /// Converts a <see cref="RealMapLoadResult"/> into combined 3D Unity meshes
    /// (Buildings, Roads, Parks, Water, Ground) using metres (X east, Y up, Z north)
    /// centred at the map origin.
    /// </summary>
    public static class RealCityMeshBuilder
    {
        public const float HeightScale = 1.0f;

        private const float GroundY = 0.0f;
        private const float ParkY   = 0.02f;
        private const float WaterY  = 0.04f;
        private const float RoadY   = 0.06f;

        public static RealCityMeshResult Build(
            RealMapLoadResult map,
            MapTheme theme = null,
            float heightScale = HeightScale,
            float minBuildingHeightMeters = 0f)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (theme == null) theme = MapTheme.LightTheme;

            int totalVerts = 0;

            Mesh groundMesh = BuildGroundMesh(map, theme, out int groundTris, out int groundVerts);
            totalVerts += groundVerts;

            Mesh buildingsMesh = BuildBuildingsMesh(
                map.Buildings, theme, heightScale, minBuildingHeightMeters,
                out int builtCount, out int skippedCount, out int buildingTris, out int buildingVerts);
            totalVerts += buildingVerts;

            Mesh roadsMesh = BuildRoadsMesh(map.Roads, theme, out int roadTris, out int roadVerts);
            totalVerts += roadVerts;

            Mesh parksMesh = BuildShapesMesh("RealCityParks", map.Parks, ParkY, theme.Park, out int parkTris, out int parkVerts);
            totalVerts += parkVerts;

            Mesh waterMesh = BuildShapesMesh("RealCityWater", map.Water, WaterY, theme.Water, out int waterTris, out int waterVerts);
            totalVerts += waterVerts;

            var stats = new RealCityMeshStats(
                builtCount,
                skippedCount,
                buildingTris,
                roadTris,
                parkTris,
                waterTris,
                groundTris,
                totalVerts);

            return new RealCityMeshResult(buildingsMesh, roadsMesh, parksMesh, waterMesh, groundMesh, stats);
        }

        private static Mesh BuildGroundMesh(
            RealMapLoadResult map,
            MapTheme theme,
            out int triCount,
            out int vertCount)
        {
            float halfW = (float)map.WidthMeters * 0.5f;
            float halfH = (float)map.HeightMeters * 0.5f;

            var verts = new List<Vector3>(4)
            {
                new Vector3(-halfW, GroundY, -halfH),
                new Vector3(-halfW, GroundY,  halfH),
                new Vector3( halfW, GroundY,  halfH),
                new Vector3( halfW, GroundY, -halfH)
            };
            var colors = new List<Color32>(4)
            {
                theme.Ground, theme.Ground, theme.Ground, theme.Ground
            };
            var indices = new List<int>(6) { 0, 1, 2, 0, 2, 3 };

            triCount = 2;
            vertCount = 4;
            return FinalizeMesh("RealCityGround", verts, colors, indices);
        }

        private static Mesh BuildBuildingsMesh(
            IReadOnlyList<RealMapBuilding> buildings,
            MapTheme theme,
            float heightScale,
            float minBuildingHeightMeters,
            out int builtCount,
            out int skippedCount,
            out int triCount,
            out int vertCount)
        {
            var verts = new List<Vector3>(8192);
            var colors = new List<Color32>(8192);
            var indices = new List<int>(16384);

            var cleaned = new List<RealMapPoint>(64);
            var polyTris = new List<int>(192);

            builtCount = 0;
            skippedCount = 0;

            const float sunX = 0.6f;
            const float sunZ = 0.8f;

            if (buildings != null)
            {
                for (int i = 0; i < buildings.Count; i++)
                {
                    RealMapBuilding b = buildings[i];
                    if (b == null || !PolygonTriangulator.TryTriangulate(b.Ring, cleaned, polyTris, out _))
                    {
                        skippedCount++;
                        continue;
                    }

                    if (b.HeightMeters <= 0d)
                    {
                        skippedCount++;
                        continue;
                    }

                    float h = Mathf.Max(minBuildingHeightMeters, (float)b.HeightMeters * heightScale);

                    builtCount++;
                    theme.GetBuildingColors(b.Id, out Color32 roofCol, out Color32 wallCol);

                    // 1. Roof (flip CCW 2D winding -> CW in XZ for +Y normal)
                    int roofBase = verts.Count;
                    for (int v = 0; v < cleaned.Count; v++)
                    {
                        verts.Add(new Vector3((float)cleaned[v].X, h, (float)cleaned[v].Y));
                        colors.Add(roofCol);
                    }
                    for (int t = 0; t < polyTris.Count; t += 3)
                    {
                        indices.Add(roofBase + polyTris[t]);
                        indices.Add(roofBase + polyTris[t + 2]);
                        indices.Add(roofBase + polyTris[t + 1]);
                    }

                    // 2. Walls (one quad per CCW edge, outward normals, directional brightness + base AO)
                    int edgeCount = cleaned.Count;
                    for (int e = 0; e < edgeCount; e++)
                    {
                        RealMapPoint p0 = cleaned[e];
                        RealMapPoint p1 = cleaned[(e + 1) % edgeCount];

                        float ex = (float)(p1.X - p0.X);
                        float ez = (float)(p1.Y - p0.Y);
                        float len = Mathf.Sqrt(ex * ex + ez * ez);
                        float dirFactor = 1f;
                        if (len > 1e-5f)
                        {
                            // Outward normal in XZ for CCW edge is (ez, -ex) / len
                            float dot = (ez * sunX - ex * sunZ) / len;
                            dirFactor = 1f + dot * theme.WallDirectionalContrast;
                        }

                        Color32 wallTopCol = MapTheme.ScaleColor(wallCol, dirFactor);
                        Color32 wallBaseCol = MapTheme.ScaleColor(wallTopCol, theme.WallBaseAoFactor);

                        int vBase = verts.Count;
                        verts.Add(new Vector3((float)p0.X, 0f, (float)p0.Y));
                        verts.Add(new Vector3((float)p1.X, 0f, (float)p1.Y));
                        verts.Add(new Vector3((float)p1.X, h,  (float)p1.Y));
                        verts.Add(new Vector3((float)p0.X, h,  (float)p0.Y));

                        colors.Add(wallBaseCol);
                        colors.Add(wallBaseCol);
                        colors.Add(wallTopCol);
                        colors.Add(wallTopCol);

                        indices.Add(vBase);
                        indices.Add(vBase + 3);
                        indices.Add(vBase + 2);

                        indices.Add(vBase);
                        indices.Add(vBase + 2);
                        indices.Add(vBase + 1);
                    }
                }
            }

            triCount = indices.Count / 3;
            vertCount = verts.Count;
            return FinalizeMesh("RealCityBuildings", verts, colors, indices);
        }

        private static Mesh BuildRoadsMesh(
            IReadOnlyList<RealMapRoad> roads,
            MapTheme theme,
            out int triCount,
            out int vertCount)
        {
            var verts = new List<Vector3>(4096);
            var colors = new List<Color32>(4096);
            var indices = new List<int>(8192);

            if (roads != null)
            {
                for (int i = 0; i < roads.Count; i++)
                {
                    RealMapRoad road = roads[i];
                    if (road == null || road.Points == null || road.Points.Count < 2)
                        continue;

                    float halfW = Mathf.Max(0.25f, (float)road.WidthMeters * 0.5f);
                    IReadOnlyList<RealMapPoint> pts = road.Points;

                    for (int s = 0; s < pts.Count - 1; s++)
                    {
                        float ax = (float)pts[s].X;
                        float az = (float)pts[s].Y;
                        float bx = (float)pts[s + 1].X;
                        float bz = (float)pts[s + 1].Y;

                        float dx = bx - ax;
                        float dz = bz - az;
                        float len = Mathf.Sqrt(dx * dx + dz * dz);
                        if (len < 1e-4f) continue;

                        float px = -dz / len * halfW;
                        float pz = dx / len * halfW;

                        int vBase = verts.Count;
                        verts.Add(new Vector3(ax - px, RoadY, az - pz));
                        verts.Add(new Vector3(ax + px, RoadY, az + pz));
                        verts.Add(new Vector3(bx + px, RoadY, bz + pz));
                        verts.Add(new Vector3(bx - px, RoadY, bz - pz));

                        colors.Add(theme.Road);
                        colors.Add(theme.Road);
                        colors.Add(theme.Road);
                        colors.Add(theme.Road);

                        indices.Add(vBase);
                        indices.Add(vBase + 1);
                        indices.Add(vBase + 2);

                        indices.Add(vBase);
                        indices.Add(vBase + 2);
                        indices.Add(vBase + 3);
                    }
                }
            }

            triCount = indices.Count / 3;
            vertCount = verts.Count;
            return FinalizeMesh("RealCityRoads", verts, colors, indices);
        }

        private static Mesh BuildShapesMesh(
            string meshName,
            IReadOnlyList<RealMapShape> shapes,
            float y,
            Color32 color,
            out int triCount,
            out int vertCount)
        {
            var verts = new List<Vector3>(1024);
            var colors = new List<Color32>(1024);
            var indices = new List<int>(2048);

            var cleaned = new List<RealMapPoint>(64);
            var polyTris = new List<int>(192);

            if (shapes != null)
            {
                for (int i = 0; i < shapes.Count; i++)
                {
                    RealMapShape shape = shapes[i];
                    if (shape == null || shape.Parts == null) continue;

                    for (int p = 0; p < shape.Parts.Count; p++)
                    {
                        RealMapPart part = shape.Parts[p];
                        if (part == null || !PolygonTriangulator.TryTriangulate(part.Ring, cleaned, polyTris, out _))
                            continue;

                        int vBase = verts.Count;
                        for (int v = 0; v < cleaned.Count; v++)
                        {
                            verts.Add(new Vector3((float)cleaned[v].X, y, (float)cleaned[v].Y));
                            colors.Add(color);
                        }

                        for (int t = 0; t < polyTris.Count; t += 3)
                        {
                            indices.Add(vBase + polyTris[t]);
                            indices.Add(vBase + polyTris[t + 2]);
                            indices.Add(vBase + polyTris[t + 1]);
                        }
                    }
                }
            }

            triCount = indices.Count / 3;
            vertCount = verts.Count;
            return FinalizeMesh(meshName, verts, colors, indices);
        }

        private static float ComputeTintFactor(string id, float range)
        {
            if (string.IsNullOrEmpty(id) || range <= 0f)
                return 1f;

            uint hash = 2166136261u;
            for (int i = 0; i < id.Length; i++)
            {
                hash ^= id[i];
                hash *= 16777619u;
            }
            float normalized = (hash & 0xFFFFu) / 65535f; // [0, 1]
            return 1f + (normalized * 2f - 1f) * range;
        }

        private static Color32 ApplyMultiplier(Color32 c, float m)
        {
            return new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * m), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * m), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * m), 0, 255),
                c.a);
        }

        private static Mesh FinalizeMesh(
            string name,
            List<Vector3> verts,
            List<Color32> colors,
            List<int> indices)
        {
            var mesh = new Mesh
            {
                name = name,
                indexFormat = IndexFormat.UInt32
            };
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
