using System.Collections.Generic;
using AirSketch.App;
using TMPro;
using UnityEngine;

namespace AirSketch.UI.Screens
{
    /// <summary>
    /// Route map of levels showing city name, stars, drone-count badge, and lock state.
    /// </summary>
    public sealed class LevelSelectScreen : MonoBehaviour
    {
        [System.Serializable]
        public sealed class LevelNodeWidgets
        {
            public int LevelId;
            public BrutalButton Button;
            public TMP_Text MetaLabel;
        }

        [SerializeField] private ScreenManager _manager;
        [SerializeField] private BrutalButton _backButton;
        [SerializeField] private LevelNodeWidgets[] _nodes;

        private List<LevelDef> _levels;

        public void Configure(ScreenManager manager, BrutalButton backButton, LevelNodeWidgets[] nodes)
        {
            _manager = manager;
            _backButton = backButton;
            _nodes = nodes;
        }

        private void Awake()
        {
            if (_backButton != null)
                _backButton.OnClicked += () => _manager.Show(ScreenId.Home);

            if (_nodes != null)
            {
                for (int i = 0; i < _nodes.Length; i++)
                {
                    int id = _nodes[i].LevelId;
                    if (_nodes[i].Button != null)
                        _nodes[i].Button.OnClicked += () => OnLevelClicked(id);
                }
            }
        }

        private void OnEnable()
        {
            Refresh();
        }

        public void Refresh()
        {
            if (_manager == null || _manager.GameFlow == null || _nodes == null) return;
            if (_levels == null) _levels = LevelLoader.LoadAll();

            SaveData save = _manager.GameFlow.SaveData;
            ThemeConfig theme = _manager.Theme;

            for (int i = 0; i < _nodes.Length; i++)
            {
                LevelNodeWidgets node = _nodes[i];
                LevelDef def = FindLevel(node.LevelId);
                bool unlocked = save.IsLevelUnlocked(node.LevelId);
                int stars = 0;
                if (save.Levels != null && save.Levels.TryGetValue(node.LevelId, out LevelProgress prog))
                    stars = prog.Stars;

                if (node.Button != null)
                {
                    string title = def != null ? $"{node.LevelId}. {def.Name}" : $"Level {node.LevelId}";
                    node.Button.SetText(unlocked ? title : $"{title} [LOCKED]");
                    node.Button.SetInteractable(unlocked);
                    if (theme != null)
                    {
                        Color fill = !unlocked ? theme.Cream : stars >= 3 ? theme.Green : theme.Blue;
                        Color txt = unlocked ? theme.Cream : theme.Ink;
                        node.Button.ApplyTheme(theme, fill, txt);
                    }
                }

                if (node.MetaLabel != null && def != null)
                {
                    string starText = new string('*', stars).PadRight(3, '-');
                    node.MetaLabel.text = $"{def.Drones} Drone{(def.Drones > 1 ? "s" : "")}  |  Stars: {starText}  |  {def.Weather}";
                }
            }
        }

        private void OnLevelClicked(int levelId)
        {
            if (_manager == null || _manager.GameFlow == null) return;
            if (!_manager.GameFlow.SaveData.IsLevelUnlocked(levelId))
            {
                _manager.ShowToast("Complete the previous level first!");
                return;
            }

            _manager.GameFlow.SelectLevel(levelId, useArMode: false);
            _manager.Show(ScreenId.Briefing);
        }

        private LevelDef FindLevel(int id)
        {
            if (_levels == null) return null;
            for (int i = 0; i < _levels.Count; i++)
            {
                if (_levels[i].Id == id) return _levels[i];
            }
            return null;
        }
    }
}
