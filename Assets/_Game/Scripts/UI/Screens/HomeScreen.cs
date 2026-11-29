using UnityEngine;

namespace AirSketch.UI.Screens
{
    public sealed class HomeScreen : MonoBehaviour
    {
        [SerializeField] private ScreenManager _manager;
        [SerializeField] private BrutalButton _playButton;
        [SerializeField] private BrutalButton _learnButton;
        [SerializeField] private BrutalButton _settingsButton;

        public void Configure(
            ScreenManager manager,
            BrutalButton playButton,
            BrutalButton learnButton,
            BrutalButton settingsButton)
        {
            _manager = manager;
            _playButton = playButton;
            _learnButton = learnButton;
            _settingsButton = settingsButton;
        }

        private void Awake()
        {
            if (_playButton != null) _playButton.OnClicked += () => _manager.Show(ScreenId.LevelSelect);
            if (_learnButton != null) _learnButton.OnClicked += () => _manager.Show(ScreenId.Learn);
            if (_settingsButton != null) _settingsButton.OnClicked += () => _manager.Show(ScreenId.Settings);
        }
    }
}
