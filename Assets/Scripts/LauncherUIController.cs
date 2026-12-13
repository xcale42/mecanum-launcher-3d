using UnityEngine;
using UnityEngine.UI;

namespace LauncherSim
{
    /// <summary>
    /// Minimal single-button UI showing ONLY an "退出" (Exit) button in the top-right corner.
    /// All settings menus and drawers have been removed.
    /// </summary>
    public class LauncherUIController : MonoBehaviour
    {
        [SerializeField] private LauncherGameManager gameManager;
        [SerializeField] private LauncherAudio audioController;
        [SerializeField] private Button quitButton;

        public void BindReferences(
            LauncherGameManager gm,
            LauncherAudio audioCtrl,
            Button qBtn)
        {
            gameManager = gm;
            audioController = audioCtrl;
            quitButton = qBtn;
        }

        private void Awake()
        {
            if (quitButton != null)
            {
                quitButton.onClick.AddListener(HandleQuitClicked);
            }
        }

        private void HandleQuitClicked()
        {
            if (audioController != null) audioController.PlayUiClick();
            if (gameManager != null)
            {
                gameManager.QuitApplication();
            }
            else
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }
    }
}
