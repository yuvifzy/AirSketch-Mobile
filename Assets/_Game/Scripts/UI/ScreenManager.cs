using System;
using AirSketch.App;
using UnityEngine;

namespace AirSketch.UI
{
    /// <summary>
    /// Single-scene screen navigator showing one panel at a time and owning
    /// the <see cref="SaveService"/> and <see cref="GameFlow"/> instances.
    /// </summary>
    public sealed class ScreenManager : MonoBehaviour
    {
        [SerializeField] private ThemeConfig _theme;
        [SerializeField] private Toast _toast;
        [SerializeField] private GameObject[] _screenRoots; // indexed by (int)ScreenId

        public ThemeConfig Theme => _theme;
        public Toast Toast => _toast;
        public SaveService SaveService { get; private set; }
        public GameFlow GameFlow { get; private set; }
        public ScreenId CurrentScreen { get; private set; }

        public event Action<ScreenId> OnScreenShown;

        public void Configure(ThemeConfig theme, Toast toast, GameObject[] screenRoots)
        {
            _theme = theme;
            _toast = toast;
            _screenRoots = screenRoots;
        }

        private void Awake()
        {
            SaveService = new SaveService(Application.persistentDataPath);
            GameFlow = new GameFlow(SaveService);
        }

        private void Start()
        {
            Show(ScreenId.Splash);
        }

        public void Show(ScreenId id)
        {
            CurrentScreen = id;
            if (_screenRoots == null) return;

            int target = (int)id;
            for (int i = 0; i < _screenRoots.Length; i++)
            {
                if (_screenRoots[i] != null)
                    _screenRoots[i].SetActive(i == target);
            }

            Debug.Log($"[ScreenManager] Showing screen: {id} (GameState={GameFlow?.State})");
            OnScreenShown?.Invoke(id);
        }

        public void ShowToast(string message, Color? accent = null)
        {
            if (_toast != null)
                _toast.Show(message, accent ?? (_theme != null ? _theme.Amber : Color.yellow));
        }

        public void ResetProgress()
        {
            SaveData fresh = SaveService.CreateDefault();
            SaveService.Save(fresh);
            GameFlow.ReplaceSaveData(fresh);
            ShowToast("Progress reset", _theme != null ? _theme.Red : Color.red);
        }
    }
}
