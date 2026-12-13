using UnityEngine;
using UnityEngine.UIElements;
using GameProject.CameraSystem;
using GameProject.World;

namespace GameProject.UI
{
    /// <summary>
    /// Top-right circular Minimap controller using UI Toolkit + Orthographic MinimapCamera RenderTexture.
    /// Displays live terrain feed, rotating Player arrow, zoom +/- buttons, active waypoint indicator,
    /// and auto-updating region name from EdoranWorldMapRegistry.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class MinimapController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private MinimapCameraController minimapCamera;
        [SerializeField] private RenderTexture minimapRenderTexture;
        [SerializeField] private Transform playerTransform;
        [SerializeField] private EdoranWorldMapRegistry worldRegistry;
        [SerializeField] private WorldMapController worldMapController;
        [SerializeField] private HudController hudController;

        [Header("HUD Clearance")]
        [Tooltip("Pushes HUD right-column (Quest Tracker) below the Minimap so they never overlap.")]
        [SerializeField] private float hudRightColumnTopOffset = 266f;

        private UIDocument _uiDocument;
        private VisualElement _boundRoot;
        private VisualElement _feedElement;
        private VisualElement _playerArrow;
        private VisualElement _waypointDot;
        private Label _regionLabel;
        private Label _coordsLabel;
        private Button _btnZoomIn;
        private Button _btnZoomOut;
        private Button _btnOpenMap;

        private Texture2D _arrowTexture;
        private float _nextTextRefreshTime;
        private bool _hudOffsetApplied;

        public VisualElement Root => _uiDocument != null ? _uiDocument.rootVisualElement : null;
        public string CurrentRegionName => _regionLabel != null ? _regionLabel.text : string.Empty;

        private void Awake()
        {
            _uiDocument = GetComponent<UIDocument>();
            _arrowTexture = CreatePlayerArrowTexture();
        }

        private void OnEnable()
        {
            ResolveReferences();
            BindUi();
        }

        private void Start()
        {
            ResolveReferences();
            if (_feedElement == null || _boundRoot != Root)
            {
                BindUi();
            }

            ApplyHudRightColumnOffset();
            RefreshRegionAndCoords();
        }

        private void OnDisable()
        {
            UnbindUi();
        }

        private void OnDestroy()
        {
            if (_arrowTexture != null)
            {
                Destroy(_arrowTexture);
                _arrowTexture = null;
            }
        }

        private void LateUpdate()
        {
            if (_feedElement == null || _boundRoot != Root)
            {
                BindUi();
            }

            if (!_hudOffsetApplied)
            {
                ApplyHudRightColumnOffset();
            }

            if (playerTransform == null)
            {
                ResolveReferences();
                if (playerTransform == null)
                {
                    return;
                }
            }

            UpdatePlayerArrow();
            UpdateWaypointMarker();

            if (Time.unscaledTime >= _nextTextRefreshTime)
            {
                _nextTextRefreshTime = Time.unscaledTime + 0.2f;
                RefreshRegionAndCoords();
            }
        }

        public void ZoomIn()
        {
            ResolveReferences();
            if (minimapCamera != null)
            {
                minimapCamera.ZoomIn();
            }
        }

        public void ZoomOut()
        {
            ResolveReferences();
            if (minimapCamera != null)
            {
                minimapCamera.ZoomOut();
            }
        }

        public void SetRenderTexture(RenderTexture rt)
        {
            minimapRenderTexture = rt;
            if (_feedElement != null && minimapRenderTexture != null)
            {
                _feedElement.style.backgroundImage = Background.FromRenderTexture(minimapRenderTexture);
            }
        }

        private void UpdatePlayerArrow()
        {
            if (_playerArrow == null || playerTransform == null)
            {
                return;
            }

            float yaw = playerTransform.eulerAngles.y;
            _playerArrow.style.rotate = new StyleRotate(new Rotate(Angle.Degrees(yaw)));
        }

        private void UpdateWaypointMarker()
        {
            if (_waypointDot == null)
            {
                return;
            }

            if (worldRegistry == null || !worldRegistry.HasWaypoint || playerTransform == null)
            {
                _waypointDot.AddToClassList("minimap-waypoint--hidden");
                return;
            }

            _waypointDot.RemoveFromClassList("minimap-waypoint--hidden");

            float ortho = minimapCamera != null ? Mathf.Max(10f, minimapCamera.CurrentOrthoSize) : 72f;
            const float halfViewportPx = 92f;
            const float clampRadiusPx = 80f;

            Vector3 delta = worldRegistry.WaypointPosition - playerTransform.position;
            float pxX = (delta.x / ortho) * halfViewportPx;
            float pxY = (-delta.z / ortho) * halfViewportPx;

            Vector2 offset = new Vector2(pxX, pxY);
            if (offset.magnitude > clampRadiusPx)
            {
                offset = offset.normalized * clampRadiusPx;
            }

            _waypointDot.style.left = halfViewportPx + offset.x;
            _waypointDot.style.top = halfViewportPx + offset.y;
        }

        private void RefreshRegionAndCoords()
        {
            if (playerTransform == null)
            {
                return;
            }

            Vector3 p = playerTransform.position;
            if (_regionLabel != null)
            {
                string region = worldRegistry != null ? worldRegistry.GetRegionNameAt(p) : "Edoran";
                _regionLabel.text = region;
            }

            if (_coordsLabel != null)
            {
                _coordsLabel.text = $"{Mathf.RoundToInt(p.x)}, {Mathf.RoundToInt(p.z)}  •  [M] Bản đồ";
            }
        }

        private void ApplyHudRightColumnOffset()
        {
            if (hudController == null)
            {
                hudController = FindAnyObjectByType<HudController>();
            }

            VisualElement hudRoot = hudController != null ? hudController.Root : null;
            if (hudRoot == null)
            {
                return;
            }

            VisualElement rightColumn = hudRoot.Q<VisualElement>("right-column");
            if (rightColumn != null)
            {
                rightColumn.style.marginTop = hudRightColumnTopOffset;
                _hudOffsetApplied = true;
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

            _feedElement = root.Q<VisualElement>("minimap-feed");
            _playerArrow = root.Q<VisualElement>("minimap-player-arrow");
            _waypointDot = root.Q<VisualElement>("minimap-waypoint");
            _regionLabel = root.Q<Label>("minimap-region-name");
            _coordsLabel = root.Q<Label>("minimap-coords");
            _btnZoomIn = root.Q<Button>("btn-zoom-in");
            _btnZoomOut = root.Q<Button>("btn-zoom-out");
            _btnOpenMap = root.Q<Button>("btn-open-worldmap");

            RenderTexture rt = minimapRenderTexture;
            if (rt == null && minimapCamera != null && minimapCamera.MinimapCamera != null)
            {
                rt = minimapCamera.MinimapCamera.targetTexture;
            }

            if (_feedElement != null && rt != null)
            {
                _feedElement.style.backgroundImage = Background.FromRenderTexture(rt);
            }

            if (_playerArrow != null && _arrowTexture != null)
            {
                _playerArrow.style.backgroundImage = new StyleBackground(_arrowTexture);
            }

            if (_btnZoomIn != null) _btnZoomIn.clicked += ZoomIn;
            if (_btnZoomOut != null) _btnZoomOut.clicked += ZoomOut;
            if (_btnOpenMap != null) _btnOpenMap.clicked += HandleOpenWorldMapClicked;
        }

        private void UnbindUi()
        {
            if (_btnZoomIn != null) _btnZoomIn.clicked -= ZoomIn;
            if (_btnZoomOut != null) _btnZoomOut.clicked -= ZoomOut;
            if (_btnOpenMap != null) _btnOpenMap.clicked -= HandleOpenWorldMapClicked;

            _boundRoot = null;
            _feedElement = null;
            _playerArrow = null;
            _waypointDot = null;
            _regionLabel = null;
            _coordsLabel = null;
            _btnZoomIn = null;
            _btnZoomOut = null;
            _btnOpenMap = null;
        }

        private void HandleOpenWorldMapClicked()
        {
            ResolveReferences();
            if (worldMapController != null)
            {
                worldMapController.ToggleMap();
            }
        }

        private void ResolveReferences()
        {
            if (minimapCamera == null) minimapCamera = FindAnyObjectByType<MinimapCameraController>();
            if (worldRegistry == null) worldRegistry = EdoranWorldMapRegistry.Resolve();
            if (worldMapController == null) worldMapController = FindAnyObjectByType<WorldMapController>();
            if (hudController == null) hudController = FindAnyObjectByType<HudController>();
            if (playerTransform == null)
            {
                GameObject player = GameObject.Find("Player");
                if (player != null)
                {
                    playerTransform = player.transform;
                }
            }
        }

        public static Texture2D CreatePlayerArrowTexture()
        {
            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            Color clear = new Color(0f, 0f, 0f, 0f);
            Color fill = new Color(1f, 0.85f, 0.25f, 1f);
            Color outline = new Color(0.06f, 0.08f, 0.12f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - (size - 1) * 0.5f) / (size * 0.5f); // -1..1
                    float ny = (y - (size - 1) * 0.5f) / (size * 0.5f); // -1..1 (+Y is top/North)

                    // Sharp chevron triangle pointing up (+Y) with tail notch
                    bool insideOuter = ny <= 0.88f && ny >= -0.78f && Mathf.Abs(nx) <= (0.88f - ny) * 0.52f && ny > (Mathf.Abs(nx) * 0.45f - 0.72f);
                    bool insideInner = ny <= 0.70f && ny >= -0.60f && Mathf.Abs(nx) <= (0.72f - ny) * 0.42f && ny > (Mathf.Abs(nx) * 0.48f - 0.56f);

                    if (insideInner)
                    {
                        tex.SetPixel(x, y, fill);
                    }
                    else if (insideOuter)
                    {
                        tex.SetPixel(x, y, outline);
                    }
                    else
                    {
                        tex.SetPixel(x, y, clear);
                    }
                }
            }

            tex.Apply(false, false);
            return tex;
        }
    }
}
