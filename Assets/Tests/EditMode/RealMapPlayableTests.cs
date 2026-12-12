using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using AirSketch.App;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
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
                    null, null, null, null, null, null, realPtr, null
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

        [TestCase(9f / 16f, "9:16")]
        [TestCase(9f / 20f, "9:20")]
        public void FitCameraCover_FourCornerRaysHitExtendedGround(float aspect, string label)
        {
            const float width = 500f;
            const float height = 900f;
            float extHalfW = width * 0.5f * RealCityView.ExtendedGroundScale;
            float extHalfH = height * 0.5f * RealCityView.ExtendedGroundScale;

            TopDownCameraFitter.FitCameraCover(
                width, height, aspect,
                TopDownCameraFitter.RealMapDefaultFov,
                TopDownCameraFitter.RealMapTiltDegrees,
                new Vector3(-150f, 0f, -250f),
                new Vector3(150f, 0f, 250f),
                TopDownCameraFitter.SafeTopFraction,
                TopDownCameraFitter.SafeBottomFraction,
                out Vector3 pos, out Quaternion rot);

            var camGo = new GameObject("TestCoverCam");
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = false;
                cam.fieldOfView = TopDownCameraFitter.RealMapDefaultFov;
                cam.aspect = aspect;
                cam.nearClipPlane = 1f;
                cam.farClipPlane = 6000f;
                camGo.transform.SetPositionAndRotation(pos, rot);

                var groundPlane = new Plane(Vector3.up, new Vector3(0f, -0.05f, 0f));
                Vector3[] corners =
                {
                    new Vector3(0f, 0f, 0f),
                    new Vector3(1f, 0f, 0f),
                    new Vector3(0f, 1f, 0f),
                    new Vector3(1f, 1f, 0f)
                };

                for (int i = 0; i < 4; i++)
                {
                    Ray ray = cam.ViewportPointToRay(corners[i]);
                    Assert.That(groundPlane.Raycast(ray, out float enter), Is.True, $"{label} corner {i} missed plane");
                    Vector3 hit = ray.GetPoint(enter);
                    Assert.That(Mathf.Abs(hit.x), Is.LessThanOrEqualTo(extHalfW), $"{label} corner {i} X out of extended ground");
                    Assert.That(Mathf.Abs(hit.z), Is.LessThanOrEqualTo(extHalfH), $"{label} corner {i} Z out of extended ground");
                }
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }
        }

        [TestCase(11, 9f / 16f)]
        [TestCase(11, 9f / 20f)]
        [TestCase(12, 9f / 16f)]
        [TestCase(12, 9f / 20f)]
        public void FitCameraCover_BothPadsProjectInsideSafeScreenRect(int levelId, float aspect)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            RealMapLoadResult map = RealMapLoader.LoadRegistered(levelId, projectRoot, 1, new PhysicsConfig());

            var pads = new List<Vector3>(2);
            RealCityView.CollectPadWorldPositions(map, pads);
            Assert.That(pads.Count, Is.EqualTo(2));

            TopDownCameraFitter.FitCameraCover(
                (float)map.WidthMeters, (float)map.HeightMeters, aspect,
                TopDownCameraFitter.RealMapDefaultFov,
                TopDownCameraFitter.RealMapTiltDegrees,
                pads,
                TopDownCameraFitter.SafeTopFraction,
                TopDownCameraFitter.SafeBottomFraction,
                out Vector3 pos, out Quaternion rot);

            var camGo = new GameObject("TestSafePadCam");
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = false;
                cam.fieldOfView = TopDownCameraFitter.RealMapDefaultFov;
                cam.aspect = aspect;
                cam.nearClipPlane = 1f;
                cam.farClipPlane = 6000f;
                camGo.transform.SetPositionAndRotation(pos, rot);

                for (int i = 0; i < pads.Count; i++)
                {
                    Vector3 vp = cam.WorldToViewportPoint(pads[i]);
                    Assert.That(vp.z, Is.GreaterThan(0f));
                    Assert.That(vp.x, Is.InRange(0.04f, 0.96f), $"Pad {i} vpX={vp.x}");
                    Assert.That(vp.y, Is.InRange(TopDownCameraFitter.SafeBottomFraction, 1f - TopDownCameraFitter.SafeTopFraction),
                        $"Pad {i} vpY={vp.y}");
                }
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void MapTheme_GroundRoadParkWater_ArePairwiseDistinct()
        {
            const float minThemeColorDistance = 0.30f;
            MapTheme t = MapTheme.LightTheme;
            Color[] cols = { t.Ground, t.Road, t.Park, t.Water };
            string[] names = { "Ground", "Road", "Park", "Water" };

            for (int i = 0; i < cols.Length; i++)
            {
                for (int j = i + 1; j < cols.Length; j++)
                {
                    float dr = cols[i].r - cols[j].r;
                    float dg = cols[i].g - cols[j].g;
                    float db = cols[i].b - cols[j].b;
                    float dist = Mathf.Sqrt(dr * dr + dg * dg + db * db);
                    Assert.That(dist, Is.GreaterThanOrEqualTo(minThemeColorDistance),
                        $"{names[i]} vs {names[j]} distance {dist:F3} < {minThemeColorDistance}");
                }
            }
        }

        [Test]
        public void Levels1To10_CameraAndCityViewUntouched_AndHeightScaleOnlyOnRealMaps()
        {
            Assert.That(RealCityView.HeightScale, Is.EqualTo(1.6f));
            Assert.That(RealCityView.MinBuildingHeightMeters, Is.EqualTo(8.0f));
            Assert.That(RealCityMeshBuilder.HeightScale, Is.EqualTo(1.0f));

            var go = new GameObject("TestProcCity");
            try
            {
                var cam = go.AddComponent<Camera>();
                var fitter = go.AddComponent<TopDownCameraFitter>();
                fitter.Fit(new GridPos(24, 36));
                Assert.That(cam.orthographic, Is.True);
                Assert.That(cam.transform.rotation.eulerAngles.x, Is.EqualTo(90f).Within(1e-3f));

                var cityView = go.AddComponent<CityView>();
                CityData city = CityGenerator.Generate(new GenParams(new GridPos(24, 36), 1, 10f, 1, 0.15f, Vec2.Right, 0f, "organic_grid_parks"), 1);
                cityView.Build(city);
                var mr = go.GetComponent<MeshRenderer>();
                Assert.That(mr.sharedMaterial, Is.Not.Null);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ZoomPanCamera_ClampsZoomAndPanWithin9x20Screen()
        {
            const float width = 500f;
            const float height = 900f;
            const float aspect = 9f / 20f;
            const float fov = TopDownCameraFitter.RealMapDefaultFov;
            const float tilt = TopDownCameraFitter.RealMapTiltDegrees;

            ZoomPanState state = ZoomPanCamera.CreateInitial(0f, 0f, 1000f, width, aspect, fov);

            // Zoom far in -> clamped to MinDistance (120m visible width)
            ZoomPanCamera.ApplyZoom(ref state, 0.05f, width, height, aspect, fov, tilt);
            Assert.That(state.Distance, Is.EqualTo(state.MinDistance).Within(1e-3f));

            // Zoom far out -> clamped to MaxDistance
            ZoomPanCamera.ApplyZoom(ref state, 50f, width, height, aspect, fov, tilt);
            Assert.That(state.Distance, Is.EqualTo(state.MaxDistance).Within(1e-3f));

            // Zoom to mid and pan wildly -> map edges stay inside/covering screen
            ZoomPanCamera.ApplyZoom(ref state, 0.5f, width, height, aspect, fov, tilt);
            ZoomPanCamera.ApplyPan(ref state, 5000f, -5000f, width, height, aspect, fov, tilt);

            float tanHalfV = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
            float visHalfW = state.Distance * tanHalfV * aspect;
            Assert.That(Mathf.Abs(state.TargetX) + visHalfW, Is.LessThanOrEqualTo(width * 0.5f + 1e-2f));
        }

        [Test]
        public void SecondTouch_EndsStrokeCleanlyWithoutAddingPoint()
        {
            Assert.That(PathDrawingController.EvaluateStrokeInput(false, 1, true, true, false),
                Is.EqualTo(StrokeInputAction.Begin));
            Assert.That(PathDrawingController.EvaluateStrokeInput(true, 1, false, true, false),
                Is.EqualTo(StrokeInputAction.Continue));
            Assert.That(PathDrawingController.EvaluateStrokeInput(true, 2, false, true, false),
                Is.EqualTo(StrokeInputAction.End));
            Assert.That(PathDrawingController.EvaluateStrokeInput(false, 2, true, true, false),
                Is.EqualTo(StrokeInputAction.None));
        }

        [Test]
        public void MarkerAndLineSize_StayAboveMinPixelSizeAtMinAndMaxZoom()
        {
            const float fov = TopDownCameraFitter.RealMapDefaultFov;
            const float screenH = 1920f;
            const float aspect = 9f / 20f;

            ZoomPanCamera.ComputeDistanceBounds(500f, aspect, fov, 1100f, out float minD, out float maxD);
            float[] dists = { minD, maxD };

            for (int i = 0; i < dists.Length; i++)
            {
                float d = dists[i];
                float worldPerPx = (2f * d * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad)) / screenH;

                float padRadius = Mathf.Max(RealCityView.PadVisualRadiusMeters,
                    RealCityView.ComputeMinWorldRadius(d, fov, screenH, RealCityView.MinPadScreenPixels));
                float padDiameterPx = (padRadius * 2f) / worldPerPx;
                Assert.That(padDiameterPx, Is.GreaterThanOrEqualTo(40f - 1e-2f));

                float lineHalfW = PathDrawingController.ComputeMinPathWorldHalfWidth(d, fov, screenH, 5f, 0.18f);
                float lineWidthPx = (lineHalfW * 5f * 2f) / worldPerPx;
                Assert.That(lineWidthPx, Is.GreaterThanOrEqualTo(5f - 1e-2f));
            }
        }

        [TestCase(11, 9f / 20f)]
        [TestCase(11, 9f / 16f)]
        [TestCase(12, 9f / 20f)]
        [TestCase(12, 9f / 16f)]
        public void FitCameraCover_PutsBothPadsBetweenHudHeights_WithRealHudFractions(int levelId, float aspect)
        {
            const float screenH = 1920f;
            const float topHudPx = 126f + 12f;
            const float botHudPx = 112f + 14f;
            float safeTop = topHudPx / screenH;
            float safeBot = botHudPx / screenH;

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            RealMapLoadResult map = RealMapLoader.LoadRegistered(levelId, projectRoot, 1, new PhysicsConfig());
            var pads = new List<Vector3>(2);
            RealCityView.CollectPadWorldPositions(map, pads);

            TopDownCameraFitter.FitCameraCover(
                (float)map.WidthMeters, (float)map.HeightMeters, aspect,
                TopDownCameraFitter.RealMapDefaultFov,
                TopDownCameraFitter.RealMapTiltDegrees,
                pads, safeTop, safeBot, out Vector3 pos, out Quaternion rot);

            var camGo = new GameObject("TestHudSafeCam");
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = false;
                cam.fieldOfView = TopDownCameraFitter.RealMapDefaultFov;
                cam.aspect = aspect;
                cam.nearClipPlane = 1f;
                cam.farClipPlane = 6000f;
                camGo.transform.SetPositionAndRotation(pos, rot);

                for (int i = 0; i < pads.Count; i++)
                {
                    Vector3 vp = cam.WorldToViewportPoint(pads[i]);
                    Assert.That(vp.y, Is.InRange(safeBot, 1f - safeTop));
                }
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }
        }

        [TestCase(11)]
        [TestCase(12)]
        public void DefaultView_FramesBothPadsAndStraightLineBetweenHudPanels_At9x20(int levelId)
        {
            const float aspect = 9f / 20f;
            const float screenH = 1920f;
            const float safeTop = (126f + 12f) / screenH;
            const float safeBot = (112f + 14f) / screenH;

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            RealMapLoadResult map = RealMapLoader.LoadRegistered(levelId, projectRoot, 1, new PhysicsConfig());
            var pads = new List<Vector3>(2);
            RealCityView.CollectPadWorldPositions(map, pads);
            Assert.That(pads.Count, Is.EqualTo(2));

            TopDownCameraFitter.FitCameraCover(
                (float)map.WidthMeters, (float)map.HeightMeters, aspect,
                TopDownCameraFitter.RealMapDefaultFov,
                TopDownCameraFitter.RealMapTiltDegrees,
                pads, safeTop, safeBot, out Vector3 pos, out Quaternion rot);

            var camGo = new GameObject("TestDefaultViewCam");
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = false;
                cam.fieldOfView = TopDownCameraFitter.RealMapDefaultFov;
                cam.aspect = aspect;
                cam.nearClipPlane = 1f;
                cam.farClipPlane = 40000f;
                camGo.transform.SetPositionAndRotation(pos, rot);

                // Both pads and the straight line between them are inside the HUD-free area
                for (int s = 0; s <= 10; s++)
                {
                    Vector3 pt = Vector3.Lerp(pads[0], pads[1], s / 10f);
                    Vector3 vp = cam.WorldToViewportPoint(pt);
                    Assert.That(vp.z, Is.GreaterThan(0f));
                    Assert.That(vp.x, Is.InRange(0f, 1f), $"Segment t={s / 10f:0.0} vpX={vp.x}");
                    Assert.That(vp.y, Is.InRange(safeBot, 1f - safeTop), $"Segment t={s / 10f:0.0} vpY={vp.y}");
                }

                // Each pad >= 40 screen pixels wide
                float d = Vector3.Distance(pos, (pads[0] + pads[1]) * 0.5f);
                float worldPerPx = (2f * d * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)) / screenH;
                float padDiameterPx = (RealCityView.PadVisualRadiusMeters * 2f) / worldPerPx;
                Assert.That(padDiameterPx, Is.GreaterThanOrEqualTo(40f));

                // All 4 screen corners hit extended ground (no empty bands)
                float extHalfW = (float)map.WidthMeters * 0.5f * RealCityView.ExtendedGroundScale;
                float extHalfH = (float)map.HeightMeters * 0.5f * RealCityView.ExtendedGroundScale;
                var extPlane = new Plane(Vector3.up, new Vector3(0f, -0.05f, 0f));
                Vector3[] corners = { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 1, 0) };
                for (int c = 0; c < 4; c++)
                {
                    Ray ray = cam.ViewportPointToRay(corners[c]);
                    Assert.That(extPlane.Raycast(ray, out float enter), Is.True);
                    Vector3 hit = ray.GetPoint(enter);
                    Assert.That(Mathf.Abs(hit.x), Is.LessThanOrEqualTo(extHalfW));
                    Assert.That(Mathf.Abs(hit.z), Is.LessThanOrEqualTo(extHalfH));
                }
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }
        }

        [TestCase(false, TestName = "PathContinuation_2DLevel_ResumeAndRejectElsewhere")]
        [TestCase(true, TestName = "PathContinuation_RealMapLevel_ResumeAndRejectElsewhere")]
        public void PathContinuation_LiftAndResumeAtEndHandle_WorksOn2DAndRealMap(bool useRealMap)
        {
            var camGo = new GameObject("TestPathContCam");
            var drawerGo = new GameObject("TestPathContDrawer");
            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.pixelRect = new Rect(0f, 0f, 1080f, 1920f);
                cam.aspect = 1080f / 1920f;

                var physics = new PhysicsConfig();
                CityData city;
                IPointerToMap pointer;
                float cellScale = 1f;
                Vector3 simOrigin = Vector3.zero;
                PhysicsConfig.WeatherPreset weather;
                float safetyMargin;

                if (useRealMap)
                {
                    string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                    RealMapLoadResult map = RealMapLoader.LoadRegistered(11, projectRoot, 1, physics);
                    city = map.City;
                    weather = map.Weather;
                    safetyMargin = physics.DroneRadius;
                    cellScale = map.CellSizeMeters;
                    simOrigin = new Vector3(-(float)map.WidthMeters * 0.5f, 0f, -(float)map.HeightMeters * 0.5f);

                    var pads = new List<Vector3>(2);
                    RealCityView.CollectPadWorldPositions(map, pads);
                    TopDownCameraFitter.FitCameraCover(
                        (float)map.WidthMeters, (float)map.HeightMeters, cam.aspect,
                        TopDownCameraFitter.RealMapDefaultFov,
                        TopDownCameraFitter.RealMapTiltDegrees,
                        pads, 0.10f, 0.10f, out Vector3 cPos, out Quaternion cRot);

                    cam.orthographic = false;
                    cam.fieldOfView = TopDownCameraFitter.RealMapDefaultFov;
                    cam.nearClipPlane = 1f;
                    cam.farClipPlane = 40000f;
                    camGo.transform.SetPositionAndRotation(cPos, cRot);

                    var realPtr = drawerGo.AddComponent<RealMapPointer>();
                    realPtr.Initialize(cam, (float)map.WidthMeters, (float)map.HeightMeters, cellScale);
                    pointer = realPtr;
                }
                else
                {
                    weather = PhysicsConfig.GetPreset("clear");
                    safetyMargin = 1.5f;
                    city = CityGenerator.Generate(new GenParams(new GridPos(24, 36), 1, 10f, 1, 0.1f, Vec2.Right, 0f, "organic_grid_parks"), 1);
                    cam.orthographic = true;
                    TopDownCameraFitter.ComputeFit(city.MapSize, cam.aspect, 3f, 50f, out Vector3 cPos, out float ortho);
                    cam.orthographicSize = ortho;
                    camGo.transform.SetPositionAndRotation(cPos, Quaternion.Euler(90f, 0f, 0f));

                    var ptr2d = drawerGo.AddComponent<Map2DPointer>();
                    ptr2d.Initialize(cam, drawerGo.transform);
                    pointer = ptr2d;
                }

                drawerGo.transform.position = simOrigin;
                drawerGo.transform.localScale = Vector3.one * cellScale;

                var refs = ReferenceMetrics.Compute(city, physics, weather, safetyMargin);
                var drawer = drawerGo.AddComponent<PathDrawingController>();
                drawer.Initialize(city, refs, 1.6f, physics, weather, pointer);
                drawer.SetRealMapMode(useRealMap, cam);

                DroneSpec spec = city.Drones[0];
                Vec2 dir = (spec.Goal.Center - spec.Start.Center).Normalized;
                Vec2 perp = new Vec2(-dir.Y, dir.X);
                Vec2 midPt = spec.Start.Center + (spec.Goal.Center - spec.Start.Center) * 0.35f;
                // Offset nextPt laterally so RDP does not collapse collinear points
                Vec2 nextPt = spec.Start.Center + (spec.Goal.Center - spec.Start.Center) * 0.70f + perp * 6f;

                Vector2 startScreen = cam.WorldToScreenPoint(drawerGo.transform.TransformPoint(new Vector3(spec.Start.Center.X, 0.12f, spec.Start.Center.Y)));
                Vector2 midScreen = cam.WorldToScreenPoint(drawerGo.transform.TransformPoint(new Vector3(midPt.X, 0.12f, midPt.Y)));
                Vector2 nextScreen = cam.WorldToScreenPoint(drawerGo.transform.TransformPoint(new Vector3(nextPt.X, 0.12f, nextPt.Y)));

                float offset = useRealMap ? PathDrawingController.DrawingOffsetPixels : 0f;

                // 1. Begin stroke at start pad, append midPt, lift finger
                Assert.That(drawer.TryBeginOrResumeStroke(startScreen - new Vector2(0f, offset), cam), Is.True);
                Assert.That(drawer.TryAppendStrokePoint(midScreen - new Vector2(0f, offset)), Is.True);
                drawer.EndStroke();

                int countAfterFirst = drawer.GetPaths()[0].Count;
                Assert.That(countAfterFirst, Is.EqualTo(2));

                // 2. Touch elsewhere (> 44 px from end handle) -> does nothing, pulses handle
                Vector2 farScreen = new Vector2(midScreen.x + 120f, midScreen.y + 120f);
                Assert.That(drawer.TryBeginOrResumeStroke(farScreen, cam), Is.False);
                Assert.That(drawer.IsDrawing, Is.False);
                Assert.That(drawer.IsHandlePulsing, Is.True);
                Assert.That(drawer.GetPaths()[0].Count, Is.EqualTo(countAfterFirst));

                // 3. Touch actual position of end-handle -> resumes & appends nextPt
                Vec2 endPt = drawer.GetPaths()[0][countAfterFirst - 1];
                Vector2 endHandleScreen = cam.WorldToScreenPoint(drawerGo.transform.TransformPoint(new Vector3(endPt.X, 0.12f, endPt.Y)));
                Assert.That(drawer.TryBeginOrResumeStroke(endHandleScreen, cam), Is.True);
                Assert.That(drawer.IsDrawing, Is.True);
                Assert.That(drawer.TryAppendStrokePoint(nextScreen - new Vector2(0f, offset)), Is.True);
                drawer.EndStroke();

                IReadOnlyList<Vec2> finalPath = drawer.GetPaths()[0];
                Assert.That(finalPath.Count, Is.GreaterThan(countAfterFirst));
                Assert.That(Vec2.Distance(finalPath[finalPath.Count - 1], nextPt), Is.LessThan(1f));
            }
            finally
            {
                Object.DestroyImmediate(drawerGo);
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void RealMapCamera_PitchIsAtLeast60Degrees()
        {
            Assert.That(TopDownCameraFitter.RealMapTiltDegrees, Is.EqualTo(78f));
            TopDownCameraFitter.FitCameraCover(
                500f, 900f, 9f / 20f,
                TopDownCameraFitter.RealMapDefaultFov,
                TopDownCameraFitter.RealMapTiltDegrees,
                new Vector3(-50f, 0f, -50f),
                new Vector3(50f, 0f, 50f),
                0.10f, 0.10f, out _, out Quaternion rot);
            Assert.That(rot.eulerAngles.x, Is.GreaterThanOrEqualTo(60f));
        }
    }
}
