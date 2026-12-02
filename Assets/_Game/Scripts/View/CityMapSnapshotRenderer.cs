using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirSketch.View
{
    /// <summary>
    /// Offscreen snapshot renderer that reuses <see cref="CityView"/> and <see cref="PathMeshBuilder"/>
    /// to render Briefing, Results, and Compare maps into a <see cref="RenderTexture"/> on demand.
    /// Zero per-frame cost (camera renders once per call and is immediately disabled).
    /// </summary>
    public sealed class CityMapSnapshotRenderer : IDisposable
    {
        private static readonly Vector3 RigOrigin = new Vector3(10000f, 0f, 10000f);

        private GameObject _rigRoot;
        private CityView _cityView;
        private Camera _camera;
        private RenderTexture _rt;

        private readonly List<GameObject> _overlayGos = new List<GameObject>(8);
        private readonly List<Mesh> _overlayMeshes = new List<Mesh>(8);
        private Material _ribbonMat;
        private Material _chevronMat;
        private Material _waypointMat;

        private readonly List<Vector3> _verts = new List<Vector3>(1024);
        private readonly List<Vector2> _uvs = new List<Vector2>(512);
        private readonly List<Color32> _colors = new List<Color32>(1024);
        private readonly List<int> _indices = new List<int>(2048);

        public RenderTexture Render(
            CityData city,
            int resolution = 512,
            float weatherWindStrength = 0f,
            IReadOnlyList<IReadOnlyList<Vec2>> youPaths = null,
            ReferenceMetrics refMetrics = null)
        {
            if (city == null) return null;
            EnsureRig(resolution);

            _rigRoot.SetActive(true);
            _cityView.SetAnimated(false);
            _cityView.Build(city, weatherWindStrength);

            ClearPathOverlays();
            if (refMetrics != null)
            {
                for (int i = 0; i < refMetrics.Count; i++)
                    AddPathOverlay(refMetrics[i].Path, CityMeshBuilder.GreenColor, 0.11f, 0.22f);
            }
            if (CountDrawablePaths(youPaths) > 0)
            {
                for (int i = 0; i < youPaths.Count; i++)
                    AddPathOverlay(youPaths[i], CityMeshBuilder.BlueColor, 0.135f, 0.22f);
            }

            float halfW = city.MapSize.X * 0.5f;
            float halfH = city.MapSize.Y * 0.5f;
            _camera.transform.localPosition = new Vector3(halfW, 20f, halfH);
            _camera.orthographicSize = Mathf.Max(halfW, halfH) + 0.6f;
            _camera.backgroundColor = CityMeshBuilder.CreamColor;
            _camera.targetTexture = _rt;
            _camera.Render();

            ClearPathOverlays();
            _rigRoot.SetActive(false);
            return _rt;
        }

        public static int CountDrawablePaths(IReadOnlyList<IReadOnlyList<Vec2>> paths)
        {
            if (paths == null) return 0;

            int count = 0;
            for (int i = 0; i < paths.Count; i++)
            {
                IReadOnlyList<Vec2> path = paths[i];
                if (path != null && path.Count >= 2)
                    count++;
            }

            return count;
        }

        private void EnsureRig(int resolution)
        {
            if (_rt == null || _rt.width != resolution || _rt.height != resolution)
            {
                if (_rt != null) _rt.Release();
                _rt = new RenderTexture(resolution, resolution, 16, RenderTextureFormat.ARGB32)
                {
                    name = "CitySnapshotRT",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                _rt.Create();
            }

            if (_rigRoot != null) return;

            _rigRoot = new GameObject("CitySnapshotRig")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            _rigRoot.transform.position = RigOrigin;

            var cityGo = new GameObject("SnapshotCityView");
            cityGo.transform.SetParent(_rigRoot.transform, false);
            _cityView = cityGo.AddComponent<CityView>();

            var camGo = new GameObject("SnapshotCamera");
            camGo.transform.SetParent(_rigRoot.transform, false);
            camGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            _camera = camGo.AddComponent<Camera>();
            _camera.enabled = false;
            _camera.orthographic = true;
            _camera.aspect = 1f;
            _camera.nearClipPlane = 0.1f;
            _camera.farClipPlane = 50f;
            _camera.clearFlags = CameraClearFlags.SolidColor;

            _ribbonMat = CityMeshBuilder.CreateVertexColorMaterial();
            _chevronMat = CityMeshBuilder.CreateSpriteMaterial(
                Resources.Load<Texture2D>("Visuals/Chevron"), Color.white);
            _waypointMat = CityMeshBuilder.CreateSpriteMaterial(
                Resources.Load<Texture2D>("Visuals/WaypointRing"), Color.white);
        }

        private void AddPathOverlay(IReadOnlyList<Vec2> path, Color32 color, float y, float halfWidth)
        {
            if (path == null || path.Count < 2) return;

            var ribbonMesh = CreateOverlayMesh("SnapshotRibbon", _ribbonMat);
            PathMeshBuilder.BuildRibbonAndGlow(
                ribbonMesh, path, null, color, halfWidth, y, _verts, _colors, _indices);

            var chevMesh = CreateOverlayMesh("SnapshotChevrons", _chevronMat);
            PathMeshBuilder.BuildChevrons(
                chevMesh, path, 2.6f, 0.42f, y + 0.01f,
                new Color32(0x11, 0x11, 0x11, 215), _verts, _uvs, _colors, _indices);

            var wpMesh = CreateOverlayMesh("SnapshotWaypoints", _waypointMat);
            PathMeshBuilder.BuildWaypoints(
                wpMesh, path, 0.24f, y + 0.014f,
                new Color32(0x11, 0x11, 0x11, 220), _verts, _uvs, _colors, _indices);
        }

        private Mesh CreateOverlayMesh(string name, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_rigRoot.transform, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mf.sharedMesh = mesh;
            mr.sharedMaterial = mat;
            _overlayGos.Add(go);
            _overlayMeshes.Add(mesh);
            return mesh;
        }

        private void ClearPathOverlays()
        {
            for (int i = 0; i < _overlayMeshes.Count; i++)
                if (_overlayMeshes[i] != null) UnityEngine.Object.Destroy(_overlayMeshes[i]);
            for (int i = 0; i < _overlayGos.Count; i++)
                if (_overlayGos[i] != null) UnityEngine.Object.Destroy(_overlayGos[i]);
            _overlayMeshes.Clear();
            _overlayGos.Clear();
        }

        public void Dispose()
        {
            ClearPathOverlays();
            if (_ribbonMat != null) UnityEngine.Object.Destroy(_ribbonMat);
            if (_chevronMat != null) UnityEngine.Object.Destroy(_chevronMat);
            if (_waypointMat != null) UnityEngine.Object.Destroy(_waypointMat);
            if (_rigRoot != null) UnityEngine.Object.Destroy(_rigRoot);
            if (_rt != null)
            {
                _rt.Release();
                UnityEngine.Object.Destroy(_rt);
            }
            _rigRoot = null;
            _rt = null;
        }
    }
}
