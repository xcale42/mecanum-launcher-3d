using UnityEngine;
using UnityEngine.UI;

namespace LauncherSim
{
    /// <summary>
    /// Minimal single-button UI showing ONLY an "Exit" button in the top-right corner.
    /// Silent by default with zero audio dependencies.
    /// </summary>
    public class LauncherUIController : MonoBehaviour
    {
        [SerializeField] private LauncherGameManager gameManager;
        [SerializeField] private Button quitButton;

        public void BindReferences(LauncherGameManager gm, Button qBtn)
        {
            gameManager = gm;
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
