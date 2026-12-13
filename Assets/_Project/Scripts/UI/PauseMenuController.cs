using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using GameProject.CameraSystem;
using GameProject.Combat;
using GameProject.Core;
using GameProject.Interaction;
using GameProject.Player;
using GameProject.Skills;
using GameProject.Stats;

namespace GameProject.UI
{
    /// <summary>
    /// Controls the in-game Pause Menu toggled via ESC (only when Skill Creator [K],
    /// NPC Dialogue, and Game Over are not active). Freezes Time.timeScale = 0, locks player/camera
    /// controls, unlocks the mouse cursor, and integrates with SaveSystem and MainMenu.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class PauseMenuController : MonoBehaviour
    {
        [Header("Scene Flow")]
        [SerializeField] private string mainMenuSceneName = "MainMenu";

        [Header("References")]
        [SerializeField] private ThirdPersonPlayerController playerController;
        [SerializeField] private ThirdPersonCameraController cameraController;
        [SerializeField] private MovementComboDetector comboDetector;
        [SerializeField] private PlayerMeleeAttack meleeAttack;
        [SerializeField] private PlayerInteractor playerInteractor;
        [SerializeField] private PlayerStats playerStats;
        [SerializeField] private SkillCreatorController skillCreator;
        [SerializeField] private DialogueUiController dialogueUi;
        [SerializeField] private WorldMapController worldMap;
        [SerializeField] private GameOverController gameOver;

        private const string HiddenOverlayClass = "pause-overlay--hidden";
        private const string HiddenStatusClass = "pause-status--hidden";
        private const string ErrorStatusClass = "pause-status--error";

        private UIDocument _uiDocument;
        private VisualElement _boundRoot;
        private VisualElement _overlay;
        private Label _statusLabel;
        private Button _btnResume;
        private Button _btnSave;
        private Button _btnMainMenu;
        private Button _btnQuit;

        private InputAction _escapeAction;
        private bool _isPaused;
        private bool _isTransitioning;

        public bool IsPaused => _isPaused;
        public VisualElement Root => _uiDocument != null ? _uiDocument.rootVisualElement : null;

        private void Awake()
        {
            _uiDocument = GetComponent<UIDocument>();
            _escapeAction = new InputAction("PauseToggle", InputActionType.Button, "<Keyboard>/escape");
        }

        private void OnEnable()
        {
            _isTransitioning = false;
            ResolveReferences();
            BindUiElements();

            if (_escapeAction != null)
            {
                _escapeAction.performed += OnEscapePressed;
                _escapeAction.Enable();
            }

            HideOverlayOnly();
        }

        private void Start()
        {
            ResolveReferences();
            if (_overlay == null || _boundRoot != Root)
            {
                BindUiElements();
            }

            if (!_isPaused)
            {
                HideOverlayOnly();
            }
        }

        private void OnDisable()
        {
            if (_isPaused)
            {
                SetPaused(false, restoreCursor: false);
            }

            if (_escapeAction != null)
            {
                _escapeAction.performed -= OnEscapePressed;
                _escapeAction.Disable();
            }

            UnbindUiElements();
        }

        private void OnDestroy()
        {
            if (_isPaused && !IsGameOverActive())
            {
                Time.timeScale = 1f;
            }

            _escapeAction?.Dispose();
        }

        public bool CanOpenPauseMenu()
        {
            ResolveReferences();

            if (skillCreator != null && (skillCreator.IsOpen || skillCreator.LastClosedFrame == Time.frameCount))
            {
                return false;
            }

            if (dialogueUi != null && (dialogueUi.IsOpen || dialogueUi.LastClosedFrame == Time.frameCount))
            {
                return false;
            }

            if (worldMap != null && (worldMap.IsOpen || worldMap.LastClosedFrame == Time.frameCount))
            {
                return false;
            }

            if (IsGameOverActive())
            {
                return false;
            }

            if (playerStats != null && !playerStats.IsAlive)
            {
                return false;
            }

            return true;
        }

        public void TogglePause()
        {
            if (_isPaused)
            {
                SetPaused(false);
            }
            else if (CanOpenPauseMenu())
            {
                SetPaused(true);
            }
        }

        public void SetPaused(bool paused, bool restoreCursor = true)
        {
            ResolveReferences();
            if (_overlay == null || _boundRoot != Root)
            {
                BindUiElements();
            }

            if (paused)
            {
                if (IsGameOverActive() || (playerStats != null && !playerStats.IsAlive))
                {
                    return;
                }

                _isPaused = true;
                Time.timeScale = 0f;

                if (_overlay != null)
                {
                    _overlay.RemoveFromClassList(HiddenOverlayClass);
                }

                if (playerController != null) playerController.InputLocked = true;
                if (cameraController != null) cameraController.InputLocked = true;
                if (comboDetector != null)
                {
                    comboDetector.InputLocked = true;
                    comboDetector.ClearBuffer();
                }
                if (meleeAttack != null) meleeAttack.InputLocked = true;
                if (playerInteractor != null) playerInteractor.InputLocked = true;
                if (skillCreator != null) skillCreator.ExternalLock = true;

                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
                return;
            }

            if (!_isPaused)
            {
                HideOverlayOnly();
                return;
            }

            _isPaused = false;
            HideOverlayOnly();

            bool gameOverActive = IsGameOverActive();
            if (!gameOverActive)
            {
                Time.timeScale = 1f;
            }

            bool otherModalOpen = HasOtherBlockingModalOpen();
            if (!otherModalOpen)
            {
                if (playerController != null) playerController.InputLocked = false;
                if (comboDetector != null) comboDetector.InputLocked = false;
                if (meleeAttack != null) meleeAttack.InputLocked = false;
                if (playerInteractor != null) playerInteractor.InputLocked = false;
            }

            if (!gameOverActive && (dialogueUi == null || !dialogueUi.IsOpen) && skillCreator != null)
            {
                skillCreator.ExternalLock = false;
            }

            if (restoreCursor && !otherModalOpen)
            {
                if (cameraController != null) cameraController.InputLocked = false;
                UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                UnityEngine.Cursor.visible = false;
            }
        }

        public void OnResumeClicked()
        {
            SetPaused(false);
        }

        public void OnSaveGameClicked()
        {
            ResolveReferences();
            if (playerStats != null && !playerStats.IsAlive)
            {
                ShowSaveStatus(false);
                return;
            }

            SaveSystem saveSystem = FindAnyObjectByType<SaveSystem>();
            if (saveSystem == null)
            {
                GameObject saveObj = new GameObject("SaveSystem");
                saveSystem = saveObj.AddComponent<SaveSystem>();
            }

            bool saved = saveSystem != null && saveSystem.SaveGame(showNotification: true);
            ShowSaveStatus(saved);
        }

        public void OnMainMenuClicked()
        {
            if (_isTransitioning)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(mainMenuSceneName) || !Application.CanStreamedLevelBeLoaded(mainMenuSceneName))
            {
                Debug.LogError($"[PauseMenuController] Main menu scene '{mainMenuSceneName}' is not in Build Settings.");
                return;
            }

            _isTransitioning = true;
            _isPaused = false;
            Time.timeScale = 1f;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            SceneManager.LoadScene(mainMenuSceneName);
        }

        public void OnQuitClicked()
        {
            _isPaused = false;
            Time.timeScale = 1f;
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        private void HideOverlayOnly()
        {
            if (_overlay != null)
            {
                _overlay.AddToClassList(HiddenOverlayClass);
            }

            if (_statusLabel != null)
            {
                _statusLabel.AddToClassList(HiddenStatusClass);
                _statusLabel.RemoveFromClassList(ErrorStatusClass);
            }
        }

        private void ShowSaveStatus(bool saved)
        {
            if (_statusLabel == null)
            {
                return;
            }

            _statusLabel.text = saved ? "✓ Đã lưu game!" : "Không thể lưu game!";
            _statusLabel.EnableInClassList(ErrorStatusClass, !saved);
            _statusLabel.RemoveFromClassList(HiddenStatusClass);
        }

        private bool IsGameOverActive()
        {
            return gameOver != null && gameOver.IsGameOver;
        }

        private bool HasOtherBlockingModalOpen()
        {
            if (IsGameOverActive()) return true;
            if (dialogueUi != null && dialogueUi.IsOpen) return true;
            if (skillCreator != null && skillCreator.IsOpen) return true;
            if (worldMap != null && worldMap.IsOpen) return true;
            return false;
        }

        private void OnEscapePressed(InputAction.CallbackContext ctx)
        {
            TogglePause();
        }

        private void BindUiElements()
        {
            UnbindUiElements();

            VisualElement root = Root;
            if (root == null)
            {
                return;
            }

            _boundRoot = root;
            root.pickingMode = PickingMode.Ignore;

            _overlay = root.Q<VisualElement>("pause-overlay");
            _statusLabel = root.Q<Label>("pause-status-label");
            _btnResume = root.Q<Button>("btn-resume");
            _btnSave = root.Q<Button>("btn-save");
            _btnMainMenu = root.Q<Button>("btn-main-menu");
            _btnQuit = root.Q<Button>("btn-quit");

            if (_btnResume != null) _btnResume.clicked += OnResumeClicked;
            if (_btnSave != null) _btnSave.clicked += OnSaveGameClicked;
            if (_btnMainMenu != null) _btnMainMenu.clicked += OnMainMenuClicked;
            if (_btnQuit != null) _btnQuit.clicked += OnQuitClicked;
        }

        private void UnbindUiElements()
        {
            if (_btnResume != null) _btnResume.clicked -= OnResumeClicked;
            if (_btnSave != null) _btnSave.clicked -= OnSaveGameClicked;
            if (_btnMainMenu != null) _btnMainMenu.clicked -= OnMainMenuClicked;
            if (_btnQuit != null) _btnQuit.clicked -= OnQuitClicked;

            _boundRoot = null;
            _overlay = null;
        }

        private void ResolveReferences()
        {
            if (playerController == null) playerController = FindAnyObjectByType<ThirdPersonPlayerController>();
            if (cameraController == null) cameraController = FindAnyObjectByType<ThirdPersonCameraController>();
            if (comboDetector == null) comboDetector = FindAnyObjectByType<MovementComboDetector>();
            if (meleeAttack == null) meleeAttack = FindAnyObjectByType<PlayerMeleeAttack>();
            if (playerInteractor == null) playerInteractor = FindAnyObjectByType<PlayerInteractor>();
            if (playerStats == null) playerStats = FindAnyObjectByType<PlayerStats>();
            if (skillCreator == null) skillCreator = FindAnyObjectByType<SkillCreatorController>();
            if (dialogueUi == null) dialogueUi = FindAnyObjectByType<DialogueUiController>();
            if (worldMap == null) worldMap = FindAnyObjectByType<WorldMapController>();
            if (gameOver == null) gameOver = FindAnyObjectByType<GameOverController>();
        }
    }
}
