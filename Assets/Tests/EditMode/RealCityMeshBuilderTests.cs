using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using AirSketch.Sim.City;
using AirSketch.Sim.Scoring;
using AirSketch.View;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace AirSketch.Tests.EditMode
{
    public sealed class RealCityMeshBuilderTests
    {
        [Test]
        public void Triangulator_AreaSumEqualsPolygonArea_SquareLAndConcaveU_BothWindings()
        {
            var square = new List<RealMapPoint>
            {
                new RealMapPoint(0, 0),
                new RealMapPoint(10, 0),
                new RealMapPoint(10, 10),
                new RealMapPoint(0, 10)
            };

            var lShape = new List<RealMapPoint>
            {
                new RealMapPoint(0, 0),
                new RealMapPoint(10, 0),
                new RealMapPoint(10, 4),
                new RealMapPoint(4, 4),
                new RealMapPoint(4, 10),
                new RealMapPoint(0, 10)
            };

            var uShape = new List<RealMapPoint>
            {
                new RealMapPoint(0, 0),
                new RealMapPoint(12, 0),
                new RealMapPoint(12, 10),
                new RealMapPoint(8, 10),
                new RealMapPoint(8, 3),
                new RealMapPoint(4, 3),
                new RealMapPoint(4, 10),
                new RealMapPoint(0, 10)
            };

            AssertTriangulationArea(square, 100d, "Square");
            AssertTriangulationArea(lShape, 64d, "L-shape");
            AssertTriangulationArea(uShape, 92d, "Concave U-shape");
        }

        [Test]
        public void BuildingOfKnownHeight_ProducesExactWallHeightAndOutwardNormals()
        {
            const double heightMeters = 24.5;
            var ring = new List<RealMapPoint>
            {
                new RealMapPoint(-5, -4),
                new RealMapPoint( 5, -4),
                new RealMapPoint( 5,  4),
                new RealMapPoint(-5,  4),
                new RealMapPoint(-5, -4)
            };

            RealMapLoadResult map = CreateSyntheticMap(
                500d, 900d,
                new[] { new RealMapBuilding("b1", ring, heightMeters, "measured") });

            RealCityMeshResult result = RealCityMeshBuilder.Build(map);
            try
            {
                Assert.That(result.Stats.BuildingCount, Is.EqualTo(1));
                Assert.That(result.Stats.SkippedBuildingCount, Is.EqualTo(0));
                Assert.That(result.Buildings.indexFormat, Is.EqualTo(IndexFormat.UInt32));

                Bounds b = result.Buildings.bounds;
                Assert.That(b.min.y, Is.EqualTo(0f).Within(1e-4f));
                Assert.That(b.max.y, Is.EqualTo((float)heightMeters * RealCityMeshBuilder.HeightScale).Within(1e-4f));

                // Verify wall normals point outward and roof normals point +Y.
                Vector3[] verts = result.Buildings.vertices;
                Vector3[] normals = result.Buildings.normals;
                int roofVertCount = 4;
                for (int i = 0; i < roofVertCount; i++)
                    Assert.That(normals[i].y, Is.GreaterThan(0.99f), "Roof normal should point +Y");

                for (int i = roofVertCount; i < verts.Length; i++)
                {
                    Vector3 n = normals[i];
                    Assert.That(Mathf.Abs(n.y), Is.LessThan(1e-4f), "Wall normal should be horizontal");
                    Vector2 outwardCheck = new Vector2(verts[i].x, verts[i].z);
                    Assert.That(Vector2.Dot(outwardCheck, new Vector2(n.x, n.z)), Is.GreaterThan(0f),
                        "Wall normal should point outward from building centre");
                }
            }
            finally
            {
                DestroyResult(result);
            }
        }

        [Test]
        public void GroundMesh_YIsUpAndBoundsMatch500x900CentredAtOrigin()
        {
            RealMapLoadResult map = CreateSyntheticMap(500d, 900d, Array.Empty<RealMapBuilding>());
            RealCityMeshResult result = RealCityMeshBuilder.Build(map);
            try
            {
                Bounds g = result.Ground.bounds;
                Assert.That(g.center.x, Is.EqualTo(0f).Within(1e-4f));
                Assert.That(g.center.y, Is.EqualTo(0f).Within(1e-4f));
                Assert.That(g.center.z, Is.EqualTo(0f).Within(1e-4f));
                Assert.That(g.size.x, Is.EqualTo(500f).Within(1e-4f));
                Assert.That(g.size.y, Is.EqualTo(0f).Within(1e-4f));
                Assert.That(g.size.z, Is.EqualTo(900f).Within(1e-4f));

                Vector3[] normals = result.Ground.normals;
                for (int i = 0; i < normals.Length; i++)
                    Assert.That(normals[i].y, Is.GreaterThan(0.99f));
            }
            finally
            {
                DestroyResult(result);
            }
        }

        [Test]
        public void DegenerateBuilding_IsSkippedAndCounted()
        {
            var validRing = new List<RealMapPoint>
            {
                new RealMapPoint(0, 0),
                new RealMapPoint(4, 0),
                new RealMapPoint(4, 4),
                new RealMapPoint(0, 4)
            };
            var degenerateRing = new List<RealMapPoint>
            {
                new RealMapPoint(0, 0),
                new RealMapPoint(5, 0),
                new RealMapPoint(10, 0)
            };

            RealMapLoadResult map = CreateSyntheticMap(
                500d, 900d,
                new[]
                {
                    new RealMapBuilding("valid", validRing, 12d, "test"),
                    new RealMapBuilding("degenerate", degenerateRing, 12d, "test"),
                    new RealMapBuilding("too-few", new List<RealMapPoint> { new RealMapPoint(0, 0), new RealMapPoint(1, 1) }, 12d, "test")
                });

            RealCityMeshResult result = RealCityMeshBuilder.Build(map);
            try
            {
                Assert.That(result.Stats.BuildingCount, Is.EqualTo(1));
                Assert.That(result.Stats.SkippedBuildingCount, Is.EqualTo(2));
            }
            finally
            {
                DestroyResult(result);
            }
        }

        [TestCase(11, "electronic-city")]
        [TestCase(12, "hsr-layout")]
        public void RealMaps_BuildAndLogTriangleTotalsAndBuildTime(int levelId, string expectedSlug)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            RealMapLoadResult map = RealMapLoader.LoadRegistered(levelId, projectRoot, droneCount: 1, physics: new PhysicsConfig());
            Assert.That(map.Slug, Is.EqualTo(expectedSlug));

            var sw = Stopwatch.StartNew();
            RealCityMeshResult result = RealCityMeshBuilder.Build(map);
            sw.Stop();

            try
            {
                RealCityMeshStats s = result.Stats;
                Debug.Log(
                    $"[RealCityMeshBuilder] {expectedSlug}: " +
                    $"Buildings={s.BuildingCount} (skipped={s.SkippedBuildingCount}), " +
                    $"BuildingTris={s.BuildingTriangles}, RoadTris={s.RoadTriangles}, " +
                    $"ParkTris={s.ParkTriangles}, WaterTris={s.WaterTriangles}, GroundTris={s.GroundTriangles}, " +
                    $"TotalVerts={s.TotalVertices}, BuildMs={sw.Elapsed.TotalMilliseconds:F2}");

                Assert.That(s.BuildingCount, Is.GreaterThan(0));
                Assert.That(s.BuildingTriangles, Is.GreaterThan(0));
                Assert.That(s.RoadTriangles, Is.GreaterThan(0));
                Assert.That(s.GroundTriangles, Is.EqualTo(2));
                Assert.That(result.Ground.bounds.size.x, Is.EqualTo((float)map.WidthMeters).Within(1e-3f));
                Assert.That(result.Ground.bounds.size.z, Is.EqualTo((float)map.HeightMeters).Within(1e-3f));
            }
            finally
            {
                DestroyResult(result);
            }
        }

        private static void AssertTriangulationArea(List<RealMapPoint> ccwRing, double expectedArea, string label)
        {
            var cleaned = new List<RealMapPoint>();
            var tris = new List<int>();

            Assert.That(PolygonTriangulator.TryTriangulate(ccwRing, cleaned, tris, out double ccwArea), Is.True, $"{label} CCW");
            Assert.That(ccwArea, Is.EqualTo(expectedArea).Within(1e-5), $"{label} CCW poly area");
            Assert.That(SumTriangleAreas(cleaned, tris), Is.EqualTo(expectedArea).Within(1e-5), $"{label} CCW tri sum");

            var cwRing = new List<RealMapPoint>(ccwRing);
            cwRing.Reverse();
            Assert.That(PolygonTriangulator.TryTriangulate(cwRing, cleaned, tris, out double cwArea), Is.True, $"{label} CW");
            Assert.That(cwArea, Is.EqualTo(expectedArea).Within(1e-5), $"{label} CW poly area");
            Assert.That(SumTriangleAreas(cleaned, tris), Is.EqualTo(expectedArea).Within(1e-5), $"{label} CW tri sum");
        }

        private static double SumTriangleAreas(List<RealMapPoint> verts, List<int> tris)
        {
            double total = 0d;
            for (int i = 0; i < tris.Count; i += 3)
            {
                RealMapPoint a = verts[tris[i]];
                RealMapPoint b = verts[tris[i + 1]];
                RealMapPoint c = verts[tris[i + 2]];
                total += Math.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) * 0.5d;
            }
            return total;
        }

        private static RealMapLoadResult CreateSyntheticMap(
            double widthMeters,
            double heightMeters,
            IReadOnlyList<RealMapBuilding> buildings)
        {
            // Load a minimal valid JSON via RealMapLoader or construct? RealMapLoadResult ctor is internal to Sim,
            // so build via RealMapLoader.LoadJson with synthetic buildings JSON.
            var sb = new System.Text.StringBuilder();
            sb.Append("{\"schemaVersion\":1,\"name\":\"Test\",\"centre\":{\"lat\":12.9,\"lon\":77.6},");
            sb.Append($"\"sizeMeters\":{{\"width\":{widthMeters},\"height\":{heightMeters}}},");
            sb.Append("\"buildings\":[");
            for (int i = 0; i < buildings.Count; i++)
            {
                if (i > 0) sb.Append(',');
                RealMapBuilding b = buildings[i];
                sb.Append($"{{\"id\":\"{b.Id}\",\"ring\":[");
                for (int j = 0; j < b.Ring.Count; j++)
                {
                    if (j > 0) sb.Append(',');
                    sb.Append($"{{\"x\":{b.Ring[j].X.ToString(System.Globalization.CultureInfo.InvariantCulture)},\"y\":{b.Ring[j].Y.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}");
                }
                sb.Append($"],\"height\":{b.HeightMeters.ToString(System.Globalization.CultureInfo.InvariantCulture)},\"heightSource\":\"{b.HeightSource}\"}}");
            }
            sb.Append("],\"roads\":[],\"parks\":[],\"water\":[]}");
            return RealMapLoader.LoadJson("electronic-city", sb.ToString(), "clear", 1, new PhysicsConfig());
        }

        private static void DestroyResult(RealCityMeshResult r)
        {
            if (r == null) return;
            if (r.Buildings != null) Object.DestroyImmediate(r.Buildings);
            if (r.Roads != null) Object.DestroyImmediate(r.Roads);
            if (r.Parks != null) Object.DestroyImmediate(r.Parks);
            if (r.Water != null) Object.DestroyImmediate(r.Water);
            if (r.Ground != null) Object.DestroyImmediate(r.Ground);
        }
    }
}
