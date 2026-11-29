using UnityEngine;

namespace AirSketch.UI.Screens
{
    public sealed class SplashScreen : MonoBehaviour
    {
        [SerializeField] private ScreenManager _manager;
        [SerializeField] private float _autoAdvanceSeconds = 1.4f;

        private float _timer;

        public void Configure(ScreenManager manager) => _manager = manager;

        private void OnEnable() => _timer = _autoAdvanceSeconds;

        private void Update()
        {
            _timer -= Time.unscaledDeltaTime;
            if (_timer <= 0f && _manager != null)
                _manager.Show(ScreenId.Home);
        }
    }
}
