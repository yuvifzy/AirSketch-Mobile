using AirSketch.App;
using AirSketch.Sim.City;
using UnityEngine;

namespace AirSketch.View
{
    /// <summary>
    /// Minimal scene bootstrap that loads Level 1 via <see cref="LevelLoader"/>,
    /// generates the city, builds <see cref="CityView"/>, and fits the top-down camera.
    /// </summary>
    public sealed class GameplayBootstrap : MonoBehaviour
    {
        [SerializeField] private int _levelId = 1;
        [SerializeField] private CityView _cityView;
        [SerializeField] private TopDownCameraFitter _cameraFitter;
        [SerializeField] private Map2DPointer _pointer;

        private void Start()
        {
            if (_cityView == null) _cityView = GetComponent<CityView>();
            if (_cameraFitter == null && Camera.main != null)
                _cameraFitter = Camera.main.GetComponent<TopDownCameraFitter>();
            if (_pointer == null) _pointer = GetComponent<Map2DPointer>();

            LevelDef def = LevelLoader.Load(_levelId);
            GenParams genParams = LevelLoader.ToGenParams(def);
            CityData city = CityGenerator.Generate(genParams, def.Seed);

            if (_cityView != null)
                _cityView.Build(city);

            if (_cameraFitter != null)
                _cameraFitter.Fit(city.MapSize);

            if (_pointer != null && _cityView != null)
                _pointer.Initialize(Camera.main, _cityView.transform);
        }
    }
}
