using UnityEngine;
using UnityEngine.InputSystem;
using GameProject.CameraSystem;
using GameProject.Combat;
using GameProject.Interaction;
using GameProject.Skills;
using GameProject.Stats;
using GameProject.UI;
using GameProject.World;

namespace GameProject.Player
{
    /// <summary>
    /// Summons and controls a fast flying mount toggled with [R] (new Unity Input System).
    /// Supports camera-relative WASD steering with banking, [Space] ascend, [Left Ctrl / C] descend,
    /// and [Left Shift] hyper-boost with Camera FOV expansion, wing-tip trails, wind VFX, and HUD hint.
    /// Safely locks walking/combo skills while airborne and lands the Player cleanly on dismount.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class FlyingMountController : MonoBehaviour
    {
        [Header("Mount Visuals")]
        [SerializeField] private GameObject mountPrefab;
        [SerializeField] private Vector3 mountLocalOffset = new Vector3(0f, -0.55f, 0f);

        [Header("Flight Speed & Feel")]
        [SerializeField] private float normalFlySpeed = 26f;
        [SerializeField] private float boostFlySpeed = 66f;
        [SerializeField] private float verticalSpeed = 18f;
        [SerializeField] private float boostVerticalSpeed = 28f;
        [SerializeField] private float acceleration = 8f;
        [SerializeField] private float turnSmoothSpeed = 9f;
        [SerializeField] private float maxBankAngle = 28f;
        [SerializeField] private float maxPitchAngle = 22f;

        [Header("Altitude & Safety")]
        [SerializeField] private float takeoffHeightBoost = 2.4f;
        [SerializeField] private float minHeightAboveGround = 1.4f;
        [SerializeField] private float maxAltitude = 210f;

        private InputAction _toggleMountAction;
        private InputAction _ascendAction;
        private InputAction _descendAction;
        private InputAction _boostAction;

        private CharacterController _characterController;
        private PlayerInputReader _inputReader;
        private ThirdPersonPlayerController _playerController;
        private MovementComboDetector _comboDetector;
        private PlayerMeleeAttack _meleeAttack;
        private PlayerInteractor _playerInteractor;
        private PlayerStats _playerStats;
        private ThirdPersonCameraController _cameraController;
        private HudController _hud;
        private EdoranWorldMapRegistry _worldRegistry;

        private PauseMenuController _pauseMenu;
        private WorldMapController _worldMap;
        private DialogueUiController _dialogueUi;
        private SkillCreatorController _skillCreator;
        private GameOverController _gameOver;

        private GameObject _mountInstance;
        private Transform _leftWingPivot;
        private Transform _rightWingPivot;
        private TrailRenderer[] _wingTrails;
        private ParticleSystem[] _windParticles;
        private Collider[] _mountColliders;

        private Vector3 _velocity;
        private float _currentBank;
        private float _currentPitch;
        private float _wingPhase;
        private bool _boostVfxActive;

        public bool IsMounted { get; private set; }
        public bool IsBoosting { get; private set; }
        public float CurrentSpeed => _velocity.magnitude;

        private void Awake()
        {
            ResolveReferences();

            _toggleMountAction = new InputAction("ToggleFlyingMount", InputActionType.Button, "<Keyboard>/r");
            _ascendAction = new InputAction("MountAscend", InputActionType.Button, "<Keyboard>/space");
            _descendAction = new InputAction("MountDescend", InputActionType.Button);
            _descendAction.AddBinding("<Keyboard>/leftCtrl");
            _descendAction.AddBinding("<Keyboard>/c");
            _boostAction = new InputAction("MountBoost", InputActionType.Button, "<Keyboard>/leftShift");
        }

        private void OnEnable()
        {
            ResolveReferences();

            if (_toggleMountAction != null)
            {
                _toggleMountAction.performed -= HandleToggleMountPerformed;
                _toggleMountAction.performed += HandleToggleMountPerformed;
                _toggleMountAction.Enable();
            }

            _ascendAction?.Enable();
            _descendAction?.Enable();
            _boostAction?.Enable();
        }

        private void OnDisable()
        {
            if (IsMounted)
            {
                Dismount();
            }

            if (_toggleMountAction != null)
            {
                _toggleMountAction.performed -= HandleToggleMountPerformed;
                _toggleMountAction.Disable();
            }

            _ascendAction?.Disable();
            _descendAction?.Disable();
            _boostAction?.Disable();
        }

        private void OnDestroy()
        {
            _toggleMountAction?.Dispose();
            _ascendAction?.Dispose();
            _descendAction?.Dispose();
            _boostAction?.Dispose();
        }

        private void Update()
        {
            if (!IsMounted)
            {
                return;
            }

            if (_playerStats != null && !_playerStats.IsAlive)
            {
                Dismount();
                return;
            }

            // Re-assert ground combat/skill locks while mounted in case a modal closed and unlocked them
            EnforceGroundLocks();

            if (Time.timeScale <= 0f || IsBlockingModalOpen())
            {
                _velocity = Vector3.Lerp(_velocity, Vector3.zero, Mathf.Clamp01(Time.unscaledDeltaTime * 10f));
                IsBoosting = false;
                UpdateVfx(moving: false, boosting: false);
                _cameraController?.SetFlightCameraState(true, false);
                _hud?.SetMountFlightHintVisible(true, false);
                return;
            }

            UpdateFlightMovement(Time.deltaTime);
            AnimateMountVisuals(Time.deltaTime);
        }

        public void ToggleMount()
        {
            if (IsMounted)
            {
                Dismount();
            }
            else
            {
                Mount();
            }
        }

        public void Mount()
        {
            if (IsMounted)
            {
                return;
            }

            ResolveReferences();

            if (_playerStats != null && !_playerStats.IsAlive)
            {
                return;
            }

            if (Time.timeScale <= 0f || IsBlockingModalOpen())
            {
                return;
            }

            if (!EnsureMountInstance())
            {
                return;
            }

            IsMounted = true;
            IsBoosting = false;
            _velocity = Vector3.zero;
            _currentBank = 0f;
            _currentPitch = 0f;

            if (_playerController != null)
            {
                _playerController.InputLocked = true;
                _playerController.enabled = false;
            }

            EnforceGroundLocks();

            _mountInstance.transform.localPosition = mountLocalOffset;
            _mountInstance.transform.localRotation = Quaternion.identity;
            _mountInstance.SetActive(true);
            SetMountCollidersEnabled(false);

            // Lift player slightly off terrain so takeoff feels snappy
            if (_characterController != null && _characterController.enabled)
            {
                _characterController.Move(Vector3.up * takeoffHeightBoost);
            }
            else
            {
                transform.position += Vector3.up * takeoffHeightBoost;
            }

            ResetTrails();
            UpdateVfx(moving: true, boosting: false);

            _cameraController?.SetFlightCameraState(true, false);
            _hud?.SetMountFlightHintVisible(true, false);
        }

        public void Dismount()
        {
            if (!IsMounted)
            {
                return;
            }

            IsMounted = false;
            IsBoosting = false;
            _velocity = Vector3.zero;
            _currentBank = 0f;
            _currentPitch = 0f;

            UpdateVfx(moving: false, boosting: false);

            if (_mountInstance != null)
            {
                _mountInstance.transform.localRotation = Quaternion.identity;
                _mountInstance.SetActive(false);
            }

            LandSafelyOnGround();

            if (_playerController != null)
            {
                _playerController.enabled = true;
                _playerController.InputLocked = IsBlockingModalOpen();
            }

            if (!IsBlockingModalOpen())
            {
                if (_comboDetector != null) _comboDetector.InputLocked = false;
                if (_meleeAttack != null) _meleeAttack.InputLocked = false;
                if (_playerInteractor != null) _playerInteractor.InputLocked = false;
            }

            _cameraController?.SetFlightCameraState(false, false);
            _hud?.SetMountFlightHintVisible(false, false);
        }

        private void HandleToggleMountPerformed(InputAction.CallbackContext ctx)
        {
            ToggleMount();
        }

        private void UpdateFlightMovement(float dt)
        {
            Vector2 moveInput = _inputReader != null ? _inputReader.MoveInput : Vector2.zero;
            bool ascend = _ascendAction != null && _ascendAction.IsPressed();
            bool descend = _descendAction != null && _descendAction.IsPressed();
            bool boost = _boostAction != null && _boostAction.IsPressed();

            float verticalInput = (ascend ? 1f : 0f) - (descend ? 1f : 0f);

            Transform camTr = UnityEngine.Camera.main != null
                ? UnityEngine.Camera.main.transform
                : (_cameraController != null ? _cameraController.transform : transform);

            Vector3 camFwd = camTr.forward;
            camFwd.y = 0f;
            if (camFwd.sqrMagnitude < 0.0001f) camFwd = transform.forward;
            camFwd.Normalize();

            Vector3 camRight = camTr.right;
            camRight.y = 0f;
            if (camRight.sqrMagnitude < 0.0001f) camRight = transform.right;
            camRight.Normalize();

            Vector3 desiredPlanarDir = camFwd * moveInput.y + camRight * moveInput.x;
            if (desiredPlanarDir.sqrMagnitude > 1f)
            {
                desiredPlanarDir.Normalize();
            }

            bool hasHorizontalInput = desiredPlanarDir.sqrMagnitude > 0.01f;
            IsBoosting = boost && (hasHorizontalInput || Mathf.Abs(verticalInput) > 0.01f);

            float targetHorizontalSpeed = IsBoosting ? boostFlySpeed : normalFlySpeed;
            float targetVerticalSpeed = IsBoosting ? boostVerticalSpeed : verticalSpeed;

            Vector3 targetVelocity = desiredPlanarDir * targetHorizontalSpeed + Vector3.up * (verticalInput * targetVerticalSpeed);
            _velocity = Vector3.Lerp(_velocity, targetVelocity, 1f - Mathf.Exp(-acceleration * dt));

            if (_characterController != null && _characterController.enabled)
            {
                _characterController.Move(_velocity * dt);
            }
            else
            {
                transform.position += _velocity * dt;
            }

            ClampAltitude();

            // Rotate player toward horizontal travel direction (or camera forward when hovering in place)
            Vector3 horizontalVel = new Vector3(_velocity.x, 0f, _velocity.z);
            Vector3 lookDir = horizontalVel.sqrMagnitude > 1.0f ? horizontalVel.normalized : (hasHorizontalInput ? desiredPlanarDir : Vector3.zero);
            if (lookDir.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(lookDir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-turnSmoothSpeed * dt));
            }

            // Calculate banking & pitch for the mount mesh
            float targetBank = -moveInput.x * maxBankAngle;
            if (lookDir.sqrMagnitude > 0.001f)
            {
                float signedTurn = Vector3.SignedAngle(transform.forward, lookDir, Vector3.up);
                targetBank += Mathf.Clamp(-signedTurn * 0.45f, -maxBankAngle * 0.55f, maxBankAngle * 0.55f);
            }
            targetBank = Mathf.Clamp(targetBank, -maxBankAngle, maxBankAngle);

            float speedNorm = Mathf.Clamp01(horizontalVel.magnitude / Mathf.Max(1f, boostFlySpeed));
            float targetPitch = Mathf.Clamp(-verticalInput * maxPitchAngle + speedNorm * 5f, -maxPitchAngle, maxPitchAngle);

            _currentBank = Mathf.Lerp(_currentBank, targetBank, 1f - Mathf.Exp(-8f * dt));
            _currentPitch = Mathf.Lerp(_currentPitch, targetPitch, 1f - Mathf.Exp(-7f * dt));

            UpdateVfx(moving: _velocity.sqrMagnitude > 2.0f, boosting: IsBoosting);
            _cameraController?.SetFlightCameraState(true, IsBoosting);
            _hud?.SetMountFlightHintVisible(true, IsBoosting);
        }

        private void AnimateMountVisuals(float dt)
        {
            if (_mountInstance == null)
            {
                return;
            }

            float hoverBob = Mathf.Sin(Time.time * 2.8f) * 0.08f;
            _mountInstance.transform.localPosition = mountLocalOffset + new Vector3(0f, hoverBob, 0f);
            _mountInstance.transform.localRotation = Quaternion.Euler(_currentPitch, 0f, _currentBank);

            float flapFreq = IsBoosting ? 13f : (_velocity.y > 1.5f ? 11f : (_velocity.sqrMagnitude > 3f ? 7.5f : 5.2f));
            _wingPhase += dt * flapFreq;
            float flapAngle = Mathf.Sin(_wingPhase) * (IsBoosting ? 18f : 24f);

            if (_leftWingPivot != null)
            {
                _leftWingPivot.localRotation = Quaternion.Euler(0f, 0f, flapAngle);
            }

            if (_rightWingPivot != null)
            {
                _rightWingPivot.localRotation = Quaternion.Euler(0f, 0f, -flapAngle);
            }
        }

        private void ClampAltitude()
        {
            Vector3 pos = transform.position;
            float minGroundY = SampleFloorHeight(pos) + minHeightAboveGround;
            float clampedY = Mathf.Clamp(pos.y, minGroundY, maxAltitude);

            if (!Mathf.Approximately(clampedY, pos.y))
            {
                if (clampedY >= minGroundY && _velocity.y < 0f && Mathf.Approximately(clampedY, minGroundY))
                {
                    _velocity.y = 0f;
                }

                if (Mathf.Approximately(clampedY, maxAltitude) && _velocity.y > 0f)
                {
                    _velocity.y = 0f;
                }

                bool wasEnabled = _characterController != null && _characterController.enabled;
                if (wasEnabled) _characterController.enabled = false;
                transform.position = new Vector3(pos.x, clampedY, pos.z);
                Physics.SyncTransforms();
                if (wasEnabled) _characterController.enabled = true;
            }
        }

        private void LandSafelyOnGround()
        {
            Vector3 pos = transform.position;
            float safeGroundY = SampleSafeGroundHeight(pos);

            if (pos.y > safeGroundY + 3.0f || pos.y < safeGroundY)
            {
                bool wasEnabled = _characterController != null && _characterController.enabled;
                if (wasEnabled) _characterController.enabled = false;
                transform.position = new Vector3(pos.x, safeGroundY + 0.2f, pos.z);
                Physics.SyncTransforms();
                if (wasEnabled) _characterController.enabled = true;
            }
        }

        private float SampleFloorHeight(Vector3 pos)
        {
            float waterLevel = _worldRegistry != null ? _worldRegistry.WaterLevel : 18f;
            float terrainY = Terrain.activeTerrain != null && Terrain.activeTerrain.terrainData != null
                ? Terrain.activeTerrain.SampleHeight(pos) + Terrain.activeTerrain.transform.position.y
                : 0f;
            return Mathf.Max(terrainY, waterLevel);
        }

        private float SampleSafeGroundHeight(Vector3 pos)
        {
            float baseFloor = SampleFloorHeight(pos);
            Vector3 rayOrigin = new Vector3(pos.x, Mathf.Max(pos.y + 2f, baseFloor + 30f), pos.z);
            RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 280f, ~0, QueryTriggerInteraction.Ignore);

            float bestY = baseFloor;
            for (int i = 0; i < hits.Length; i++)
            {
                Transform hitTr = hits[i].transform;
                if (hitTr == transform || hitTr.IsChildOf(transform))
                {
                    continue;
                }

                if (hits[i].point.y > bestY)
                {
                    bestY = hits[i].point.y;
                }
            }

            float waterLevel = _worldRegistry != null ? _worldRegistry.WaterLevel : 18f;
            return Mathf.Max(bestY, waterLevel + 0.35f);
        }

        private bool EnsureMountInstance()
        {
            if (_mountInstance != null)
            {
                return true;
            }

            if (mountPrefab == null)
            {
                mountPrefab = Resources.Load<GameObject>("Mount_Flying");
            }

            if (mountPrefab == null)
            {
                Debug.LogWarning("[FlyingMountController] mountPrefab is not assigned.");
                return false;
            }

            _mountInstance = Instantiate(mountPrefab, transform);
            _mountInstance.name = "Mount_Flying_Instance";
            _mountInstance.transform.localPosition = mountLocalOffset;
            _mountInstance.transform.localRotation = Quaternion.identity;

            _leftWingPivot = _mountInstance.transform.Find("LeftWingPivot");
            _rightWingPivot = _mountInstance.transform.Find("RightWingPivot");
            _wingTrails = _mountInstance.GetComponentsInChildren<TrailRenderer>(true);
            _windParticles = _mountInstance.GetComponentsInChildren<ParticleSystem>(true);
            _mountColliders = _mountInstance.GetComponentsInChildren<Collider>(true);
            SetMountCollidersEnabled(false);

            return true;
        }

        private void SetMountCollidersEnabled(bool enabledState)
        {
            if (_mountColliders == null) return;
            for (int i = 0; i < _mountColliders.Length; i++)
            {
                if (_mountColliders[i] != null)
                {
                    _mountColliders[i].enabled = enabledState;
                }
            }
        }

        private void ResetTrails()
        {
            if (_wingTrails == null) return;
            for (int i = 0; i < _wingTrails.Length; i++)
            {
                if (_wingTrails[i] != null)
                {
                    _wingTrails[i].Clear();
                }
            }
        }

        private void UpdateVfx(bool moving, bool boosting)
        {
            if (_wingTrails != null)
            {
                for (int i = 0; i < _wingTrails.Length; i++)
                {
                    if (_wingTrails[i] != null)
                    {
                        _wingTrails[i].emitting = IsMounted && moving;
                        _wingTrails[i].time = boosting ? 0.65f : 0.35f;
                    }
                }
            }

            if (_windParticles != null && _boostVfxActive != boosting)
            {
                _boostVfxActive = boosting;
                for (int i = 0; i < _windParticles.Length; i++)
                {
                    ParticleSystem ps = _windParticles[i];
                    if (ps == null) continue;
                    if (boosting && IsMounted)
                    {
                        if (!ps.isPlaying) ps.Play();
                    }
                    else
                    {
                        if (ps.isPlaying) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    }
                }
            }
        }

        private void EnforceGroundLocks()
        {
            if (_comboDetector != null && !_comboDetector.InputLocked)
            {
                _comboDetector.InputLocked = true;
                _comboDetector.ClearBuffer();
            }

            if (_meleeAttack != null) _meleeAttack.InputLocked = true;
            if (_playerInteractor != null) _playerInteractor.InputLocked = true;
        }

        private bool IsBlockingModalOpen()
        {
            if (_pauseMenu != null && _pauseMenu.IsPaused) return true;
            if (_worldMap != null && _worldMap.IsOpen) return true;
            if (_dialogueUi != null && _dialogueUi.IsOpen) return true;
            if (_skillCreator != null && _skillCreator.IsOpen) return true;
            if (_gameOver != null && _gameOver.IsGameOver) return true;
            return false;
        }

        private void ResolveReferences()
        {
            if (_characterController == null) _characterController = GetComponent<CharacterController>();
            if (_inputReader == null) _inputReader = GetComponent<PlayerInputReader>();
            if (_playerController == null) _playerController = GetComponent<ThirdPersonPlayerController>();
            if (_comboDetector == null) _comboDetector = GetComponent<MovementComboDetector>();
            if (_meleeAttack == null) _meleeAttack = GetComponent<PlayerMeleeAttack>();
            if (_playerInteractor == null) _playerInteractor = GetComponent<PlayerInteractor>();
            if (_playerStats == null) _playerStats = GetComponent<PlayerStats>();

            if (_cameraController == null) _cameraController = FindAnyObjectByType<ThirdPersonCameraController>();
            if (_hud == null) _hud = FindAnyObjectByType<HudController>();
            if (_worldRegistry == null) _worldRegistry = EdoranWorldMapRegistry.Resolve();

            if (_pauseMenu == null) _pauseMenu = FindAnyObjectByType<PauseMenuController>();
            if (_worldMap == null) _worldMap = FindAnyObjectByType<WorldMapController>();
            if (_dialogueUi == null) _dialogueUi = FindAnyObjectByType<DialogueUiController>();
            if (_skillCreator == null) _skillCreator = FindAnyObjectByType<SkillCreatorController>();
            if (_gameOver == null) _gameOver = FindAnyObjectByType<GameOverController>();
        }
    }
}
