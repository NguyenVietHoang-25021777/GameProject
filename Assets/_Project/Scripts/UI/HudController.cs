using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;
using GameProject.Interaction;
using GameProject.Quests;
using GameProject.Skills;
using GameProject.Stats;

namespace GameProject.UI
{
    /// <summary>
    /// Binds PlayerStats (HP/Stamina), MovementComboDetector (skill banner, live combo buffer,
    /// equipped skill list), PlayerInteractor ([E] prompt), and QuestTrackerManager (Quest Tracker)
    /// to the UI Toolkit HUD (UIDocument).
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class HudController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerStats playerStats;
        [SerializeField] private MovementComboDetector comboDetector;
        [SerializeField] private PlayerInteractor playerInteractor;
        [SerializeField] private QuestTrackerManager questTracker;

        [Header("Skill Banner")]
        [SerializeField] private float bannerDisplayDuration = 2.6f;

        private const string ExhaustedClassName = "bar-fill--exhausted";
        private const string LowHealthClassName = "bar-fill--low";
        private const string BannerHiddenClass = "skill-banner--hidden";
        private const string BannerWarningClass = "skill-banner--warning";
        private const string KickerWarningClass = "skill-banner-kicker--warning";
        private const string BufferHiddenClass = "combo-buffer-bar--hidden";
        private const string PromptHiddenClass = "interact-prompt--hidden";
        private const string MountHintHiddenClass = "mount-flight-hint--hidden";
        private const string MountHintBoostClass = "mount-flight-hint--boost";

        private UIDocument _uiDocument;
        private VisualElement _boundRoot;
        private VisualElement _hpFill;
        private Label _hpValueLabel;
        private VisualElement _staminaFill;
        private Label _staminaValueLabel;

        private VisualElement _skillsLegendList;
        private VisualElement _questPanel;
        private Label _questCategory;
        private Label _questTitle;
        private Label _questDesc;

        private VisualElement _skillBanner;
        private Label _skillBannerKicker;
        private Label _skillBannerName;
        private Label _skillBannerDetail;
        private VisualElement _interactPrompt;
        private Label _interactPromptText;
        private VisualElement _comboBufferBar;
        private Label _comboBufferText;
        private VisualElement _mountFlightHint;
        private Label _mountFlightHintText;

        private bool _isStatsSubscribed;
        private bool _isSkillsSubscribed;
        private bool _isInteractorSubscribed;
        private bool _isQuestSubscribed;
        private bool _hasStarted;
        private float _bannerTimer;

        public VisualElement Root => _uiDocument != null ? _uiDocument.rootVisualElement : null;

        private void Awake()
        {
            _uiDocument = GetComponent<UIDocument>();
        }

        private void OnEnable()
        {
            CacheUiElements();
            BindPlayerStats(syncValues: _hasStarted);
            BindComboDetector(syncValues: _hasStarted);
            BindInteractor(syncValues: _hasStarted);
            BindQuestTracker(syncValues: _hasStarted);
        }

        private void Start()
        {
            _hasStarted = true;
            EnsureUiCached();

            if (!_isStatsSubscribed || playerStats == null) BindPlayerStats(syncValues: true);
            else if (playerStats != null)
            {
                SetHealth(playerStats.CurrentHealth, playerStats.MaxHealth);
                SetStamina(playerStats.CurrentStamina, playerStats.MaxStamina);
            }

            if (!_isSkillsSubscribed || comboDetector == null) BindComboDetector(syncValues: true);
            else if (comboDetector != null)
            {
                RefreshSkillsLegend(comboDetector.EquippedSkills);
                UpdateComboBufferDisplay(comboDetector.CurrentBuffer);
            }

            if (!_isInteractorSubscribed || playerInteractor == null) BindInteractor(syncValues: true);
            else if (playerInteractor != null)
            {
                UpdateInteractPrompt(playerInteractor.CurrentTarget);
            }

            if (!_isQuestSubscribed || questTracker == null) BindQuestTracker(syncValues: true);
            else if (questTracker != null)
            {
                UpdateQuestDisplay(questTracker.CurrentQuest);
            }
        }

        private void OnDisable()
        {
            UnbindPlayerStats();
            UnbindComboDetector();
            UnbindInteractor();
            UnbindQuestTracker();
            _boundRoot = null;
        }

        private void Update()
        {
            if (_bannerTimer > 0f)
            {
                _bannerTimer -= Time.deltaTime;
                if (_bannerTimer <= 0f && _skillBanner != null)
                {
                    _skillBanner.AddToClassList(BannerHiddenClass);
                }
            }
        }

        public void SetHealth(float current, float max)
        {
            EnsureUiCached();
            float safeMax = Mathf.Max(1f, max);
            float clamped = Mathf.Clamp(current, 0f, safeMax);
            float percent = (clamped / safeMax) * 100f;

            if (_hpFill != null)
            {
                _hpFill.style.width = Length.Percent(percent);
                bool isLow = (clamped / safeMax) <= 0.25f;
                _hpFill.EnableInClassList(LowHealthClassName, isLow);
            }

            if (_hpValueLabel != null)
            {
                _hpValueLabel.text = $"{Mathf.CeilToInt(clamped)} / {Mathf.CeilToInt(safeMax)}";
            }
        }

        public void SetStamina(float current, float max)
        {
            EnsureUiCached();
            float safeMax = Mathf.Max(1f, max);
            float clamped = Mathf.Clamp(current, 0f, safeMax);
            float percent = (clamped / safeMax) * 100f;

            if (_staminaFill != null)
            {
                _staminaFill.style.width = Length.Percent(percent);
                bool exhausted = playerStats != null && playerStats.IsExhausted;
                _staminaFill.EnableInClassList(ExhaustedClassName, exhausted);
            }

            if (_staminaValueLabel != null)
            {
                _staminaValueLabel.text = $"{Mathf.CeilToInt(clamped)} / {Mathf.CeilToInt(safeMax)}";
            }
        }

        public void SetMountFlightHintVisible(bool visible, bool boosting = false)
        {
            EnsureUiCached();
            if (_mountFlightHint == null)
            {
                return;
            }

            _mountFlightHint.EnableInClassList(MountHintHiddenClass, !visible);
            _mountFlightHint.EnableInClassList(MountHintBoostClass, visible && boosting);
            if (_mountFlightHintText != null)
            {
                _mountFlightHintText.text = boosting
                    ? "[R] Xuống thú cưỡi  |  [Space/Ctrl] Lên/Xuống  |  [Shift] ĐANG TĂNG TỐC BAY ⚡"
                    : "[R] Xuống thú cưỡi  |  [Space/Ctrl] Lên/Xuống  |  [Shift] Tăng tốc bay";
            }
        }

        public void ShowCustomBanner(string kicker, string title, string detail, float duration = 3.2f)
        {
            EnsureUiCached();
            if (_skillBanner == null)
            {
                return;
            }

            _skillBanner.RemoveFromClassList(BannerHiddenClass);
            _skillBanner.RemoveFromClassList(BannerWarningClass);

            if (_skillBannerKicker != null)
            {
                _skillBannerKicker.RemoveFromClassList(KickerWarningClass);
                _skillBannerKicker.text = kicker ?? string.Empty;
            }

            if (_skillBannerName != null) _skillBannerName.text = title ?? string.Empty;
            if (_skillBannerDetail != null) _skillBannerDetail.text = detail ?? string.Empty;

            _bannerTimer = Mathf.Max(0.1f, duration);
        }

        public void ShowSkillActivated(CustomSkillData skill)
        {
            if (skill == null)
            {
                return;
            }

            ShowCustomBanner(
                "KÍCH HOẠT CHIÊU THỨC",
                (skill.skillName ?? string.Empty).ToUpperInvariant(),
                $"{skill.FormatComboString()}  |  {skill.FormatEffectsString()}",
                bannerDisplayDuration);
        }

        public void ShowSkillFailed(CustomSkillData skill, string reason)
        {
            EnsureUiCached();
            if (skill == null || _skillBanner == null)
            {
                return;
            }

            _skillBanner.RemoveFromClassList(BannerHiddenClass);
            _skillBanner.AddToClassList(BannerWarningClass);

            if (_skillBannerKicker != null)
            {
                _skillBannerKicker.AddToClassList(KickerWarningClass);
                _skillBannerKicker.text = "KHÔNG THỂ KÍCH HOẠT";
            }

            if (_skillBannerName != null) _skillBannerName.text = (skill.skillName ?? string.Empty).ToUpperInvariant();
            if (_skillBannerDetail != null) _skillBannerDetail.text = reason ?? string.Empty;

            _bannerTimer = 1.6f;
        }

        public void UpdateInteractPrompt(IInteractable target)
        {
            EnsureUiCached();
            if (_interactPrompt == null || _interactPromptText == null)
            {
                return;
            }

            bool targetDestroyed = target is UnityEngine.Object unityObj && unityObj == null;
            if (target == null || targetDestroyed || !target.CanInteract)
            {
                _interactPrompt.AddToClassList(PromptHiddenClass);
                return;
            }

            _interactPromptText.text = $"Nhấn [E] để tương tác với {target.InteractionName}";
            _interactPrompt.RemoveFromClassList(PromptHiddenClass);
        }

        public void UpdateQuestDisplay(QuestDisplayState quest)
        {
            EnsureUiCached();
            if (string.IsNullOrEmpty(quest.CategoryLabel) &&
                string.IsNullOrEmpty(quest.Title) &&
                string.IsNullOrEmpty(quest.Description))
            {
                return;
            }

            if (_questCategory != null)
            {
                _questCategory.text = quest.CategoryLabel ?? string.Empty;
                _questCategory.EnableInClassList("quest-category--secret", quest.Tone == QuestTone.Secret);
                _questCategory.EnableInClassList("quest-category--danger", quest.Tone == QuestTone.Danger);
                _questCategory.EnableInClassList("quest-category--completed", quest.Tone == QuestTone.Completed);
            }

            if (_questPanel != null)
            {
                _questPanel.EnableInClassList("quest-panel--secret", quest.Tone == QuestTone.Secret);
                _questPanel.EnableInClassList("quest-panel--danger", quest.Tone == QuestTone.Danger);
                _questPanel.EnableInClassList("quest-panel--completed", quest.Tone == QuestTone.Completed);
            }

            if (_questTitle != null) _questTitle.text = quest.Title ?? string.Empty;
            if (_questDesc != null) _questDesc.text = quest.Description ?? string.Empty;
        }

        public void UpdateComboBufferDisplay(IReadOnlyList<MoveStep> steps)
        {
            EnsureUiCached();
            if (_comboBufferBar == null || _comboBufferText == null)
            {
                return;
            }

            if (steps == null || steps.Count == 0)
            {
                _comboBufferBar.AddToClassList(BufferHiddenClass);
                _comboBufferText.text = string.Empty;
                return;
            }

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < steps.Count; i++)
            {
                if (i > 0) sb.Append("  →  ");
                sb.Append('[');
                sb.Append(SkillLabelUtility.GetStepShortKey(steps[i]));
                sb.Append(']');
            }

            _comboBufferText.text = sb.ToString();
            _comboBufferBar.RemoveFromClassList(BufferHiddenClass);
        }

        public void RefreshSkillsLegend(IReadOnlyList<CustomSkillData> skills)
        {
            EnsureUiCached();
            if (_skillsLegendList == null)
            {
                return;
            }

            _skillsLegendList.Clear();

            if (skills == null)
            {
                return;
            }

            for (int i = 0; i < skills.Count; i++)
            {
                CustomSkillData skill = skills[i];
                if (skill == null) continue;

                VisualElement row = new VisualElement();
                row.AddToClassList("legend-item");
                row.pickingMode = PickingMode.Ignore;

                Label nameLabel = new Label(skill.skillName ?? string.Empty);
                nameLabel.AddToClassList("legend-item-name");
                nameLabel.pickingMode = PickingMode.Ignore;

                Label comboLabel = new Label(skill.FormatComboString());
                comboLabel.AddToClassList("legend-item-combo");
                comboLabel.pickingMode = PickingMode.Ignore;

                row.Add(nameLabel);
                row.Add(comboLabel);
                _skillsLegendList.Add(row);
            }
        }

        private void EnsureUiCached()
        {
            VisualElement root = Root;
            if (root != null && (_boundRoot != root || _hpFill == null || _skillBanner == null))
            {
                CacheUiElements();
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

            _hpFill = root.Q<VisualElement>("hp-fill");
            _hpValueLabel = root.Q<Label>("hp-value");
            _staminaFill = root.Q<VisualElement>("stamina-fill");
            _staminaValueLabel = root.Q<Label>("stamina-value");

            _skillsLegendList = root.Q<VisualElement>("skills-legend-list");
            _questPanel = root.Q<VisualElement>("quest-panel");
            _questCategory = root.Q<Label>("quest-category");
            _questTitle = root.Q<Label>("quest-title");
            _questDesc = root.Q<Label>("quest-desc");

            _skillBanner = root.Q<VisualElement>("skill-banner");
            _skillBannerKicker = root.Q<Label>("skill-banner-kicker");
            _skillBannerName = root.Q<Label>("skill-banner-name");
            _skillBannerDetail = root.Q<Label>("skill-banner-detail");

            _interactPrompt = root.Q<VisualElement>("interact-prompt");
            _interactPromptText = root.Q<Label>("interact-prompt-text");
            _comboBufferBar = root.Q<VisualElement>("combo-buffer-bar");
            _comboBufferText = root.Q<Label>("combo-buffer-text");
            _mountFlightHint = root.Q<VisualElement>("mount-flight-hint");
            _mountFlightHintText = root.Q<Label>("mount-flight-hint-text");
        }

        private void BindPlayerStats(bool syncValues = true)
        {
            if (playerStats == null)
            {
                _isStatsSubscribed = false;
                playerStats = FindAnyObjectByType<PlayerStats>();
            }
            if (playerStats == null || _isStatsSubscribed) return;

            playerStats.OnHealthChanged += SetHealth;
            playerStats.OnStaminaChanged += SetStamina;
            _isStatsSubscribed = true;

            if (syncValues)
            {
                SetHealth(playerStats.CurrentHealth, playerStats.MaxHealth);
                SetStamina(playerStats.CurrentStamina, playerStats.MaxStamina);
            }
        }

        private void UnbindPlayerStats()
        {
            if (playerStats != null && _isStatsSubscribed)
            {
                playerStats.OnHealthChanged -= SetHealth;
                playerStats.OnStaminaChanged -= SetStamina;
            }
            _isStatsSubscribed = false;
        }

        private void BindComboDetector(bool syncValues = true)
        {
            if (comboDetector == null)
            {
                _isSkillsSubscribed = false;
                comboDetector = FindAnyObjectByType<MovementComboDetector>();
            }
            if (comboDetector == null || _isSkillsSubscribed) return;

            comboDetector.OnSkillActivated += ShowSkillActivated;
            comboDetector.OnSkillFailed += ShowSkillFailed;
            comboDetector.OnComboBufferChanged += UpdateComboBufferDisplay;
            comboDetector.OnSkillsListChanged += RefreshSkillsLegend;
            _isSkillsSubscribed = true;

            if (syncValues)
            {
                RefreshSkillsLegend(comboDetector.EquippedSkills);
                UpdateComboBufferDisplay(comboDetector.CurrentBuffer);
            }
        }

        private void UnbindComboDetector()
        {
            if (comboDetector != null && _isSkillsSubscribed)
            {
                comboDetector.OnSkillActivated -= ShowSkillActivated;
                comboDetector.OnSkillFailed -= ShowSkillFailed;
                comboDetector.OnComboBufferChanged -= UpdateComboBufferDisplay;
                comboDetector.OnSkillsListChanged -= RefreshSkillsLegend;
            }
            _isSkillsSubscribed = false;
        }

        private void BindInteractor(bool syncValues = true)
        {
            if (playerInteractor == null)
            {
                _isInteractorSubscribed = false;
                playerInteractor = FindAnyObjectByType<PlayerInteractor>();
            }
            if (playerInteractor == null || _isInteractorSubscribed) return;

            playerInteractor.OnFocusTargetChanged += UpdateInteractPrompt;
            _isInteractorSubscribed = true;

            if (syncValues)
            {
                UpdateInteractPrompt(playerInteractor.CurrentTarget);
            }
        }

        private void UnbindInteractor()
        {
            if (playerInteractor != null && _isInteractorSubscribed)
            {
                playerInteractor.OnFocusTargetChanged -= UpdateInteractPrompt;
            }
            _isInteractorSubscribed = false;
        }

        private void BindQuestTracker(bool syncValues = true)
        {
            if (questTracker == null)
            {
                _isQuestSubscribed = false;
                questTracker = FindAnyObjectByType<QuestTrackerManager>();
            }
            if (questTracker == null || _isQuestSubscribed) return;

            questTracker.OnQuestUpdated += UpdateQuestDisplay;
            _isQuestSubscribed = true;

            if (syncValues)
            {
                UpdateQuestDisplay(questTracker.CurrentQuest);
            }
        }

        private void UnbindQuestTracker()
        {
            if (questTracker != null && _isQuestSubscribed)
            {
                questTracker.OnQuestUpdated -= UpdateQuestDisplay;
            }
            _isQuestSubscribed = false;
        }
    }
}
