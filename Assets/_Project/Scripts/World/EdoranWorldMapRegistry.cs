using System;
using System.Collections.Generic;
using UnityEngine;
using GameProject.Player;
using GameProject.UI;

namespace GameProject.World
{
    public enum WorldLocationKind
    {
        City,
        Fortress,
        Port,
        Ruins,
        Region,
        SeaLandmark
    }

    [Serializable]
    public class WorldLocationInfo
    {
        public string id;
        public string displayName;
        public string subtitle;
        public WorldLocationKind kind = WorldLocationKind.City;
        public Vector3 worldPosition;
        public float regionRadius = 75f;
        public float discoveryRadius = 42f;
        public bool isFastTravelPoint = true;
        public bool unlockedByDefault;
        public Color markerColor = new Color(0.96f, 0.78f, 0.32f, 1f);
    }

    /// <summary>
    /// Central registry for World_Edoran geography, named regions, fast-travel unlock state
    /// (persisted in WorldStateManager), active waypoints, and coordinate conversion (0..1000 Terrain).
    /// </summary>
    public class EdoranWorldMapRegistry : MonoBehaviour
    {
        public static EdoranWorldMapRegistry Instance { get; private set; }

        [Header("Terrain Bounds")]
        [SerializeField] private Vector3 terrainOrigin = Vector3.zero;
        [SerializeField] private Vector3 terrainSize = new Vector3(1000f, 150f, 1000f);
        [SerializeField] private float waterLevel = 18f;

        [Header("World Locations")]
        [SerializeField] private List<WorldLocationInfo> locations = new List<WorldLocationInfo>();

        private const string FastTravelFlagPrefix = "edoran_ft_";

        private Transform _playerTransform;
        private HudController _hud;
        private float _nextDiscoveryCheckTime;

        public Vector3 TerrainOrigin => terrainOrigin;
        public Vector3 TerrainSize => terrainSize;
        public float WaterLevel => waterLevel;
        public IReadOnlyList<WorldLocationInfo> Locations => locations;

        public bool HasWaypoint { get; private set; }
        public Vector3 WaypointPosition { get; private set; }
        public string WaypointLabel { get; private set; } = string.Empty;

        public event Action OnWaypointChanged;
        public event Action<WorldLocationInfo> OnLocationUnlocked;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            if (locations == null || locations.Count == 0)
            {
                PopulateDefaultEdoranLocations(Terrain.activeTerrain);
            }
        }

        private void Start()
        {
            SyncDefaultUnlocks();
            ResolveRuntimeReferences();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            if (Time.time < _nextDiscoveryCheckTime)
            {
                return;
            }

            _nextDiscoveryCheckTime = Time.time + 0.5f;
            CheckAutoDiscoveryAndWaypointArrival();
        }

        public static EdoranWorldMapRegistry Resolve()
        {
            return Instance != null ? Instance : FindAnyObjectByType<EdoranWorldMapRegistry>();
        }

        public void ConfigureBounds(Vector3 origin, Vector3 size, float seaHeight)
        {
            terrainOrigin = origin;
            terrainSize = size;
            waterLevel = seaHeight;
        }

        public Vector2 WorldToNormalized(Vector3 worldPos)
        {
            float sx = Mathf.Max(1f, terrainSize.x);
            float sz = Mathf.Max(1f, terrainSize.z);
            float u = Mathf.Clamp01((worldPos.x - terrainOrigin.x) / sx);
            float v = Mathf.Clamp01((worldPos.z - terrainOrigin.z) / sz);
            return new Vector2(u, v);
        }

        public Vector3 NormalizedToWorld(Vector2 uv)
        {
            float x = terrainOrigin.x + Mathf.Clamp01(uv.x) * terrainSize.x;
            float z = terrainOrigin.z + Mathf.Clamp01(uv.y) * terrainSize.z;
            float y = SampleSurfaceHeight(x, z);
            return new Vector3(x, y, z);
        }

        public float SampleSurfaceHeight(float x, float z)
        {
            Terrain active = Terrain.activeTerrain;
            if (active != null && active.terrainData != null)
            {
                float h = active.SampleHeight(new Vector3(x, 0f, z)) + active.transform.position.y;
                return Mathf.Max(h, waterLevel);
            }

            return waterLevel + 2f;
        }

        public WorldLocationInfo FindLocationById(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            for (int i = 0; i < locations.Count; i++)
            {
                if (string.Equals(locations[i].id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return locations[i];
                }
            }

            return null;
        }

        public string GetRegionNameAt(Vector3 worldPos)
        {
            WorldLocationInfo bestMatch = null;
            float bestRatio = float.MaxValue;
            WorldLocationInfo nearestFallback = null;
            float nearestDistSq = float.MaxValue;

            for (int i = 0; i < locations.Count; i++)
            {
                WorldLocationInfo loc = locations[i];
                float dx = worldPos.x - loc.worldPosition.x;
                float dz = worldPos.z - loc.worldPosition.z;
                float distSq = dx * dx + dz * dz;

                if (distSq < nearestDistSq)
                {
                    nearestDistSq = distSq;
                    nearestFallback = loc;
                }

                float radius = Mathf.Max(10f, loc.regionRadius);
                float dist = Mathf.Sqrt(distSq);
                if (dist <= radius)
                {
                    // Prefer tighter named landmarks (cities/fortresses) over wide regional umbrellas when inside both
                    float ratio = dist / radius;
                    if (loc.kind == WorldLocationKind.City || loc.kind == WorldLocationKind.Fortress ||
                        loc.kind == WorldLocationKind.Port || loc.kind == WorldLocationKind.Ruins)
                    {
                        ratio *= 0.72f;
                    }

                    if (ratio < bestRatio)
                    {
                        bestRatio = ratio;
                        bestMatch = loc;
                    }
                }
            }

            if (bestMatch != null)
            {
                return bestMatch.displayName;
            }

            if (nearestFallback != null)
            {
                return nearestFallback.displayName;
            }

            return "Edoran";
        }

        public bool IsLocationUnlocked(WorldLocationInfo loc)
        {
            if (loc == null || !loc.isFastTravelPoint)
            {
                return false;
            }

            if (loc.unlockedByDefault)
            {
                return true;
            }

            WorldStateManager state = WorldStateManager.Resolve();
            return state != null && state.HasFlag(FastTravelFlagPrefix + loc.id);
        }

        public bool UnlockLocation(string id, bool showNotification = true)
        {
            WorldLocationInfo loc = FindLocationById(id);
            if (loc == null || !loc.isFastTravelPoint)
            {
                return false;
            }

            if (IsLocationUnlocked(loc))
            {
                return false;
            }

            WorldStateManager state = WorldStateManager.Resolve();
            if (state != null)
            {
                state.SetFlag(FastTravelFlagPrefix + loc.id, true);
            }
            else
            {
                loc.unlockedByDefault = true;
            }

            OnLocationUnlocked?.Invoke(loc);

            if (showNotification)
            {
                ResolveRuntimeReferences();
                if (_hud != null)
                {
                    _hud.ShowCustomBanner(
                        "KHÁM PHÁ ĐỊA DANH",
                        loc.displayName.ToUpperInvariant(),
                        "Đã mở khóa điểm Dịch chuyển nhanh (Mở bản đồ [M])",
                        3.4f);
                }
            }

            return true;
        }

        public void SetWaypoint(Vector3 worldPos, string label)
        {
            HasWaypoint = true;
            WaypointPosition = worldPos;
            WaypointLabel = string.IsNullOrWhiteSpace(label) ? "Điểm đánh dấu" : label;
            OnWaypointChanged?.Invoke();
        }

        public void ClearWaypoint()
        {
            if (!HasWaypoint)
            {
                return;
            }

            HasWaypoint = false;
            WaypointLabel = string.Empty;
            OnWaypointChanged?.Invoke();
        }

        public bool FastTravelTo(WorldLocationInfo loc)
        {
            if (loc == null || !IsLocationUnlocked(loc))
            {
                return false;
            }

            Vector3 destination = loc.worldPosition;
            destination.y = SampleSurfaceHeight(destination.x, destination.z) + 0.35f;
            return TeleportPlayerTo(destination, loc.displayName);
        }

        public bool TeleportPlayerTo(Vector3 targetPosition, string destinationLabel = null)
        {
            ResolveRuntimeReferences();
            if (_playerTransform == null)
            {
                return false;
            }

            CharacterController cc = _playerTransform.GetComponent<CharacterController>();
            ThirdPersonPlayerController playerCtrl = _playerTransform.GetComponent<ThirdPersonPlayerController>();

            if (cc != null) cc.enabled = false;
            _playerTransform.position = targetPosition;
            Physics.SyncTransforms();
            if (cc != null) cc.enabled = true;

            if (playerCtrl != null)
            {
                // Keep controller responsive right after teleport
                playerCtrl.ApplySkillImpulse(Vector3.zero, 0f);
            }

            if (!string.IsNullOrWhiteSpace(destinationLabel) && _hud != null)
            {
                _hud.ShowCustomBanner(
                    "DỊCH CHUYỂN NHANH",
                    destinationLabel.ToUpperInvariant(),
                    "Đã đến nơi an toàn.",
                    2.6f);
            }

            return true;
        }

        public void PopulateDefaultEdoranLocations(Terrain terrain)
        {
            locations.Clear();

            AddLoc("xhalleah", "Xhalleah", "Thủ phủ đồng bằng Tây Bắc — Điểm khởi hành", WorldLocationKind.City, 250f, 750f, 70f, 45f, true, true, new Color(0.98f, 0.80f, 0.30f), terrain);
            AddLoc("elendir", "Elendir", "Thành đá tuyết vùng núi cực Bắc", WorldLocationKind.City, 240f, 945f, 72f, 45f, true, false, new Color(0.76f, 0.92f, 1.0f), terrain);
            AddLoc("endesia_snowfield", "Endesia Snowfield", "Cánh đồng tuyết vĩnh cửu Đông Bắc", WorldLocationKind.Region, 825f, 935f, 95f, 50f, false, false, new Color(0.84f, 0.94f, 1.0f), terrain);
            AddLoc("frost_sea", "Frost Sea", "Biển băng giá phía Đông Bắc", WorldLocationKind.SeaLandmark, 940f, 845f, 85f, 45f, false, false, new Color(0.55f, 0.82f, 0.96f), terrain);
            AddLoc("gorgol", "Gorgol", "Thành phố cảng bán đảo Đông Bắc", WorldLocationKind.Port, 810f, 855f, 65f, 42f, true, false, new Color(0.45f, 0.86f, 0.95f), terrain);
            AddLoc("garol_bay", "Garol Bay", "Vịnh biển phía Nam cảng Gorgol", WorldLocationKind.SeaLandmark, 775f, 800f, 55f, 35f, false, false, new Color(0.35f, 0.72f, 0.92f), terrain);
            AddLoc("seat_of_aghol", "Seat of Aghol", "Rừng thông cổ và thành lũy ven vịnh", WorldLocationKind.Fortress, 800f, 710f, 68f, 42f, true, false, new Color(0.52f, 0.84f, 0.56f), terrain);
            AddLoc("xylidur", "Xylidur", "Thành phố cảng phía Tây", WorldLocationKind.Port, 85f, 650f, 64f, 42f, true, true, new Color(0.45f, 0.86f, 0.95f), terrain);
            AddLoc("fort_thana", "Fort Thana", "Pháo đài biên trấn Trung Tây", WorldLocationKind.Fortress, 240f, 580f, 58f, 38f, true, false, new Color(0.85f, 0.74f, 0.52f), terrain);
            AddLoc("ruins_kyeborism", "Ruins of Kyeborism", "Tàn tích cổ giữa vùng đầm lầy", WorldLocationKind.Ruins, 400f, 590f, 72f, 45f, true, false, new Color(0.62f, 0.88f, 0.68f), terrain);
            AddLoc("northwood_channel", "Northwood Channel", "Eo biển chia cắt hai lục địa Bắc – Nam", WorldLocationKind.SeaLandmark, 695f, 595f, 82f, 40f, false, false, new Color(0.30f, 0.68f, 0.90f), terrain);
            AddLoc("villion_bay", "Villion Bay", "Vịnh trung tâm bao quanh đảo Belegor", WorldLocationKind.SeaLandmark, 375f, 465f, 85f, 40f, false, false, new Color(0.30f, 0.68f, 0.90f), terrain);
            AddLoc("belegor", "Belegor", "Pháo đài đảo kiên cố giữa vịnh Villion", WorldLocationKind.Fortress, 320f, 480f, 52f, 38f, true, true, new Color(0.95f, 0.68f, 0.34f), terrain);
            AddLoc("moon_bay", "Moon Bay", "Vịnh trăng khuyết phía Tây Nam", WorldLocationKind.SeaLandmark, 130f, 435f, 55f, 35f, false, false, new Color(0.35f, 0.72f, 0.92f), terrain);
            AddLoc("zoldrah", "Zoldrah", "Thành phố rừng rậm bán đảo Tây Nam", WorldLocationKind.City, 230f, 310f, 78f, 45f, true, false, new Color(0.56f, 0.90f, 0.45f), terrain);
            AddLoc("oeldrah", "Oeldrah", "Pháo đài núi lửa dung nham cực Nam", WorldLocationKind.Fortress, 318f, 120f, 68f, 45f, true, false, new Color(1.0f, 0.36f, 0.20f), terrain);
            AddLoc("southern_tidal_flow", "Southern Tidal Flow", "Dòng hải lưu lớn ngăn cách Tây Nam và Đông Nam", WorldLocationKind.SeaLandmark, 445f, 250f, 82f, 40f, false, false, new Color(0.28f, 0.64f, 0.88f), terrain);
            AddLoc("belagur", "Belagur", "Thành phố cảng trù phú phía Đông Nam", WorldLocationKind.City, 600f, 380f, 70f, 45f, true, true, new Color(0.98f, 0.80f, 0.30f), terrain);
            AddLoc("golden_grove", "Golden Grove", "Khu rừng lá vàng rực rỡ phía Bắc Belagur", WorldLocationKind.Region, 645f, 435f, 68f, 40f, false, false, new Color(0.96f, 0.76f, 0.24f), terrain);
            AddLoc("ferion_woods", "Ferion Woods", "Rừng rậm nguyên sinh lục địa Đông Nam", WorldLocationKind.Region, 765f, 410f, 88f, 45f, false, false, new Color(0.42f, 0.78f, 0.36f), terrain);
            AddLoc("celegon", "Celegon", "Hòn đảo tiền tiêu ngoài khơi phía Đông", WorldLocationKind.Port, 935f, 535f, 56f, 38f, true, false, new Color(0.55f, 0.86f, 0.95f), terrain);
            AddLoc("the_barrens", "The Barrens", "Hoang mạc cát khô cằn miền Đông Nam", WorldLocationKind.Region, 790f, 210f, 92f, 45f, true, false, new Color(0.94f, 0.74f, 0.40f), terrain);
            AddLoc("ohima", "O'Hima", "Vòng xoáy nước khổng lồ huyền bí", WorldLocationKind.SeaLandmark, 610f, 255f, 75f, 45f, false, false, new Color(0.36f, 0.96f, 1.0f), terrain);
            AddLoc("storm_isles", "Storm Isles", "Quần đảo vòng cung bao quanh xoáy nước O'Hima", WorldLocationKind.Region, 540f, 215f, 68f, 40f, false, false, new Color(0.68f, 0.80f, 0.74f), terrain);
            AddLoc("dragon_belt", "Dragon Belt", "Vùng biển phía Nam ngoài rìa quần đảo", WorldLocationKind.SeaLandmark, 480f, 45f, 95f, 45f, false, false, new Color(0.24f, 0.56f, 0.80f), terrain);
        }

        private void AddLoc(
            string id,
            string displayName,
            string subtitle,
            WorldLocationKind kind,
            float x,
            float z,
            float regionRadius,
            float discoveryRadius,
            bool fastTravel,
            bool unlockedDefault,
            Color color,
            Terrain terrain)
        {
            float y = waterLevel + 2f;
            if (terrain != null && terrain.terrainData != null)
            {
                y = Mathf.Max(waterLevel, terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y);
            }

            locations.Add(new WorldLocationInfo
            {
                id = id,
                displayName = displayName,
                subtitle = subtitle,
                kind = kind,
                worldPosition = new Vector3(x, y, z),
                regionRadius = regionRadius,
                discoveryRadius = discoveryRadius,
                isFastTravelPoint = fastTravel,
                unlockedByDefault = unlockedDefault,
                markerColor = color
            });
        }

        private void SyncDefaultUnlocks()
        {
            WorldStateManager state = WorldStateManager.Resolve();
            if (state == null)
            {
                return;
            }

            for (int i = 0; i < locations.Count; i++)
            {
                WorldLocationInfo loc = locations[i];
                if (loc.isFastTravelPoint && loc.unlockedByDefault && !state.HasFlag(FastTravelFlagPrefix + loc.id))
                {
                    state.SetFlag(FastTravelFlagPrefix + loc.id, true);
                }
            }
        }

        private void CheckAutoDiscoveryAndWaypointArrival()
        {
            ResolveRuntimeReferences();
            if (_playerTransform == null)
            {
                return;
            }

            Vector3 p = _playerTransform.position;

            for (int i = 0; i < locations.Count; i++)
            {
                WorldLocationInfo loc = locations[i];
                if (!loc.isFastTravelPoint || IsLocationUnlocked(loc))
                {
                    continue;
                }

                float dx = p.x - loc.worldPosition.x;
                float dz = p.z - loc.worldPosition.z;
                if (dx * dx + dz * dz <= loc.discoveryRadius * loc.discoveryRadius)
                {
                    UnlockLocation(loc.id, showNotification: true);
                }
            }

            if (HasWaypoint)
            {
                float dx = p.x - WaypointPosition.x;
                float dz = p.z - WaypointPosition.z;
                if (dx * dx + dz * dz <= 144f) // within 12m
                {
                    string reached = WaypointLabel;
                    ClearWaypoint();
                    if (_hud != null)
                    {
                        _hud.ShowCustomBanner("ĐÃ ĐẾN ĐIỂM ĐÁNH DẤU", reached.ToUpperInvariant(), "Đã xóa điểm đánh dấu trên bản đồ.", 2.2f);
                    }
                }
            }
        }

        private void ResolveRuntimeReferences()
        {
            if (_playerTransform == null)
            {
                GameObject player = GameObject.Find("Player");
                if (player != null)
                {
                    _playerTransform = player.transform;
                }
            }

            if (_hud == null)
            {
                _hud = FindAnyObjectByType<HudController>();
            }
        }
    }
}
