using AirSketch.Sim.City;
using UnityEngine;

namespace AirSketch.View
{
    /// <summary>
    /// Renders a <see cref="CityData"/> with layered blueprint grid, 2D fake-height buildings,
    /// hatched/dashed/pulsing no-fly zones, concentric start/goal pads with S/G marks,
    /// and an animated wind streak overlay. Zero per-frame allocations.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class CityView : MonoBehaviour
    {
        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private Material _baseMat;

        private MeshFilter _zoneHatchFilter;
        private MeshRenderer _zoneHatchRenderer;
        private Material _zoneHatchMat;

        private MeshFilter _zoneDashFilter;
        private MeshRenderer _zoneDashRenderer;
        private Material _zoneDashMat;

        private MeshFilter _zoneGlowFilter;
        private MeshRenderer _zoneGlowRenderer;
        private Material _zoneGlowMat;

        private MeshFilter _startMarksFilter;
        private MeshRenderer _startMarksRenderer;
        private Material _startMarksMat;

        private MeshFilter _goalMarksFilter;
        private MeshRenderer _goalMarksRenderer;
        private Material _goalMarksMat;

        private MeshFilter _windFilter;
        private MeshRenderer _windRenderer;
        private Material _windMat;

        private GameObject[] _goalPulseGos;
        private Material[] _goalPulseMats;
        private float[] _goalBaseRadii;
        private Color[] _goalColors;

        private Mesh _sharedQuadMesh;
        private Texture2D _fallbackRingTex;
        private float _windStrength;
        private Vector2 _windOffset;
        private bool _animate = true;

        public void Build(CityData city) => Build(city, 0f);

        public void Build(CityData city, float weatherWindStrength)
        {
            if (city == null) return;
            EnsureComponents();

            _windStrength = Mathf.Max(city.WindStrength, weatherWindStrength);
            _windOffset = Vector2.zero;

            ReplaceMesh(_meshFilter, CityMeshBuilder.BuildBaseMesh(city));
            _meshRenderer.sharedMaterial = _baseMat;

            ReplaceMesh(_zoneHatchFilter, CityMeshBuilder.BuildZoneHatchMesh(city));
            _zoneHatchRenderer.sharedMaterial = _zoneHatchMat;

            ReplaceMesh(_zoneDashFilter, CityMeshBuilder.BuildZoneDashMesh(city));
            _zoneDashRenderer.sharedMaterial = _zoneDashMat;

            ReplaceMesh(_zoneGlowFilter, CityMeshBuilder.BuildZoneGlowMesh(city));
            _zoneGlowRenderer.sharedMaterial = _zoneGlowMat;

            ReplaceMesh(_startMarksFilter, CityMeshBuilder.BuildPadMarksMesh(city, isStart: true));
            _startMarksRenderer.sharedMaterial = _startMarksMat;

            ReplaceMesh(_goalMarksFilter, CityMeshBuilder.BuildPadMarksMesh(city, isStart: false));
            _goalMarksRenderer.sharedMaterial = _goalMarksMat;

            bool hasWind = _windStrength > 0.02f;
            _windRenderer.enabled = hasWind;
            if (hasWind)
            {
                ReplaceMesh(_windFilter, CityMeshBuilder.BuildWindOverlayMesh(city));
                _windRenderer.sharedMaterial = _windMat;
                Color wc = CityMeshBuilder.BlueColor;
                wc.a = Mathf.Lerp(0.06f, 0.20f, Mathf.Clamp01(_windStrength));
                SetMatColor(_windMat, wc);
                _windMat.mainTextureOffset = Vector2.zero;
            }

            RebuildGoalPulseRings(city);
        }

        public void SetAnimated(bool animated)
        {
            _animate = animated;
        }

        private void Update()
        {
            if (!_animate) return;

            float t = Time.time;

            if (_zoneGlowMat != null)
            {
                float alpha = 0.12f + 0.26f * (0.5f + 0.5f * Mathf.Sin(t * 2.2f));
                Color c = CityMeshBuilder.RedColor;
                c.a = alpha;
                SetMatColor(_zoneGlowMat, c);
            }

            if (_goalPulseGos != null)
            {
                for (int i = 0; i < _goalPulseGos.Length; i++)
                {
                    if (_goalPulseGos[i] == null) continue;
                    float frac = Mathf.Repeat(t * 0.62f + i * 0.28f, 1f);
                    float scale = _goalBaseRadii[i] * Mathf.Lerp(1.0f, 1.55f, frac);
                    _goalPulseGos[i].transform.localScale = new Vector3(scale, 1f, scale);

                    Color c = _goalColors[i];
                    c.a = (1f - frac) * 0.60f;
                    SetMatColor(_goalPulseMats[i], c);
                }
            }

            if (_windRenderer != null && _windRenderer.enabled && _windMat != null)
            {
                float speed = 0.25f + _windStrength * 0.85f;
                _windOffset.x = Mathf.Repeat(_windOffset.x - Time.deltaTime * speed, 1f);
                _windMat.mainTextureOffset = _windOffset;
            }
        }

        private void EnsureComponents()
        {
            if (_meshFilter == null) _meshFilter = GetComponent<MeshFilter>();
            if (_meshRenderer == null) _meshRenderer = GetComponent<MeshRenderer>();
            if (_baseMat == null) _baseMat = CityMeshBuilder.CreateVertexColorMaterial();

            if (_zoneHatchFilter == null)
            {
                CreateLayer("ZoneHatch", out _zoneHatchFilter, out _zoneHatchRenderer);
                Texture2D hatchTex = Resources.Load<Texture2D>("Visuals/ZoneHatch");
                _zoneHatchMat = CityMeshBuilder.CreateSpriteMaterial(hatchTex, Color.white);
                _zoneHatchRenderer.enabled = hatchTex != null;
            }

            if (_zoneDashFilter == null)
            {
                CreateLayer("ZoneDash", out _zoneDashFilter, out _zoneDashRenderer);
                Texture2D dashTex = Resources.Load<Texture2D>("Visuals/DashedLine");
                _zoneDashMat = CityMeshBuilder.CreateSpriteMaterial(dashTex, Color.white);
                _zoneDashRenderer.enabled = dashTex != null;
            }

            if (_zoneGlowFilter == null)
            {
                CreateLayer("ZoneGlow", out _zoneGlowFilter, out _zoneGlowRenderer);
                Color c = CityMeshBuilder.RedColor;
                c.a = 0.25f;
                _zoneGlowMat = CityMeshBuilder.CreateSpriteMaterial(null, c);
            }

            if (_startMarksFilter == null)
            {
                CreateLayer("PadMarksS", out _startMarksFilter, out _startMarksRenderer);
                Texture2D sTex = Resources.Load<Texture2D>("Visuals/PadMarkS");
                _startMarksMat = CityMeshBuilder.CreateSpriteMaterial(sTex, Color.white);
                _startMarksRenderer.enabled = sTex != null;
            }

            if (_goalMarksFilter == null)
            {
                CreateLayer("PadMarksG", out _goalMarksFilter, out _goalMarksRenderer);
                Texture2D gTex = Resources.Load<Texture2D>("Visuals/PadMarkG");
                _goalMarksMat = CityMeshBuilder.CreateSpriteMaterial(gTex, Color.white);
                _goalMarksRenderer.enabled = gTex != null;
            }

            if (_windFilter == null)
            {
                CreateLayer("WindOverlay", out _windFilter, out _windRenderer);
                Texture2D windTex = Resources.Load<Texture2D>("Visuals/WindStreak");
                _windMat = CityMeshBuilder.CreateSpriteMaterial(windTex, Color.white);
                _windRenderer.enabled = windTex != null;
            }

            if (_sharedQuadMesh == null)
                _sharedQuadMesh = CreateUnitQuadXZ();
        }

        private void CreateLayer(string childName, out MeshFilter mf, out MeshRenderer mr)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            mf = go.AddComponent<MeshFilter>();
            mr = go.AddComponent<MeshRenderer>();
        }

        private void RebuildGoalPulseRings(CityData city)
        {
            CleanupGoalPulseRings();
            if (city.Drones == null || city.Drones.Count == 0) return;

            Texture2D ringTex = Resources.Load<Texture2D>("Visuals/PadRing");
            if (ringTex == null)
                ringTex = GetOrCreateFallbackRingTex();
            int n = city.Drones.Count;
            _goalPulseGos = new GameObject[n];
            _goalPulseMats = new Material[n];
            _goalBaseRadii = new float[n];
            _goalColors = new Color[n];

            for (int i = 0; i < n; i++)
            {
                DroneSpec d = city.Drones[i];
                Color col = CityMeshBuilder.DroneColors[i % CityMeshBuilder.DroneColors.Length];
                col.a = 0.55f;

                var go = new GameObject($"GoalPulse_{i}");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(d.Goal.Center.X, 0.046f, d.Goal.Center.Y);
                float baseDiameter = d.Goal.Radius * 2f;
                go.transform.localScale = new Vector3(baseDiameter, 1f, baseDiameter);

                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _sharedQuadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                var mat = CityMeshBuilder.CreateSpriteMaterial(ringTex, col);
                mr.sharedMaterial = mat;

                _goalPulseGos[i] = go;
                _goalPulseMats[i] = mat;
                _goalBaseRadii[i] = baseDiameter;
                _goalColors[i] = col;
            }
        }

        private void CleanupGoalPulseRings()
        {
            if (_goalPulseGos != null)
            {
                for (int i = 0; i < _goalPulseGos.Length; i++)
                    if (_goalPulseGos[i] != null) Destroy(_goalPulseGos[i]);
            }
            if (_goalPulseMats != null)
            {
                for (int i = 0; i < _goalPulseMats.Length; i++)
                    if (_goalPulseMats[i] != null) Destroy(_goalPulseMats[i]);
            }
            _goalPulseGos = null;
            _goalPulseMats = null;
        }

        private static Mesh CreateUnitQuadXZ()
        {
            var mesh = new Mesh { name = "UnitQuadXZ" };
            mesh.SetVertices(new[]
            {
                new Vector3(-0.5f, 0f, -0.5f),
                new Vector3(-0.5f, 0f,  0.5f),
                new Vector3( 0.5f, 0f,  0.5f),
                new Vector3( 0.5f, 0f, -0.5f)
            });
            mesh.SetUVs(0, new[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f)
            });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        private static void ReplaceMesh(MeshFilter mf, Mesh next)
        {
            if (mf.sharedMesh != null) Destroy(mf.sharedMesh);
            mf.sharedMesh = next;
        }

        private static void SetMatColor(Material mat, Color c)
        {
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        }

        private Texture2D GetOrCreateFallbackRingTex()
        {
            if (_fallbackRingTex != null) return _fallbackRingTex;
            const int size = 64;
            _fallbackRingTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "FallbackPadRing",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                    float dist = Mathf.Abs(r - 0.74f);
                    float ringA = 1f - Mathf.SmoothStep(0.04f, 0.16f, dist);
                    float edgeFade = 1f - Mathf.SmoothStep(0.84f, 0.94f, r);
                    px[y * size + x] = new Color(1f, 1f, 1f, ringA * edgeFade);
                }
            }
            _fallbackRingTex.SetPixels(px);
            _fallbackRingTex.Apply();
            return _fallbackRingTex;
        }

        private void OnDestroy()
        {
            if (_meshFilter != null && _meshFilter.sharedMesh != null) Destroy(_meshFilter.sharedMesh);
            if (_zoneHatchFilter != null && _zoneHatchFilter.sharedMesh != null) Destroy(_zoneHatchFilter.sharedMesh);
            if (_zoneDashFilter != null && _zoneDashFilter.sharedMesh != null) Destroy(_zoneDashFilter.sharedMesh);
            if (_zoneGlowFilter != null && _zoneGlowFilter.sharedMesh != null) Destroy(_zoneGlowFilter.sharedMesh);
            if (_startMarksFilter != null && _startMarksFilter.sharedMesh != null) Destroy(_startMarksFilter.sharedMesh);
            if (_goalMarksFilter != null && _goalMarksFilter.sharedMesh != null) Destroy(_goalMarksFilter.sharedMesh);
            if (_windFilter != null && _windFilter.sharedMesh != null) Destroy(_windFilter.sharedMesh);
            if (_sharedQuadMesh != null) Destroy(_sharedQuadMesh);
            if (_fallbackRingTex != null) Destroy(_fallbackRingTex);

            DestroyMat(_baseMat);
            DestroyMat(_zoneHatchMat);
            DestroyMat(_zoneDashMat);
            DestroyMat(_zoneGlowMat);
            DestroyMat(_startMarksMat);
            DestroyMat(_goalMarksMat);
            DestroyMat(_windMat);
            CleanupGoalPulseRings();
        }

        private static void DestroyMat(Material m)
        {
            if (m != null) Destroy(m);
        }
    }
}
