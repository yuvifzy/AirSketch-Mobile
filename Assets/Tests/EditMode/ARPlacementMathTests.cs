#if UNITY_5_3_OR_NEWER
using AirSketch.Sim.Core;
using AirSketch.View;
using NUnit.Framework;
using UnityEngine;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public sealed class ARPlacementMathTests
    {
        private const float ProjectionTolerance = 1e-4f;
        private const float RayDistance = 5f;
        private const float ExpectedMapX = 2f;
        private const float ExpectedMapY = 3f;
        private const float RotationDegrees = 90f;
        private const float MapScale = ARPlacementMath.DefaultScale;

        [TestCase(ARPlacementMath.MinScale - 1f, ARPlacementMath.MinScale)]
        [TestCase(ARPlacementMath.DefaultScale, ARPlacementMath.DefaultScale)]
        [TestCase(ARPlacementMath.MaxScale + 1f, ARPlacementMath.MaxScale)]
        public void ClampScale_ConstrainsScale(float input, float expected)
        {
            Assert.That(ARPlacementMath.ClampScale(input), Is.EqualTo(expected).Within(1e-6f));
        }

        [Test]
        public void PlaceCityAtPose_CentersScaledRotatedMapOnPlaneHit()
        {
            Vector3 planeCenter = new Vector3(1.2f, 0f, -0.8f);
            Quaternion planeRotation = Quaternion.Euler(0f, 20f, 0f);
            Vector2 mapSize = new Vector2(40f, 24f);
            float scale = 0.02f;
            float twist = 70f;

            ARCityPlacement placement = ARPlacementMath.PlaceCityAtPose(
                planeCenter, planeRotation, mapSize, scale, twist);
            Vector3 localCenter = new Vector3(mapSize.x * 0.5f, 0f, mapSize.y * 0.5f) * placement.Scale;
            Vector3 worldCenter = placement.Position + placement.Rotation * localCenter;

            Assert.That(Vector3.Distance(worldCenter, planeCenter), Is.LessThan(1e-5f));
            Assert.That(
                Quaternion.Angle(placement.Rotation, planeRotation * Quaternion.AngleAxis(twist, Vector3.up)),
                Is.LessThan(1e-4f));
        }

        [Test]
        public void ScaleFromPinchAndAddTwist_ClampAndWrapGestures()
        {
            Assert.That(ARPlacementMath.ScaleFromPinch(0.02f, 100f, 150f), Is.EqualTo(0.03f).Within(1e-6f));
            Assert.That(ARPlacementMath.ScaleFromPinch(0.02f, 100f, 10000f), Is.EqualTo(ARPlacementMath.MaxScale).Within(1e-6f));
            Assert.That(ARPlacementMath.AddTwist(350f, 20f), Is.EqualTo(10f).Within(1e-6f));
        }

        [Test]
        public void TryProjectRayToMap_HitsMapPlane_ReturnsCellCoordinates()
        {
            Vector3 mapPlanePoint = new Vector3(1f, 2f, 3f);
            Vector3 expectedLocalPoint = new Vector3(ExpectedMapX, 0f, ExpectedMapY);
            Vector3 worldHit = mapPlanePoint + expectedLocalPoint * MapScale;
            Vector3 rayOrigin = worldHit + Vector3.up * RayDistance;

            bool hit = ARPlacementMath.TryProjectRayToMap(
                rayOrigin, Vector3.down, mapPlanePoint, Vector3.up,
                Quaternion.identity, MapScale, out Vec2 mapPoint);

            Assert.That(hit, Is.True);
            Assert.That(mapPoint.X, Is.EqualTo(ExpectedMapX).Within(ProjectionTolerance));
            Assert.That(mapPoint.Y, Is.EqualTo(ExpectedMapY).Within(ProjectionTolerance));
        }

        [Test]
        public void TryProjectRayToMap_ParallelRay_ReturnsFalse()
        {
            bool hit = ARPlacementMath.TryProjectRayToMap(
                Vector3.up * RayDistance, Vector3.right, Vector3.zero, Vector3.up,
                Quaternion.identity, MapScale, out Vec2 mapPoint);

            Assert.That(hit, Is.False);
            Assert.That(mapPoint, Is.EqualTo(Vec2.Zero));
        }

        [Test]
        public void TryProjectRayToMap_RayPointingAway_ReturnsFalse()
        {
            bool hit = ARPlacementMath.TryProjectRayToMap(
                Vector3.up * RayDistance, Vector3.up, Vector3.zero, Vector3.up,
                Quaternion.identity, MapScale, out Vec2 mapPoint);

            Assert.That(hit, Is.False);
            Assert.That(mapPoint, Is.EqualTo(Vec2.Zero));
        }

        [Test]
        public void TryProjectRayToMap_RotatedPlane_ReturnsMapLocalCoordinates()
        {
            Vector3 mapPlanePoint = new Vector3(1f, 2f, 3f);
            Quaternion mapRotation = Quaternion.AngleAxis(RotationDegrees, Vector3.forward);
            Vector3 normal = mapRotation * Vector3.up;
            Vector3 localOffset = new Vector3(ExpectedMapX, 0f, ExpectedMapY) * MapScale;
            Vector3 worldHit = mapPlanePoint + mapRotation * localOffset;
            Vector3 rayOrigin = worldHit + normal * RayDistance;

            bool hit = ARPlacementMath.TryProjectRayToMap(
                rayOrigin, -normal, mapPlanePoint, normal,
                mapRotation, MapScale, out Vec2 mapPoint);

            Assert.That(hit, Is.True);
            Assert.That(mapPoint.X, Is.EqualTo(ExpectedMapX).Within(ProjectionTolerance));
            Assert.That(mapPoint.Y, Is.EqualTo(ExpectedMapY).Within(ProjectionTolerance));
        }

        [Test]
        public void ClampScale_RejectsNonFiniteValues()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => ARPlacementMath.ClampScale(float.NaN));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => ARPlacementMath.ClampScale(float.PositiveInfinity));
        }
    }

    [TestFixture]
    public sealed class ARPointerToMapTests
    {
        private const float AboveHorizonFraction = 0.9f;
        private const float CameraHeight = 2f;
        private const float CenterCameraPitchDegrees = 90f;
        private const float HorizonCameraPitchDegrees = 10f;
        private const float CameraYawDegrees = 0f;
        private const float CameraRollDegrees = 0f;
        private const float CameraFieldOfViewDegrees = 60f;
        private const float MapOriginX = 1f;
        private const float MapOriginY = 0f;
        private const float MapOriginZ = -1f;
        private const float ExpectedCellX = 2f;
        private const float ExpectedCellY = 3f;
        private const float ProjectionTolerance = 1e-4f;
        private const float MapScale = ARPlacementMath.DefaultScale;

        private GameObject _cameraObject;
        private GameObject _mapObject;
        private GameObject _pointerObject;
        private Camera _camera;
        private ARPointerToMap _pointer;

        [SetUp]
        public void SetUp()
        {
            _mapObject = new GameObject("ARPointerToMapTest_Map");
            _mapObject.transform.position = new Vector3(MapOriginX, MapOriginY, MapOriginZ);
            _mapObject.transform.localScale = Vector3.one * MapScale;

            _cameraObject = new GameObject("ARPointerToMapTest_Camera");
            _camera = _cameraObject.AddComponent<Camera>();
            _camera.fieldOfView = CameraFieldOfViewDegrees;

            _pointerObject = new GameObject("ARPointerToMapTest_Pointer");
            _pointer = _pointerObject.AddComponent<ARPointerToMap>();
            _pointer.Initialize(_camera, _mapObject.transform);
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_pointerObject);
            UnityEngine.Object.DestroyImmediate(_cameraObject);
            UnityEngine.Object.DestroyImmediate(_mapObject);
        }

        [Test]
        public void TryGetMapPoint_ScreenCenterHit_ReturnsExpectedCell()
        {
            SetCameraAtExpectedCell(CenterCameraPitchDegrees);
            Vector2 screenCenter = _camera.pixelRect.center;

            bool hit = _pointer.TryGetMapPoint(screenCenter, out Vec2 mapPoint);

            Assert.That(hit, Is.True);
            Assert.That(mapPoint.X, Is.EqualTo(ExpectedCellX).Within(ProjectionTolerance));
            Assert.That(mapPoint.Y, Is.EqualTo(ExpectedCellY).Within(ProjectionTolerance));
        }

        [Test]
        public void TryGetMapPoint_TouchAboveHorizon_ReturnsFalse()
        {
            SetCameraAtExpectedCell(HorizonCameraPitchDegrees);
            Vector2 aboveHorizonTouch = new Vector2(
                _camera.pixelRect.center.x,
                _camera.pixelRect.y + _camera.pixelRect.height * AboveHorizonFraction);

            bool hit = _pointer.TryGetMapPoint(aboveHorizonTouch, out Vec2 mapPoint);

            Assert.That(hit, Is.False);
            Assert.That(mapPoint, Is.EqualTo(Vec2.Zero));
        }

        private void SetCameraAtExpectedCell(float pitchDegrees)
        {
            _camera.transform.SetPositionAndRotation(
                new Vector3(
                    MapOriginX + ExpectedCellX * MapScale,
                    CameraHeight,
                    MapOriginZ + ExpectedCellY * MapScale),
                Quaternion.Euler(pitchDegrees, CameraYawDegrees, CameraRollDegrees));
        }
    }
}
#endif
