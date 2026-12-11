using System;
using System.Collections.Generic;
using AirSketch.App;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using AirSketch.Sim.Simulator;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirSketch.View
{
    /// <summary>
    /// Steps <see cref="Simulator"/> at fixed dt (0.02 s) scaled by 1x/2x speed,
    /// animates quadcopter top-view drones (rotors, shadow, turn tilt, hover bob,
    /// collision flash/shake, landing ring + particle burst, multi-drone badges),
    /// fading path-coloured trails, fires typed <see cref="SimEvent"/> callbacks,
    /// supports Skip, and returns the final <see cref="ScoreResult"/>.
    /// Zero per-frame allocations.
    /// </summary>
    public sealed class SimulationPlayback : MonoBehaviour
    {
        private const int TrailCapacity = 28;
        private const int BurstParticleCount = 6;
        private const float TrailSampleStepSq = 0.04f;
        private const float TrailHalfWidth = 0.22f;
        private const float TrailY = 0.16f;

        private static readonly Color[] DroneColors =
        {
            CityMeshBuilder.BlueColor,
            CityMeshBuilder.GreenColor,
            CityMeshBuilder.AmberColor,
        };

        private static readonly Vector3[] RotorOffsets =
        {
            new Vector3(-0.39f, 0.03f,  0.39f),
            new Vector3( 0.39f, 0.03f,  0.39f),
            new Vector3(-0.39f, 0.03f, -0.39f),
            new Vector3( 0.39f, 0.03f, -0.39f),
        };

        private sealed class DroneVisual
        {
            public GameObject Root;
            public Transform TiltPivot;
            public Transform Shadow;
            public Transform[] Rotors;
            public Transform Badge;
            public Material BodyMat;
            public Color BaseColor;

            public GameObject LandingRingGo;
            public Material LandingRingMat;
            public GameObject[] BurstGos;
            public Material[] BurstMats;
            public Vector2[] BurstDirs;

            public float Yaw;
            public float Tilt;
            public float RotorAngle;
            public float FlashTimer;
            public float ShakeTimer;
            public bool LandedTriggered;
            public float LandingTimer;
            public Vector3 LandingPos;
        }

        private sealed class DroneTrail
        {
            public readonly Vec2[] Points = new Vec2[TrailCapacity];
            public readonly Color32[] Colors = new Color32[TrailCapacity];
            public int Head;
            public int Count;
            public GameObject Go;
            public Mesh Mesh;
        }

        private Simulator _sim;
        private ReferenceMetrics _refs;
        private ScoreConfig _scoreConfig;
        private DroneVisual[] _droneVisuals;
        private Mesh _sharedQuadMesh;
        private Texture2D _fallbackRingTex;
        private Texture2D _fallbackCircleTex;
        private Material _shadowMat;
        private Material _rotorMat;
        private Material[] _badgeMats;

        private DroneTrail[] _trails;
        private Material _trailMat;
        private float[][] _cumSegDist;
        private Color32[][] _segColors;

        private readonly List<Vector3> _trailVerts = new List<Vector3>(TrailCapacity * 2);
        private readonly List<Color32> _trailColors = new List<Color32>(TrailCapacity * 2);
        private readonly List<int> _trailIndices = new List<int>(TrailCapacity * 6);

        private float _accumulator;
        private int _drainedEventCount;
        private bool _completionPublished;

        public bool IsRunning { get; private set; }
        public float SpeedMultiplier { get; private set; } = 1f;
        public ScoreResult LastScore { get; private set; }
        public SimResult[] LastResults { get; private set; }
        public int LastNearMissCount { get; private set; }
        public float LastCongestionIndex { get; private set; }

        public event Action<SimEvent> OnSimEvent;
        public event Action<ScoreResult> OnCompleted;

        public void Begin(
            CityData city,
            IReadOnlyList<IReadOnlyList<Vec2>> paths,
            ReferenceMetrics refs,
            float batteryMargin,
            float[] launchDelays,
            PhysicsConfig physics,
            PhysicsConfig.WeatherPreset weather,
            ScoreConfig scoreConfig,
            IReadOnlyList<Color32>[] pathSegmentColors = null)
        {
            _refs = refs ?? throw new ArgumentNullException(nameof(refs));
            _scoreConfig = scoreConfig ?? throw new ArgumentNullException(nameof(scoreConfig));

            int count = paths.Count;
            var capacities = new float[count];
            for (int i = 0; i < count; i++)
                capacities[i] = batteryMargin * refs[i].Energy;

            BuildPathColorLookup(paths, pathSegmentColors);

            _sim = new Simulator(city, paths, capacities, launchDelays, physics, weather);
            _accumulator = 0f;
            _drainedEventCount = 0;
            _completionPublished = false;
            LastScore = null;
            IsRunning = true;

            EnsureDroneViews(count);
            SyncDroneViews(0f);
        }

        public void SetSpeed(float multiplier)
        {
            SpeedMultiplier = multiplier >= 2f ? 2f : 1f;
        }

        public ScoreResult Skip()
        {
            if (_sim == null) return LastScore;

            if (IsRunning)
            {
                _sim.RunToCompletion();
                DrainEvents();
                SyncDroneViews(0f);
                Finish();
            }

            return LastScore;
        }

        private void Update()
        {
            if (!IsRunning || _sim == null)
                return;

            float dt = Time.deltaTime;
            _accumulator += dt * SpeedMultiplier;
            bool stillActive = true;

            while (_accumulator >= Simulator.FixedDt && stillActive)
            {
                _accumulator -= Simulator.FixedDt;
                stillActive = _sim.Step();
                DrainEvents();
            }

            SyncDroneViews(dt);

            if (!stillActive)
                Finish();
        }

        private void DrainEvents()
        {
            IReadOnlyList<SimEvent> events = _sim.Events;
            while (_drainedEventCount < events.Count)
            {
                SimEvent ev = events[_drainedEventCount];
                if ((ev.Kind == SimEventKind.BuildingCollision ||
                     ev.Kind == SimEventKind.DroneCollision ||
                     ev.Kind == SimEventKind.NoFlyZone) &&
                    _droneVisuals != null &&
                    ev.DroneId >= 0 && ev.DroneId < _droneVisuals.Length)
                {
                    _droneVisuals[ev.DroneId].FlashTimer = 0.35f;
                    _droneVisuals[ev.DroneId].ShakeTimer = 0.35f;
                }
                _drainedEventCount++;
                InvokeSimEventHandlers(ev);
            }
        }

        private void Finish()
        {
            if (_sim == null || _completionPublished) return;

            IsRunning = false;
            var results = new SimResult[_sim.Drones.Count];
            for (int i = 0; i < results.Length; i++)
                results[i] = _sim.GetResult(i);

            LastResults = results;
            LastNearMissCount = _sim.NearMissCount;
            LastCongestionIndex = _sim.CongestionIndex;
            LastScore = CostFunction.Evaluate(
                results, _refs, _sim.NearMissCount, _sim.CongestionIndex, _scoreConfig);
            _completionPublished = true;
            AppLog.Info("[Results] playback completed");
            InvokeCompletedHandlers(LastScore);
        }

        private void InvokeSimEventHandlers(SimEvent ev)
        {
            Action<SimEvent> handlers = OnSimEvent;
            if (handlers == null) return;

            Delegate[] invocationList = handlers.GetInvocationList();
            for (int i = 0; i < invocationList.Length; i++)
            {
                try
                {
                    ((Action<SimEvent>)invocationList[i])(ev);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
        }

        private void InvokeCompletedHandlers(ScoreResult score)
        {
            Action<ScoreResult> handlers = OnCompleted;
            if (handlers == null) return;

            Delegate[] invocationList = handlers.GetInvocationList();
            for (int i = 0; i < invocationList.Length; i++)
            {
                try
                {
                    ((Action<ScoreResult>)invocationList[i])(score);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
        }

        public void StopAndClear()
        {
            IsRunning = false;
            _sim = null;
            CleanupDroneViews();
        }

        private void BuildPathColorLookup(
            IReadOnlyList<IReadOnlyList<Vec2>> paths,
            IReadOnlyList<Color32>[] pathSegmentColors)
        {
            int count = paths.Count;
            _cumSegDist = new float[count][];
            _segColors = new Color32[count][];

            for (int i = 0; i < count; i++)
            {
                IReadOnlyList<Vec2> p = paths[i];
                int segs = p != null && p.Count >= 2 ? p.Count - 1 : 0;
                _cumSegDist[i] = new float[segs];
                _segColors[i] = new Color32[segs];

                float acc = 0f;
                Color32 fallback = (Color32)DroneColors[i % DroneColors.Length];
                IReadOnlyList<Color32> src = pathSegmentColors != null && i < pathSegmentColors.Length
                    ? pathSegmentColors[i]
                    : null;

                for (int s = 0; s < segs; s++)
                {
                    acc += Vec2.Distance(p[s], p[s + 1]);
                    _cumSegDist[i][s] = acc;
                    _segColors[i][s] = (src != null && s < src.Count) ? src[s] : fallback;
                }
            }
        }

        private Color32 SamplePathColor(int droneIndex, float distTravelled)
        {
            float[] dists = _cumSegDist[droneIndex];
            Color32[] cols = _segColors[droneIndex];
            if (dists == null || dists.Length == 0)
                return (Color32)DroneColors[droneIndex % DroneColors.Length];

            for (int s = 0; s < dists.Length; s++)
            {
                if (distTravelled <= dists[s])
                    return cols[s];
            }
            return cols[cols.Length - 1];
        }

        private void SyncDroneViews(float dt)
        {
            IReadOnlyList<DroneState> drones = _sim.Drones;
            float time = Time.time;

            for (int i = 0; i < drones.Count; i++)
            {
                DroneState d = drones[i];
                DroneVisual v = _droneVisuals[i];

                // 1. Shake offset on collision
                Vector3 shakeOffset = Vector3.zero;
                if (v.ShakeTimer > 0f)
                {
                    v.ShakeTimer = Mathf.Max(0f, v.ShakeTimer - dt);
                    float mag = (v.ShakeTimer / 0.35f) * 0.25f;
                    shakeOffset = new Vector3(Mathf.Sin(time * 55f) * mag, 0f, Mathf.Cos(time * 47f) * mag);
                }

                v.Root.transform.localPosition = new Vector3(d.Position.X, 0.5f, d.Position.Y) + shakeOffset;

                // 2. Yaw & turn tilt
                float targetYaw = v.Yaw;
                if (d.Heading.LengthSq > 1e-6f)
                    targetYaw = Mathf.Atan2(d.Heading.X, d.Heading.Y) * Mathf.Rad2Deg;

                float yawDelta = Mathf.DeltaAngle(v.Yaw, targetYaw);
                v.Yaw = targetYaw;
                v.Root.transform.localRotation = Quaternion.Euler(0f, v.Yaw, 0f);

                float targetTilt = dt > 1e-5f ? Mathf.Clamp(-yawDelta / (dt * 120f) * 16f, -18f, 18f) : 0f;
                v.Tilt = Mathf.Lerp(v.Tilt, targetTilt, dt * 12f);

                // 3. Idle hover bob
                float bob = (d.Status == DroneStatus.Waiting || d.Status == DroneStatus.Flying)
                    ? Mathf.Sin(time * 4.5f + i * 1.3f) * 0.045f
                    : 0f;
                v.TiltPivot.localPosition = new Vector3(0f, bob, 0f);
                v.TiltPivot.localRotation = Quaternion.Euler(0f, 0f, v.Tilt);

                // 4. Offset ink shadow (fixed down-right world offset)
                if (v.Shadow != null)
                {
                    v.Shadow.localPosition = new Vector3(d.Position.X + 0.22f, 0.30f, d.Position.Y - 0.22f);
                    v.Shadow.localRotation = Quaternion.Euler(0f, v.Yaw, 0f);
                }

                // 5. Spinning rotors
                float rotorSpeed = d.Status == DroneStatus.Flying ? 1440f : (d.Status == DroneStatus.Waiting ? 420f : 0f);
                v.RotorAngle = Mathf.Repeat(v.RotorAngle + rotorSpeed * dt, 360f);
                for (int r = 0; r < 4; r++)
                {
                    float dir = (r == 0 || r == 3) ? 1f : -1f;
                    v.Rotors[r].localRotation = Quaternion.Euler(0f, v.RotorAngle * dir, 0f);
                }

                // 6. Keep number badge upright in world space
                if (v.Badge != null)
                    v.Badge.rotation = Quaternion.identity;

                // 7. Collision red flash
                if (d.Status == DroneStatus.Failed && v.FlashTimer <= 0f)
                    v.FlashTimer = 0.25f;
                if (v.FlashTimer > 0f)
                {
                    v.FlashTimer = Mathf.Max(0f, v.FlashTimer - dt);
                    float flashMix = Mathf.PingPong(v.FlashTimer * 12f, 1f);
                    SetMatColor(v.BodyMat, Color.Lerp(v.BaseColor, CityMeshBuilder.RedColor, flashMix));
                }
                else
                {
                    SetMatColor(v.BodyMat, v.BaseColor);
                }

                // 8. Landing green ring pulse + small particle burst
                if (d.Status == DroneStatus.Arrived && !v.LandedTriggered)
                {
                    v.LandedTriggered = true;
                    v.LandingTimer = 0.55f;
                    v.LandingPos = new Vector3(d.Position.X, 0.18f, d.Position.Y);
                    v.LandingRingGo.SetActive(true);
                    v.LandingRingGo.transform.localPosition = v.LandingPos;
                    for (int p = 0; p < BurstParticleCount; p++)
                    {
                        v.BurstGos[p].SetActive(true);
                        v.BurstGos[p].transform.localPosition = v.LandingPos;
                    }
                }
                UpdateLandingEffect(v, dt);

                UpdateDroneTrail(i, d);
            }
        }

        private static void UpdateLandingEffect(DroneVisual v, float dt)
        {
            if (v.LandingTimer <= 0f) return;
            v.LandingTimer = Mathf.Max(0f, v.LandingTimer - dt);
            float t = 1f - (v.LandingTimer / 0.55f);

            float ringScale = Mathf.Lerp(0.6f, 2.2f, t);
            v.LandingRingGo.transform.localScale = new Vector3(ringScale, 1f, ringScale);
            Color rc = CityMeshBuilder.GreenColor;
            rc.a = (1f - t) * 0.85f;
            SetMatColor(v.LandingRingMat, rc);

            for (int p = 0; p < BurstParticleCount; p++)
            {
                Vector2 dir = v.BurstDirs[p];
                float dist = t * 1.15f;
                v.BurstGos[p].transform.localPosition = v.LandingPos + new Vector3(dir.x * dist, 0.02f, dir.y * dist);
                float pScale = Mathf.Lerp(0.24f, 0.06f, t);
                v.BurstGos[p].transform.localScale = new Vector3(pScale, 1f, pScale);
                Color pc = CityMeshBuilder.GreenColor;
                pc.a = 1f - t;
                SetMatColor(v.BurstMats[p], pc);
            }

            if (v.LandingTimer <= 0f)
            {
                v.LandingRingGo.SetActive(false);
                for (int p = 0; p < BurstParticleCount; p++)
                    v.BurstGos[p].SetActive(false);
            }
        }

        private void UpdateDroneTrail(int idx, DroneState d)
        {
            if (_trails == null || idx >= _trails.Length) return;
            DroneTrail trail = _trails[idx];

            if (d.Status == DroneStatus.Waiting)
                return;

            bool shouldSample = trail.Count == 0;
            if (!shouldSample)
            {
                int newest = (trail.Head - 1 + TrailCapacity) % TrailCapacity;
                Vec2 delta = d.Position - trail.Points[newest];
                if (delta.LengthSq >= TrailSampleStepSq)
                    shouldSample = true;
            }

            if (shouldSample)
            {
                trail.Points[trail.Head] = d.Position;
                trail.Colors[trail.Head] = SamplePathColor(idx, d.DistanceTravelled);
                trail.Head = (trail.Head + 1) % TrailCapacity;
                if (trail.Count < TrailCapacity) trail.Count++;
                RebuildTrailMesh(trail);
            }
        }

        private void RebuildTrailMesh(DroneTrail trail)
        {
            trail.Mesh.Clear();
            if (trail.Count < 2) return;

            _trailVerts.Clear();
            _trailColors.Clear();
            _trailIndices.Clear();

            int start = (trail.Head - trail.Count + TrailCapacity) % TrailCapacity;

            for (int i = 0; i < trail.Count; i++)
            {
                int slot = (start + i) % TrailCapacity;
                Vec2 p = trail.Points[slot];
                Vec2 dir;

                if (i < trail.Count - 1)
                {
                    int nextSlot = (start + i + 1) % TrailCapacity;
                    dir = trail.Points[nextSlot] - p;
                }
                else
                {
                    int prevSlot = (start + i - 1) % TrailCapacity;
                    dir = p - trail.Points[prevSlot];
                }

                float len = dir.Length;
                Vec2 perp = len > 1e-5f
                    ? new Vec2(-dir.Y / len, dir.X / len)
                    : new Vec2(0f, 1f);

                float frac = (float)i / (trail.Count - 1);
                float hw = TrailHalfWidth * Mathf.Lerp(0.25f, 1.0f, frac);
                byte alpha = (byte)(frac * frac * 200f);

                Color32 baseCol = trail.Colors[slot];
                var col = new Color32(baseCol.r, baseCol.g, baseCol.b, alpha);

                _trailVerts.Add(new Vector3(p.X - perp.X * hw, TrailY, p.Y - perp.Y * hw));
                _trailVerts.Add(new Vector3(p.X + perp.X * hw, TrailY, p.Y + perp.Y * hw));
                _trailColors.Add(col);
                _trailColors.Add(col);
            }

            for (int i = 0; i < trail.Count - 1; i++)
            {
                int v = i * 2;
                _trailIndices.Add(v); _trailIndices.Add(v + 1); _trailIndices.Add(v + 3);
                _trailIndices.Add(v); _trailIndices.Add(v + 3); _trailIndices.Add(v + 2);
            }

            trail.Mesh.SetVertices(_trailVerts);
            trail.Mesh.SetColors(_trailColors);
            trail.Mesh.SetTriangles(_trailIndices, 0);
        }

        private void EnsureDroneViews(int count)
        {
            CleanupDroneViews();

            if (_sharedQuadMesh == null)
                _sharedQuadMesh = CreateUnitQuadXZ();

            Texture2D bodyTex = Resources.Load<Texture2D>("Visuals/DroneBody");
            Texture2D rotorTex = Resources.Load<Texture2D>("Visuals/DroneRotor");
            Texture2D shadowTex = Resources.Load<Texture2D>("Visuals/DroneShadow");
            Texture2D ringTex = Resources.Load<Texture2D>("Visuals/PadRing") ?? GetOrCreateFallbackRingTex();
            Texture2D circleTex = Resources.Load<Texture2D>("Visuals/SoftCircle") ?? GetOrCreateFallbackCircleTex();

            Color shadowCol = CityMeshBuilder.InkColor;
            shadowCol.a = 0.40f;
            _shadowMat = CityMeshBuilder.CreateSpriteMaterial(shadowTex, shadowCol);
            _rotorMat = CityMeshBuilder.CreateSpriteMaterial(rotorTex, Color.white);

            _badgeMats = new Material[3];
            for (int b = 0; b < 3; b++)
                _badgeMats[b] = CityMeshBuilder.CreateSpriteMaterial(
                    Resources.Load<Texture2D>($"Visuals/Badge{b + 1}"), Color.white);

            _droneVisuals = new DroneVisual[count];
            _trails = new DroneTrail[count];
            _trailMat = CityMeshBuilder.CreateVertexColorMaterial();

            for (int i = 0; i < count; i++)
            {
                Color col = DroneColors[i % DroneColors.Length];
                var dv = new DroneVisual { BaseColor = col };

                dv.Root = new GameObject($"DroneView_{i}");
                dv.Root.transform.SetParent(transform, false);

                var pivotGo = new GameObject("TiltPivot");
                pivotGo.transform.SetParent(dv.Root.transform, false);
                dv.TiltPivot = pivotGo.transform;

                var bodyGo = CreateQuadChild("Body", dv.TiltPivot, _sharedQuadMesh,
                    CityMeshBuilder.CreateSpriteMaterial(bodyTex, col), out dv.BodyMat);
                bodyGo.transform.localScale = new Vector3(1.25f, 1f, 1.25f);

                dv.Rotors = new Transform[4];
                for (int r = 0; r < 4; r++)
                {
                    var rotorGo = CreateQuadChild($"Rotor_{r}", dv.TiltPivot, _sharedQuadMesh, _rotorMat, out _);
                    rotorGo.transform.localPosition = RotorOffsets[r];
                    rotorGo.transform.localScale = new Vector3(0.52f, 1f, 0.52f);
                    dv.Rotors[r] = rotorGo.transform;
                }

                var shadowGo = CreateQuadChild("Shadow", transform, _sharedQuadMesh, _shadowMat, out _);
                shadowGo.transform.localScale = new Vector3(1.30f, 1f, 1.30f);
                if (shadowTex == null) shadowGo.GetComponent<MeshRenderer>().enabled = false;
                dv.Shadow = shadowGo.transform;

                if (count > 1)
                {
                    var badgeGo = CreateQuadChild("Badge", dv.Root.transform, _sharedQuadMesh, _badgeMats[i % 3], out _);
                    badgeGo.transform.localPosition = new Vector3(0.46f, 0.08f, 0.46f);
                    badgeGo.transform.localScale = new Vector3(0.46f, 1f, 0.46f);
                    dv.Badge = badgeGo.transform;
                }

                dv.LandingRingGo = CreateQuadChild($"LandingRing_{i}", transform, _sharedQuadMesh,
                    CityMeshBuilder.CreateSpriteMaterial(ringTex, CityMeshBuilder.GreenColor), out dv.LandingRingMat);
                dv.LandingRingGo.SetActive(false);

                dv.BurstGos = new GameObject[BurstParticleCount];
                dv.BurstMats = new Material[BurstParticleCount];
                dv.BurstDirs = new Vector2[BurstParticleCount];
                for (int p = 0; p < BurstParticleCount; p++)
                {
                    float a = p * (Mathf.PI * 2f / BurstParticleCount);
                    dv.BurstDirs[p] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    dv.BurstGos[p] = CreateQuadChild($"Burst_{i}_{p}", transform, _sharedQuadMesh,
                        CityMeshBuilder.CreateSpriteMaterial(circleTex, CityMeshBuilder.GreenColor), out dv.BurstMats[p]);
                    dv.BurstGos[p].SetActive(false);
                }

                _droneVisuals[i] = dv;

                var trail = new DroneTrail();
                var tGo = new GameObject($"DroneTrail_{i}");
                tGo.transform.SetParent(transform, false);
                var mf = tGo.AddComponent<MeshFilter>();
                var mr = tGo.AddComponent<MeshRenderer>();
                var tMesh = new Mesh { name = $"DroneTrailMesh_{i}", indexFormat = IndexFormat.UInt32 };
                tMesh.MarkDynamic();
                mf.sharedMesh = tMesh;
                mr.sharedMaterial = _trailMat;
                trail.Go = tGo;
                trail.Mesh = tMesh;
                _trails[i] = trail;
            }
        }

        private static GameObject CreateQuadChild(string name, Transform parent, Mesh quad, Material mat, out Material outMat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = quad;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            outMat = mat;
            return go;
        }

        private static Mesh CreateUnitQuadXZ()
        {
            var mesh = new Mesh { name = "DroneUnitQuadXZ" };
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

        private static void SetMatColor(Material mat, Color c)
        {
            if (mat == null) return;
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        }

        private void CleanupDroneViews()
        {
            if (_droneVisuals != null)
            {
                for (int i = 0; i < _droneVisuals.Length; i++)
                {
                    DroneVisual dv = _droneVisuals[i];
                    if (dv == null) continue;
                    if (dv.Root != null) Destroy(dv.Root);
                    if (dv.Shadow != null) Destroy(dv.Shadow.gameObject);
                    if (dv.BodyMat != null) Destroy(dv.BodyMat);
                    if (dv.LandingRingGo != null) Destroy(dv.LandingRingGo);
                    if (dv.LandingRingMat != null) Destroy(dv.LandingRingMat);
                    if (dv.BurstGos != null)
                        for (int p = 0; p < dv.BurstGos.Length; p++)
                            if (dv.BurstGos[p] != null) Destroy(dv.BurstGos[p]);
                    if (dv.BurstMats != null)
                        for (int p = 0; p < dv.BurstMats.Length; p++)
                            if (dv.BurstMats[p] != null) Destroy(dv.BurstMats[p]);
                }
            }
            if (_shadowMat != null) Destroy(_shadowMat);
            if (_rotorMat != null) Destroy(_rotorMat);
            if (_badgeMats != null)
                for (int i = 0; i < _badgeMats.Length; i++)
                    if (_badgeMats[i] != null) Destroy(_badgeMats[i]);

            if (_trails != null)
            {
                for (int i = 0; i < _trails.Length; i++)
                {
                    if (_trails[i] == null) continue;
                    if (_trails[i].Mesh != null) Destroy(_trails[i].Mesh);
                    if (_trails[i].Go != null) Destroy(_trails[i].Go);
                }
            }
            if (_trailMat != null) Destroy(_trailMat);

            _droneVisuals = null;
            _shadowMat = null;
            _rotorMat = null;
            _badgeMats = null;
            _trails = null;
            _trailMat = null;
        }

        private Texture2D GetOrCreateFallbackRingTex()
        {
            if (_fallbackRingTex != null) return _fallbackRingTex;
            const int size = 64;
            _fallbackRingTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "FallbackLandingRing",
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

        private Texture2D GetOrCreateFallbackCircleTex()
        {
            if (_fallbackCircleTex != null) return _fallbackCircleTex;
            const int size = 32;
            _fallbackCircleTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "FallbackSoftCircle",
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
                    float a = 1f - Mathf.SmoothStep(0.35f, 0.90f, r);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            _fallbackCircleTex.SetPixels(px);
            _fallbackCircleTex.Apply();
            return _fallbackCircleTex;
        }

        private void OnDestroy()
        {
            CleanupDroneViews();
            if (_sharedQuadMesh != null) Destroy(_sharedQuadMesh);
            if (_fallbackRingTex != null) Destroy(_fallbackRingTex);
            if (_fallbackCircleTex != null) Destroy(_fallbackCircleTex);
        }
    }
}
