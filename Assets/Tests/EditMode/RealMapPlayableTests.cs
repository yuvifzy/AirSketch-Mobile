using System;
using System.IO;
using System.Reflection;
using AirSketch.App;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Scoring;
using AirSketch.View;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AirSketch.Tests.EditMode
{
    public sealed class RealMapPlayableTests
    {
        [TestCase(0.5625f, "Portrait 9:16")]
        [TestCase(0.4615f, "Portrait 9:19.5")]
        [TestCase(1.7778f, "Landscape 16:9")]
        public void FitCamera_CentersMapAndFitsWidth(float aspect, string label)
        {
            const float width = 500f;
            const float height = 900f;
            const float fov = TopDownCameraFitter.RealMapDefaultFov;
            const float tilt = TopDownCameraFitter.RealMapTiltDegrees;

            TopDownCameraFitter.FitCamera(width, height, aspect, fov, tilt, out Vector3 pos, out Quaternion rot);

            var camGo = new GameObject("TestFitCam");
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = false;
                cam.fieldOfView = fov;
                cam.aspect = aspect;
                cam.nearClipPlane = 1f;
                cam.farClipPlane = 3000f;
                camGo.transform.SetPositionAndRotation(pos, rot);

                Vector3 centerVp = cam.WorldToViewportPoint(Vector3.zero);
                Assert.That(centerVp.x, Is.EqualTo(0.5f).Within(1e-3f), $"{label} center X");
                Assert.That(centerVp.y, Is.EqualTo(0.5f).Within(1e-3f), $"{label} center Y");
                Assert.That(centerVp.z, Is.GreaterThan(0f), $"{label} in front of camera");

                Vector3 leftVp = cam.WorldToViewportPoint(new Vector3(-width * 0.5f, 0f, 0f));
                Vector3 rightVp = cam.WorldToViewportPoint(new Vector3(width * 0.5f, 0f, 0f));
                Assert.That(leftVp.x, Is.EqualTo(0f).Within(1e-3f), $"{label} left edge");
                Assert.That(rightVp.x, Is.EqualTo(1f).Within(1e-3f), $"{label} right edge");
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void RealMapPointer_MapsScreenCenterToGridCenter_AndRejectsAboveHorizonRay()
        {
            var go = new GameObject("TestRealMapPointerRig");
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.orthographic = false;
                cam.fieldOfView = TopDownCameraFitter.RealMapDefaultFov;
                cam.aspect = 0.5625f;
                cam.pixelRect = new Rect(0f, 0f, 1080f, 1920f);
                TopDownCameraFitter.FitCamera(500f, 900f, cam.aspect, cam.fieldOfView,
                    TopDownCameraFitter.RealMapTiltDegrees, out Vector3 pos, out Quaternion rot);
                go.transform.SetPositionAndRotation(pos, rot);

                var pointer = go.AddComponent<RealMapPointer>();
                pointer.Initialize(cam, 500f, 900f, RealMapLoader.CellSizeMeters);

                // Ray straight through map centre (0, 0, 0) should hit grid centre (50, 90)
                var centerRay = new Ray(pos, (Vector3.zero - pos).normalized);
                Assert.That(pointer.TryProjectRay(centerRay, out Vec2 gridCenter), Is.True);
                Assert.That(gridCenter.X, Is.EqualTo(50f).Within(1e-2f));
                Assert.That(gridCenter.Y, Is.EqualTo(90f).Within(1e-2f));

                // Ray pointing above horizon (+Y) must return false
                var aboveHorizonRay = new Ray(pos, new Vector3(0f, 0.4f, 1f).normalized);
                Assert.That(pointer.TryProjectRay(aboveHorizonRay, out _), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Session_PicksRealMapPointerForId11_AndMap2DPointerForId1_AndLevels1To10Unchanged()
        {
            Type sessionType = Type.GetType("AirSketch.UI.GameplaySessionController, Assembly-CSharp");
            Assert.That(sessionType, Is.Not.Null, "GameplaySessionController type should exist in Assembly-CSharp.");

            var go = new GameObject("TestSessionRig");
            try
            {
                var map2d = go.AddComponent<Map2DPointer>();
                var realPtr = go.AddComponent<RealMapPointer>();
                Component session = go.AddComponent(sessionType);

                MethodInfo cfg = sessionType.GetMethod("Configure");
                Assert.That(cfg, Is.Not.Null);
                cfg.Invoke(session, new object[]
                {
                    null, go, null, null, map2d, null, null, null, null,
                    null, null, null, null, null, null, realPtr
                });

                MethodInfo selectPtr = sessionType.GetMethod("SelectPointerForLevel");
                Assert.That(selectPtr, Is.Not.Null);

                object p11 = selectPtr.Invoke(session, new object[] { 11, false });
                object p1 = selectPtr.Invoke(session, new object[] { 1, false });

                Assert.That(p11, Is.SameAs(realPtr));
                Assert.That(p1, Is.SameAs(map2d));

                for (int id = 1; id <= 10; id++)
                {
                    LevelDef def = LevelLoader.Load(id);
                    Assert.That(def.Id, Is.EqualTo(id));
                    Assert.That(LevelLoader.IsRealMapLevel(id), Is.False);
                }

                LevelDef l11 = LevelLoader.Load(11);
                LevelDef l12 = LevelLoader.Load(12);
                Assert.That(l11.Name, Is.EqualTo("Electronic City"));
                Assert.That(l12.Name, Is.EqualTo("HSR Layout"));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [TestCase(11, "electronic-city")]
        [TestCase(12, "hsr-layout")]
        public void RealCities_LogTotalTriangleCount(int levelId, string slug)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            RealMapLoadResult map = RealMapLoader.LoadRegistered(levelId, projectRoot, 1, new PhysicsConfig());
            RealCityMeshResult res = RealCityMeshBuilder.Build(map);
            try
            {
                RealCityMeshStats s = res.Stats;
                int totalTris = s.BuildingTriangles + s.RoadTriangles + s.ParkTriangles + s.WaterTriangles + s.GroundTriangles;
                Debug.Log($"[RealCity] {slug}: TotalTriangles={totalTris} (B={s.BuildingTriangles}, R={s.RoadTriangles}, P={s.ParkTriangles}, W={s.WaterTriangles}, G={s.GroundTriangles})");
                Assert.That(totalTris, Is.GreaterThan(0));
            }
            finally
            {
                if (res.Buildings != null) Object.DestroyImmediate(res.Buildings);
                if (res.Roads != null) Object.DestroyImmediate(res.Roads);
                if (res.Parks != null) Object.DestroyImmediate(res.Parks);
                if (res.Water != null) Object.DestroyImmediate(res.Water);
                if (res.Ground != null) Object.DestroyImmediate(res.Ground);
            }
        }
    }
}
