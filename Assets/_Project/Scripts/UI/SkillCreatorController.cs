using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using GameProject.CameraSystem;
using GameProject.Combat;
using GameProject.Interaction;
using GameProject.Player;
using GameProject.Skills;
using GameProject.Stats;

namespace GameProject.UI
{
    /// <summary>
    /// Controls the multi-elemental UI Toolkit Skill Creator modal (toggled with K).
    /// Lets players choose from 7 Elements, 7 Skill Forms, and 3-4 Movement Steps with live stat preview,
    /// while locking camera/movement and preserving all modal/Esc/PauseMenu safety.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class SkillCreatorController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private MovementComboDetector comboDetector;
        [SerializeField] private ThirdPersonPlayerController playerController;
        [SerializeField] private ThirdPersonCameraController cameraController;
        [SerializeField] private PlayerMeleeAttack meleeAttack;
        [SerializeField] private PlayerInteractor playerInteractor;
        [SerializeField] private PlayerStats playerStats;
        [SerializeField] private PauseMenuController pauseMenu;
        [SerializeField] private DialogueUiController dialogueUi;
        [SerializeField] private GameOverController gameOver;

        private const int MinSteps = 3;
        private const int MaxSteps = 4;

        private UIDocument _uiDocument;
        private VisualElement _boundRoot;
        private VisualElement _overlay;
        private TextField _nameInput;
        private Label _stepPreviewLabel;
        private Label _statsPreviewLabel;
        private Label _elementTraitLabel;
        private Label _formDescLabel;
        private Label _statusMessage;
        private ScrollView _equippedList;

        private Button _btnClose;
        private Button _btnUndoStep;
        private Button _btnClearSteps;
        private Button _btnSaveSkill;

        private Button _btnForward;
        private Button _btnBackward;
        private Button _btnLeft;
        private Button _btnRight;
        private Button _btnJump;
        private Button _btnDash;

        private readonly Dictionary<ElementType, Button> _elementButtons = new Dictionary<ElementType, Button>();
        private readonly Dictionary<ElementType, Action> _elementHandlers = new Dictionary<ElementType, Action>();
        private readonly Dictionary<SkillFormType, Button> _formButtons = new Dictionary<SkillFormType, Button>();
        private readonly Dictionary<SkillFormType, Action> _formHandlers = new Dictionary<SkillFormType, Action>();

        private InputAction _toggleMenuAction;
        private InputAction _escapeCloseAction;

        private readonly List<MoveStep> _draftSteps = new List<MoveStep>();
        private ElementType _selectedElement = ElementType.Fire;
        private SkillFormType _selectedForm = SkillFormType.DashStrike;
        private bool _isOpen;
        private bool _isComboSubscribed;

        public bool IsOpen => _isOpen;
        public bool ExternalLock { get; set; }
        public int LastClosedFrame { get; private set; } = -1;
        public VisualElement Root => _uiDocument != null ? _uiDocument.rootVisualElement : null;
        public ElementType SelectedElement => _selectedElement;
        public SkillFormType SelectedForm => _selectedForm;

        private void Awake()
        {
            _uiDocument = GetComponent<UIDocument>();
            _toggleMenuAction = new InputAction("ToggleSkillCreator", InputActionType.Button, "<Keyboard>/k");
            _escapeCloseAction = new InputAction("CloseSkillCreator", InputActionType.Button, "<Keyboard>/escape");
        }

        private void OnEnable()
        {
            ResolveReferences();
            BindUiElements();

            if (_toggleMenuAction != null)
            {
                _toggleMenuAction.performed += OnToggleKeyPressed;
                _toggleMenuAction.Enable();
            }

            if (_escapeCloseAction != null)
            {
                _escapeCloseAction.performed += OnEscapePressed;
                _escapeCloseAction.Enable();
            }

            SubscribeComboDetector();
            HideOverlayOnly();
        }

        private void Start()
        {
            ResolveReferences();
            if (_overlay == null || _boundRoot != Root)
            {
                BindUiElements();
            }

            SubscribeComboDetector();
            if (comboDetector != null)
            {
                RefreshEquippedList(comboDetector.EquippedSkills);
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

            UnbindUiElements();

            if (_toggleMenuAction != null)
            {
                _toggleMenuAction.performed -= OnToggleKeyPressed;
                _toggleMenuAction.Disable();
            }

            if (_escapeCloseAction != null)
            {
                _escapeCloseAction.performed -= OnEscapePressed;
                _escapeCloseAction.Disable();
            }

            UnsubscribeComboDetector();
        }

        private void OnDestroy()
        {
            _toggleMenuAction?.Dispose();
            _escapeCloseAction?.Dispose();
        }

        public void SetOpen(bool open)
        {
            ResolveReferences();
            if (_overlay == null || _boundRoot != Root)
            {
                BindUiElements();
            }

            if (open)
            {
                if (ExternalLock || IsBlockedByOtherModal())
                {
                    return;
                }

                _isOpen = true;
                if (_overlay != null)
                {
                    _overlay.RemoveFromClassList("creator-overlay--hidden");
                }

                if (playerController != null) playerController.InputLocked = true;
                if (cameraController != null) cameraController.InputLocked = true;
                if (meleeAttack != null) meleeAttack.InputLocked = true;
                if (playerInteractor != null) playerInteractor.InputLocked = true;

                if (comboDetector != null)
                {
                    SubscribeComboDetector();
                    comboDetector.InputLocked = true;
                    comboDetector.ClearBuffer();
                    RefreshEquippedList(comboDetector.EquippedSkills);
                }

                RefreshSelectionVisuals();
                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
                return;
            }

            if (!_isOpen)
            {
                HideOverlayOnly();
                return;
            }

            CloseInternal(restoreCursor: true);
        }

        public void ToggleOpen() => SetOpen(!_isOpen);

        public void SelectElement(ElementType element)
        {
            _selectedElement = element;
            RefreshSelectionVisuals();
            UpdateStatsPreview();
        }

        public void SelectForm(SkillFormType form)
        {
            _selectedForm = form;
            RefreshSelectionVisuals();
            UpdateStatsPreview();
        }

        public void AddStep(MoveStep step)
        {
            if (_draftSteps.Count >= MaxSteps)
            {
                SetStatus("Tối đa 4 bước cho mỗi chiêu thức. Bấm 'Xóa 1' để chỉnh sửa.", isError: true);
                return;
            }

            _draftSteps.Add(step);
            UpdateStepPreview();
            SetStatus($"Đã thêm bước {SkillLabelUtility.GetStepDisplayName(step)} ({_draftSteps.Count}/{MaxSteps}).", isError: false);
        }

        public bool TrySaveSkill(string overrideName = null)
        {
            string skillName = !string.IsNullOrWhiteSpace(overrideName)
                ? overrideName.Trim()
                : (_nameInput != null && _nameInput.value != null ? _nameInput.value.Trim() : string.Empty);

            if (string.IsNullOrWhiteSpace(skillName))
            {
                SetStatus("Vui lòng nhập tên chiêu thức!", isError: true);
                return false;
            }

            if (_draftSteps.Count < MinSteps || _draftSteps.Count > MaxSteps)
            {
                SetStatus($"Cần chọn từ {MinSteps} đến {MaxSteps} bước di chuyển (hiện có {_draftSteps.Count}).", isError: true);
                return false;
            }

            ResolveReferences();
            if (comboDetector == null)
            {
                SetStatus("Không tìm thấy MovementComboDetector trên Player!", isError: true);
                return false;
            }

            CustomSkillData newSkill = new CustomSkillData(
                skillName,
                _draftSteps,
                _selectedElement,
                _selectedForm);

            bool wasSubscribed = _isComboSubscribed;
            SubscribeComboDetector();
            comboDetector.AddOrUpdateSkill(newSkill);
            if (!wasSubscribed && !_isComboSubscribed)
            {
                RefreshEquippedList(comboDetector.EquippedSkills);
            }

            SetStatus(
                $"Đã lưu '{newSkill.skillName}' ({newSkill.FormatComboString()} — {newSkill.FormatEffectsString()})! Nhấn K để đóng và thử ngay.",
                isError: false,
                isSuccess: true);

            _draftSteps.Clear();
            UpdateStepPreview();
            return true;
        }

        /// <summary>
        /// Kept for backward compatibility with older external references.
        /// </summary>
        public void RefreshEffectUnlockStates()
        {
            UpdateStatsPreview();
        }

        private void HideOverlayOnly()
        {
            _isOpen = false;
            _nameInput?.Blur();
            if (_overlay != null)
            {
                _overlay.AddToClassList("creator-overlay--hidden");
            }
        }

        private void CloseInternal(bool restoreCursor)
        {
            _isOpen = false;
            _nameInput?.Blur();

            if (_overlay != null)
            {
                _overlay.AddToClassList("creator-overlay--hidden");
            }

            if (IsBlockedByOtherModal()) return;

            if (playerController != null) playerController.InputLocked = false;
            if (meleeAttack != null) meleeAttack.InputLocked = false;
            if (playerInteractor != null) playerInteractor.InputLocked = false;
            if (comboDetector != null) comboDetector.InputLocked = false;

            if (restoreCursor)
            {
                if (cameraController != null) cameraController.InputLocked = false;
                UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                UnityEngine.Cursor.visible = false;
            }
        }

        private bool IsBlockedByOtherModal()
        {
            if (pauseMenu != null && pauseMenu.IsPaused) return true;
            if (dialogueUi != null && dialogueUi.IsOpen) return true;
            if (gameOver != null && gameOver.IsGameOver) return true;
            if (playerStats != null && !playerStats.IsAlive) return true;
            return false;
        }

        private void SubscribeComboDetector()
        {
            if (comboDetector == null || _isComboSubscribed) return;

            comboDetector.OnSkillsListChanged += RefreshEquippedList;
            _isComboSubscribed = true;
        }

        private void UnsubscribeComboDetector()
        {
            if (comboDetector != null && _isComboSubscribed)
            {
                comboDetector.OnSkillsListChanged -= RefreshEquippedList;
            }

            _isComboSubscribed = false;
        }

        private void ResolveReferences()
        {
            if (comboDetector == null)
            {
                _isComboSubscribed = false;
                comboDetector = FindAnyObjectByType<MovementComboDetector>();
            }

            if (playerController == null) playerController = FindAnyObjectByType<ThirdPersonPlayerController>();
            if (cameraController == null) cameraController = FindAnyObjectByType<ThirdPersonCameraController>();
            if (meleeAttack == null) meleeAttack = FindAnyObjectByType<PlayerMeleeAttack>();
            if (playerInteractor == null) playerInteractor = FindAnyObjectByType<PlayerInteractor>();
            if (playerStats == null) playerStats = FindAnyObjectByType<PlayerStats>();
            if (pauseMenu == null) pauseMenu = FindAnyObjectByType<PauseMenuController>();
            if (dialogueUi == null) dialogueUi = FindAnyObjectByType<DialogueUiController>();
            if (gameOver == null) gameOver = FindAnyObjectByType<GameOverController>();
        }

        private void OnToggleKeyPressed(InputAction.CallbackContext ctx)
        {
            ResolveReferences();
            if (ExternalLock || IsBlockedByOtherModal()) return;

            // Do not close the modal while typing 'k' inside the skill name TextField
            if (_isOpen && IsTextFieldFocused()) return;

            ToggleOpen();
        }

        private void OnEscapePressed(InputAction.CallbackContext ctx)
        {
            if (_isOpen)
            {
                LastClosedFrame = Time.frameCount;
                SetOpen(false);
            }
        }

        private bool IsTextFieldFocused()
        {
            VisualElement root = Root;
            return root?.focusController?.focusedElement == _nameInput
                || (root?.focusController?.focusedElement is VisualElement el && _nameInput != null && _nameInput.Contains(el));
        }

        private void BindUiElements()
        {
            UnbindUiElements();

            VisualElement root = Root;
            if (root == null) return;

            _boundRoot = root;
            root.pickingMode = PickingMode.Ignore;

            _overlay = root.Q<VisualElement>("creator-overlay");
            _nameInput = root.Q<TextField>("skill-name-input");
            _stepPreviewLabel = root.Q<Label>("step-preview-label");
            _statsPreviewLabel = root.Q<Label>("stats-preview-label");
            _elementTraitLabel = root.Q<Label>("element-trait-label");
            _formDescLabel = root.Q<Label>("form-desc-label");
            _statusMessage = root.Q<Label>("status-message");
            _equippedList = root.Q<ScrollView>("equipped-list");

            _btnClose = root.Q<Button>("btn-close");
            _btnUndoStep = root.Q<Button>("btn-undo-step");
            _btnClearSteps = root.Q<Button>("btn-clear-steps");
            _btnSaveSkill = root.Q<Button>("btn-save-skill");

            _btnForward = root.Q<Button>("btn-step-forward");
            _btnBackward = root.Q<Button>("btn-step-backward");
            _btnLeft = root.Q<Button>("btn-step-left");
            _btnRight = root.Q<Button>("btn-step-right");
            _btnJump = root.Q<Button>("btn-step-jump");
            _btnDash = root.Q<Button>("btn-step-dash");

            if (_btnClose != null) _btnClose.clicked += OnCloseClicked;
            if (_btnUndoStep != null) _btnUndoStep.clicked += OnUndoStepClicked;
            if (_btnClearSteps != null) _btnClearSteps.clicked += OnClearStepsClicked;
            if (_btnSaveSkill != null) _btnSaveSkill.clicked += OnSaveSkillClicked;

            if (_btnForward != null) _btnForward.clicked += OnAddForward;
            if (_btnBackward != null) _btnBackward.clicked += OnAddBackward;
            if (_btnLeft != null) _btnLeft.clicked += OnAddLeft;
            if (_btnRight != null) _btnRight.clicked += OnAddRight;
            if (_btnJump != null) _btnJump.clicked += OnAddJump;
            if (_btnDash != null) _btnDash.clicked += OnAddDash;

            BindElementButton(root, ElementType.Fire, "btn-elem-fire");
            BindElementButton(root, ElementType.Frost, "btn-elem-frost");
            BindElementButton(root, ElementType.Lightning, "btn-elem-lightning");
            BindElementButton(root, ElementType.Wind, "btn-elem-wind");
            BindElementButton(root, ElementType.Earth, "btn-elem-earth");
            BindElementButton(root, ElementType.Light, "btn-elem-light");
            BindElementButton(root, ElementType.Void, "btn-elem-void");

            BindFormButton(root, SkillFormType.DashStrike, "btn-form-dash");
            BindFormButton(root, SkillFormType.NovaBurst, "btn-form-nova");
            BindFormButton(root, SkillFormType.ProjectileVolley, "btn-form-volley");
            BindFormButton(root, SkillFormType.MeteorSlam, "btn-form-meteor");
            BindFormButton(root, SkillFormType.VortexZone, "btn-form-vortex");
            BindFormButton(root, SkillFormType.BeamSlash, "btn-form-beam");
            BindFormButton(root, SkillFormType.AuraShield, "btn-form-aura");

            RefreshSelectionVisuals();
            UpdateStepPreview();
            UpdateStatsPreview();
        }

        private void BindElementButton(VisualElement root, ElementType element, string buttonName)
        {
            Button btn = root.Q<Button>(buttonName);
            if (btn == null) return;
            Action handler = () => SelectElement(element);
            btn.clicked += handler;
            _elementButtons[element] = btn;
            _elementHandlers[element] = handler;
        }

        private void BindFormButton(VisualElement root, SkillFormType form, string buttonName)
        {
            Button btn = root.Q<Button>(buttonName);
            if (btn == null) return;
            Action handler = () => SelectForm(form);
            btn.clicked += handler;
            _formButtons[form] = btn;
            _formHandlers[form] = handler;
        }

        private void UnbindUiElements()
        {
            if (_btnClose != null) _btnClose.clicked -= OnCloseClicked;
            if (_btnUndoStep != null) _btnUndoStep.clicked -= OnUndoStepClicked;
            if (_btnClearSteps != null) _btnClearSteps.clicked -= OnClearStepsClicked;
            if (_btnSaveSkill != null) _btnSaveSkill.clicked -= OnSaveSkillClicked;

            if (_btnForward != null) _btnForward.clicked -= OnAddForward;
            if (_btnBackward != null) _btnBackward.clicked -= OnAddBackward;
            if (_btnLeft != null) _btnLeft.clicked -= OnAddLeft;
            if (_btnRight != null) _btnRight.clicked -= OnAddRight;
            if (_btnJump != null) _btnJump.clicked -= OnAddJump;
            if (_btnDash != null) _btnDash.clicked -= OnAddDash;

            foreach (KeyValuePair<ElementType, Button> kv in _elementButtons)
            {
                if (kv.Value != null && _elementHandlers.TryGetValue(kv.Key, out Action h))
                {
                    kv.Value.clicked -= h;
                }
            }
            _elementButtons.Clear();
            _elementHandlers.Clear();

            foreach (KeyValuePair<SkillFormType, Button> kv in _formButtons)
            {
                if (kv.Value != null && _formHandlers.TryGetValue(kv.Key, out Action h))
                {
                    kv.Value.clicked -= h;
                }
            }
            _formButtons.Clear();
            _formHandlers.Clear();

            _boundRoot = null;
            _overlay = null;
        }

        private void OnCloseClicked() => SetOpen(false);
        private void OnAddForward() => AddStep(MoveStep.Forward);
        private void OnAddBackward() => AddStep(MoveStep.Backward);
        private void OnAddLeft() => AddStep(MoveStep.Left);
        private void OnAddRight() => AddStep(MoveStep.Right);
        private void OnAddJump() => AddStep(MoveStep.Jump);
        private void OnAddDash() => AddStep(MoveStep.Dash);
        private void OnSaveSkillClicked() => TrySaveSkill();

        private void OnUndoStepClicked()
        {
            if (_draftSteps.Count > 0)
            {
                _draftSteps.RemoveAt(_draftSteps.Count - 1);
                UpdateStepPreview();
            }
        }

        private void OnClearStepsClicked()
        {
            _draftSteps.Clear();
            UpdateStepPreview();
        }

        private void RefreshSelectionVisuals()
        {
            foreach (KeyValuePair<ElementType, Button> kv in _elementButtons)
            {
                kv.Value?.EnableInClassList("btn-element--selected", kv.Key == _selectedElement);
            }

            foreach (KeyValuePair<SkillFormType, Button> kv in _formButtons)
            {
                kv.Value?.EnableInClassList("btn-form--selected", kv.Key == _selectedForm);
            }

            if (_elementTraitLabel != null)
            {
                _elementTraitLabel.text = $"{SkillLabelUtility.GetElementDisplayName(_selectedElement)}: {SkillLabelUtility.GetElementShortTrait(_selectedElement)}";
            }

            if (_formDescLabel != null)
            {
                _formDescLabel.text = $"{SkillLabelUtility.GetFormDisplayName(_selectedForm)}: {SkillLabelUtility.GetFormDescription(_selectedForm)}";
            }
        }

        private void UpdateStepPreview()
        {
            if (_stepPreviewLabel == null) return;

            if (_draftSteps.Count == 0)
            {
                _stepPreviewLabel.text = "Chưa chọn bước nào (chọn 3–4 bước)";
                return;
            }

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < _draftSteps.Count; i++)
            {
                if (i > 0) sb.Append("  →  ");
                sb.Append('[');
                sb.Append(SkillLabelUtility.GetStepShortKey(_draftSteps[i]));
                sb.Append(']');
            }

            _stepPreviewLabel.text = sb.ToString();
        }

        private void UpdateStatsPreview()
        {
            if (_statsPreviewLabel == null) return;

            CustomSkillData.ComputeStats(_selectedElement, _selectedForm, out float dmg, out float stamina, out float cd, out float range);
            string dmgSuffix = _selectedForm == SkillFormType.VortexZone ? "/0.5s" : (_selectedForm == SkillFormType.ProjectileVolley ? "×3" : "");
            _statsPreviewLabel.text = $"Sát thương: {dmg:0}{dmgSuffix}  •  Stamina: {stamina:0}  •  Hồi chiêu: {cd:0.1}s  •  Tầm: {range:0.1}m";
        }

        private void RefreshEquippedList(IReadOnlyList<CustomSkillData> skills)
        {
            if (_equippedList == null) return;

            _equippedList.Clear();
            if (skills == null) return;

            for (int i = 0; i < skills.Count; i++)
            {
                CustomSkillData skill = skills[i];
                if (skill == null) continue;
                skill.MigrateLegacyIfNeeded();

                VisualElement card = new VisualElement();
                card.AddToClassList("equipped-card");
                card.style.borderLeftColor = SkillLabelUtility.GetElementColor(skill.element);

                VisualElement header = new VisualElement();
                header.AddToClassList("equipped-card-header");

                Label nameLabel = new Label(skill.skillName ?? string.Empty);
                nameLabel.AddToClassList("equipped-card-name");

                Label comboLabel = new Label(skill.FormatComboString());
                comboLabel.AddToClassList("equipped-card-combo");

                header.Add(nameLabel);
                header.Add(comboLabel);

                Label metaLabel = new Label($"{skill.FormatEffectsString()}  •  DMG {skill.baseDamage:0}  •  ST {skill.staminaCost:0}  •  CD {skill.cooldown:0.1}s");
                metaLabel.AddToClassList("equipped-card-meta");

                card.Add(header);
                card.Add(metaLabel);
                _equippedList.Add(card);
            }
        }

        private void SetStatus(string message, bool isError, bool isSuccess = false)
        {
            if (_statusMessage == null) return;

            _statusMessage.text = message;
            _statusMessage.EnableInClassList("status-message--error", isError);
            _statusMessage.EnableInClassList("status-message--success", isSuccess);
        }
    }
}
