using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using GameProject.CameraSystem;
using GameProject.Combat;
using GameProject.Interaction;
using GameProject.Player;
using GameProject.Skills;
using GameProject.Stats;
using GameProject.World;

namespace GameProject.UI
{
    /// <summary>
    /// Controls the UI Toolkit NPC Dialogue panel.
    /// Unlocks mouse cursor and locks movement/camera/combat while conversing,
    /// filters branching choices via WorldStateManager conditions, and applies state mutations on click.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class DialogueUiController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private WorldStateManager worldState;
        [SerializeField] private ThirdPersonPlayerController playerController;
        [SerializeField] private ThirdPersonCameraController cameraController;
        [SerializeField] private MovementComboDetector comboDetector;
        [SerializeField] private PlayerMeleeAttack meleeAttack;
        [SerializeField] private PlayerInteractor playerInteractor;
        [SerializeField] private PlayerStats playerStats;
        [SerializeField] private SkillCreatorController skillCreator;
        [SerializeField] private PauseMenuController pauseMenu;
        [SerializeField] private GameOverController gameOver;

        private UIDocument _uiDocument;
        private VisualElement _boundRoot;
        private VisualElement _overlay;
        private Label _speakerLabel;
        private Label _bodyLabel;
        private VisualElement _choicesContainer;

        private InputAction _escapeCloseAction;
        private DialogueData _activeDialogue;
        private DialogueNode _currentNode;
        private readonly List<DialogueChoice> _visibleChoices = new List<DialogueChoice>();
        private bool _isOpen;

        public bool IsOpen => _isOpen;
        public int LastClosedFrame { get; private set; } = -1;
        public VisualElement Root => _uiDocument != null ? _uiDocument.rootVisualElement : null;
        public IReadOnlyList<DialogueChoice> VisibleChoices => _visibleChoices;

        private void Awake()
        {
            _uiDocument = GetComponent<UIDocument>();
            _escapeCloseAction = new InputAction("CloseDialogue", InputActionType.Button, "<Keyboard>/escape");
        }

        private void OnEnable()
        {
            ResolveReferences();
            CacheUiElements();

            if (_escapeCloseAction != null)
            {
                _escapeCloseAction.performed += OnEscapePressed;
                _escapeCloseAction.Enable();
            }

            HideOverlayOnly();
        }

        private void Start()
        {
            ResolveReferences();
            if (_overlay == null || _choicesContainer == null || _boundRoot != Root)
            {
                CacheUiElements();
            }

            if (!_isOpen)
            {
                HideOverlayOnly();
            }
        }

        private void OnDisable()
        {
            if (_isOpen)
            {
                CloseInternal(restoreCursor: false);
            }

            if (_escapeCloseAction != null)
            {
                _escapeCloseAction.performed -= OnEscapePressed;
                _escapeCloseAction.Disable();
            }

            _boundRoot = null;
            _overlay = null;
            _choicesContainer = null;
        }

        private void OnDestroy()
        {
            _escapeCloseAction?.Dispose();
        }

        public void StartDialogue(DialogueData dialogue)
        {
            if (dialogue == null)
            {
                return;
            }

            ResolveReferences();
            if (IsBlockedByHigherModal())
            {
                return;
            }

            if (skillCreator != null && skillCreator.IsOpen)
            {
                skillCreator.SetOpen(false);
            }

            if (_overlay == null || _choicesContainer == null || _boundRoot != Root)
            {
                CacheUiElements();
            }

            DialogueNode startNode = dialogue.GetNode(dialogue.startNodeId);
            if (startNode == null && dialogue.nodes != null && dialogue.nodes.Count > 0)
            {
                startNode = dialogue.nodes[0];
            }

            if (startNode == null)
            {
                return;
            }

            _activeDialogue = dialogue;
            SetOpenState(true);
            DisplayNode(startNode);
        }

        public void CloseDialogue()
        {
            if (!_isOpen)
            {
                HideOverlayOnly();
                return;
            }

            CloseInternal(restoreCursor: true);
        }

        private void HideOverlayOnly()
        {
            _isOpen = false;
            _activeDialogue = null;
            _currentNode = null;
            _visibleChoices.Clear();
            _choicesContainer?.Clear();

            if (_overlay != null)
            {
                _overlay.AddToClassList("dialogue-overlay--hidden");
            }
        }

        private void CloseInternal(bool restoreCursor)
        {
            _activeDialogue = null;
            _currentNode = null;
            _visibleChoices.Clear();
            _choicesContainer?.Clear();
            SetOpenState(false, restoreCursor);
        }

        /// <summary>
        /// Programmatically selects a currently visible choice by index (used by buttons and automated tests).
        /// </summary>
        public void SelectChoice(int visibleIndex)
        {
            if (!_isOpen || visibleIndex < 0 || visibleIndex >= _visibleChoices.Count)
            {
                return;
            }

            DialogueChoice choice = _visibleChoices[visibleIndex];

            if (worldState != null && choice.stateEffects != null && choice.stateEffects.Count > 0)
            {
                worldState.ApplyMutations(choice.stateEffects);
            }

            if (string.IsNullOrWhiteSpace(choice.nextNodeId) || _activeDialogue == null)
            {
                CloseDialogue();
                return;
            }

            DialogueNode nextNode = _activeDialogue.GetNode(choice.nextNodeId);
            if (nextNode == null)
            {
                CloseDialogue();
                return;
            }

            DisplayNode(nextNode);
        }

        private void DisplayNode(DialogueNode node)
        {
            _currentNode = node;
            _visibleChoices.Clear();

            if (_overlay == null || _choicesContainer == null || _boundRoot != Root)
            {
                CacheUiElements();
            }

            string speaker = !string.IsNullOrWhiteSpace(node.speakerOverride)
                ? node.speakerOverride
                : (_activeDialogue != null && !string.IsNullOrWhiteSpace(_activeDialogue.speakerName)
                    ? _activeDialogue.speakerName
                    : "NPC");

            if (_speakerLabel != null)
            {
                _speakerLabel.text = speaker.ToUpperInvariant();
            }

            if (_bodyLabel != null)
            {
                _bodyLabel.text = node.bodyText ?? string.Empty;
            }

            _choicesContainer?.Clear();

            if (node.choices != null)
            {
                for (int i = 0; i < node.choices.Count; i++)
                {
                    DialogueChoice choice = node.choices[i];
                    if (choice == null) continue;

                    bool passes = worldState == null || worldState.EvaluateAllConditions(choice.conditions);
                    if (!passes)
                    {
                        continue;
                    }

                    int choiceIndex = _visibleChoices.Count;
                    _visibleChoices.Add(choice);

                    if (_choicesContainer != null)
                    {
                        Button btn = new Button(() => SelectChoice(choiceIndex));
                        btn.text = string.IsNullOrWhiteSpace(choice.choiceText) ? "Tiếp tục" : choice.choiceText;
                        btn.AddToClassList("dialogue-choice-btn");
                        _choicesContainer.Add(btn);
                    }
                }
            }

            if (_visibleChoices.Count == 0 && _choicesContainer != null)
            {
                Button closeBtn = new Button(CloseDialogue);
                closeBtn.text = "Kết thúc trò chuyện";
                closeBtn.AddToClassList("dialogue-choice-btn");
                _choicesContainer.Add(closeBtn);
            }
        }

        private void SetOpenState(bool open, bool restoreCursor = true)
        {
            _isOpen = open;

            if (_overlay != null)
            {
                _overlay.EnableInClassList("dialogue-overlay--hidden", !_isOpen);
            }

            if (_isOpen)
            {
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

            if (HasOtherBlockingModalOpen())
            {
                return;
            }

            if (playerController != null) playerController.InputLocked = false;
            if (comboDetector != null) comboDetector.InputLocked = false;
            if (meleeAttack != null) meleeAttack.InputLocked = false;
            if (playerInteractor != null) playerInteractor.InputLocked = false;
            if (skillCreator != null) skillCreator.ExternalLock = false;

            if (restoreCursor)
            {
                if (cameraController != null) cameraController.InputLocked = false;
                UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                UnityEngine.Cursor.visible = false;
            }
        }

        private bool IsBlockedByHigherModal()
        {
            if (pauseMenu != null && pauseMenu.IsPaused) return true;
            if (gameOver != null && gameOver.IsGameOver) return true;
            if (playerStats != null && !playerStats.IsAlive) return true;
            return false;
        }

        private bool HasOtherBlockingModalOpen()
        {
            if (IsBlockedByHigherModal()) return true;
            if (skillCreator != null && skillCreator.IsOpen) return true;
            return false;
        }

        private void OnEscapePressed(InputAction.CallbackContext ctx)
        {
            if (_isOpen)
            {
                LastClosedFrame = Time.frameCount;
                CloseDialogue();
            }
        }

        private void CacheUiElements()
        {
            if (_uiDocument == null)
            {
                _uiDocument = GetComponent<UIDocument>();
            }

            VisualElement root = Root;
            if (root == null)
            {
                return;
            }

            _boundRoot = root;
            root.pickingMode = PickingMode.Ignore;

            _overlay = root.Q<VisualElement>("dialogue-overlay");
            _speakerLabel = root.Q<Label>("speaker-name");
            _bodyLabel = root.Q<Label>("dialogue-body");
            _choicesContainer = root.Q<VisualElement>("choices-container");
        }

        private void ResolveReferences()
        {
            worldState = WorldStateManager.Resolve();
            if (playerController == null) playerController = FindAnyObjectByType<ThirdPersonPlayerController>();
            if (cameraController == null) cameraController = FindAnyObjectByType<ThirdPersonCameraController>();
            if (comboDetector == null) comboDetector = FindAnyObjectByType<MovementComboDetector>();
            if (meleeAttack == null) meleeAttack = FindAnyObjectByType<PlayerMeleeAttack>();
            if (playerInteractor == null) playerInteractor = FindAnyObjectByType<PlayerInteractor>();
            if (playerStats == null) playerStats = FindAnyObjectByType<PlayerStats>();
            if (skillCreator == null) skillCreator = FindAnyObjectByType<SkillCreatorController>();
            if (pauseMenu == null) pauseMenu = FindAnyObjectByType<PauseMenuController>();
            if (gameOver == null) gameOver = FindAnyObjectByType<GameOverController>();
        }
    }
}
