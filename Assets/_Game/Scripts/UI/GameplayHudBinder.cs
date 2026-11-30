using AirSketch.View;
using UnityEngine;

namespace AirSketch.UI
{
    /// <summary>
    /// Binds <see cref="GameplayHudView"/> to <see cref="GameplayBootstrap"/>
    /// without introducing an assembly dependency from View to UI.
    /// </summary>
    public sealed class GameplayHudBinder : MonoBehaviour
    {
        [SerializeField] private GameplayBootstrap _bootstrap;
        [SerializeField] private GameplayHudView _hud;
        [SerializeField] private BrutalButton _launchButton;

        public void Configure(GameplayBootstrap bootstrap, GameplayHudView hud, BrutalButton launchButton)
        {
            _bootstrap = bootstrap;
            _hud = hud;
            _launchButton = launchButton;
        }

        private void Start()
        {
            if (_bootstrap == null || _hud == null) return;

            _bootstrap.SetMapViewport(_hud.MapViewport);

            _hud.Bind(
                _bootstrap.City,
                _bootstrap.LevelDef.Weather,
                _bootstrap.Drawer,
                _bootstrap.Playback,
                _bootstrap.ScoreSource,
                _bootstrap.LaunchDelays);

            if (_launchButton != null)
                _launchButton.OnClicked += _bootstrap.Launch;
        }
    }
}
