#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using AirSketch.App;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Scoring;
using AirSketch.Sim.Simulator;
using AirSketch.View;
using NUnit.Framework;
using UnityEngine;

namespace AirSketch.Tests.EditMode
{
    [TestFixture]
    public class GameFlowAndSaveTests
    {
        private string _tempDir;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), $"airsketch_save_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }

        // ── SaveService tests ─────────────────────────────────────────────────

        [Test]
        public void SaveService_MissingFile_ReturnsDefaultsWithLevel1Unlocked()
        {
            var svc = new SaveService(_tempDir);
            SaveData data = svc.Load();

            Assert.That(data.SchemaVersion, Is.EqualTo(SaveData.CurrentSchemaVersion));
            Assert.That(data.HighestUnlockedLevel, Is.EqualTo(1));
            Assert.That(data.IsLevelUnlocked(1), Is.True);
            Assert.That(data.IsLevelUnlocked(2), Is.False);
        }

        [Test]
        public void SaveService_HapticsSettings_DefaultAndRoundTrip()
        {
            var svc = new SaveService(_tempDir);
            SaveData data = svc.Load();

            Assert.That(data.Settings.HapticsEnabled, Is.True);
            Assert.That(data.Settings.HapticsIntensity, Is.EqualTo(0.7f).Within(1e-4f));

            data.Settings.HapticsEnabled = false;
            data.Settings.HapticsIntensity = 0.35f;
            svc.Save(data);

            SaveData reloaded = svc.Load();
            Assert.That(reloaded.Settings.HapticsEnabled, Is.False);
            Assert.That(reloaded.Settings.HapticsIntensity, Is.EqualTo(0.35f).Within(1e-4f));
        }

        [Test]
        public void SaveService_AtomicSaveAndBackupFallback_RecoversFromCorruptPrimary()
        {
            var svc = new SaveService(_tempDir);

            SaveData first = svc.Load();
            first.HighestUnlockedLevel = 3;
            first.Settings.HapticsIntensity = 0.6f;
            svc.Save(first);

            Assert.That(File.Exists(svc.SavePath), Is.True);
            Assert.That(File.Exists(svc.TempPath), Is.False);

            // Second save creates .bak from first save
            first.HighestUnlockedLevel = 4;
            svc.Save(first);
            Assert.That(File.Exists(svc.BackupPath), Is.True);

            // Corrupt primary save.json -> should fall back to .bak (HighestUnlockedLevel == 3)
            File.WriteAllText(svc.SavePath, "{ invalid json !!!");
            SaveData recovered = svc.Load();
            Assert.That(recovered.HighestUnlockedLevel, Is.EqualTo(3));
            Assert.That(recovered.Settings.HapticsIntensity, Is.EqualTo(0.6f).Within(1e-4f));

            // Corrupt both -> falls back to defaults without throwing
            File.WriteAllText(svc.BackupPath, "corrupt");
            SaveData fallback = svc.Load();
            Assert.That(fallback.HighestUnlockedLevel, Is.EqualTo(1));
        }

        [Test]
        public void SaveService_Migrate_UpgradesOldSchema()
        {
            var legacy = new SaveData
            {
                SchemaVersion = 0,
                HighestUnlockedLevel = 0,
                Levels = null,
                Settings = null,
                UnlockedLearnCards = null
            };

            SaveData migrated = SaveService.Migrate(legacy);

            Assert.That(migrated.SchemaVersion, Is.EqualTo(SaveData.CurrentSchemaVersion));
            Assert.That(migrated.HighestUnlockedLevel, Is.EqualTo(1));
            Assert.That(migrated.IsLevelUnlocked(1), Is.True);
            Assert.That(migrated.Settings, Is.Not.Null);
            Assert.That(migrated.UnlockedLearnCards, Is.Not.Null);
        }

        [Test]
        public void SaveService_RecordRun_UnlocksNextLevelOnlyAtOneStarOrMore()
        {
            var svc = new SaveService(_tempDir);
            SaveData data = svc.Load();

            var failScore = new ScoreResult(
                new DroneScore[1], 0f, 0f, 0f, 0, true, false, default);
            svc.RecordRun(data, 1, failScore, "learn_shortest_path");
            Assert.That(data.IsLevelUnlocked(2), Is.False);
            Assert.That(data.Levels[1].Attempts, Is.EqualTo(1));

            var passScore = new ScoreResult(
                new DroneScore[1], 0f, 1.0f, 100f, 3, false, false, default);
            svc.RecordRun(data, 1, passScore, "learn_shortest_path");
            Assert.That(data.IsLevelUnlocked(2), Is.True);
            Assert.That(data.Levels[1].Stars, Is.EqualTo(3));
            Assert.That(data.Levels[1].Attempts, Is.EqualTo(2));
            Assert.That(data.UnlockedLearnCards, Contains.Item("learn_shortest_path"));
        }

        // ── GameFlow tests ────────────────────────────────────────────────────

        [Test]
        public void GameFlow_FullLifecycle_LoadsLevel1SimulatesAndUnlocksLevel2()
        {
            var svc = new SaveService(_tempDir);
            var flow = new GameFlow(svc);
            var transitions = new List<(GameState from, GameState to)>();
            flow.OnStateChanged += (a, b) => transitions.Add((a, b));

            Assert.That(flow.State, Is.EqualTo(GameState.Menu));

            flow.SelectLevel(1, useArMode: false);
            Assert.That(flow.State, Is.EqualTo(GameState.Briefing));

            flow.StartPlanning();
            Assert.That(flow.State, Is.EqualTo(GameState.Planning));
            Assert.That(flow.CurrentCity, Is.Not.Null);
            Assert.That(flow.ReferenceMetrics, Is.Not.Null);

            var refPath = new List<IReadOnlyList<Vec2>> { flow.ReferenceMetrics[0].Path };
            flow.StartSimulation(refPath);
            Assert.That(flow.State, Is.EqualTo(GameState.Simulating));

            ScoreResult score = flow.RunSimulationToCompletion();
            Assert.That(flow.State, Is.EqualTo(GameState.Results));
            Assert.That(score.Efficiency, Is.EqualTo(100f).Within(1.0f));
            Assert.That(score.Stars, Is.EqualTo(3));
            Assert.That(flow.SaveData.IsLevelUnlocked(2), Is.True);

            flow.OpenCompare();
            Assert.That(flow.State, Is.EqualTo(GameState.Compare));

            flow.BackToResults();
            Assert.That(flow.State, Is.EqualTo(GameState.Results));

            flow.RetryLevel();
            Assert.That(flow.State, Is.EqualTo(GameState.Planning));

            flow.ReturnToMenu();
            Assert.That(flow.State, Is.EqualTo(GameState.Menu));

            // Reloading from disk preserves Level 2 unlock
            SaveData reloaded = svc.Load();
            Assert.That(reloaded.IsLevelUnlocked(2), Is.True);
            Assert.That(transitions.Count, Is.EqualTo(8));
        }

        [Test]
        public void GameFlow_LockedLevelOrInvalidTransition_Throws()
        {
            var svc = new SaveService(_tempDir);
            var flow = new GameFlow(svc);

            Assert.Throws<InvalidOperationException>(() => flow.SelectLevel(2));
            Assert.Throws<InvalidOperationException>(() => flow.StartPlanning());
            Assert.Throws<InvalidOperationException>(() => flow.OpenCompare());
        }

        [Test]
        public void GameFlow_SecondStartPlanning_ThrowsAndDoesNotCorruptState()
        {
            var svc = new SaveService(_tempDir);
            var flow = new GameFlow(svc);

            flow.SelectLevel(1, useArMode: false);
            flow.StartPlanning();

            var cityBefore = flow.CurrentCity;
            var refsBefore = flow.ReferenceMetrics;

            Assert.Throws<InvalidOperationException>(() => flow.StartPlanning());
            Assert.That(flow.State, Is.EqualTo(GameState.Planning));
            Assert.That(flow.CurrentCity, Is.SameAs(cityBefore));
            Assert.That(flow.ReferenceMetrics, Is.SameAs(refsBefore));
        }

        [Test]
        public void GameFlow_ArPlacement_PreparesCityBeforeEnteringPlanning()
        {
            var flow = new GameFlow(new SaveService(_tempDir));
            flow.SelectLevel(1, useArMode: true);

            Assert.Throws<InvalidOperationException>(() => flow.StartPlanning());
            Assert.That(flow.State, Is.EqualTo(GameState.Briefing));

            flow.BeginARPlacement();

            Assert.That(flow.State, Is.EqualTo(GameState.ARPlacement));
            Assert.That(flow.UseArMode, Is.True);
            Assert.That(flow.CurrentCity, Is.Not.Null);
            Assert.That(flow.ReferenceMetrics, Is.Not.Null);

            flow.StartPlanning();

            Assert.That(flow.State, Is.EqualTo(GameState.Planning));
            Assert.That(flow.CurrentCity, Is.Not.Null);
        }

        [Test]
        public void GameFlow_RetryAndNextLevel_WorkCleanlyWithoutStaleState()
        {
            var svc = new SaveService(_tempDir);
            var flow = new GameFlow(svc);

            flow.SelectLevel(1, useArMode: false);
            flow.StartPlanning();
            flow.StartSimulation(new IReadOnlyList<Vec2>[] { flow.ReferenceMetrics[0].Path });
            flow.RunSimulationToCompletion();
            Assert.That(flow.State, Is.EqualTo(GameState.Results));

            // Retry same level
            flow.RetryLevel();
            Assert.That(flow.State, Is.EqualTo(GameState.Planning));
            flow.StartSimulation(new IReadOnlyList<Vec2>[] { flow.ReferenceMetrics[0].Path });
            flow.RunSimulationToCompletion();
            Assert.That(flow.State, Is.EqualTo(GameState.Results));

            // Advance to unlocked Level 2
            flow.SelectLevel(2, useArMode: false);
            Assert.That(flow.State, Is.EqualTo(GameState.Briefing));
            flow.StartPlanning();
            Assert.That(flow.State, Is.EqualTo(GameState.Planning));
            Assert.That(flow.SelectedLevel.Id, Is.EqualTo(2));
        }

        [Test]
        public void CityMapSnapshotRenderer_CountDrawablePaths_HandlesNullAndEmptyPaths()
        {
            Assert.That(CityMapSnapshotRenderer.CountDrawablePaths(null), Is.Zero);
            Assert.That(
                CityMapSnapshotRenderer.CountDrawablePaths(Array.Empty<IReadOnlyList<Vec2>>()),
                Is.Zero);

            IReadOnlyList<Vec2>[] invalidPaths =
            {
                null,
                Array.Empty<Vec2>(),
                new List<Vec2> { new Vec2(0f, 0f) }
            };
            Assert.That(CityMapSnapshotRenderer.CountDrawablePaths(invalidPaths), Is.Zero);
        }

        [TestCase(1, 1)]
        [TestCase(4, 2)]
        public void CityMapSnapshotRenderer_CountDrawablePaths_AcceptsGameFlowDronePaths(
            int levelId,
            int expectedDroneCount)
        {
            var flow = new GameFlow(new SaveService(_tempDir));
            flow.SaveData.HighestUnlockedLevel = levelId;
            flow.SelectLevel(levelId);
            flow.StartPlanning();

            Assert.That(flow.CurrentCity.Drones.Count, Is.EqualTo(expectedDroneCount));
            var paths = new IReadOnlyList<Vec2>[expectedDroneCount];
            for (int i = 0; i < paths.Length; i++)
                paths[i] = flow.ReferenceMetrics[i].Path;

            flow.StartSimulation(paths);

            Assert.That(
                CityMapSnapshotRenderer.CountDrawablePaths(flow.DrawnPaths),
                Is.EqualTo(expectedDroneCount));
        }
    }

    [TestFixture]
    public sealed class GameplaySessionPointerSelectionTests
    {
        private const string SessionTypeName = "AirSketch.UI.GameplaySessionController, Assembly-CSharp";
        private const int ArTriangleBudget = 20000;
        private const int GoalPulseTrianglesPerDrone = 2;
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        [Test]
        public void GameplaySession_SelectsPointerForEachMode_AndIgnoresUnplacedArMap()
        {
            Type sessionType = Type.GetType(SessionTypeName, throwOnError: true);
            MethodInfo selectPointer = sessionType.GetMethod("SelectPointerForMode", PrivateInstance);
            Assert.That(selectPointer, Is.Not.Null);

            GameObject sessionObject = new GameObject("GameplaySessionPointerSelectionTest_Session");
            GameObject arPointerObject = new GameObject("GameplaySessionPointerSelectionTest_ARPointer");
            GameObject mapPointerObject = new GameObject("GameplaySessionPointerSelectionTest_MapPointer");
            GameObject cameraObject = new GameObject("GameplaySessionPointerSelectionTest_Camera");
            GameObject mapObject = new GameObject("GameplaySessionPointerSelectionTest_Map");

            try
            {
                Component session = sessionObject.AddComponent(sessionType);
                ARPointerToMap arPointer = arPointerObject.AddComponent<ARPointerToMap>();
                Map2DPointer mapPointer = mapPointerObject.AddComponent<Map2DPointer>();
                arPointer.Initialize(cameraObject.AddComponent<Camera>(), mapObject.transform);

                SetPrivateField(sessionType, session, "_arPointer", arPointer);
                SetPrivateField(sessionType, session, "_pointer", mapPointer);

                object selectedArPointer = selectPointer.Invoke(session, new object[] { true });
                Assert.That(selectedArPointer, Is.SameAs(arPointer));
                Assert.That(arPointer.TryGetMapPoint(Vector2.zero, out Vec2 _), Is.False);

                object selectedMapPointer = selectPointer.Invoke(session, new object[] { false });
                Assert.That(selectedMapPointer, Is.SameAs(mapPointer));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sessionObject);
                UnityEngine.Object.DestroyImmediate(arPointerObject);
                UnityEngine.Object.DestroyImmediate(mapPointerObject);
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(mapObject);
            }
        }

        [Test]
        public void HighestLevelCityViewMeshes_StayBelowArTriangleBudget()
        {
            LevelDef level = LevelLoader.Load(10);
            PhysicsConfig physics = new PhysicsConfig();
            GenParams generation = LevelLoader.ToGenParams(level, fiveLevelCut: false);
            CityData city = CityGenerator.Generate(generation, level.Seed, physics);
            Mesh[] meshes =
            {
                CityMeshBuilder.BuildBaseMesh(city),
                CityMeshBuilder.BuildZoneHatchMesh(city),
                CityMeshBuilder.BuildZoneDashMesh(city),
                CityMeshBuilder.BuildZoneGlowMesh(city),
                CityMeshBuilder.BuildPadMarksMesh(city, isStart: true),
                CityMeshBuilder.BuildPadMarksMesh(city, isStart: false),
                CityMeshBuilder.BuildWindOverlayMesh(city)
            };

            try
            {
                int triangleCount = city.Drones.Count * GoalPulseTrianglesPerDrone;
                for (int i = 0; i < meshes.Length; i++)
                    triangleCount += meshes[i].triangles.Length / 3;

                TestContext.WriteLine(
                    $"Level {level.Id} generated CityView geometry: {triangleCount} triangles.");
                Assert.That(triangleCount, Is.LessThan(ArTriangleBudget));
            }
            finally
            {
                for (int i = 0; i < meshes.Length; i++)
                    UnityEngine.Object.DestroyImmediate(meshes[i]);
            }
        }

        private static void SetPrivateField(
            Type sessionType,
            Component session,
            string fieldName,
            object value)
        {
            FieldInfo field = sessionType.GetField(fieldName, PrivateInstance);
            Assert.That(field, Is.Not.Null);
            field.SetValue(session, value);
        }
    }
}
#endif
