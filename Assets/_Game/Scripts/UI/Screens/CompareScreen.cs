using System.Collections.Generic;
using AirSketch.App;
using AirSketch.Sim.City;
using AirSketch.Sim.Core;
using AirSketch.Sim.Pathing;
using AirSketch.Sim.Scoring;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AirSketch.UI.Screens
{
    /// <summary>
    /// Compare screen: toggle You / A* route overlays on the city mini-map,
    /// side-by-side metrics table (L, T, N, E), and green/red delta chips.
    /// </summary>
    public sealed class CompareScreen : MonoBehaviour
    {
        [System.Serializable]
        public sealed class MetricRowWidgets
        {
            public TMP_Text PlayerLabel;
            public TMP_Text RefLabel;
            public Image DeltaChipBg;
            public TMP_Text DeltaChipLabel;
        }

        [SerializeField] private ScreenManager _manager;
        [SerializeField] private RawImage _overlayImage;
        [SerializeField] private BrutalButton _toggleYouButton;
        [SerializeField] private BrutalButton _toggleRefButton;
        [SerializeField] private MetricRowWidgets[] _rows; // 0:L, 1:T, 2:N, 3:E
        [SerializeField] private BrutalButton _backButton;

        private bool _showYou = true;
        private bool _showRef = true;
        private Texture2D _overlayTex;

        public void Configure(
            ScreenManager manager,
            RawImage overlayImage,
            BrutalButton toggleYouButton,
            BrutalButton toggleRefButton,
            MetricRowWidgets[] rows,
            BrutalButton backButton)
        {
            _manager = manager;
            _overlayImage = overlayImage;
            _toggleYouButton = toggleYouButton;
            _toggleRefButton = toggleRefButton;
            _rows = rows;
            _backButton = backButton;
        }

        private void Awake()
        {
            if (_backButton != null)
                _backButton.OnClicked += () =>
                {
                    _manager.GameFlow.BackToResults();
                    _manager.Show(ScreenId.Results);
                };

            if (_toggleYouButton != null)
                _toggleYouButton.OnClicked += () =>
                {
                    _showYou = !_showYou;
                    RefreshOverlay();
                };

            if (_toggleRefButton != null)
                _toggleRefButton.OnClicked += () =>
                {
                    _showRef = !_showRef;
                    RefreshOverlay();
                };
        }

        private void OnEnable()
        {
            _showYou = true;
            _showRef = true;
            RefreshMetrics();
            RefreshOverlay();
        }

        private void RefreshMetrics()
        {
            if (_manager == null || _manager.GameFlow == null) return;
            GameFlow flow = _manager.GameFlow;
            ScoreResult score = flow.LastScore;
            ReferenceMetrics refs = flow.ReferenceMetrics;
            if (score == null || refs == null || score.Drones.Length == 0) return;

            float sumL = 0f, sumT = 0f, sumN = 0f, sumE = 0f;
            float refL = 0f, refT = 0f, refN = 0f, refE = 0f;

            for (int i = 0; i < score.Drones.Length; i++)
            {
                DroneScore d = score.Drones[i];
                DroneReferenceMetrics r = refs[i];
                sumL += d.RatioLength * r.Length;
                sumT += d.RatioTime * r.Time;
                sumN += d.RatioTurns * (r.Turns + 1f) - 1f;
                sumE += d.RatioEnergy * r.Energy;

                refL += r.Length;
                refT += r.Time;
                refN += r.Turns;
                refE += r.Energy;
            }

            SetRow(0, "L", sumL, refL, "0.0");
            SetRow(1, "T", sumT, refT, "0.0s");
            SetRow(2, "N", sumN, refN, "0");
            SetRow(3, "E", sumE, refE, "0.0");
        }

        private void SetRow(int idx, string code, float playerVal, float refVal, string fmt)
        {
            if (_rows == null || idx >= _rows.Length || _rows[idx] == null) return;
            MetricRowWidgets row = _rows[idx];
            ThemeConfig theme = _manager.Theme;

            if (row.PlayerLabel != null) row.PlayerLabel.text = $"{code}: {playerVal.ToString(fmt)}";
            if (row.RefLabel != null) row.RefLabel.text = $"{code}*: {refVal.ToString(fmt)}";

            float delta = playerVal - refVal;
            bool playerWon = delta <= 1e-3f;
            if (row.DeltaChipBg != null && theme != null)
                row.DeltaChipBg.color = playerWon ? theme.Green : theme.Red;

            if (row.DeltaChipLabel != null)
            {
                string sign = delta > 0f ? "+" : "";
                row.DeltaChipLabel.text = $"{sign}{delta.ToString(fmt)}";
                if (theme != null)
                    row.DeltaChipLabel.color = playerWon ? theme.Ink : theme.Cream;
            }
        }

        private void RefreshOverlay()
        {
            if (_toggleYouButton != null)
                _toggleYouButton.SetText(_showYou ? "YOU: ON" : "YOU: OFF");
            if (_toggleRefButton != null)
                _toggleRefButton.SetText(_showRef ? "A*: ON" : "A*: OFF");

            if (_overlayImage == null || _manager == null || _manager.GameFlow == null) return;
            CityData city = _manager.GameFlow.CurrentCity;
            if (city == null) return;

            if (_overlayTex != null) Destroy(_overlayTex);
            _overlayTex = BuildCompareTexture(
                city,
                _showYou ? _manager.GameFlow.DrawnPaths : null,
                _showRef ? _manager.GameFlow.ReferenceMetrics : null,
                _manager.Theme);
            _overlayImage.texture = _overlayTex;
        }

        private void OnDestroy()
        {
            if (_overlayTex != null) Destroy(_overlayTex);
        }

        private static Texture2D BuildCompareTexture(
            CityData city,
            IReadOnlyList<IReadOnlyList<Vec2>> youPaths,
            ReferenceMetrics refs,
            ThemeConfig theme)
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            Color bg = theme != null ? theme.Cream : Color.white;
            Color bldg = theme != null ? theme.Ink : Color.black;
            Color youCol = theme != null ? theme.Blue : Color.blue;
            Color refCol = theme != null ? theme.Green : Color.green;

            var px = new Color[size * size];
            for (int i = 0; i < px.Length; i++) px[i] = bg;

            float sx = (float)size / city.MapSize.X;
            float sy = (float)size / city.MapSize.Y;

            if (city.Buildings != null)
            {
                for (int i = 0; i < city.Buildings.Count; i++)
                {
                    RectF b = city.Buildings[i];
                    int x0 = Mathf.Clamp(Mathf.FloorToInt(b.Min.X * sx), 0, size - 1);
                    int y0 = Mathf.Clamp(Mathf.FloorToInt(b.Min.Y * sy), 0, size - 1);
                    int x1 = Mathf.Clamp(Mathf.CeilToInt(b.Max.X * sx), 0, size - 1);
                    int y1 = Mathf.Clamp(Mathf.CeilToInt(b.Max.Y * sy), 0, size - 1);
                    for (int y = y0; y <= y1; y++)
                    {
                        int row = y * size;
                        for (int x = x0; x <= x1; x++)
                            px[row + x] = bldg;
                    }
                }
            }

            if (refs != null)
            {
                for (int d = 0; d < refs.Count; d++)
                    DrawPolyline(px, size, refs[d].Path, sx, sy, refCol);
            }

            if (youPaths != null)
            {
                for (int d = 0; d < youPaths.Count; d++)
                    DrawPolyline(px, size, youPaths[d], sx, sy, youCol);
            }

            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private static void DrawPolyline(Color[] px, int size, IReadOnlyList<Vec2> poly, float sx, float sy, Color col)
        {
            if (poly == null || poly.Count < 2) return;
            for (int i = 0; i < poly.Count - 1; i++)
            {
                int x0 = Mathf.RoundToInt(poly[i].X * sx);
                int y0 = Mathf.RoundToInt(poly[i].Y * sy);
                int x1 = Mathf.RoundToInt(poly[i + 1].X * sx);
                int y1 = Mathf.RoundToInt(poly[i + 1].Y * sy);
                int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
                if (steps == 0) continue;
                for (int s = 0; s <= steps; s++)
                {
                    int cx = Mathf.RoundToInt(Mathf.Lerp(x0, x1, (float)s / steps));
                    int cy = Mathf.RoundToInt(Mathf.Lerp(y0, y1, (float)s / steps));
                    for (int dy = 0; dy <= 1; dy++)
                    {
                        for (int dx = 0; dx <= 1; dx++)
                        {
                            int x = Mathf.Clamp(cx + dx, 0, size - 1);
                            int y = Mathf.Clamp(cy + dy, 0, size - 1);
                            px[y * size + x] = col;
                        }
                    }
                }
            }
        }
    }
}
