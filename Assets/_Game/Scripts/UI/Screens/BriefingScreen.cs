using AirSketch.App;
using AirSketch.Sim.City;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AirSketch.UI.Screens
{
    /// <summary>
    /// Level briefing screen: city mini-map, weather sticker, battery margin,
    /// AR/2D mode toggle (AR disabled with explanation for now), and Start button.
    /// </summary>
    public sealed class BriefingScreen : MonoBehaviour
    {
        [SerializeField] private ScreenManager _manager;
        [SerializeField] private TMP_Text _titleLabel;
        [SerializeField] private RawImage _miniMapImage;
        [SerializeField] private Sticker _weatherSticker;
        [SerializeField] private Sticker _batterySticker;
        [SerializeField] private BrutalButton _mode2DButton;
        [SerializeField] private BrutalButton _modeArButton;
        [SerializeField] private TMP_Text _arNoteLabel;
        [SerializeField] private BrutalButton _startButton;
        [SerializeField] private BrutalButton _backButton;

        private Texture2D _miniMapTex;
        private float _lastStartClickTime = -10f;

        public void Configure(
            ScreenManager manager,
            TMP_Text titleLabel,
            RawImage miniMapImage,
            Sticker weatherSticker,
            Sticker batterySticker,
            BrutalButton mode2DButton,
            BrutalButton modeArButton,
            TMP_Text arNoteLabel,
            BrutalButton startButton,
            BrutalButton backButton)
        {
            _manager = manager;
            _titleLabel = titleLabel;
            _miniMapImage = miniMapImage;
            _weatherSticker = weatherSticker;
            _batterySticker = batterySticker;
            _mode2DButton = mode2DButton;
            _modeArButton = modeArButton;
            _arNoteLabel = arNoteLabel;
            _startButton = startButton;
            _backButton = backButton;
        }

        private void OnEnable()
        {
            if (_backButton != null) _backButton.OnClicked += OnBackClicked;
            if (_modeArButton != null) _modeArButton.OnClicked += OnArClicked;
            if (_mode2DButton != null) _mode2DButton.OnClicked += On2DClicked;
            if (_startButton != null) _startButton.OnClicked += OnStartClicked;
            Refresh();
        }

        private void OnDisable()
        {
            if (_backButton != null) _backButton.OnClicked -= OnBackClicked;
            if (_modeArButton != null) _modeArButton.OnClicked -= OnArClicked;
            if (_mode2DButton != null) _mode2DButton.OnClicked -= On2DClicked;
            if (_startButton != null) _startButton.OnClicked -= OnStartClicked;
        }

        public void Refresh()
        {
            if (_manager == null || _manager.GameFlow == null) return;
            LevelDef def = _manager.GameFlow.SelectedLevel;
            if (def == null) return;

            if (_titleLabel != null)
                _titleLabel.text = $"{def.Id}. {def.Name} ({def.Drones} Drone{(def.Drones > 1 ? "s" : "")})";

            if (_weatherSticker != null)
                _weatherSticker.SetText($"WEATHER: {def.Weather.ToUpperInvariant()}");

            if (_batterySticker != null)
                _batterySticker.SetText($"BATTERY: {def.BatteryMargin:0.0}x");

            if (_arNoteLabel != null)
                _arNoteLabel.text = "AR mode unavailable (unsupported on this device) — using 2D mode.";

            if (_modeArButton != null)
                _modeArButton.SetInteractable(false);

            if (_startButton != null)
                _startButton.SetInteractable(_manager.GameFlow.State == GameState.Briefing);

            if (_miniMapImage != null)
            {
                GenParams gp = LevelLoader.ToGenParams(def);
                CityData previewCity = CityGenerator.Generate(gp, def.Seed);
                if (_miniMapTex != null) Destroy(_miniMapTex);
                _miniMapTex = BuildMiniMapTexture(previewCity, _manager.Theme);
                _miniMapImage.texture = _miniMapTex;
            }
        }

        private void OnBackClicked()
        {
            _manager.GameFlow.ReturnToMenu();
            _manager.Show(ScreenId.LevelSelect);
        }

        private void OnArClicked()
        {
            _manager.ShowToast("AR is unsupported on this device.");
        }

        private void On2DClicked()
        {
            _manager.ShowToast("2D Top-Down mode selected.");
        }

        private void OnStartClicked()
        {
            if (_manager == null || _manager.GameFlow == null) return;
            if (_manager.GameFlow.State != GameState.Briefing) return;

            float now = Time.unscaledTime;
            if (now - _lastStartClickTime < 0.35f) return;
            _lastStartClickTime = now;

            if (_startButton != null) _startButton.SetInteractable(false);
            _manager.GameFlow.StartPlanning();
            _manager.ShowToast($"Planning {_manager.GameFlow.SelectedLevel.Name} (2D)", _manager.Theme.Green);
        }

        private void OnDestroy()
        {
            if (_miniMapTex != null) Destroy(_miniMapTex);
        }

        private static Texture2D BuildMiniMapTexture(CityData city, ThemeConfig theme)
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            Color bg = theme != null ? theme.Cream : new Color32(255, 246, 229, 255);
            Color bldg = theme != null ? theme.Ink : new Color32(17, 17, 17, 255);
            Color zone = theme != null ? theme.Red : new Color32(255, 77, 77, 255);
            Color pad = theme != null ? theme.Blue : new Color32(59, 108, 255, 255);

            var pixels = new Color[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = bg;

            float sx = (float)size / city.MapSize.X;
            float sy = (float)size / city.MapSize.Y;

            if (city.Buildings != null)
            {
                for (int i = 0; i < city.Buildings.Count; i++)
                {
                    RectF r = city.Buildings[i];
                    FillRect(pixels, size, r.Min.X * sx, r.Min.Y * sy, r.Max.X * sx, r.Max.Y * sy, bldg);
                }
            }

            if (city.Zones != null)
            {
                for (int i = 0; i < city.Zones.Count; i++)
                {
                    NoFlyZone z = city.Zones[i];
                    if (z.IsCircle)
                        FillDisc(pixels, size, z.Center.X * sx, z.Center.Y * sy, z.Radius * sx, zone);
                    else
                        FillRect(pixels, size, z.Rect.Min.X * sx, z.Rect.Min.Y * sy, z.Rect.Max.X * sx, z.Rect.Max.Y * sy, zone);
                }
            }

            if (city.Drones != null)
            {
                for (int i = 0; i < city.Drones.Count; i++)
                {
                    DroneSpec d = city.Drones[i];
                    FillDisc(pixels, size, d.Start.Center.X * sx, d.Start.Center.Y * sy, 3.5f, pad);
                    FillDisc(pixels, size, d.Goal.Center.X * sx, d.Goal.Center.Y * sy, 3.5f, pad);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static void FillRect(Color[] px, int size, float x0, float y0, float x1, float y1, Color c)
        {
            int ix0 = Mathf.Clamp(Mathf.FloorToInt(x0), 0, size - 1);
            int iy0 = Mathf.Clamp(Mathf.FloorToInt(y0), 0, size - 1);
            int ix1 = Mathf.Clamp(Mathf.CeilToInt(x1), 0, size - 1);
            int iy1 = Mathf.Clamp(Mathf.CeilToInt(y1), 0, size - 1);
            for (int y = iy0; y <= iy1; y++)
            {
                for (int x = ix0; x <= ix1; x++)
                    px[y * size + x] = c;
            }
        }

        private static void FillDisc(Color[] px, int size, float cx, float cy, float r, Color c)
        {
            float rSq = r * r;
            int ix0 = Mathf.Clamp(Mathf.FloorToInt(cx - r), 0, size - 1);
            int iy0 = Mathf.Clamp(Mathf.FloorToInt(cy - r), 0, size - 1);
            int ix1 = Mathf.Clamp(Mathf.CeilToInt(cx + r), 0, size - 1);
            int iy1 = Mathf.Clamp(Mathf.CeilToInt(cy + r), 0, size - 1);
            for (int y = iy0; y <= iy1; y++)
            {
                for (int x = ix0; x <= ix1; x++)
                {
                    float dx = x - cx;
                    float dy = y - cy;
                    if (dx * dx + dy * dy <= rSq)
                        px[y * size + x] = c;
                }
            }
        }
    }
}
