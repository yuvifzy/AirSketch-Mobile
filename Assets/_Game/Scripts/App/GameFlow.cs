using System;
using System.Collections.Generic;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using AirSketch.Sim.Simulator;

namespace AirSketch.App
{
    public enum GameState
    {
        Menu,
        Briefing,
        ARPlacement,
        Planning,
        Simulating,
        Results,
        Compare
    }

    /// <summary>
    /// Pure C# game flow state machine (Menu -> Briefing -> optional ARPlacement -> Planning -> Simulating -> Results -> Compare)
    /// wired to <see cref="LevelLoader"/>, <see cref="CityGenerator"/>, <see cref="Simulator"/>,
    /// <see cref="CostFunction"/>, <see cref="HintEngine"/>, and <see cref="SaveService"/>.
    /// </summary>
    public sealed class GameFlow
    {
        private readonly SaveService _saveService;
        private readonly Func<int, LevelDef> _levelProvider;
        private readonly PhysicsConfig _physics;
        private readonly ScoreConfig _scoreConfig;

        private int _preparedLevelId;
        private RealMapLoadResult _preparedRealMap;
        private ReferenceMetrics _preparedRefs;

        public GameState State { get; private set; } = GameState.Menu;
        public SaveData SaveData { get; private set; }
        public LevelDef SelectedLevel { get; private set; }
        public bool UseArMode { get; private set; }
        public CityData CurrentCity { get; private set; }
        public RealMapLoadResult CurrentRealMap { get; private set; }
        public ReferenceMetrics ReferenceMetrics { get; private set; }
        public PhysicsConfig.WeatherPreset CurrentWeather { get; private set; }
        public IReadOnlyList<IReadOnlyList<Vec2>> DrawnPaths { get; private set; }
        public float[] LaunchDelays { get; private set; }
        public ScoreResult LastScore { get; private set; }
        public HintResult LastHint { get; private set; }

        public event Action<GameState, GameState> OnStateChanged;

        public GameFlow(
            SaveService saveService,
            Func<int, LevelDef> levelProvider = null,
            PhysicsConfig physics = null,
            ScoreConfig scoreConfig = null)
        {
            _saveService = saveService ?? throw new ArgumentNullException(nameof(saveService));
            _levelProvider = levelProvider ?? LevelLoader.Load;
            _physics = physics ?? new PhysicsConfig();
            _scoreConfig = scoreConfig ?? new ScoreConfig();

            SaveData = _saveService.Load();
        }

        public void SelectLevel(int levelId, bool useArMode = false)
        {
            if (State != GameState.Menu && State != GameState.Results && State != GameState.Compare)
                throw new InvalidOperationException($"Cannot select level from state {State}.");

            if (!SaveData.IsLevelUnlocked(levelId))
                throw new InvalidOperationException($"Level {levelId} is locked.");

            SelectedLevel = _levelProvider(levelId);
            UseArMode = useArMode;
            TransitionTo(GameState.Briefing);
        }

        public void SetArMode(bool useArMode)
        {
            if (State != GameState.Briefing && State != GameState.ARPlacement)
                throw new InvalidOperationException($"Cannot change mode from state {State}.");
            UseArMode = useArMode;
        }

        public void BeginARPlacement()
        {
            if (State != GameState.Briefing)
                throw new InvalidOperationException($"Cannot begin AR placement from state {State}.");
            if (!UseArMode)
                throw new InvalidOperationException("AR mode must be selected before placement.");

            PreparePlanningData();
            TransitionTo(GameState.ARPlacement);
        }

        public void StartPlanning()
        {
            if (State == GameState.Briefing)
            {
                if (UseArMode)
                    throw new InvalidOperationException("AR mode requires placement before planning.");
                PreparePlanningData();
            }
            else if (State != GameState.ARPlacement)
                throw new InvalidOperationException($"Cannot start planning from state {State}.");
            TransitionTo(GameState.Planning);
        }

        public void StartSimulation(IReadOnlyList<IReadOnlyList<Vec2>> paths, float[] launchDelays = null)
        {
            if (State != GameState.Planning)
                throw new InvalidOperationException($"Cannot start simulation from state {State}.");
            if (paths == null || paths.Count != CurrentCity.Drones.Count)
                throw new ArgumentException("Path count must match drone count.", nameof(paths));

            DrawnPaths = paths;
            LaunchDelays = launchDelays ?? new float[CurrentCity.Drones.Count];
            TransitionTo(GameState.Simulating);
        }

        public ScoreResult RunSimulationToCompletion()
        {
            if (State != GameState.Simulating)
                throw new InvalidOperationException($"Cannot run simulation from state {State}.");

            int count = CurrentCity.Drones.Count;
            var capacities = new float[count];
            for (int i = 0; i < count; i++)
                capacities[i] = SelectedLevel.BatteryMargin * ReferenceMetrics[i].Energy;

            var sim = new Simulator(
                CurrentCity, DrawnPaths, capacities, LaunchDelays, _physics, CurrentWeather);
            IReadOnlyList<SimResult> results = sim.RunToCompletion();

            return CompleteSimulation(results, sim.NearMissCount, sim.CongestionIndex);
        }

        public ScoreResult CompleteSimulation(
            IReadOnlyList<SimResult> simResults,
            int nearMissCount,
            float congestionIndex)
        {
            if (State != GameState.Simulating)
                throw new InvalidOperationException($"Cannot complete simulation from state {State}.");

            ScoreResult score = CostFunction.Evaluate(
                simResults, ReferenceMetrics, nearMissCount, congestionIndex, _scoreConfig);

            var refArray = new DroneReferenceMetrics[ReferenceMetrics.Count];
            for (int i = 0; i < refArray.Length; i++)
                refArray[i] = ReferenceMetrics[i];

            LastScore = score;
            LastHint = HintEngine.PickHint(
                score, simResults, refArray, nearMissCount, congestionIndex, _scoreConfig);

            _saveService.RecordRun(SaveData, SelectedLevel.Id, score, SelectedLevel.LearnCardId);
            _saveService.Save(SaveData);

            TransitionTo(GameState.Results);
            return score;
        }

        public void OpenCompare()
        {
            if (State != GameState.Results)
                throw new InvalidOperationException($"Cannot open compare from state {State}.");
            TransitionTo(GameState.Compare);
        }

        public void BackToResults()
        {
            if (State != GameState.Compare)
                throw new InvalidOperationException($"Cannot return to results from state {State}.");
            TransitionTo(GameState.Results);
        }

        public void RetryLevel()
        {
            if (State != GameState.Results && State != GameState.Compare)
                throw new InvalidOperationException($"Cannot retry from state {State}.");
            TransitionTo(GameState.Planning);
        }

        public void ReturnToMenu()
        {
            TransitionTo(GameState.Menu);
        }

        public void ReplaceSaveData(SaveData data)
        {
            SaveData = data ?? throw new ArgumentNullException(nameof(data));
        }

        public void SetPreparedRealMapData(int levelId, RealMapLoadResult realMap, ReferenceMetrics refs)
        {
            _preparedLevelId = levelId;
            _preparedRealMap = realMap;
            _preparedRefs = refs;
        }

        private void TransitionTo(GameState next)
        {
            GameState prev = State;
            State = next;
#if UNITY_5_3_OR_NEWER
            UnityEngine.Debug.Log($"[GameFlow] {prev} -> {next}");

            Action<GameState, GameState> handlers = OnStateChanged;
            if (handlers == null) return;

            Delegate[] invocationList = handlers.GetInvocationList();
            for (int i = 0; i < invocationList.Length; i++)
            {
                try
                {
                    ((Action<GameState, GameState>)invocationList[i])(prev, next);
                }
                catch (Exception exception)
                {
                    UnityEngine.Debug.LogException(exception);
                }
            }
#else
            OnStateChanged?.Invoke(prev, next);
#endif
        }

        private void PreparePlanningData()
        {
            if (SelectedLevel == null)
                throw new InvalidOperationException("No level selected.");

            GenParams genParams = LevelLoader.ToGenParams(SelectedLevel);

            if (_preparedRealMap != null && _preparedRefs != null && _preparedLevelId == SelectedLevel.Id)
            {
                CurrentRealMap = _preparedRealMap;
                CurrentCity = _preparedRealMap.City;
                CurrentWeather = _preparedRealMap.Weather;
                ReferenceMetrics = _preparedRefs;
                _preparedRealMap = null;
                _preparedRefs = null;
            }
            else if (LevelLoader.IsRealMapLevel(SelectedLevel.Id))
            {
                CurrentRealMap = LevelLoader.LoadRealMap(SelectedLevel.Id, SelectedLevel.Drones, _physics);
                CurrentCity = CurrentRealMap.City;
                CurrentWeather = CurrentRealMap.Weather;
                ReferenceMetrics = ReferenceMetrics.Compute(
                    CurrentCity, _physics, CurrentWeather, genParams.SafetyMargin);
            }
            else
            {
                CurrentRealMap = null;
                CurrentWeather = PhysicsConfig.GetPreset(
                    string.IsNullOrEmpty(SelectedLevel.Weather) ? "clear" : SelectedLevel.Weather);
                CurrentCity = CityGenerator.Generate(genParams, SelectedLevel.Seed, _physics);
                ReferenceMetrics = ReferenceMetrics.Compute(
                    CurrentCity, _physics, CurrentWeather, genParams.SafetyMargin);
            }

            DrawnPaths = null;
            LaunchDelays = new float[CurrentCity.Drones.Count];
            LastScore = null;
        }
    }
}
