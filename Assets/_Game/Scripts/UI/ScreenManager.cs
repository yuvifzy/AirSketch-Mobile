using System;
using System.Collections.Generic;
using AirSketch.App;
using AirSketch.Platform;
using UnityEngine;

namespace AirSketch.UI
{
    /// <summary>
    /// Single-scene screen navigator showing one panel at a time, owning
    /// <see cref="SaveService"/> and <see cref="GameFlow"/>, with a 0.2s slide+fade
    /// transition and staggered entry for stickers and buttons. Zero per-frame allocations.
    /// </summary>
    public sealed class ScreenManager : MonoBehaviour
    {
        private const int MaxStaggerItems = 24;
        private const float TransitionDuration = 0.20f;
        private const float SlideOffsetX = 42f;

        private struct StaggerItem
        {
            public RectTransform Rect;
            public float Delay;
            public TweenTimer Tween;
            public bool Started;
        }

        [SerializeField] private ThemeConfig _theme;
        [SerializeField] private Toast _toast;
        [SerializeField] private GameObject[] _screenRoots; // indexed by (int)ScreenId

        private CanvasGroup[] _screenGroups;
        private RectTransform[] _screenRects;
        private TweenTimer _screenTween;
        private int _activeScreenIndex = -1;

        private readonly StaggerItem[] _stagger = new StaggerItem[MaxStaggerItems];
        private int _staggerCount;
        private readonly List<Sticker> _stickerScratch = new List<Sticker>(16);
        private readonly List<BrutalButton> _buttonScratch = new List<BrutalButton>(16);

        public ThemeConfig Theme => _theme;
        public Toast Toast => _toast;
        public SaveService SaveService { get; private set; }
        public GameFlow GameFlow { get; private set; }
        public HapticsService Haptics { get; private set; }
        public ScreenId CurrentScreen { get; private set; }

        public event Action<ScreenId> OnScreenShown;

        public bool IsScreenVisible(ScreenId id)
        {
            int index = (int)id;
            return CurrentScreen == id &&
                   _screenRoots != null &&
                   index >= 0 &&
                   index < _screenRoots.Length &&
                   _screenRoots[index] != null &&
                   _screenRoots[index].activeInHierarchy;
        }

        public void Configure(ThemeConfig theme, Toast toast, GameObject[] screenRoots)
        {
            _theme = theme;
            _toast = toast;
            _screenRoots = screenRoots;
            CacheScreenComponents();
        }

        private void Awake()
        {
            SaveService = new SaveService(Application.persistentDataPath);
            GameFlow = new GameFlow(SaveService);
            Haptics = new HapticsService(
                () => (long)(Time.realtimeSinceStartup * 1000f),
                AndroidHaptics.Vibrate);
            ApplyHapticsSettings();
            CacheScreenComponents();
        }

        private void Start()
        {
            Show(ScreenId.Splash);
        }

        public void Show(ScreenId id)
        {
            CurrentScreen = id;
            int target = (int)id;
            bool isResults = id == ScreenId.Results;
            if (isResults)
                AppLog.Info("[Results] Show(Results) called");

            try
            {
                if (_screenRoots != null)
                {
                    if (_screenGroups == null || _screenGroups.Length != _screenRoots.Length)
                        CacheScreenComponents();

                    for (int i = 0; i < _screenRoots.Length; i++)
                    {
                        if (_screenRoots[i] == null) continue;

                        bool active = i == target;
                        _screenRoots[i].SetActive(active);
                        if (_screenGroups[i] != null)
                        {
                            _screenGroups[i].interactable = active;
                            _screenGroups[i].blocksRaycasts = active;
                        }
                    }

                    _activeScreenIndex = target;
                    if (target >= 0 && target < _screenRoots.Length && _screenRoots[target] != null)
                    {
                        if (_screenGroups[target] != null) _screenGroups[target].alpha = 0f;
                        if (_screenRects[target] != null)
                            _screenRects[target].anchoredPosition = new Vector2(SlideOffsetX, 0f);
                        _screenTween.Start(TransitionDuration, TweenTimer.EaseOutCubic);

                        if (id != ScreenId.Gameplay)
                            SetupStagger(_screenRoots[target]);
                        else
                            _staggerCount = 0;
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                SetScreenVisibleFallback(target);
            }

            try
            {
                Action<ScreenId> handlers = OnScreenShown;
                if (handlers != null)
                {
                    Delegate[] invocationList = handlers.GetInvocationList();
                    for (int i = 0; i < invocationList.Length; i++)
                    {
                        try
                        {
                            ((Action<ScreenId>)invocationList[i])(id);
                        }
                        catch (Exception exception)
                        {
                            Debug.LogException(exception);
                            SetScreenVisibleFallback(target);
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                SetScreenVisibleFallback(target);
            }

            if (isResults)
                LogResultsVisibility(target);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            if (_screenTween.IsActive && _activeScreenIndex >= 0 && _activeScreenIndex < _screenRoots.Length)
            {
                bool wasActive = _screenTween.IsActive;
                _screenTween.Step(dt, out float t);
                CanvasGroup cg = _screenGroups[_activeScreenIndex];
                RectTransform rt = _screenRects[_activeScreenIndex];
                if (cg != null) cg.alpha = t;
                if (rt != null) rt.anchoredPosition = new Vector2(Mathf.Lerp(SlideOffsetX, 0f, t), 0f);
                if (wasActive && !_screenTween.IsActive && _activeScreenIndex == (int)ScreenId.Results)
                    LogResultsVisibility(_activeScreenIndex);
            }

            for (int i = 0; i < _staggerCount; i++)
            {
                if (_stagger[i].Rect == null) continue;
                if (!_stagger[i].Started)
                {
                    _stagger[i].Delay -= dt;
                    if (_stagger[i].Delay <= 0f)
                    {
                        _stagger[i].Started = true;
                        _stagger[i].Tween.Start(0.18f, TweenTimer.EaseOutBack);
                    }
                }

                else if (_stagger[i].Tween.IsActive)
                {
                    _stagger[i].Tween.Step(dt, out float st);
                    float s = Mathf.LerpUnclamped(0.86f, 1f, st);
                    _stagger[i].Rect.localScale = new Vector3(s, s, 1f);
                }
            }
        }

        private void SetScreenVisibleFallback(int target)
        {
            try
            {
                if (_screenRoots == null ||
                    target < 0 ||
                    target >= _screenRoots.Length ||
                    _screenRoots[target] == null)
                    return;

                GameObject root = _screenRoots[target];
                root.SetActive(true);
                for (int i = 0; i < _screenRoots.Length; i++)
                {
                    if (i != target && _screenRoots[i] != null)
                        _screenRoots[i].SetActive(false);
                }

                CanvasGroup group = root.GetComponent<CanvasGroup>();
                if (group == null) group = root.AddComponent<CanvasGroup>();
                group.alpha = 1f;
                group.interactable = true;
                group.blocksRaycasts = true;

                RectTransform rect = root.GetComponent<RectTransform>();
                if (rect != null) rect.anchoredPosition = Vector2.zero;
                if (_screenGroups != null && target < _screenGroups.Length)
                    _screenGroups[target] = group;
                if (_screenRects != null && target < _screenRects.Length)
                    _screenRects[target] = rect;

                _activeScreenIndex = target;
                _screenTween = default;
                _staggerCount = 0;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        private void LogResultsVisibility(int target)
        {
            bool visible = IsScreenVisible(ScreenId.Results);
            CanvasGroup group = null;
            if (_screenGroups != null && target >= 0 && target < _screenGroups.Length)
                group = _screenGroups[target];
            if (group == null &&
                _screenRoots != null &&
                target >= 0 &&
                target < _screenRoots.Length &&
                _screenRoots[target] != null)
                group = _screenRoots[target].GetComponent<CanvasGroup>();

            float alpha = group != null ? group.alpha : 0f;
            AppLog.Info($"[Results] visible={visible.ToString().ToLowerInvariant()} alpha={alpha:0.###}");
        }

        private void SetupStagger(GameObject root)
        {
            _staggerCount = 0;
            _stickerScratch.Clear();
            _buttonScratch.Clear();
            root.GetComponentsInChildren(false, _stickerScratch);
            root.GetComponentsInChildren(false, _buttonScratch);

            for (int i = 0; i < _stickerScratch.Count && _staggerCount < MaxStaggerItems; i++)
                AddStaggerItem(_stickerScratch[i].GetComponent<RectTransform>());

            for (int i = 0; i < _buttonScratch.Count && _staggerCount < MaxStaggerItems; i++)
                AddStaggerItem(_buttonScratch[i].GetComponent<RectTransform>());
        }

        private void AddStaggerItem(RectTransform rect)
        {
            if (rect == null) return;
            rect.localScale = new Vector3(0.86f, 0.86f, 1f);
            _stagger[_staggerCount] = new StaggerItem
            {
                Rect = rect,
                Delay = 0.025f * _staggerCount,
                Started = false
            };
            _staggerCount++;
        }

        private void CacheScreenComponents()
        {
            if (_screenRoots == null) return;
            _screenGroups = new CanvasGroup[_screenRoots.Length];
            _screenRects = new RectTransform[_screenRoots.Length];

            for (int i = 0; i < _screenRoots.Length; i++)
            {
                GameObject go = _screenRoots[i];
                if (go == null) continue;
                var cg = go.GetComponent<CanvasGroup>();
                if (cg == null) cg = go.AddComponent<CanvasGroup>();
                _screenGroups[i] = cg;
                _screenRects[i] = go.GetComponent<RectTransform>();
            }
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
            ApplyHapticsSettings();
            ShowToast("Progress reset", _theme != null ? _theme.Red : Color.red);
        }

        public void ApplyHapticsSettings()
        {
            if (Haptics == null || GameFlow == null || GameFlow.SaveData == null ||
                GameFlow.SaveData.Settings == null)
                return;

            Haptics.Enabled = GameFlow.SaveData.Settings.HapticsEnabled;
            Haptics.Intensity = GameFlow.SaveData.Settings.HapticsIntensity;
        }
    }
}
