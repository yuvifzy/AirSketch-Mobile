using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using AirSketch.Sim.Simulator;

namespace AirSketch.Tools.DataGen
{
    internal static class Program
    {
        private sealed class LevelJson
        {
            public int id { get; set; }
            public string name { get; set; }
            public string archetype { get; set; }
            public int seed { get; set; }
            public int[] mapSize { get; set; }
            public int drones { get; set; }
            public float minRouteLength { get; set; }
            public int noFlyZones { get; set; }
            public float buildingDensity { get; set; }
            public string weather { get; set; }
            public float[] windDirection { get; set; }
            public float batteryMargin { get; set; }
        }

        private sealed class GoldenVectorEntry
        {
            public int levelId { get; set; }
            public string category { get; set; }
            public float[][][] paths { get; set; }
            public float[] features { get; set; }
            public float efficiency { get; set; }
            public int failed { get; set; }
        }

        public static int Main(string[] args)
        {
            string levelsArg = "1,2,3,4,5";
            int totalCount = 20000;
            int seed = 42;
            string outCsv = "Tools/ml/data/training_data.csv";
            string outGolden = "Tools/ml/golden_vectors.json";

            for (int i = 0; i < args.Length - 1; i++)
            {
                switch (args[i])
                {
                    case "--levels": levelsArg = args[++i]; break;
                    case "--count": totalCount = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                    case "--seed": seed = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                    case "--out": outCsv = args[++i]; break;
                    case "--golden": outGolden = args[++i]; break;
                }
            }

            string repoRoot = FindRepoRoot();
            string csvFullPath = Path.IsPathRooted(outCsv) ? outCsv : Path.Combine(repoRoot, outCsv);
            string goldenFullPath = Path.IsPathRooted(outGolden) ? outGolden : Path.Combine(repoRoot, outGolden);

            Directory.CreateDirectory(Path.GetDirectoryName(csvFullPath)!);
            Directory.CreateDirectory(Path.GetDirectoryName(goldenFullPath)!);

            string[] levelTokens = levelsArg.Split(',', StringSplitOptions.RemoveEmptyEntries);
            var levelIds = new int[levelTokens.Length];
            for (int i = 0; i < levelTokens.Length; i++)
                levelIds[i] = int.Parse(levelTokens[i].Trim(), CultureInfo.InvariantCulture);

            var physics = new PhysicsConfig();
            var scoreCfg = new ScoreConfig();
            var rootRng = new Rng(seed);

            int perLevel = Math.Max(1, totalCount / levelIds.Length);
            int remainder = totalCount - perLevel * levelIds.Length;

            var goldenEntries = new List<GoldenVectorEntry>(10);
            var featBuf = new float[FeatureExtractor.FeatureCount];

            using (var writer = new StreamWriter(csvFullPath, false, Encoding.UTF8))
            {
                writer.WriteLine(
                    "level_id,n_L,n_N,n_T,n_E,closest_hazard_dist,predicted_near_misses,congestion_index,wind_alignment,efficiency,failed");

                for (int li = 0; li < levelIds.Length; li++)
                {
                    int lvlId = levelIds[li];
                    int rowsForLevel = perLevel + (li < remainder ? 1 : 0);

                    LevelJson lvl = LoadLevelJson(repoRoot, lvlId);
                    PhysicsConfig.WeatherPreset weather = PhysicsConfig.GetPreset(
                        string.IsNullOrEmpty(lvl.weather) ? "clear" : lvl.weather);
                    Vec2 windDir = (lvl.windDirection != null && lvl.windDirection.Length >= 2)
                        ? new Vec2(lvl.windDirection[0], lvl.windDirection[1])
                        : Vec2.Right;

                    var gp = new GenParams(
                        new GridPos(lvl.mapSize[0], lvl.mapSize[1]),
                        lvl.drones,
                        lvl.minRouteLength,
                        lvl.noFlyZones,
                        lvl.buildingDensity,
                        windDir,
                        weather.WindStrength,
                        lvl.archetype);

                    CityData city = CityGenerator.Generate(gp, lvl.seed, physics);
                    var grid = new HazardGrid(city);
                    ReferenceMetrics refs = ReferenceMetrics.Compute(city, physics, weather, gp.SafetyMargin);

                    var capacities = new float[city.Drones.Count];
                    for (int d = 0; d < capacities.Length; d++)
                        capacities[d] = lvl.batteryMargin * refs[d].Energy;
                    var delays = new float[city.Drones.Count];

                    Rng lvlRng = rootRng.Fork(lvlId);

                    for (int r = 0; r < rowsForLevel; r++)
                    {
                        int kind = r % 4; // 0: light perturb, 1: heavy perturb, 2: random waypoints, 3: bad route
                        var paths = new IReadOnlyList<Vec2>[city.Drones.Count];
                        for (int d = 0; d < city.Drones.Count; d++)
                        {
                            paths[d] = GeneratePath(
                                kind, r, city, city.Drones[d], refs[d].Path, lvlRng);
                        }

                        FeatureExtractor.Extract(
                            city, grid, paths, refs, lvl.batteryMargin, physics, weather, featBuf);

                        var sim = new Simulator(city, paths, capacities, delays, physics, weather);
                        IReadOnlyList<SimResult> simRes = sim.RunToCompletion();
                        ScoreResult score = CostFunction.Evaluate(
                            simRes, refs, sim.NearMissCount, sim.CongestionIndex, scoreCfg);

                        int failedFlag = score.AnyFailure ? 1 : 0;

                        writer.Write(lvlId);
                        for (int f = 0; f < FeatureExtractor.FeatureCount; f++)
                        {
                            writer.Write(',');
                            writer.Write(featBuf[f].ToString("G6", CultureInfo.InvariantCulture));
                        }
                        writer.Write(',');
                        writer.Write(score.Efficiency.ToString("F2", CultureInfo.InvariantCulture));
                        writer.Write(',');
                        writer.WriteLine(failedFlag);

                        if (goldenEntries.Count < 10 && (r == 0 || r == 1 || r == 2 || r == 3) && li < 3)
                        {
                            goldenEntries.Add(new GoldenVectorEntry
                            {
                                levelId = lvlId,
                                category = CategoryName(kind),
                                paths = ToFloatPolylines(paths),
                                features = (float[])featBuf.Clone(),
                                efficiency = score.Efficiency,
                                failed = failedFlag
                            });
                        }
                    }
                }
            }

            string goldenJson = JsonSerializer.Serialize(
                goldenEntries,
                new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(goldenFullPath, goldenJson);

            Console.WriteLine($"Generated {totalCount} rows -> {csvFullPath}");
            Console.WriteLine($"Generated {goldenEntries.Count} golden vectors -> {goldenFullPath}");
            return 0;
        }

        private static string CategoryName(int kind) => kind switch
        {
            0 => "perturbed_light",
            1 => "perturbed_heavy",
            2 => "random_waypoints",
            _ => "bad_route"
        };

        private static List<Vec2> GeneratePath(
            int kind,
            int index,
            CityData city,
            DroneSpec spec,
            IReadOnlyList<Vec2> refPath,
            Rng rng)
        {
            Vec2 start = spec.Start.Center;
            Vec2 goal = spec.Goal.Center;
            float maxX = city.MapSize.X - 1.5f;
            float maxY = city.MapSize.Y - 1.5f;

            if (kind == 0 || kind == 1)
            {
                float jitter = kind == 0 ? 1.2f : 4.5f;
                var pts = new List<Vec2>(refPath.Count + 2) { start };
                for (int i = 1; i < refPath.Count - 1; i++)
                {
                    float x = Clamp(refPath[i].X + rng.NextFloat(-jitter, jitter), 1.5f, maxX);
                    float y = Clamp(refPath[i].Y + rng.NextFloat(-jitter, jitter), 1.5f, maxY);
                    pts.Add(new Vec2(x, y));
                }
                if (kind == 1 && pts.Count == 2)
                {
                    Vec2 mid = (start + goal) * 0.5f;
                    pts.Insert(1, new Vec2(
                        Clamp(mid.X + rng.NextFloat(-6f, 6f), 1.5f, maxX),
                        Clamp(mid.Y + rng.NextFloat(-6f, 6f), 1.5f, maxY)));
                }
                pts.Add(goal);
                return pts;
            }

            if (kind == 2)
            {
                int wp = rng.NextInt(1, 5);
                var pts = new List<Vec2>(wp + 2) { start };
                for (int i = 0; i < wp; i++)
                    pts.Add(new Vec2(rng.NextFloat(2f, maxX), rng.NextFloat(2f, maxY)));
                pts.Add(goal);
                return pts;
            }

            // kind == 3: deliberately bad routes (wall-hugging, loops, or many turns)
            int badSub = index % 3;
            if (badSub == 0 && city.Buildings.Count > 0)
            {
                RectF b = city.Buildings[rng.NextInt(0, city.Buildings.Count)];
                Vec2 center = new Vec2((b.Min.X + b.Max.X) * 0.5f, (b.Min.Y + b.Max.Y) * 0.5f);
                return new List<Vec2> { start, center, goal };
            }
            if (badSub == 1)
            {
                Vec2 mid = (start + goal) * 0.5f;
                Vec2 detour = new Vec2(
                    Clamp(mid.X + rng.NextFloat(-8f, 8f), 2f, maxX),
                    Clamp(mid.Y + rng.NextFloat(-8f, 8f), 2f, maxY));
                return new List<Vec2> { start, mid, detour, mid, goal };
            }

            // Zig-zag many turns
            var zig = new List<Vec2>(10) { start };
            for (int s = 1; s <= 6; s++)
            {
                float t = s / 7f;
                Vec2 p = start + (goal - start) * t;
                float offset = (s % 2 == 0 ? 1f : -1f) * rng.NextFloat(2.5f, 5.5f);
                zig.Add(new Vec2(Clamp(p.X + offset, 1.5f, maxX), Clamp(p.Y - offset, 1.5f, maxY)));
            }
            zig.Add(goal);
            return zig;
        }

        private static float[][][] ToFloatPolylines(IReadOnlyList<Vec2>[] paths)
        {
            var res = new float[paths.Length][][];
            for (int d = 0; d < paths.Length; d++)
            {
                IReadOnlyList<Vec2> p = paths[d];
                res[d] = new float[p.Count][];
                for (int i = 0; i < p.Count; i++)
                    res[d][i] = new[] { p[i].X, p[i].Y };
            }
            return res;
        }

        private static LevelJson LoadLevelJson(string repoRoot, int id)
        {
            string path = Path.Combine(repoRoot, "Assets", "_Game", "Levels", $"level_{id:D2}.json");
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<LevelJson>(json);
        }

        private static string FindRepoRoot()
        {
            string dir = Directory.GetCurrentDirectory();
            while (!string.IsNullOrEmpty(dir))
            {
                if (Directory.Exists(Path.Combine(dir, "Assets")) && Directory.Exists(Path.Combine(dir, "Tools")))
                    return dir;
                dir = Directory.GetParent(dir)?.FullName;
            }
            throw new DirectoryNotFoundException("Could not locate AirSketch repository root.");
        }

        private static float Clamp(float v, float min, float max)
            => v < min ? min : v > max ? max : v;
    }
}
