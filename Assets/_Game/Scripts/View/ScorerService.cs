using System;
using System.Collections.Generic;
using AirSketch.App;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using Unity.InferenceEngine;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace AirSketch.View
{
    public sealed class ScorerService : IScoreSource, IDisposable
    {
        private const int LatencyWindowSize = 16;
        private static readonly long MinimumInferenceIntervalTicks = Stopwatch.Frequency / 10;

        private readonly IScoreSource _exactFallback;
        private readonly CityData _city;
        private readonly HazardGrid _grid;
        private readonly ReferenceMetrics _references;
        private readonly PhysicsConfig _physics;
        private readonly PhysicsConfig.WeatherPreset _weather;
        private readonly float _batteryMargin;
        private readonly IReadOnlyList<Vec2>[] _featurePaths;
        private readonly float[] _features = new float[FeatureExtractor.FeatureCount];
        private readonly float[] _normalizedFeatures = new float[FeatureExtractor.FeatureCount];
        private readonly float[] _means = new float[FeatureExtractor.FeatureCount];
        private readonly float[] _standardDeviations = new float[FeatureExtractor.FeatureCount];
        private readonly float[] _latencySamples = new float[LatencyWindowSize];
        private readonly Stopwatch _stopwatch = new Stopwatch();

        private Worker _worker;
        private Tensor<float> _input;
        private bool _hasCachedResult;
        private float _cachedEfficiency;
        private float _cachedFailRisk;
        private long _lastInferenceTimestamp;
        private int _latencySampleCount;
        private int _nextLatencySample;
        private string _fallbackReason;

        public bool IsMachineLearning => _worker != null;
        public string FallbackReason => _fallbackReason;

        public ScorerService(
            IScoreSource exactFallback,
            CityData city,
            ReferenceMetrics references,
            float batteryMargin,
            PhysicsConfig physics,
            PhysicsConfig.WeatherPreset weather,
            ModelAsset modelAsset,
            TextAsset normalizationAsset)
        {
            _exactFallback = exactFallback ?? throw new ArgumentNullException(nameof(exactFallback));
            _city = city ?? throw new ArgumentNullException(nameof(city));
            _references = references ?? throw new ArgumentNullException(nameof(references));
            _physics = physics ?? throw new ArgumentNullException(nameof(physics));
            _weather = weather;
            _batteryMargin = batteryMargin;
            _grid = new HazardGrid(city);
            _featurePaths = new IReadOnlyList<Vec2>[references.Count];

            try
            {
                if (modelAsset == null)
                    throw new InvalidOperationException("The scorer ModelAsset is missing.");
                if (normalizationAsset == null)
                    throw new InvalidOperationException("The scorer normalization TextAsset is missing.");

                LoadNormalization(normalizationAsset.text);
                Model model = ModelLoader.Load(modelAsset);
                _worker = new Worker(model, BackendType.CPU);
                _input = new Tensor<float>(
                    new TensorShape(1, FeatureExtractor.FeatureCount),
                    _normalizedFeatures);
            }
            catch (Exception exception)
            {
                _fallbackReason = exception.Message;
                Debug.LogWarning($"[ScorerService] ML scorer unavailable; using exact Sim scorer. {exception}");
                DisposeInferenceResources();
            }
        }

        public bool TryEstimateScore(
            IReadOnlyList<IReadOnlyList<Vec2>> paths,
            float[] launchDelays,
            out float efficiency,
            out float failRisk,
            bool forceInference = false)
        {
            if (_worker == null)
                return _exactFallback.TryEstimateScore(paths, launchDelays, out efficiency, out failRisk);

            if (!TryPrepareFeaturePaths(paths))
                return _exactFallback.TryEstimateScore(paths, launchDelays, out efficiency, out failRisk);

            long now = Stopwatch.GetTimestamp();
            if (!forceInference && _hasCachedResult &&
                now - _lastInferenceTimestamp < MinimumInferenceIntervalTicks)
            {
                efficiency = _cachedEfficiency;
                failRisk = _cachedFailRisk;
                return true;
            }

            try
            {
                FeatureExtractor.Extract(
                    _city,
                    _grid,
                    _featurePaths,
                    _references,
                    _batteryMargin,
                    _physics,
                    _weather,
                    _features);

                for (int i = 0; i < _features.Length; i++)
                    _normalizedFeatures[i] = (_features[i] - _means[i]) / _standardDeviations[i];

                _input.Upload(_normalizedFeatures);
                _stopwatch.Restart();
                _worker.Schedule(_input);
                Tensor<float> output = (Tensor<float>)_worker.PeekOutput();
                output.CompleteAllPendingOperations();
                efficiency = output[0, 0];
                failRisk = output[0, 1];
                _stopwatch.Stop();

                _cachedEfficiency = efficiency;
                _cachedFailRisk = failRisk;
                _hasCachedResult = true;
                _lastInferenceTimestamp = Stopwatch.GetTimestamp();
                RecordLatency((float)_stopwatch.Elapsed.TotalMilliseconds);
                return true;
            }
            catch (Exception exception)
            {
                _stopwatch.Stop();
                _fallbackReason = exception.Message;
                Debug.LogWarning($"[ScorerService] ML inference failed; using exact Sim scorer. {exception}");
                DisposeInferenceResources();
                return _exactFallback.TryEstimateScore(paths, launchDelays, out efficiency, out failRisk);
            }
        }

        public void Dispose()
        {
            DisposeInferenceResources();
        }

        private bool TryPrepareFeaturePaths(IReadOnlyList<IReadOnlyList<Vec2>> paths)
        {
            if (paths == null || paths.Count != _featurePaths.Length || _featurePaths.Length == 0)
                return false;

            bool anyDrawnPath = false;
            for (int i = 0; i < paths.Count; i++)
            {
                IReadOnlyList<Vec2> path = paths[i];
                if (path != null && path.Count >= 2)
                {
                    _featurePaths[i] = path;
                    anyDrawnPath = true;
                }
                else
                {
                    _featurePaths[i] = _references[i].Path;
                }
            }

            return anyDrawnPath;
        }

        private void LoadNormalization(string json)
        {
            NormalizationData normalization = JsonUtility.FromJson<NormalizationData>(json);
            if (normalization == null ||
                normalization.mean == null ||
                normalization.std == null ||
                normalization.mean.Length != FeatureExtractor.FeatureCount ||
                normalization.std.Length != FeatureExtractor.FeatureCount)
                throw new InvalidOperationException("The scorer normalization file must contain 8 means and 8 standard deviations.");

            for (int i = 0; i < FeatureExtractor.FeatureCount; i++)
            {
                float mean = normalization.mean[i];
                float standardDeviation = normalization.std[i];
                if (float.IsNaN(mean) || float.IsInfinity(mean) ||
                    float.IsNaN(standardDeviation) || float.IsInfinity(standardDeviation) ||
                    standardDeviation <= 0f)
                    throw new InvalidOperationException($"Invalid scorer normalization values at feature {i}.");

                _means[i] = mean;
                _standardDeviations[i] = standardDeviation;
            }
        }

        private void RecordLatency(float milliseconds)
        {
            _latencySamples[_nextLatencySample] = milliseconds;
            _nextLatencySample = (_nextLatencySample + 1) % LatencyWindowSize;
            if (_latencySampleCount < LatencyWindowSize)
                _latencySampleCount++;

            float total = 0f;
            for (int i = 0; i < _latencySampleCount; i++)
                total += _latencySamples[i];

            AppLog.Info(
                $"[ScorerService] CPU inference {milliseconds:F2} ms; rolling average " +
                $"{total / _latencySampleCount:F2} ms ({_latencySampleCount} samples).");
        }

        private void DisposeInferenceResources()
        {
            Tensor<float> input = _input;
            Worker worker = _worker;
            _input = null;
            _worker = null;

            if (input != null)
            {
                try
                {
                    input.Dispose();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }

            if (worker != null)
            {
                try
                {
                    worker.Dispose();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
            }
        }

        [Serializable]
        private sealed class NormalizationData
        {
            public float[] mean;
            public float[] std;
        }
    }
}
