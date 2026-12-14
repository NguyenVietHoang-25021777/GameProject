using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using GameProject.Combat;
using GameProject.Feedback;
using GameProject.Player;
using GameProject.Stats;

namespace GameProject.Skills
{
    /// <summary>
    /// Records discrete movement/action steps within a rolling time window (default 1.5s)
    /// and triggers matching multi-elemental CustomSkillData combos using PlayerStats Stamina.
    /// Supports all 7 Elements x 7 Skill Forms, elemental reactions, and backward compatibility with legacy saves/shrines.
    /// </summary>
    [RequireComponent(typeof(PlayerStats))]
    [RequireComponent(typeof(ThirdPersonPlayerController))]
    public class MovementComboDetector : MonoBehaviour
    {
        private struct TimedStep
        {
            public MoveStep Step;
            public float Timestamp;
        }

        [Header("References")]
        [SerializeField] private PlayerStats playerStats;
        [SerializeField] private ThirdPersonPlayerController playerController;
        [SerializeField] private SkillVFXController skillVfx;

        [Header("Combo Settings")]
        [SerializeField] private float comboWindowSeconds = 1.5f;
        [SerializeField] private int maxBufferLength = 6;

        [Header("Form Tuning")]
        [SerializeField] private float dashImpulseSpeed = 18.5f;
        [SerializeField] private float dashUpwardLift = 1.5f;
        [SerializeField] private float dashHitRadius = 1.75f;
        [SerializeField] private float dashHitDuration = 0.30f;
        [SerializeField] private float meteorLeapVelocity = 13.8f;
        [SerializeField] private float vortexCastDistance = 5.2f;
        [SerializeField] private float beamHitRadius = 1.45f;
        [SerializeField] private float shockwavePhysicsForce = 10.0f;

        [Header("Unlocked Legacy Effects (Kept for SkillShards & Save Compatibility)")]
        [SerializeField] private List<SkillEffectType> unlockedEffects = new List<SkillEffectType>
        {
            SkillEffectType.ForwardLunge,
            SkillEffectType.AreaShockwave,
            SkillEffectType.HighLeap,
            SkillEffectType.HealBurst
        };

        [Header("Equipped Skills")]
        [SerializeField] private List<CustomSkillData> equippedSkills = new List<CustomSkillData>();

        private readonly List<TimedStep> _timedBuffer = new List<TimedStep>();
        private readonly List<MoveStep> _publicBuffer = new List<MoveStep>();
        private readonly Dictionary<CustomSkillData, float> _cooldownReadyTimes = new Dictionary<CustomSkillData, float>();
        private readonly HashSet<IDamageable> _dashHitTargets = new HashSet<IDamageable>();
        private readonly HashSet<IDamageable> _aoeHitTargets = new HashSet<IDamageable>();

        // Active DashStrike state
        private float _activeDashTimer;
        private ElementType _activeDashElement = ElementType.Fire;
        private float _activeDashDamage = 32f;

        // Active MeteorSlam landing state
        private bool _awaitingMeteorLanding;
        private bool _meteorLeftGround;
        private float _meteorElapsed;
        private ElementType _meteorElement = ElementType.Earth;
        private float _meteorDamage = 46f;
        private float _meteorRange = 6.2f;

        private bool _inputLocked;

        private AudioFeedbackManager _audioManager;
        private CameraShake _cameraShake;

        private InputAction _forwardAction;
        private InputAction _backwardAction;
        private InputAction _leftAction;
        private InputAction _rightAction;
        private InputAction _jumpAction;
        private InputAction _dashAction;

        public bool InputLocked
        {
            get => _inputLocked;
            set
            {
                if (_inputLocked == value) return;
                _inputLocked = value;
                if (_inputLocked) ClearBuffer();
            }
        }

        public IReadOnlyList<CustomSkillData> EquippedSkills => equippedSkills;
        public IReadOnlyList<SkillEffectType> UnlockedEffects => unlockedEffects;
        public IReadOnlyList<MoveStep> CurrentBuffer => _publicBuffer;

        public event Action<CustomSkillData> OnSkillActivated;
        public event Action<CustomSkillData, string> OnSkillFailed;
        public event Action<IReadOnlyList<MoveStep>> OnComboBufferChanged;
        public event Action<IReadOnlyList<CustomSkillData>> OnSkillsListChanged;
        public event Action<SkillEffectType> OnEffectUnlocked;
        public event Action<IReadOnlyList<SkillEffectType>> OnUnlockedEffectsChanged;

        private void Awake()
        {
            if (playerStats == null) playerStats = GetComponent<PlayerStats>();
            if (playerController == null) playerController = GetComponent<ThirdPersonPlayerController>();
            if (skillVfx == null) skillVfx = GetComponent<SkillVFXController>();

            EnsureDefaultUnlockedEffects();
            EnsureDefaultSkills();
            MigrateAllEquippedSkills();
            InitializeStepActions();
        }

        private void OnEnable()
        {
            BindStepActions(true);
            EnableStepActions(true);
        }

        private void OnDisable()
        {
            BindStepActions(false);
            EnableStepActions(false);
            ClearBuffer();
        }

        private void OnDestroy()
        {
            BindStepActions(false);
            EnableStepActions(false);
            _forwardAction?.Dispose();
            _backwardAction?.Dispose();
            _leftAction?.Dispose();
            _rightAction?.Dispose();
            _jumpAction?.Dispose();
            _dashAction?.Dispose();
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f) return;

            PruneExpiredSteps();
            TickActiveDashHitbox();
            TickMeteorLanding();
        }

        /// <summary>
        /// Records a movement step into the rolling combo buffer and checks for a matching skill.
        /// </summary>
        public void RecordStep(MoveStep step)
        {
            if (_inputLocked || Time.timeScale <= 0f || (playerStats != null && !playerStats.IsAlive))
            {
                return;
            }

            PruneExpiredSteps();

            _timedBuffer.Add(new TimedStep
            {
                Step = step,
                Timestamp = Time.time
            });

            while (_timedBuffer.Count > maxBufferLength)
            {
                _timedBuffer.RemoveAt(0);
            }

            SyncPublicBuffer();

            if (!TryMatchAndActivateSkill())
            {
                OnComboBufferChanged?.Invoke(_publicBuffer);
            }
        }

        /// <summary>
        /// Adds a new custom skill at runtime (or replaces an existing skill with the exact same combo sequence).
        /// </summary>
        public void AddOrUpdateSkill(CustomSkillData skill)
        {
            if (skill == null || !skill.IsValid())
            {
                return;
            }

            skill.MigrateLegacyIfNeeded();

            for (int i = 0; i < equippedSkills.Count; i++)
            {
                if (equippedSkills[i] != null && equippedSkills[i].HasSameCombo(skill.comboSteps))
                {
                    _cooldownReadyTimes.Remove(equippedSkills[i]);
                    equippedSkills[i] = skill;
                    OnSkillsListChanged?.Invoke(equippedSkills);
                    return;
                }
            }

            equippedSkills.Add(skill);
            OnSkillsListChanged?.Invoke(equippedSkills);
        }

        public float GetRemainingCooldown(CustomSkillData skill)
        {
            if (skill != null && _cooldownReadyTimes.TryGetValue(skill, out float readyTime))
            {
                return Mathf.Max(0f, readyTime - Time.time);
            }

            return 0f;
        }

        public void ClearBuffer()
        {
            if (_timedBuffer.Count == 0 && _publicBuffer.Count == 0) return;

            _timedBuffer.Clear();
            _publicBuffer.Clear();
            OnComboBufferChanged?.Invoke(_publicBuffer);
        }

        public List<CustomSkillData> ExportSkillsCopy()
        {
            List<CustomSkillData> copy = new List<CustomSkillData>();
            if (equippedSkills == null) return copy;

            for (int i = 0; i < equippedSkills.Count; i++)
            {
                CustomSkillData src = equippedSkills[i];
                if (src == null) continue;
                copy.Add(src.Clone());
            }

            return copy;
        }

        public void ImportSkills(List<CustomSkillData> skills)
        {
            if (skills == null || skills.Count == 0) return;

            equippedSkills = new List<CustomSkillData>(skills.Count);
            for (int i = 0; i < skills.Count; i++)
            {
                CustomSkillData src = skills[i];
                if (src == null || !src.IsValid()) continue;
                equippedSkills.Add(src.Clone());
            }

            EnsureDefaultSkills();
            _cooldownReadyTimes.Clear();
            OnSkillsListChanged?.Invoke(equippedSkills);
        }

        public bool IsEffectUnlocked(SkillEffectType effect)
        {
            return unlockedEffects != null && unlockedEffects.Contains(effect);
        }

        public bool UnlockEffect(SkillEffectType effect)
        {
            EnsureDefaultUnlockedEffects();
            if (unlockedEffects.Contains(effect)) return false;

            unlockedEffects.Add(effect);
            OnEffectUnlocked?.Invoke(effect);
            OnUnlockedEffectsChanged?.Invoke(unlockedEffects);
            return true;
        }

        public List<SkillEffectType> ExportUnlockedEffectsCopy()
        {
            EnsureDefaultUnlockedEffects();
            return new List<SkillEffectType>(unlockedEffects);
        }

        public void ImportUnlockedEffects(List<SkillEffectType> effects)
        {
            unlockedEffects = new List<SkillEffectType>();
            EnsureDefaultUnlockedEffects();

            if (effects != null)
            {
                for (int i = 0; i < effects.Count; i++)
                {
                    if (!unlockedEffects.Contains(effects[i]))
                    {
                        unlockedEffects.Add(effects[i]);
                    }
                }
            }

            OnUnlockedEffectsChanged?.Invoke(unlockedEffects);
        }

        private void EnsureDefaultUnlockedEffects()
        {
            if (unlockedEffects == null) unlockedEffects = new List<SkillEffectType>();

            if (!unlockedEffects.Contains(SkillEffectType.ForwardLunge)) unlockedEffects.Add(SkillEffectType.ForwardLunge);
            if (!unlockedEffects.Contains(SkillEffectType.AreaShockwave)) unlockedEffects.Add(SkillEffectType.AreaShockwave);
            if (!unlockedEffects.Contains(SkillEffectType.HighLeap)) unlockedEffects.Add(SkillEffectType.HighLeap);
            if (!unlockedEffects.Contains(SkillEffectType.HealBurst)) unlockedEffects.Add(SkillEffectType.HealBurst);
        }

        /// <summary>
        /// Preloads all 7 signature multi-elemental starter skills (1 per Element) when empty.
        /// </summary>
        public static List<CustomSkillData> CreateDefaultSignatureSkills()
        {
            return new List<CustomSkillData>
            {
                new CustomSkillData(
                    "Hỏa Long Trảm",
                    new[] { MoveStep.Forward, MoveStep.Forward, MoveStep.Jump },
                    ElementType.Fire,
                    SkillFormType.DashStrike),
                new CustomSkillData(
                    "Băng Tinh Bộc Phá",
                    new[] { MoveStep.Left, MoveStep.Right, MoveStep.Jump },
                    ElementType.Frost,
                    SkillFormType.NovaBurst),
                new CustomSkillData(
                    "Lôi Điện Liên Kích",
                    new[] { MoveStep.Forward, MoveStep.Right, MoveStep.Dash },
                    ElementType.Lightning,
                    SkillFormType.ProjectileVolley),
                new CustomSkillData(
                    "Phong Bạo Toàn Phong",
                    new[] { MoveStep.Backward, MoveStep.Forward, MoveStep.Jump },
                    ElementType.Wind,
                    SkillFormType.VortexZone),
                new CustomSkillData(
                    "Địa Chấn Trụ Thạch",
                    new[] { MoveStep.Backward, MoveStep.Backward, MoveStep.Jump },
                    ElementType.Earth,
                    SkillFormType.MeteorSlam),
                new CustomSkillData(
                    "Quang Minh Hộ Thể",
                    new[] { MoveStep.Left, MoveStep.Backward, MoveStep.Right },
                    ElementType.Light,
                    SkillFormType.AuraShield),
                new CustomSkillData(
                    "Hư Không Hắc Động",
                    new[] { MoveStep.Right, MoveStep.Left, MoveStep.Dash },
                    ElementType.Void,
                    SkillFormType.VortexZone)
            };
        }

        private void EnsureDefaultSkills()
        {
            if (equippedSkills != null && equippedSkills.Count > 0)
            {
                return;
            }

            equippedSkills = CreateDefaultSignatureSkills();
        }

        private void MigrateAllEquippedSkills()
        {
            if (equippedSkills == null) return;
            for (int i = 0; i < equippedSkills.Count; i++)
            {
                equippedSkills[i]?.MigrateLegacyIfNeeded();
            }
        }

        private void InitializeStepActions()
        {
            _forwardAction = new InputAction("StepForward", InputActionType.Button);
            _forwardAction.AddBinding("<Keyboard>/w");
            _forwardAction.AddBinding("<Keyboard>/upArrow");

            _backwardAction = new InputAction("StepBackward", InputActionType.Button);
            _backwardAction.AddBinding("<Keyboard>/s");
            _backwardAction.AddBinding("<Keyboard>/downArrow");

            _leftAction = new InputAction("StepLeft", InputActionType.Button);
            _leftAction.AddBinding("<Keyboard>/a");
            _leftAction.AddBinding("<Keyboard>/leftArrow");

            _rightAction = new InputAction("StepRight", InputActionType.Button);
            _rightAction.AddBinding("<Keyboard>/d");
            _rightAction.AddBinding("<Keyboard>/rightArrow");

            _jumpAction = new InputAction("StepJump", InputActionType.Button, "<Keyboard>/space");
            _dashAction = new InputAction("StepDash", InputActionType.Button, "<Keyboard>/leftShift");
        }

        private void BindStepActions(bool register)
        {
            if (_forwardAction != null) _forwardAction.performed -= OnForwardPerformed;
            if (_backwardAction != null) _backwardAction.performed -= OnBackwardPerformed;
            if (_leftAction != null) _leftAction.performed -= OnLeftPerformed;
            if (_rightAction != null) _rightAction.performed -= OnRightPerformed;
            if (_jumpAction != null) _jumpAction.performed -= OnJumpPerformed;
            if (_dashAction != null) _dashAction.performed -= OnDashPerformed;

            if (register)
            {
                if (_forwardAction != null) _forwardAction.performed += OnForwardPerformed;
                if (_backwardAction != null) _backwardAction.performed += OnBackwardPerformed;
                if (_leftAction != null) _leftAction.performed += OnLeftPerformed;
                if (_rightAction != null) _rightAction.performed += OnRightPerformed;
                if (_jumpAction != null) _jumpAction.performed += OnJumpPerformed;
                if (_dashAction != null) _dashAction.performed += OnDashPerformed;
            }
        }

        private void EnableStepActions(bool enable)
        {
            if (enable)
            {
                _forwardAction?.Enable();
                _backwardAction?.Enable();
                _leftAction?.Enable();
                _rightAction?.Enable();
                _jumpAction?.Enable();
                _dashAction?.Enable();
            }
            else
            {
                _forwardAction?.Disable();
                _backwardAction?.Disable();
                _leftAction?.Disable();
                _rightAction?.Disable();
                _jumpAction?.Disable();
                _dashAction?.Disable();
            }
        }

        private void OnForwardPerformed(InputAction.CallbackContext ctx) => RecordStep(MoveStep.Forward);
        private void OnBackwardPerformed(InputAction.CallbackContext ctx) => RecordStep(MoveStep.Backward);
        private void OnLeftPerformed(InputAction.CallbackContext ctx) => RecordStep(MoveStep.Left);
        private void OnRightPerformed(InputAction.CallbackContext ctx) => RecordStep(MoveStep.Right);
        private void OnJumpPerformed(InputAction.CallbackContext ctx) => RecordStep(MoveStep.Jump);
        private void OnDashPerformed(InputAction.CallbackContext ctx) => RecordStep(MoveStep.Dash);

        private void PruneExpiredSteps()
        {
            if (_timedBuffer.Count == 0) return;

            float cutoff = Time.time - comboWindowSeconds;
            bool removedAny = false;

            while (_timedBuffer.Count > 0 && _timedBuffer[0].Timestamp < cutoff)
            {
                _timedBuffer.RemoveAt(0);
                removedAny = true;
            }

            if (removedAny)
            {
                SyncPublicBuffer();
                OnComboBufferChanged?.Invoke(_publicBuffer);
            }
        }

        private void SyncPublicBuffer()
        {
            _publicBuffer.Clear();
            for (int i = 0; i < _timedBuffer.Count; i++)
            {
                _publicBuffer.Add(_timedBuffer[i].Step);
            }
        }

        private bool TryMatchAndActivateSkill()
        {
            CustomSkillData bestMatch = null;
            int bestLength = 0;

            for (int i = 0; i < equippedSkills.Count; i++)
            {
                CustomSkillData skill = equippedSkills[i];
                if (skill == null || !skill.IsValid()) continue;

                int len = skill.comboSteps.Count;
                if (len > _publicBuffer.Count || len < bestLength) continue;

                if (MatchesSuffix(skill.comboSteps))
                {
                    bestMatch = skill;
                    bestLength = len;
                }
            }

            if (bestMatch == null) return false;

            _timedBuffer.Clear();
            _publicBuffer.Clear();
            OnComboBufferChanged?.Invoke(_publicBuffer);

            float remainingCooldown = GetRemainingCooldown(bestMatch);
            if (remainingCooldown > 0.05f)
            {
                OnSkillFailed?.Invoke(bestMatch, $"Đang hồi chiêu ({remainingCooldown:0.1}s)");
                return true;
            }

            if (playerStats != null && !playerStats.TryConsumeStamina(bestMatch.staminaCost))
            {
                OnSkillFailed?.Invoke(bestMatch, $"Không đủ Stamina (cần {Mathf.CeilToInt(bestMatch.staminaCost)})");
                return true;
            }

            _cooldownReadyTimes[bestMatch] = Time.time + bestMatch.cooldown;
            ExecuteSkill(bestMatch);
            OnSkillActivated?.Invoke(bestMatch);
            return true;
        }

        private bool MatchesSuffix(List<MoveStep> pattern)
        {
            int offset = _publicBuffer.Count - pattern.Count;
            for (int i = 0; i < pattern.Count; i++)
            {
                if (_publicBuffer[offset + i] != pattern[i]) return false;
            }

            return true;
        }

        private AudioFeedbackManager ResolveAudio()
        {
            if (_audioManager == null) _audioManager = FindAnyObjectByType<AudioFeedbackManager>();
            return _audioManager;
        }

        private CameraShake ResolveCameraShake()
        {
            if (_cameraShake == null) _cameraShake = FindAnyObjectByType<CameraShake>();
            return _cameraShake;
        }

        private Vector3 GetHorizontalForward()
        {
            Vector3 f = transform.forward;
            f.y = 0f;
            return f.sqrMagnitude > 0.001f ? f.normalized : Vector3.forward;
        }

        // =====================================================================
        // 7-FORM MULTI-ELEMENTAL EXECUTION
        // =====================================================================

        private void ExecuteSkill(CustomSkillData skill)
        {
            if (skill == null) return;
            skill.MigrateLegacyIfNeeded();

            switch (skill.form)
            {
                case SkillFormType.DashStrike:
                    ExecuteDashStrike(skill.element, skill.baseDamage, skill.range);
                    break;
                case SkillFormType.NovaBurst:
                    ExecuteNovaBurst(skill.element, skill.baseDamage, skill.range);
                    break;
                case SkillFormType.ProjectileVolley:
                    ExecuteProjectileVolley(skill.element, skill.baseDamage, skill.range);
                    break;
                case SkillFormType.MeteorSlam:
                    ExecuteMeteorSlam(skill.element, skill.baseDamage, skill.range);
                    break;
                case SkillFormType.VortexZone:
                    ExecuteVortexZone(skill.element, skill.baseDamage, skill.range);
                    break;
                case SkillFormType.BeamSlash:
                    ExecuteBeamSlash(skill.element, skill.baseDamage, skill.range);
                    break;
                case SkillFormType.AuraShield:
                    ExecuteAuraShield(skill.element, skill.baseDamage, skill.range);
                    break;
            }
        }

        private void ExecuteDashStrike(ElementType element, float damage, float range)
        {
            Vector3 forward = GetHorizontalForward();
            float speed = Mathf.Max(dashImpulseSpeed, range * 2.4f);

            if (playerController != null)
            {
                playerController.ApplySkillImpulse(forward * speed, dashUpwardLift);
            }

            _dashHitTargets.Clear();
            _activeDashTimer = dashHitDuration;
            _activeDashElement = element;
            _activeDashDamage = damage;
            CheckActiveDashHits();

            ElementalVFXFactory.SpawnDashEffect(element, transform);
            ResolveAudio()?.PlayLungeDash();
            ResolveCameraShake()?.Shake(0.14f, 0.10f);
        }

        private void TickActiveDashHitbox()
        {
            if (_activeDashTimer <= 0f) return;

            _activeDashTimer -= Time.deltaTime;
            CheckActiveDashHits();
        }

        private void CheckActiveDashHits()
        {
            Vector3 forward = GetHorizontalForward();
            Vector3 hitCenter = transform.position + forward * 1.15f + Vector3.up * 1.0f;
            Collider[] hits = Physics.OverlapSphere(hitCenter, dashHitRadius, ~0, QueryTriggerInteraction.Ignore);

            int enemiesHit = 0;
            for (int i = 0; i < hits.Length; i++)
            {
                Transform hitTransform = hits[i].transform;
                Vector3 pushDir = hitTransform.position - transform.position;
                pushDir.y = 0f;
                pushDir = pushDir.sqrMagnitude > 0.001f ? pushDir.normalized : forward;
                Vector3 knockback = pushDir * 10.0f + Vector3.up * 2.5f;

                if (ApplyElementalHitToTarget(hitTransform, _activeDashElement, _activeDashDamage, knockback, transform.position, _dashHitTargets))
                {
                    enemiesHit++;
                }
            }

            if (enemiesHit > 0)
            {
                HitStopManager.Trigger(0.045f, 0.05f);
            }
        }

        private void ExecuteNovaBurst(ElementType element, float damage, float range)
        {
            Vector3 origin = transform.position;
            float vfxScale = Mathf.Clamp(range / 5.2f, 0.85f, 1.45f);
            ElementalVFXFactory.SpawnElementalNova(element, origin, vfxScale);

            PlayAudioForElement(element);
            ResolveCameraShake()?.Shake(0.22f, 0.20f);

            if (element == ElementType.Light && playerStats != null)
            {
                playerStats.Heal(14f);
            }

            _aoeHitTargets.Clear();
            int enemiesHit = 0;
            Collider[] hits = Physics.OverlapSphere(origin + Vector3.up * 0.5f, range, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Transform hitTransform = hits[i].transform;
                Vector3 pushDir = hitTransform.position - origin;
                pushDir.y = 0f;
                pushDir = pushDir.sqrMagnitude > 0.001f ? pushDir.normalized : GetHorizontalForward();
                Vector3 knockback = pushDir * 11.0f + Vector3.up * 2.8f;

                if (ApplyElementalHitToTarget(hitTransform, element, damage, knockback, origin, _aoeHitTargets))
                {
                    enemiesHit++;
                }

                Rigidbody rb = hits[i].attachedRigidbody;
                if (rb != null && !rb.isKinematic && hitTransform != transform && !hitTransform.IsChildOf(transform))
                {
                    rb.AddExplosionForce(shockwavePhysicsForce, origin, range, 0.4f, ForceMode.Impulse);
                }
            }

            if (enemiesHit > 0)
            {
                HitStopManager.Trigger(0.055f, 0.04f);
            }
        }

        private void ExecuteProjectileVolley(ElementType element, float damage, float range)
        {
            Vector3 forward = GetHorizontalForward();
            float[] spreadAngles = { -18f, 0f, 18f };

            for (int i = 0; i < spreadAngles.Length; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, spreadAngles[i], 0f) * forward;
                Vector3 spawnPos = transform.position + Vector3.up * 1.15f + dir * 0.85f;
                ElementalProjectile.Spawn(element, spawnPos, dir, damage, range, transform, playerStats);
            }

            PlayAudioForElement(element);
            ResolveCameraShake()?.Shake(0.11f, 0.07f);
        }

        private void ExecuteMeteorSlam(ElementType element, float damage, float range)
        {
            Vector3 forward = GetHorizontalForward();
            if (playerController != null)
            {
                playerController.ApplySkillImpulse(forward * 4.5f, meteorLeapVelocity);
            }

            _awaitingMeteorLanding = true;
            _meteorLeftGround = false;
            _meteorElapsed = 0f;
            _meteorElement = element;
            _meteorDamage = damage;
            _meteorRange = range;

            ElementalVFXFactory.SpawnLeapTakeoff(element, transform);
            ResolveAudio()?.PlayHighLeap();
            ResolveCameraShake()?.Shake(0.12f, 0.09f);
        }

        private void TickMeteorLanding()
        {
            if (!_awaitingMeteorLanding) return;

            _meteorElapsed += Time.deltaTime;
            bool grounded = playerController != null && playerController.IsGrounded;
            if (!grounded && _meteorElapsed >= 0.06f)
            {
                _meteorLeftGround = true;
            }

            bool landed = (_meteorLeftGround && grounded) || (_meteorElapsed >= 0.45f && grounded) || _meteorElapsed >= 2.2f;
            if (!landed) return;

            _awaitingMeteorLanding = false;
            _meteorLeftGround = false;

            Vector3 impactOrigin = transform.position;
            ElementalVFXFactory.SpawnElementalNova(_meteorElement, impactOrigin, 1.32f);
            ResolveAudio()?.PlayShockwave();
            ResolveCameraShake()?.Shake(0.26f, 0.24f);

            _aoeHitTargets.Clear();
            int enemiesHit = 0;
            Collider[] hits = Physics.OverlapSphere(impactOrigin + Vector3.up * 0.5f, _meteorRange, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Transform hitTransform = hits[i].transform;
                Vector3 pushDir = hitTransform.position - impactOrigin;
                pushDir.y = 0f;
                pushDir = pushDir.sqrMagnitude > 0.001f ? pushDir.normalized : GetHorizontalForward();
                Vector3 knockback = pushDir * 13.0f + Vector3.up * 4.2f;

                if (ApplyElementalHitToTarget(hitTransform, _meteorElement, _meteorDamage, knockback, impactOrigin, _aoeHitTargets))
                {
                    enemiesHit++;
                }
            }

            if (enemiesHit > 0)
            {
                HitStopManager.Trigger(0.06f, 0.04f);
            }
        }

        private void ExecuteVortexZone(ElementType element, float damage, float range)
        {
            Vector3 forward = GetHorizontalForward();
            Vector3 targetPos = transform.position + forward * vortexCastDistance;

            // Snap cleanly onto ground / terrain surface
            if (Physics.Raycast(targetPos + Vector3.up * 8f, Vector3.down, out RaycastHit groundHit, 25f, ~0, QueryTriggerInteraction.Ignore))
            {
                targetPos.y = groundHit.point.y;
            }
            else if (Terrain.activeTerrain != null)
            {
                targetPos.y = Terrain.activeTerrain.SampleHeight(targetPos) + Terrain.activeTerrain.GetPosition().y;
            }

            ElementalVortexZone.Spawn(element, targetPos, damage, range, transform, playerStats);
            PlayAudioForElement(element);
            ResolveCameraShake()?.Shake(0.15f, 0.11f);
        }

        private void ExecuteBeamSlash(ElementType element, float damage, float range)
        {
            Vector3 origin = transform.position;
            Vector3 forward = GetHorizontalForward();

            ElementalVFXFactory.SpawnBeamSlash(element, origin, forward, range);
            PlayAudioForElement(element);
            ResolveCameraShake()?.Shake(0.18f, 0.15f);

            Vector3 p0 = origin + Vector3.up * 1.0f + forward * 0.6f;
            Vector3 p1 = p0 + forward * range;

            _aoeHitTargets.Clear();
            int enemiesHit = 0;
            Collider[] hits = Physics.OverlapCapsule(p0, p1, beamHitRadius, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Transform hitTransform = hits[i].transform;
                Vector3 knockback = forward * 11.5f + Vector3.up * 2.2f;

                if (ApplyElementalHitToTarget(hitTransform, element, damage, knockback, origin, _aoeHitTargets))
                {
                    enemiesHit++;
                }
            }

            if (enemiesHit > 0)
            {
                HitStopManager.Trigger(0.05f, 0.045f);
            }
        }

        private void ExecuteAuraShield(ElementType element, float damage, float range)
        {
            ElementalAuraShield.ActivateOn(transform, element, damage, range);
            if (element == ElementType.Light)
            {
                ResolveAudio()?.PlayHeal();
            }
            else
            {
                PlayAudioForElement(element);
            }
            ResolveCameraShake()?.Shake(0.10f, 0.07f);
        }

        private bool ApplyElementalHitToTarget(
            Transform hitTransform,
            ElementType element,
            float damage,
            Vector3 knockback,
            Vector3 skillOrigin,
            HashSet<IDamageable> deduplicator)
        {
            if (hitTransform == null || hitTransform == transform || hitTransform.IsChildOf(transform))
            {
                return false;
            }

            IDamageable damageable = hitTransform.GetComponentInParent<IDamageable>();
            if (damageable == null || !damageable.IsAlive || !deduplicator.Add(damageable))
            {
                return false;
            }

            ElementalStatusHandler handler = ElementalStatusHandler.ResolveFor(hitTransform);
            if (handler != null)
            {
                handler.ApplyElementalHit(element, damage, knockback, skillOrigin, playerStats);
            }
            else
            {
                damageable.TakeDamage(damage, knockback);
            }

            return true;
        }

        private void PlayAudioForElement(ElementType element)
        {
            AudioFeedbackManager audio = ResolveAudio();
            if (audio == null) return;

            switch (element)
            {
                case ElementType.Fire:
                    audio.PlayFlameNova();
                    break;
                case ElementType.Frost:
                    audio.PlayFrostSlow();
                    break;
                case ElementType.Light:
                    audio.PlayHeal();
                    break;
                case ElementType.Wind:
                    audio.PlayLungeDash();
                    break;
                default:
                    audio.PlayShockwave();
                    break;
            }
        }
    }
}
