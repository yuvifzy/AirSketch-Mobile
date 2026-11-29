using TMPro;
using UnityEngine;

namespace AirSketch.UI.Screens
{
    public sealed class LearnScreen : MonoBehaviour
    {
        [SerializeField] private ScreenManager _manager;
        [SerializeField] private TMP_Text _emptyStateLabel;
        [SerializeField] private BrutalButton _backButton;

        public void Configure(ScreenManager manager, TMP_Text emptyStateLabel, BrutalButton backButton)
        {
            _manager = manager;
            _emptyStateLabel = emptyStateLabel;
            _backButton = backButton;
        }

        private void Awake()
        {
            if (_backButton != null)
                _backButton.OnClicked += () => _manager.Show(ScreenId.Home);
        }

        private void OnEnable()
        {
            if (_emptyStateLabel != null)
                _emptyStateLabel.text = "No Learn Cards yet.\nComplete levels to unlock drone routing tips!";
        }
    }
}
