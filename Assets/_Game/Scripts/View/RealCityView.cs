using System.Collections.Generic;
using AirSketch.Sim.City;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirSketch.View
{
    /// <summary>
    /// Renders a 3D real-map city (<see cref="RealMapLoadResult"/>) as 5 combined mesh groups
    /// (Buildings, Roads, Parks, Water, Ground), an extended surrounding ground quad,
    /// large pulsing start/goal pads with 60 m vertical light beams, and translucent no-fly zones.
    /// </summary>
    public sealed class RealCityView : MonoBehaviour
    {
        public const float HeightScale = 1.6f;
        public const float MinBuildingHeightMeters = 8.0f;
        public const float ExtendedGroundScale = 40.0f;
        public const float PadVisualRadiusMeters = 18.0f;
        public const float MinPadScreenPixels = 44.0f;
        public const float PadBeamHeightMeters = 60.0f;
        public const float PadBeamRadiusMeters = 2.4f;

        private static readonly string[] GroupNames =
        {
            "Buildings",
            "Roads",
            "Parks",
            "Water",
            "Ground"
        };

        private readonly MeshFilter[] _groupFilters = new MeshFilter[5];
        private readonly MeshRenderer[] _groupRenderers = new MeshRenderer[5];
        private readonly Material[] _fallbackMats = new Material[5];
        private MaterialPropertyBlock _propBlock;

        private MeshFilter _extGroundFilter;
        private MeshRenderer _extGroundRenderer;

        private MeshFilter _padsFilter;
        private MeshRenderer _padsRenderer;
        private MeshFilter _zonesFilter;
        private MeshRenderer _zonesRenderer;
        private Material _sharedUnlitMat;

        private readonly List<GameObject> _pulseRingGos = new List<GameObject>(6);
        private readonly List<MeshRenderer> _pulseRingRenderers = new List<MeshRenderer>(6);
        private readonly List<Color> _pulseRingColors = new List<Color>(6);
        private readonly List<Transform> _padMarkerTransforms = new List<Transform>(6);
        private Mesh _pulseRingMesh;
        private Camera _camera;

        public RealCityMeshStats LastStats { get; private set; }

        public void Build(RealMapLoadResult map, MapTheme theme = null)
        {
            if (map == null) return;
            if (theme == null) theme = MapTheme.LightTheme;

            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;

            EnsureChildren();

            RealCityMeshResult result = RealCityMeshBuilder.Build(
                map, theme, HeightScale, MinBuildingHeightMeters);
            LastStats = result.Stats;

            int totalTris = result.Stats.BuildingTriangles
                          + result.Stats.RoadTriangles
                          + result.Stats.ParkTriangles
                          + result.Stats.WaterTriangles
                          + result.Stats.GroundTriangles;
            Debug.Log(
                $"[RealCity] {map.Slug}: TotalTris={totalTris} " +
                $"(Buildings={result.Stats.BuildingTriangles}, Roads={result.Stats.RoadTriangles}, " +
                $"Parks={result.Stats.ParkTriangles}, Water={result.Stats.WaterTriangles}, Ground={result.Stats.GroundTriangles})");

            Mesh[] meshes = { result.Buildings, result.Roads, result.Parks, result.Water, result.Ground };
            for (int i = 0; i < 5; i++)
            {
                if (_groupFilters[i].sharedMesh != null)
                    DestroySafe(_groupFilters[i].sharedMesh);
                _groupFilters[i].sharedMesh = meshes[i];

                _propBlock.Clear();
                _propBlock.SetColor("_AmbientColor", theme.AmbientColor);
                _propBlock.SetFloat("_LightIntensity", theme.LightIntensity);
                _groupRenderers[i].SetPropertyBlock(_propBlock);
            }

            RebuildExtendedGround(map, theme);
            RebuildPadsAndZones(map, theme);
        }

        public static void CollectPadWorldPositions(RealMapLoadResult map, List<Vector3> outPositions)
        {
            outPositions.Clear();
            if (map == null || map.City == null || map.City.Drones == null) return;

            float cellSize = map.CellSizeMeters;
            float halfW = (float)map.WidthMeters * 0.5f;
            float halfH = (float)map.HeightMeters * 0.5f;

            for (int i = 0; i < map.City.Drones.Count; i++)
            {
                DroneSpec d = map.City.Drones[i];
                outPositions.Add(new Vector3(d.Start.Center.X * cellSize - halfW, 0f, d.Start.Center.Y * cellSize - halfH));
                outPositions.Add(new Vector3(d.Goal.Center.X * cellSize - halfW, 0f, d.Goal.Center.Y * cellSize - halfH));
            }
        }

        public static float ComputeMinWorldRadius(
            float cameraDistance,
            float fovDegrees,
            float screenHeight,
            float minPixels)
        {
            float safeH = Mathf.Max(1f, screenHeight);
            float worldPerPx = (2f * cameraDistance * Mathf.Tan(fovDegrees * 0.5f * Mathf.Deg2Rad)) / safeH;
            return 0.5f * minPixels * worldPerPx;
        }

        private void Update()
        {
            if (_camera == null) _camera = Camera.main;
            float t = Time.time;
            float padScaleFactor = 1f;
            if (_camera != null && !_camera.orthographic)
            {
                float dist = Vector3.Distance(_camera.transform.position, Vector3.zero);
                float minWorldR = ComputeMinWorldRadius(dist, _camera.fieldOfView, Screen.height, MinPadScreenPixels);
                padScaleFactor = Mathf.Max(1f, minWorldR / PadVisualRadiusMeters);
            }

            for (int i = 0; i < _padMarkerTransforms.Count; i++)
            {
                if (_padMarkerTransforms[i] != null)
                    _padMarkerTransforms[i].localScale = new Vector3(padScaleFactor, 1f, padScaleFactor);
            }

            if (_pulseRingGos.Count == 0 || _propBlock == null) return;

            for (int i = 0; i < _pulseRingGos.Count; i++)
            {
                GameObject go = _pulseRingGos[i];
                if (go == null) continue;
                float frac = Mathf.Repeat(t * 0.55f + i * 0.25f, 1f);
                float scale = padScaleFactor * Mathf.Lerp(1.0f, 1.55f, frac);
                go.transform.localScale = new Vector3(scale, 1f, scale);

                Color c = _pulseRingColors[i];
                c.a = (1f - frac) * 0.72f;
                _propBlock.Clear();
                _propBlock.SetColor("_Color", c);
                _pulseRingRenderers[i].SetPropertyBlock(_propBlock);
            }
        }

        private void EnsureChildren()
        {
            if (_propBlock == null)
                _propBlock = new MaterialPropertyBlock();

            Shader fallbackShader = Shader.Find("AirSketch/CityVertexColor")
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Sprites/Default");

            for (int i = 0; i < 5; i++)
            {
                if (_groupFilters[i] != null) continue;

                var go = new GameObject(GroupNames[i]);
                go.transform.SetParent(transform, false);
                _groupFilters[i] = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;

                Material mat = Resources.Load<Material>($"RealCity/Materials/{GroupNames[i]}");
                if (mat == null)
                {
                    mat = new Material(fallbackShader) { name = $"{GroupNames[i]}_Fallback" };
                    _fallbackMats[i] = mat;
                }
                mr.sharedMaterial = mat;
                _groupRenderers[i] = mr;
            }

            if (_sharedUnlitMat == null)
                _sharedUnlitMat = CityMeshBuilder.CreateVertexColorMaterial();

            if (_extGroundFilter == null)
            {
                var egGo = new GameObject("ExtendedGround");
                egGo.transform.SetParent(transform, false);
                _extGroundFilter = egGo.AddComponent<MeshFilter>();
                _extGroundRenderer = egGo.AddComponent<MeshRenderer>();
                _extGroundRenderer.shadowCastingMode = ShadowCastingMode.Off;
                _extGroundRenderer.receiveShadows = false;
                _extGroundRenderer.sharedMaterial = _groupRenderers[4].sharedMaterial;
            }

            if (_padsFilter == null)
            {
                var padsGo = new GameObject("PadsAndBeams");
                padsGo.transform.SetParent(transform, false);
                _padsFilter = padsGo.AddComponent<MeshFilter>();
                _padsRenderer = padsGo.AddComponent<MeshRenderer>();
                _padsRenderer.shadowCastingMode = ShadowCastingMode.Off;
                _padsRenderer.receiveShadows = false;
                _padsRenderer.sharedMaterial = _sharedUnlitMat;
            }

            if (_zonesFilter == null)
            {
                var zonesGo = new GameObject("NoFlyZones");
                zonesGo.transform.SetParent(transform, false);
                _zonesFilter = zonesGo.AddComponent<MeshFilter>();
                _zonesRenderer = zonesGo.AddComponent<MeshRenderer>();
                _zonesRenderer.shadowCastingMode = ShadowCastingMode.Off;
                _zonesRenderer.receiveShadows = false;
                _zonesRenderer.sharedMaterial = _sharedUnlitMat;
            }

            if (_pulseRingMesh == null)
                _pulseRingMesh = BuildRingMesh(PadVisualRadiusMeters * 0.92f, PadVisualRadiusMeters * 1.12f, 32);
        }

        private void RebuildExtendedGround(RealMapLoadResult map, MapTheme theme)
        {
            float halfW = (float)map.WidthMeters * 0.5f * ExtendedGroundScale;
            float halfH = (float)map.HeightMeters * 0.5f * ExtendedGroundScale;
            const float y = -0.05f;

            var verts = new List<Vector3>(4)
            {
                new Vector3(-halfW, y, -halfH),
                new Vector3(-halfW, y,  halfH),
                new Vector3( halfW, y,  halfH),
                new Vector3( halfW, y, -halfH)
            };
            var colors = new List<Color32>(4)
            {
                theme.Ground, theme.Ground, theme.Ground, theme.Ground
            };
            var indices = new List<int>(6) { 0, 1, 2, 0, 2, 3 };

            if (_extGroundFilter.sharedMesh != null) DestroySafe(_extGroundFilter.sharedMesh);
            _extGroundFilter.sharedMesh = BuildMesh("ExtendedGroundMesh", verts, colors, indices);

            _propBlock.Clear();
            _propBlock.SetColor("_AmbientColor", theme.AmbientColor);
            _propBlock.SetFloat("_LightIntensity", theme.LightIntensity);
            _extGroundRenderer.SetPropertyBlock(_propBlock);
        }

        private void RebuildPadsAndZones(RealMapLoadResult map, MapTheme theme)
        {
            ClearPulseRings();

            float cellSize = map.CellSizeMeters;
            float halfW = (float)map.WidthMeters * 0.5f;
            float halfH = (float)map.HeightMeters * 0.5f;

            var verts = new List<Vector3>(512);
            var colors = new List<Color32>(512);
            var indices = new List<int>(1024);

            IReadOnlyList<DroneSpec> drones = map.City.Drones;
            if (drones != null)
            {
                bool multiDrone = drones.Count > 1;
                for (int i = 0; i < drones.Count; i++)
                {
                    DroneSpec d = drones[i];
                    Color32 accent = CityMeshBuilder.DroneColors[i % CityMeshBuilder.DroneColors.Length];
                    Color32 startCol = multiDrone ? accent : theme.PadStartColor;
                    Color32 goalCol = multiDrone ? accent : theme.PadGoalColor;

                    float sx = d.Start.Center.X * cellSize - halfW;
                    float sz = d.Start.Center.Y * cellSize - halfH;
                    float gx = d.Goal.Center.X * cellSize - halfW;
                    float gz = d.Goal.Center.Y * cellSize - halfH;

                    AddBeamOnly(verts, colors, indices, sx, sz, startCol);
                    AddBeamOnly(verts, colors, indices, gx, gz, goalCol);

                    SpawnPadMarker($"StartPad_{i}", sx, sz, startCol);
                    SpawnPadMarker($"GoalPad_{i}", gx, gz, goalCol);
                    SpawnPulseRing($"StartPulse_{i}", sx, sz, startCol);
                    SpawnPulseRing($"GoalPulse_{i}", gx, gz, goalCol);
                }
            }

            if (_padsFilter.sharedMesh != null) DestroySafe(_padsFilter.sharedMesh);
            _padsFilter.sharedMesh = BuildMesh("RealCityPadsAndBeams", verts, colors, indices);

            verts.Clear();
            colors.Clear();
            indices.Clear();

            Color32 zoneCol = theme.NoFlyZoneColor;
            if (map.City.Zones != null)
            {
                for (int i = 0; i < map.City.Zones.Count; i++)
                {
                    NoFlyZone z = map.City.Zones[i];
                    if (z.IsCircle)
                    {
                        AddDiscXZ(verts, colors, indices,
                            z.Center.X * cellSize - halfW,
                            z.Center.Y * cellSize - halfH,
                            z.Radius * cellSize, 0.10f, 28, zoneCol);
                    }
                    else
                    {
                        AddQuadXZ(verts, colors, indices,
                            z.Rect.Min.X * cellSize - halfW,
                            z.Rect.Min.Y * cellSize - halfH,
                            z.Rect.Max.X * cellSize - halfW,
                            z.Rect.Max.Y * cellSize - halfH,
                            0.10f, zoneCol);
                    }
                }
            }

            if (_zonesFilter.sharedMesh != null) DestroySafe(_zonesFilter.sharedMesh);
            _zonesFilter.sharedMesh = BuildMesh("RealCityZones", verts, colors, indices);
        }

        private void SpawnPulseRing(string name, float x, float z, Color32 col)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(x, 0.22f, z);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _pulseRingMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.sharedMaterial = _sharedUnlitMat;

            _pulseRingGos.Add(go);
            _pulseRingRenderers.Add(mr);
            _pulseRingColors.Add(col);
        }

        private void SpawnPadMarker(string name, float x, float z, Color32 col)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(x, 0.14f, z);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.sharedMaterial = _sharedUnlitMat;

            var verts = new List<Vector3>(128);
            var colors = new List<Color32>(128);
            var indices = new List<int>(256);
            var white = new Color32(255, 255, 255, 255);
            var dark = new Color32(17, 17, 17, 255);
            AddDiscXZ(verts, colors, indices, 0f, 0f, PadVisualRadiusMeters + 1.4f, 0.00f, 28, dark);
            AddDiscXZ(verts, colors, indices, 0f, 0f, PadVisualRadiusMeters, 0.02f, 28, col);
            AddDiscXZ(verts, colors, indices, 0f, 0f, PadVisualRadiusMeters * 0.62f, 0.04f, 24, white);
            AddDiscXZ(verts, colors, indices, 0f, 0f, PadVisualRadiusMeters * 0.44f, 0.06f, 20, col);
            mf.sharedMesh = BuildMesh(name + "_Mesh", verts, colors, indices);

            _padMarkerTransforms.Add(go.transform);
        }

        private void ClearPulseRings()
        {
            for (int i = 0; i < _pulseRingGos.Count; i++)
                if (_pulseRingGos[i] != null) DestroySafe(_pulseRingGos[i]);
            _pulseRingGos.Clear();
            _pulseRingRenderers.Clear();
            _pulseRingColors.Clear();

            for (int i = 0; i < _padMarkerTransforms.Count; i++)
            {
                if (_padMarkerTransforms[i] == null) continue;
                var mf = _padMarkerTransforms[i].GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) DestroySafe(mf.sharedMesh);
                DestroySafe(_padMarkerTransforms[i].gameObject);
            }
            _padMarkerTransforms.Clear();
        }

        private static void AddBeamOnly(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            float cx, float cz, Color32 col)
        {
            // Thin translucent vertical light beam (~60 m tall)
            var beamBaseCol = new Color32(col.r, col.g, col.b, 110);
            var beamTopCol = new Color32(col.r, col.g, col.b, 0);
            AddCrossedBeamQuad(verts, colors, indices, cx, cz, PadBeamRadiusMeters, PadBeamHeightMeters, beamBaseCol, beamTopCol, 0f);
            AddCrossedBeamQuad(verts, colors, indices, cx, cz, PadBeamRadiusMeters, PadBeamHeightMeters, beamBaseCol, beamTopCol, Mathf.PI * 0.5f);
        }

        private static void AddCrossedBeamQuad(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            float cx, float cz, float halfW, float height, Color32 baseCol, Color32 topCol, float angleRad)
        {
            float dx = Mathf.Cos(angleRad) * halfW;
            float dz = Mathf.Sin(angleRad) * halfW;

            int v = verts.Count;
            verts.Add(new Vector3(cx - dx, 0.20f, cz - dz));
            verts.Add(new Vector3(cx + dx, 0.20f, cz + dz));
            verts.Add(new Vector3(cx + dx, height, cz + dz));
            verts.Add(new Vector3(cx - dx, height, cz - dz));

            colors.Add(baseCol); colors.Add(baseCol);
            colors.Add(topCol);  colors.Add(topCol);

            // Double-sided so visible from any yaw
            indices.Add(v); indices.Add(v + 1); indices.Add(v + 2);
            indices.Add(v); indices.Add(v + 2); indices.Add(v + 3);
            indices.Add(v); indices.Add(v + 2); indices.Add(v + 1);
            indices.Add(v); indices.Add(v + 3); indices.Add(v + 2);
        }

        private static Mesh BuildRingMesh(float rIn, float rOut, int segs)
        {
            var verts = new List<Vector3>((segs + 1) * 2);
            var colors = new List<Color32>((segs + 1) * 2);
            var indices = new List<int>(segs * 6);
            var white = new Color32(255, 255, 255, 255);

            float step = Mathf.PI * 2f / segs;
            for (int i = 0; i <= segs; i++)
            {
                float a = i * step;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                verts.Add(new Vector3(ca * rIn, 0f, sa * rIn));
                verts.Add(new Vector3(ca * rOut, 0f, sa * rOut));
                colors.Add(white);
                colors.Add(white);
            }

            for (int i = 0; i < segs; i++)
            {
                int b = i * 2;
                indices.Add(b); indices.Add(b + 1); indices.Add(b + 3);
                indices.Add(b); indices.Add(b + 3); indices.Add(b + 2);
            }

            return BuildMesh("PadPulseRingMesh", verts, colors, indices);
        }

        private static void AddQuadXZ(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            float x0, float z0, float x1, float z1, float y, Color32 color)
        {
            int v = verts.Count;
            verts.Add(new Vector3(x0, y, z0));
            verts.Add(new Vector3(x0, y, z1));
            verts.Add(new Vector3(x1, y, z1));
            verts.Add(new Vector3(x1, y, z0));
            colors.Add(color); colors.Add(color); colors.Add(color); colors.Add(color);
            indices.Add(v); indices.Add(v + 1); indices.Add(v + 2);
            indices.Add(v); indices.Add(v + 2); indices.Add(v + 3);
        }

        private static void AddDiscXZ(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            float cx, float cz, float radius, float y, int segments, Color32 color)
        {
            int centerIdx = verts.Count;
            verts.Add(new Vector3(cx, y, cz));
            colors.Add(color);

            float step = Mathf.PI * 2f / segments;
            for (int i = 0; i <= segments; i++)
            {
                float a = i * step;
                verts.Add(new Vector3(cx + Mathf.Cos(a) * radius, y, cz + Mathf.Sin(a) * radius));
                colors.Add(color);
            }

            for (int i = 0; i < segments; i++)
            {
                indices.Add(centerIdx);
                indices.Add(centerIdx + i + 2);
                indices.Add(centerIdx + i + 1);
            }
        }

        private static Mesh BuildMesh(string name, List<Vector3> verts, List<Color32> colors, List<int> indices)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void OnDestroy()
        {
            ClearPulseRings();
            if (_pulseRingMesh != null) DestroySafe(_pulseRingMesh);
            for (int i = 0; i < 5; i++)
            {
                if (_groupFilters[i] != null && _groupFilters[i].sharedMesh != null)
                    DestroySafe(_groupFilters[i].sharedMesh);
                if (_fallbackMats[i] != null)
                    DestroySafe(_fallbackMats[i]);
            }
            if (_extGroundFilter != null && _extGroundFilter.sharedMesh != null) DestroySafe(_extGroundFilter.sharedMesh);
            if (_padsFilter != null && _padsFilter.sharedMesh != null) DestroySafe(_padsFilter.sharedMesh);
            if (_zonesFilter != null && _zonesFilter.sharedMesh != null) DestroySafe(_zonesFilter.sharedMesh);
            if (_sharedUnlitMat != null) DestroySafe(_sharedUnlitMat);
        }

        private static void DestroySafe(Object obj)
        {
            if (obj == null) return;
            if (!Application.isPlaying) DestroyImmediate(obj);
            else Destroy(obj);
        }
    }
}
