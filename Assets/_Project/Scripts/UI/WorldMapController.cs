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
    /// Full-screen Edoran World Map toggled via [M] (closed via [M] or [Esc]).
    /// Displays MapOfEdoran.jpg (or fallback terrain overview), real-time Player marker scaled to 0..1000 Terrain,
    /// clickable city markers for Waypoints & unlocked Fast Travel, and locks camera/movement while open.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class WorldMapController : MonoBehaviour
    {
        [Header("Map Artwork")]
        [SerializeField] private Texture2D worldMapTexture;
        [SerializeField] private Texture2D fallbackOverviewTexture;

        [Header("References")]
        [SerializeField] private EdoranWorldMapRegistry worldRegistry;
        [SerializeField] private Transform playerTransform;
        [SerializeField] private ThirdPersonPlayerController playerController;
        [SerializeField] private ThirdPersonCameraController cameraController;
        [SerializeField] private MovementComboDetector comboDetector;
        [SerializeField] private PlayerMeleeAttack meleeAttack;
        [SerializeField] private PlayerInteractor playerInteractor;
        [SerializeField] private PlayerStats playerStats;
        [SerializeField] private SkillCreatorController skillCreator;
        [SerializeField] private DialogueUiController dialogueUi;
        [SerializeField] private PauseMenuController pauseMenu;
        [SerializeField] private GameOverController gameOver;

        private const string HiddenOverlayClass = "worldmap-overlay--hidden";

        private UIDocument _uiDocument;
        private VisualElement _boundRoot;
        private VisualElement _overlay;
        private VisualElement _mapCanvas;
        private VisualElement _mapImage;
        private VisualElement _markersLayer;
        private VisualElement _playerDot;
        private VisualElement _waypointPin;
        private Label _waypointLabel;
        private Label _playerStatusLabel;
        private Label _selectedNameLabel;
        private Label _selectedSubtitleLabel;
        private Label _selectedStateLabel;
        private ScrollView _locationList;
        private Button _btnClose;
        private Button _btnFastTravel;
        private Button _btnSetWaypoint;
        private Button _btnClearWaypoint;

        private readonly Dictionary<string, Button> _markerButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _listButtons = new Dictionary<string, Button>();

        private InputAction _toggleMapAction;
        private InputAction _escapeCloseAction;
        private Texture2D _arrowTexture;
        private WorldLocationInfo _selectedLocation;
        private bool _isOpen;

        public bool IsOpen => _isOpen;
        public int LastClosedFrame { get; private set; } = -1;
        public VisualElement Root => _uiDocument != null ? _uiDocument.rootVisualElement : null;

        private void Awake()
        {
            _uiDocument = GetComponent<UIDocument>();
            _arrowTexture = MinimapController.CreatePlayerArrowTexture();
            _toggleMapAction = new InputAction("ToggleWorldMap", InputActionType.Button, "<Keyboard>/m");
            _escapeCloseAction = new InputAction("CloseWorldMap", InputActionType.Button, "<Keyboard>/escape");
        }

        private void OnEnable()
        {
            ResolveReferences();
            BindUi();

            if (_toggleMapAction != null)
            {
                _toggleMapAction.performed += OnToggleKeyPressed;
                _toggleMapAction.Enable();
            }

            if (_escapeCloseAction != null)
            {
                _escapeCloseAction.performed += OnEscapePressed;
                _escapeCloseAction.Enable();
            }

            if (worldRegistry != null)
            {
                worldRegistry.OnWaypointChanged += RefreshWaypointVisual;
                worldRegistry.OnLocationUnlocked += HandleLocationUnlocked;
            }

            HideOverlayOnly();
        }

        private void Start()
        {
            ResolveReferences();
            if (_overlay == null || _boundRoot != Root)
            {
                BindUi();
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
                SetOpen(false, restoreCursor: false);
            }

            if (_toggleMapAction != null)
            {
                _toggleMapAction.performed -= OnToggleKeyPressed;
                _toggleMapAction.Disable();
            }

            if (_escapeCloseAction != null)
            {
                _escapeCloseAction.performed -= OnEscapePressed;
                _escapeCloseAction.Disable();
            }

            if (worldRegistry != null)
            {
                worldRegistry.OnWaypointChanged -= RefreshWaypointVisual;
                worldRegistry.OnLocationUnlocked -= HandleLocationUnlocked;
            }

            UnbindUi();
        }

        private void OnDestroy()
        {
            _toggleMapAction?.Dispose();
            _escapeCloseAction?.Dispose();
            if (_arrowTexture != null)
            {
                Destroy(_arrowTexture);
                _arrowTexture = null;
            }
        }

        private void Update()
        {
            if (!_isOpen)
            {
                return;
            }

            UpdatePlayerMarker();
        }

        public void ToggleMap()
        {
            if (_isOpen)
            {
                CloseMap();
            }
            else if (CanOpenMap())
            {
                OpenMap();
            }
        }

        public void OpenMap(string preselectLocationId = null)
        {
            ResolveReferences();
            if (!CanOpenMap())
            {
                return;
            }

            if (_overlay == null || _boundRoot != Root)
            {
                BindUi();
            }

            SetOpen(true);
            RebuildMarkersAndList();

            if (!string.IsNullOrWhiteSpace(preselectLocationId) && worldRegistry != null)
            {
                WorldLocationInfo target = worldRegistry.FindLocationById(preselectLocationId);
                if (target != null)
                {
                    SelectLocation(target);
                    return;
                }
            }

            if (_selectedLocation == null && worldRegistry != null && worldRegistry.Locations.Count > 0)
            {
                SelectLocation(worldRegistry.Locations[0]);
            }
            else
            {
                RefreshSelectionDetails();
            }
        }

        public void CloseMap()
        {
            if (!_isOpen)
            {
                return;
            }

            LastClosedFrame = Time.frameCount;
            SetOpen(false, restoreCursor: true);
        }

        public bool CanOpenMap()
        {
            ResolveReferences();
            if (pauseMenu != null && pauseMenu.IsPaused) return false;
            if (dialogueUi != null && dialogueUi.IsOpen) return false;
            if (skillCreator != null && skillCreator.IsOpen) return false;
            if (gameOver != null && gameOver.IsGameOver) return false;
            if (playerStats != null && !playerStats.IsAlive) return false;
            return true;
        }

        public void SelectLocation(WorldLocationInfo loc)
        {
            _selectedLocation = loc;
            RefreshSelectionDetails();
        }

        public bool FastTravelToSelected()
        {
            if (_selectedLocation == null || worldRegistry == null)
            {
                return false;
            }

            if (!worldRegistry.FastTravelTo(_selectedLocation))
            {
                return false;
            }

            CloseMap();
            return true;
        }

        public void SetWaypointToSelected()
        {
            if (_selectedLocation == null || worldRegistry == null)
            {
                return;
            }

            worldRegistry.SetWaypoint(_selectedLocation.worldPosition, _selectedLocation.displayName);
            RefreshWaypointVisual();
            RefreshSelectionDetails();
        }

        public void ClearActiveWaypoint()
        {
            if (worldRegistry != null)
            {
                worldRegistry.ClearWaypoint();
            }

            RefreshWaypointVisual();
            RefreshSelectionDetails();
        }

        private void SetOpen(bool open, bool restoreCursor = true)
        {
            ResolveReferences();
            _isOpen = open;

            if (open)
            {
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

                UpdatePlayerMarker();
                RefreshWaypointVisual();
                return;
            }

            HideOverlayOnly();

            bool otherModalOpen = (pauseMenu != null && pauseMenu.IsPaused)
                                  || (dialogueUi != null && dialogueUi.IsOpen)
                                  || (skillCreator != null && skillCreator.IsOpen)
                                  || (gameOver != null && gameOver.IsGameOver);

            if (!otherModalOpen)
            {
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
        }

        private void HideOverlayOnly()
        {
            if (_overlay != null)
            {
                _overlay.AddToClassList(HiddenOverlayClass);
            }
        }

        private void UpdatePlayerMarker()
        {
            if (playerTransform == null || worldRegistry == null)
            {
                return;
            }

            Vector3 p = playerTransform.position;
            Vector2 uv = worldRegistry.WorldToNormalized(p);

            if (_playerDot != null)
            {
                _playerDot.style.left = Length.Percent(uv.x * 100f);
                _playerDot.style.top = Length.Percent((1f - uv.y) * 100f);
                _playerDot.style.rotate = new StyleRotate(new Rotate(Angle.Degrees(playerTransform.eulerAngles.y)));
            }

            if (_playerStatusLabel != null)
            {
                string region = worldRegistry.GetRegionNameAt(p);
                _playerStatusLabel.text = $"Vị trí hiện tại: {region} ({Mathf.RoundToInt(p.x)}, {Mathf.RoundToInt(p.z)})";
            }
        }

        private void RefreshWaypointVisual()
        {
            if (_waypointPin == null || worldRegistry == null)
            {
                return;
            }

            if (!worldRegistry.HasWaypoint)
            {
                _waypointPin.AddToClassList("map-waypoint-pin--hidden");
                return;
            }

            Vector2 uv = worldRegistry.WorldToNormalized(worldRegistry.WaypointPosition);
            _waypointPin.RemoveFromClassList("map-waypoint-pin--hidden");
            _waypointPin.style.left = Length.Percent(uv.x * 100f);
            _waypointPin.style.top = Length.Percent((1f - uv.y) * 100f);

            if (_waypointLabel != null)
            {
                _waypointLabel.text = worldRegistry.WaypointLabel;
            }
        }

        private void RebuildMarkersAndList()
        {
            if (_markersLayer == null || _locationList == null || worldRegistry == null)
            {
                return;
            }

            _markersLayer.Clear();
            _locationList.Clear();
            _markerButtons.Clear();
            _listButtons.Clear();

            IReadOnlyList<WorldLocationInfo> locs = worldRegistry.Locations;
            for (int i = 0; i < locs.Count; i++)
            {
                WorldLocationInfo loc = locs[i];
                bool showOnMap = loc.isFastTravelPoint || loc.id == "ohima";
                if (!showOnMap)
                {
                    continue;
                }

                Vector2 uv = worldRegistry.WorldToNormalized(loc.worldPosition);
                bool unlocked = worldRegistry.IsLocationUnlocked(loc);

                Button marker = new Button(() => SelectLocation(loc));
                marker.AddToClassList("map-marker");
                if (!unlocked && loc.isFastTravelPoint)
                {
                    marker.AddToClassList("map-marker--locked");
                }
                else
                {
                    marker.style.backgroundColor = loc.markerColor;
                }

                marker.style.left = Length.Percent(uv.x * 100f);
                marker.style.top = Length.Percent((1f - uv.y) * 100f);
                marker.tooltip = loc.displayName;
                _markersLayer.Add(marker);
                _markerButtons[loc.id] = marker;

                Label tag = new Label(loc.displayName);
                tag.AddToClassList("map-marker-label");
                tag.pickingMode = PickingMode.Ignore;
                tag.style.left = Length.Percent(Mathf.Clamp(uv.x * 100f - 4.5f, 1f, 82f));
                tag.style.top = Length.Percent(Mathf.Clamp((1f - uv.y) * 100f + 1.8f, 1f, 94f));
                _markersLayer.Add(tag);

                string badge = !loc.isFastTravelPoint ? "✦" : (unlocked ? "★" : "🔒");
                Button row = new Button(() => SelectLocation(loc))
                {
                    text = $"{badge}  {loc.displayName}"
                };
                row.AddToClassList("location-row");
                _locationList.Add(row);
                _listButtons[loc.id] = row;
            }

            RefreshSelectionDetails();
        }

        private void RefreshSelectionDetails()
        {
            foreach (KeyValuePair<string, Button> kv in _markerButtons)
            {
                bool selected = _selectedLocation != null && kv.Key == _selectedLocation.id;
                kv.Value.EnableInClassList("map-marker--selected", selected);
            }

            foreach (KeyValuePair<string, Button> kv in _listButtons)
            {
                bool selected = _selectedLocation != null && kv.Key == _selectedLocation.id;
                kv.Value.EnableInClassList("location-row--selected", selected);
            }

            if (_selectedLocation == null || worldRegistry == null)
            {
                if (_btnFastTravel != null) _btnFastTravel.SetEnabled(false);
                if (_btnSetWaypoint != null) _btnSetWaypoint.SetEnabled(false);
                if (_btnClearWaypoint != null) _btnClearWaypoint.SetEnabled(worldRegistry != null && worldRegistry.HasWaypoint);
                return;
            }

            bool unlocked = worldRegistry.IsLocationUnlocked(_selectedLocation);

            if (_selectedNameLabel != null) _selectedNameLabel.text = _selectedLocation.displayName;
            if (_selectedSubtitleLabel != null) _selectedSubtitleLabel.text = _selectedLocation.subtitle;

            if (_selectedStateLabel != null)
            {
                if (!_selectedLocation.isFastTravelPoint)
                {
                    _selectedStateLabel.text = "Kỳ quan biển / Không thể dịch chuyển trực tiếp";
                    _selectedStateLabel.AddToClassList("selected-state--locked");
                }
                else if (unlocked)
                {
                    _selectedStateLabel.text = "★ Đã mở khóa — Sẵn sàng Dịch chuyển nhanh";
                    _selectedStateLabel.RemoveFromClassList("selected-state--locked");
                }
                else
                {
                    _selectedStateLabel.text = "🔒 Chưa khám phá — Hãy đặt Waypoint và tới gần để mở khóa";
                    _selectedStateLabel.AddToClassList("selected-state--locked");
                }
            }

            if (_btnFastTravel != null) _btnFastTravel.SetEnabled(unlocked);
            if (_btnSetWaypoint != null) _btnSetWaypoint.SetEnabled(true);
            if (_btnClearWaypoint != null) _btnClearWaypoint.SetEnabled(worldRegistry.HasWaypoint);
        }

        private void OnMapImagePointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || _mapImage == null || worldRegistry == null)
            {
                return;
            }

            Rect rect = _mapImage.contentRect;
            if (rect.width <= 1f || rect.height <= 1f)
            {
                return;
            }

            float u = Mathf.Clamp01(evt.localPosition.x / rect.width);
            float v = Mathf.Clamp01(1f - (evt.localPosition.y / rect.height));
            Vector3 worldPos = worldRegistry.NormalizedToWorld(new Vector2(u, v));
            string region = worldRegistry.GetRegionNameAt(worldPos);
            worldRegistry.SetWaypoint(worldPos, $"Đánh dấu ({region})");
            RefreshWaypointVisual();
            RefreshSelectionDetails();
        }

        private void OnToggleKeyPressed(InputAction.CallbackContext ctx)
        {
            ToggleMap();
        }

        private void OnEscapePressed(InputAction.CallbackContext ctx)
        {
            if (_isOpen)
            {
                CloseMap();
            }
        }

        private void HandleLocationUnlocked(WorldLocationInfo loc)
        {
            if (_isOpen)
            {
                RebuildMarkersAndList();
            }
        }

        private void BindUi()
        {
            UnbindUi();

            VisualElement root = Root;
            if (root == null)
            {
                return;
            }

            _boundRoot = root;
            root.pickingMode = PickingMode.Ignore;

            _overlay = root.Q<VisualElement>("worldmap-overlay");
            _mapCanvas = root.Q<VisualElement>("map-canvas");
            _mapImage = root.Q<VisualElement>("map-image");
            _markersLayer = root.Q<VisualElement>("map-markers-layer");
            _playerDot = root.Q<VisualElement>("map-player-dot");
            _waypointPin = root.Q<VisualElement>("map-waypoint-pin");
            _waypointLabel = root.Q<Label>("map-waypoint-label");
            _playerStatusLabel = root.Q<Label>("worldmap-player-status");
            _selectedNameLabel = root.Q<Label>("selected-name");
            _selectedSubtitleLabel = root.Q<Label>("selected-subtitle");
            _selectedStateLabel = root.Q<Label>("selected-state");
            _locationList = root.Q<ScrollView>("location-list");
            _btnClose = root.Q<Button>("btn-close-map");
            _btnFastTravel = root.Q<Button>("btn-fast-travel");
            _btnSetWaypoint = root.Q<Button>("btn-set-waypoint");
            _btnClearWaypoint = root.Q<Button>("btn-clear-waypoint");

            Texture2D mapTex = worldMapTexture != null ? worldMapTexture : fallbackOverviewTexture;
            if (_mapImage != null && mapTex != null)
            {
                _mapImage.style.backgroundImage = new StyleBackground(mapTex);
            }

            if (_playerDot != null && _arrowTexture != null)
            {
                _playerDot.style.backgroundImage = new StyleBackground(_arrowTexture);
            }

            if (_mapImage != null) _mapImage.RegisterCallback<PointerDownEvent>(OnMapImagePointerDown);
            if (_btnClose != null) _btnClose.clicked += CloseMap;
            if (_btnFastTravel != null) _btnFastTravel.clicked += OnFastTravelClicked;
            if (_btnSetWaypoint != null) _btnSetWaypoint.clicked += SetWaypointToSelected;
            if (_btnClearWaypoint != null) _btnClearWaypoint.clicked += ClearActiveWaypoint;
        }

        private void UnbindUi()
        {
            if (_mapImage != null) _mapImage.UnregisterCallback<PointerDownEvent>(OnMapImagePointerDown);
            if (_btnClose != null) _btnClose.clicked -= CloseMap;
            if (_btnFastTravel != null) _btnFastTravel.clicked -= OnFastTravelClicked;
            if (_btnSetWaypoint != null) _btnSetWaypoint.clicked -= SetWaypointToSelected;
            if (_btnClearWaypoint != null) _btnClearWaypoint.clicked -= ClearActiveWaypoint;

            _boundRoot = null;
            _overlay = null;
            _mapCanvas = null;
            _mapImage = null;
            _markersLayer = null;
        }

        private void OnFastTravelClicked()
        {
            FastTravelToSelected();
        }

        private void ResolveReferences()
        {
            if (worldRegistry == null) worldRegistry = EdoranWorldMapRegistry.Resolve();
            if (playerController == null) playerController = FindAnyObjectByType<ThirdPersonPlayerController>();
            if (cameraController == null) cameraController = FindAnyObjectByType<ThirdPersonCameraController>();
            if (comboDetector == null) comboDetector = FindAnyObjectByType<MovementComboDetector>();
            if (meleeAttack == null) meleeAttack = FindAnyObjectByType<PlayerMeleeAttack>();
            if (playerInteractor == null) playerInteractor = FindAnyObjectByType<PlayerInteractor>();
            if (playerStats == null) playerStats = FindAnyObjectByType<PlayerStats>();
            if (skillCreator == null) skillCreator = FindAnyObjectByType<SkillCreatorController>();
            if (dialogueUi == null) dialogueUi = FindAnyObjectByType<DialogueUiController>();
            if (pauseMenu == null) pauseMenu = FindAnyObjectByType<PauseMenuController>();
            if (gameOver == null) gameOver = FindAnyObjectByType<GameOverController>();
            if (playerTransform == null && playerController != null)
            {
                playerTransform = playerController.transform;
            }
        }
    }
}
