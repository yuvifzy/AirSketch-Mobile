using System.Collections.Generic;
using AirSketch.Sim.City;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirSketch.View
{
    /// <summary>
    /// Renders a 3D real-map city (<see cref="RealMapLoadResult"/>) as 5 combined mesh groups
    /// (Buildings, Roads, Parks, Water, Ground) plus start/goal pads and no-fly zones
    /// centred at the world origin.
    /// </summary>
    public sealed class RealCityView : MonoBehaviour
    {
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

        private MeshFilter _padsFilter;
        private MeshRenderer _padsRenderer;
        private Material _padsMat;

        private MeshFilter _zonesFilter;
        private MeshRenderer _zonesRenderer;
        private Material _zonesMat;

        public RealCityMeshStats LastStats { get; private set; }

        public void Build(RealMapLoadResult map, MapTheme theme = null)
        {
            if (map == null) return;
            if (theme == null) theme = MapTheme.LightTheme;

            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;

            EnsureChildren();

            RealCityMeshResult result = RealCityMeshBuilder.Build(map, theme);
            LastStats = result.Stats;

            Mesh[] meshes = { result.Buildings, result.Roads, result.Parks, result.Water, result.Ground };
            for (int i = 0; i < 5; i++)
            {
                if (_groupFilters[i].sharedMesh != null)
                    Destroy(_groupFilters[i].sharedMesh);
                _groupFilters[i].sharedMesh = meshes[i];

                _propBlock.Clear();
                _propBlock.SetColor("_AmbientColor", theme.AmbientColor);
                _propBlock.SetFloat("_LightIntensity", theme.LightIntensity);
                _groupRenderers[i].SetPropertyBlock(_propBlock);
            }

            RebuildPadsAndZones(map);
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

            if (_padsFilter == null)
            {
                var padsGo = new GameObject("Pads");
                padsGo.transform.SetParent(transform, false);
                _padsFilter = padsGo.AddComponent<MeshFilter>();
                _padsRenderer = padsGo.AddComponent<MeshRenderer>();
                _padsRenderer.shadowCastingMode = ShadowCastingMode.Off;
                _padsRenderer.receiveShadows = false;
                _padsMat = CityMeshBuilder.CreateVertexColorMaterial();
                _padsRenderer.sharedMaterial = _padsMat;
            }

            if (_zonesFilter == null)
            {
                var zonesGo = new GameObject("NoFlyZones");
                zonesGo.transform.SetParent(transform, false);
                _zonesFilter = zonesGo.AddComponent<MeshFilter>();
                _zonesRenderer = zonesGo.AddComponent<MeshRenderer>();
                _zonesRenderer.shadowCastingMode = ShadowCastingMode.Off;
                _zonesRenderer.receiveShadows = false;
                _zonesMat = CityMeshBuilder.CreateVertexColorMaterial();
                _zonesRenderer.sharedMaterial = _zonesMat;
            }
        }

        private void RebuildPadsAndZones(RealMapLoadResult map)
        {
            float cellSize = map.CellSizeMeters;
            float halfW = (float)map.WidthMeters * 0.5f;
            float halfH = (float)map.HeightMeters * 0.5f;

            // 1. Start / Goal pads (flat concentric discs)
            var verts = new List<Vector3>(256);
            var colors = new List<Color32>(256);
            var indices = new List<int>(512);

            if (map.City.Drones != null)
            {
                for (int i = 0; i < map.City.Drones.Count; i++)
                {
                    DroneSpec d = map.City.Drones[i];
                    Color32 c = CityMeshBuilder.DroneColors[i % CityMeshBuilder.DroneColors.Length];
                    AddPadDiscs(verts, colors, indices,
                        d.Start.Center.X * cellSize - halfW,
                        d.Start.Center.Y * cellSize - halfH,
                        d.Start.Radius * cellSize, 0.12f, c);
                    AddPadDiscs(verts, colors, indices,
                        d.Goal.Center.X * cellSize - halfW,
                        d.Goal.Center.Y * cellSize - halfH,
                        d.Goal.Radius * cellSize, 0.12f, c);
                }
            }

            if (_padsFilter.sharedMesh != null) Destroy(_padsFilter.sharedMesh);
            _padsFilter.sharedMesh = BuildMesh("RealCityPads", verts, colors, indices);

            // 2. No-fly zones (translucent flat discs / rectangles)
            verts.Clear();
            colors.Clear();
            indices.Clear();

            var zoneCol = new Color32(
                CityMeshBuilder.RedColor.r,
                CityMeshBuilder.RedColor.g,
                CityMeshBuilder.RedColor.b,
                84);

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

            if (_zonesFilter.sharedMesh != null) Destroy(_zonesFilter.sharedMesh);
            _zonesFilter.sharedMesh = BuildMesh("RealCityZones", verts, colors, indices);
        }

        private static void AddPadDiscs(
            List<Vector3> verts, List<Color32> colors, List<int> indices,
            float cx, float cz, float radius, float y, Color32 col)
        {
            AddDiscXZ(verts, colors, indices, cx, cz, radius + 0.35f, y, 28, CityMeshBuilder.InkColor);
            AddDiscXZ(verts, colors, indices, cx, cz, radius, y + 0.02f, 28, col);
            AddDiscXZ(verts, colors, indices, cx, cz, radius * 0.72f, y + 0.04f, 24, CityMeshBuilder.CreamColor);
            AddDiscXZ(verts, colors, indices, cx, cz, radius * 0.56f, y + 0.06f, 24, col);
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
            for (int i = 0; i < 5; i++)
            {
                if (_groupFilters[i] != null && _groupFilters[i].sharedMesh != null)
                    Destroy(_groupFilters[i].sharedMesh);
                if (_fallbackMats[i] != null)
                    Destroy(_fallbackMats[i]);
            }
            if (_padsFilter != null && _padsFilter.sharedMesh != null) Destroy(_padsFilter.sharedMesh);
            if (_zonesFilter != null && _zonesFilter.sharedMesh != null) Destroy(_zonesFilter.sharedMesh);
            if (_padsMat != null) Destroy(_padsMat);
            if (_zonesMat != null) Destroy(_zonesMat);
        }
    }
}
