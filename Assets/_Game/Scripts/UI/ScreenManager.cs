using System;
using System.Collections.Generic;
using AirSketch.App;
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
            CacheScreenComponents();
        }

        private void Start()
        {
            Show(ScreenId.Splash);
        }

        public void Show(ScreenId id)
        {
            CurrentScreen = id;
            if (_screenRoots == null) return;
            if (_screenGroups == null || _screenGroups.Length != _screenRoots.Length)
                CacheScreenComponents();

            int target = (int)id;
            for (int i = 0; i < _screenRoots.Length; i++)
            {
                if (_screenRoots[i] != null)
                    _screenRoots[i].SetActive(i == target);
            }

            _activeScreenIndex = target;
            if (target >= 0 && target < _screenRoots.Length && _screenRoots[target] != null)
            {
                if (_screenGroups[target] != null) _screenGroups[target].alpha = 0f;
                if (_screenRects[target] != null) _screenRects[target].anchoredPosition = new Vector2(SlideOffsetX, 0f);
                _screenTween.Start(TransitionDuration, TweenTimer.EaseOutCubic);

                if (id != ScreenId.Gameplay)
                    SetupStagger(_screenRoots[target]);
                else
                    _staggerCount = 0;
            }

            OnScreenShown?.Invoke(id);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            if (_screenTween.IsActive && _activeScreenIndex >= 0 && _activeScreenIndex < _screenRoots.Length)
            {
                _screenTween.Step(dt, out float t);
                CanvasGroup cg = _screenGroups[_activeScreenIndex];
                RectTransform rt = _screenRects[_activeScreenIndex];
                if (cg != null) cg.alpha = t;
                if (rt != null) rt.anchoredPosition = new Vector2(Mathf.Lerp(SlideOffsetX, 0f, t), 0f);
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
            ShowToast("Progress reset", _theme != null ? _theme.Red : Color.red);
        }
    }
}
