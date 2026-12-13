#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using GameProject.CameraSystem;
using GameProject.Combat;
using GameProject.Core;
using GameProject.Enemies;
using GameProject.Feedback;
using GameProject.Interaction;
using GameProject.Player;
using GameProject.Quests;
using GameProject.Skills;
using GameProject.Stats;
using GameProject.UI;
using GameProject.World;

namespace GameProject.EditorTools
{
    /// <summary>
    /// Procedural open-world generator for Assets/_Project/Scenes/World_Edoran.unity.
    /// Sculpts a 1000m x 1000m (max height 150m, sea level Y = 18m) URP Terrain modeled after Map of Edoran,
    /// paints 8 URP TerrainLayers, builds modular landmarks/bridges/docks/biome props, wires all gameplay & UI
    /// systems (including Minimap and [M] World Map), and registers World_Edoran in Build Settings.
    /// </summary>
    public static class EdoranWorldGenerator
    {
        public const string ScenePath = "Assets/_Project/Scenes/World_Edoran.unity";
        private const string TerrainDir = "Assets/_Project/Terrain/Edoran";
        private const string WorldMatDir = "Assets/_Project/Materials/World";
        private const string WorldPrefabDir = "Assets/_Project/Prefabs/World";
        private const string TexturesDir = "Assets/_Project/Textures";
        private const string SettingsDir = "Assets/_Project/Settings";
        private const string MountPrefabPath = "Assets/_Project/Prefabs/Mount_Flying.prefab";

        private const float WorldSize = 1000f;
        private const float MaxHeight = 150f;
        private const float WaterLevel = 18f;
        private const int HeightmapRes = 513;
        private const int AlphamapRes = 512;

        private const string MinimapLayerName = "Minimap";

        private struct CityPad
        {
            public float X;
            public float Z;
            public float FlatRadius;
            public float BlendRadius;
            public float TargetHeight;
        }

        private static readonly CityPad[] CityPads =
        {
            new CityPad { X = 250f, Z = 750f, FlatRadius = 24f, BlendRadius = 46f, TargetHeight = 28f }, // Xhalleah (Start)
            new CityPad { X = 240f, Z = 945f, FlatRadius = 18f, BlendRadius = 38f, TargetHeight = 46f }, // Elendir
            new CityPad { X = 810f, Z = 855f, FlatRadius = 18f, BlendRadius = 34f, TargetHeight = 24f }, // Gorgol
            new CityPad { X = 800f, Z = 710f, FlatRadius = 16f, BlendRadius = 32f, TargetHeight = 27f }, // Seat of Aghol
            new CityPad { X = 85f,  Z = 650f, FlatRadius = 16f, BlendRadius = 30f, TargetHeight = 23f }, // Xylidur
            new CityPad { X = 240f, Z = 580f, FlatRadius = 16f, BlendRadius = 32f, TargetHeight = 32f }, // Fort Thana
            new CityPad { X = 400f, Z = 590f, FlatRadius = 18f, BlendRadius = 34f, TargetHeight = 22f }, // Ruins of Kyeborism
            new CityPad { X = 320f, Z = 480f, FlatRadius = 16f, BlendRadius = 30f, TargetHeight = 26f }, // Belegor
            new CityPad { X = 230f, Z = 310f, FlatRadius = 20f, BlendRadius = 38f, TargetHeight = 28f }, // Zoldrah
            new CityPad { X = 318f, Z = 120f, FlatRadius = 18f, BlendRadius = 34f, TargetHeight = 34f }, // Oeldrah
            new CityPad { X = 600f, Z = 380f, FlatRadius = 20f, BlendRadius = 38f, TargetHeight = 24f }, // Belagur
            new CityPad { X = 935f, Z = 535f, FlatRadius = 15f, BlendRadius = 28f, TargetHeight = 24f }, // Celegon
            new CityPad { X = 790f, Z = 210f, FlatRadius = 18f, BlendRadius = 34f, TargetHeight = 26f }, // The Barrens
        };

        [MenuItem("Tools/GameProject/Generate World_Edoran Scene")]
        public static void GenerateWorldEdoranMenu()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[EdoranWorldGenerator] Exit Play Mode before generating World_Edoran.");
                return;
            }

            GenerateWorldEdoran();
        }

        public static void GenerateWorldEdoran()
        {
            EnsureDirectories();
            EnsureThirdPartyAssetsUseUrpLit();
            int minimapLayer = EnsureLayerExists(MinimapLayerName);

            Dictionary<string, Material> mats = CreateOrLoadWorldMaterials();
            TerrainLayer[] terrainLayers = CreateOrLoadTerrainLayers();
            Dictionary<string, GameObject> worldPrefabs = CreateOrLoadWorldPrefabs(mats, minimapLayer);
            RenderTexture minimapRt = CreateOrLoadMinimapRenderTexture();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Lighting, Fog & URP Post-Processing (Global Volume)
            ConfigureLightingSkyAndPostProcessing();

            // 2. Terrain (1000x1000, max height 150) & Water (Y = 18)
            GameObject worldRoot = new GameObject("--- WORLD_EDORAN ---");
            Terrain terrain = CreateEdoranTerrain(worldRoot.transform, terrainLayers, mats["TerrainLit"]);
            CreateOceanAndWater(worldRoot.transform, mats["SeaWater"]);

            // 3. Registry & World Landmarks
            GameObject mapSysObj = new GameObject("EdoranWorldMap");
            EdoranWorldMapRegistry registry = mapSysObj.AddComponent<EdoranWorldMapRegistry>();
            registry.ConfigureBounds(Vector3.zero, new Vector3(WorldSize, MaxHeight, WorldSize), WaterLevel);
            registry.PopulateDefaultEdoranLocations(terrain);

            // 4. Spawn Player (with FlyingMountController) & Main Camera at Xhalleah
            float spawnY = SampleTerrain(terrain, 250f, 740f);
            GameObject player = SpawnPlayer(new Vector3(250f, spawnY + 0.1f, 740f), worldPrefabs["MountFlying"]);
            GameObject mainCamObj = CreateMainCamera(player, minimapLayer);

            // 5. Core Gameplay Systems (WorldState, Quest, Save, AudioFeedback)
            WorldStateManager worldState = CreateSingleton<WorldStateManager>("WorldStateManager");
            QuestTrackerManager questTracker = CreateQuestSystem(worldState);
            CreateSingleton<SaveSystem>("SaveSystem");
            CreateFeedbackSystem();

            // 6. UI Toolkit Stack (HUD, SkillCreator, Dialogue, Pause, GameOver)
            PanelSettings panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/HudPanelSettings.asset");
            HudController hud = CreateUiDoc<HudController>("HUD", panelSettings, "Assets/_Project/UI/PlayerHud.uxml", 0);
            SkillCreatorController skillUi = CreateUiDoc<SkillCreatorController>("SkillCreatorUI", panelSettings, "Assets/_Project/UI/SkillCreator.uxml", 10);
            DialogueUiController dialogueUi = CreateUiDoc<DialogueUiController>("DialogueUI", panelSettings, "Assets/_Project/UI/DialoguePanel.uxml", 20);
            WorldMapController worldMapUi = CreateUiDoc<WorldMapController>("WorldMapUI", panelSettings, "Assets/_Project/UI/WorldMap.uxml", 25);
            PauseMenuController pauseUi = CreateUiDoc<PauseMenuController>("PauseMenuUI", panelSettings, "Assets/_Project/UI/PauseMenu.uxml", 30);
            GameOverController gameOverUi = CreateUiDoc<GameOverController>("GameOverUI", panelSettings, "Assets/_Project/UI/GameOver.uxml", 40);
            MinimapController minimapUi = CreateUiDoc<MinimapController>("MinimapUI", panelSettings, "Assets/_Project/UI/Minimap.uxml", 5);

            // 7. Minimap Camera
            MinimapCameraController minimapCam = CreateMinimapCamera(player.transform, minimapRt, minimapLayer);

            // 8. Populate Cities, Landmarks, Bridges, Docks, NPCs, Enemies, Minimap Icons & Biome Vegetation
            GameObject landmarksRoot = new GameObject("Landmarks");
            landmarksRoot.transform.SetParent(worldRoot.transform);
            BuildAllLandmarks(landmarksRoot.transform, terrain, mats, worldPrefabs, dialogueUi, minimapLayer, registry);

            GameObject bridgesRoot = new GameObject("Bridges_And_Docks");
            bridgesRoot.transform.SetParent(worldRoot.transform);
            BuildBridgesAndDocks(bridgesRoot.transform, terrain, worldPrefabs);

            GameObject natureRoot = new GameObject("Nature_Biomes");
            natureRoot.transform.SetParent(worldRoot.transform);
            PopulateBiomeVegetation(natureRoot.transform, terrain, worldPrefabs);

            // 9. Capture Overhead Terrain Fallback Texture (1024x1024)
            Texture2D fallbackOverview = CaptureOverheadFallbackTexture(terrain, minimapLayer);

            // 10. Wire UI Controller References Cleanly
            WireAllUiControllers(
                player,
                mainCamObj.GetComponent<ThirdPersonCameraController>(),
                worldState,
                questTracker,
                registry,
                minimapCam,
                minimapRt,
                fallbackOverview,
                hud,
                skillUi,
                dialogueUi,
                minimapUi,
                worldMapUi,
                pauseUi,
                gameOverUi);

            // 11. Save Scene & Register in Build Settings
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();

            Debug.Log($"[EdoranWorldGenerator] World_Edoran generated and saved={saved} at '{ScenePath}'.");
        }

        // =====================================================================
        // TERRAIN SCULPTING & 8-LAYER BIOME PAINTING (MAP OF EDORAN)
        // =====================================================================

        private static Terrain CreateEdoranTerrain(Transform parent, TerrainLayer[] layers, Material terrainMat)
        {
            string terrainDataPath = $"{TerrainDir}/EdoranTerrainData.asset";
            TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(terrainDataPath);
            bool isNew = data == null;
            if (isNew)
            {
                data = new TerrainData();
            }

            data.heightmapResolution = HeightmapRes;
            data.alphamapResolution = AlphamapRes;
            data.baseMapResolution = 512;
            data.size = new Vector3(WorldSize, MaxHeight, WorldSize);
            data.terrainLayers = layers;

            float[,] heights = new float[HeightmapRes, HeightmapRes];
            for (int iz = 0; iz < HeightmapRes; iz++)
            {
                float v = (float)iz / (HeightmapRes - 1);
                float wz = v * WorldSize;
                for (int ix = 0; ix < HeightmapRes; ix++)
                {
                    float u = (float)ix / (HeightmapRes - 1);
                    float wx = u * WorldSize;
                    float hMeters = EvaluateTerrainHeightMeters(u, v, wx, wz);
                    heights[iz, ix] = Mathf.Clamp01(hMeters / MaxHeight);
                }
            }

            data.SetHeights(0, 0, heights);

            // Paint 8 URP TerrainLayers by biome, height, and slope
            float[,,] splat = new float[AlphamapRes, AlphamapRes, 8];
            for (int iz = 0; iz < AlphamapRes; iz++)
            {
                float v = (float)iz / (AlphamapRes - 1);
                float wz = v * WorldSize;
                for (int ix = 0; ix < AlphamapRes; ix++)
                {
                    float u = (float)ix / (AlphamapRes - 1);
                    float wx = u * WorldSize;

                    float h = data.GetInterpolatedHeight(u, v);
                    float slope = data.GetSteepness(u, v);
                    ComputeBiomeWeights(u, v, wx, wz, h, slope, out float[] w);

                    for (int l = 0; l < 8; l++)
                    {
                        splat[iz, ix, l] = w[l];
                    }
                }
            }

            data.SetAlphamaps(0, 0, splat);

            if (isNew)
            {
                AssetDatabase.CreateAsset(data, terrainDataPath);
            }
            else
            {
                EditorUtility.SetDirty(data);
            }

            GameObject terrainGo = Terrain.CreateTerrainGameObject(data);
            terrainGo.name = "Terrain_Edoran";
            terrainGo.transform.SetParent(parent);
            terrainGo.transform.position = Vector3.zero;

            Terrain terrain = terrainGo.GetComponent<Terrain>();
            terrain.materialTemplate = terrainMat;
            terrain.drawTreesAndFoliage = false;
            terrain.heightmapPixelError = 6f;
            terrain.basemapDistance = 1200f;
            terrain.shadowCastingMode = ShadowCastingMode.On;

            return terrain;
        }

        private static float EvaluateTerrainHeightMeters(float u, float v, float wx, float wz)
        {
            float coastNoise = (Fbm(u * 9.5f + 1.7f, v * 9.5f + 3.1f, 4) - 0.5f) * 0.085f;
            float landMask = EvaluateEdoranLandMask(u, v) + coastNoise;

            // Deep O'Hima whirlpool depression
            float ohimaDist = Vector2.Distance(new Vector2(u, v), new Vector2(0.61f, 0.255f));
            if (ohimaDist < 0.095f)
            {
                float t = Mathf.Clamp01(ohimaDist / 0.095f);
                return Mathf.Lerp(2.0f, 13.5f, t * t);
            }

            // Soft ocean edge clamp around outermost frame (keeps North snow mountains touching top edge naturally)
            float edgeFade = 1f;
            if (u < 0.035f) edgeFade = Mathf.Min(edgeFade, u / 0.035f);
            if (u > 0.968f) edgeFade = Mathf.Min(edgeFade, (1f - u) / 0.032f);
            if (v < 0.045f) edgeFade = Mathf.Min(edgeFade, v / 0.045f);
            landMask = Mathf.Lerp(-0.35f, landMask, Mathf.Clamp01(edgeFade));

            if (landMask <= 0f)
            {
                // Underwater seabed sloping smoothly below WaterLevel (18m)
                float depthT = Mathf.Clamp01(-landMask / 0.16f);
                return Mathf.Lerp(WaterLevel - 0.4f, 4.0f, SmoothStep(depthT));
            }

            // Base land height above water
            float shoreRise = SmoothStep(Mathf.Clamp01(landMask / 0.09f));
            float rolling = Fbm(u * 14f + 5.2f, v * 14f + 8.4f, 4);
            float fine = Fbm(u * 38f + 11.1f, v * 38f + 2.3f, 2);
            float height = WaterLevel + 1.5f + shoreRise * (6.5f + rolling * 14.5f + fine * 2.5f);

            // 1. Great Northern Alpine Mountains (Elendir & Endesia Snowbelt)
            float northBand = SmoothStep(Mathf.InverseLerp(0.74f, 0.93f, v)) * SmoothStep(Mathf.InverseLerp(0.90f, 0.72f, u));
            float ridge = RidgedFbm(u * 10f + 2.1f, v * 10f + 7.4f, 4);
            height += northBand * (28f + ridge * 78f);

            // Secondary central-north alpine spur (west of Northwood)
            float spurMask = EllipseMask(u, v, 0.48f, 0.86f, 0.14f, 0.10f);
            if (spurMask > 0f)
            {
                height += spurMask * (24f + ridge * 52f);
            }

            // Endesia Snowfield highland plateau (NE)
            float endesiaMask = EllipseMask(u, v, 0.81f, 0.93f, 0.11f, 0.07f);
            if (endesiaMask > 0f)
            {
                height += endesiaMask * (18f + rolling * 20f);
            }

            // 2. Central-East Mountain Ridge (between Northwood Channel & Ferion Woods)
            float eastRidge = EllipseMask(u, v, 0.75f, 0.51f, 0.14f, 0.055f);
            if (eastRidge > 0f)
            {
                height += eastRidge * (18f + ridge * 38f);
            }

            // 3. Oeldrah Volcanic Peaks & Caldera (SW Southern Tip)
            float oeldrahVolcano = EllipseMask(u, v, 0.315f, 0.115f, 0.085f, 0.07f);
            if (oeldrahVolcano > 0f)
            {
                float craterDist = Vector2.Distance(new Vector2(u, v), new Vector2(0.305f, 0.095f));
                float rim = Mathf.Exp(-Mathf.Pow((craterDist - 0.028f) / 0.018f, 2f));
                height += oeldrahVolcano * (16f + ridge * 26f) + rim * 34f;
            }

            // 4. Ruins of Kyeborism low marsh depression
            float swampMask = EllipseMask(u, v, 0.40f, 0.59f, 0.095f, 0.07f);
            if (swampMask > 0f)
            {
                height = Mathf.Lerp(height, WaterLevel + 3.2f + fine * 1.8f, swampMask * 0.78f);
            }

            // 5. The Barrens arid sand dunes
            float barrensMask = EllipseMask(u, v, 0.79f, 0.21f, 0.11f, 0.085f);
            if (barrensMask > 0f)
            {
                float dunes = Mathf.Sin((u * 36f + v * 14f) * Mathf.PI) * 0.5f + 0.5f;
                height = Mathf.Lerp(height, WaterLevel + 8.5f + dunes * 6.5f + rolling * 6f, barrensMask * 0.65f);
            }

            // 6. Flatten city / fortress / bridge pads smoothly
            for (int i = 0; i < CityPads.Length; i++)
            {
                CityPad pad = CityPads[i];
                float dist = Vector2.Distance(new Vector2(wx, wz), new Vector2(pad.X, pad.Z));
                if (dist < pad.BlendRadius)
                {
                    float t = dist <= pad.FlatRadius
                        ? 1f
                        : 1f - SmoothStep((dist - pad.FlatRadius) / Mathf.Max(1f, pad.BlendRadius - pad.FlatRadius));
                    height = Mathf.Lerp(height, pad.TargetHeight, t);
                }
            }

            return Mathf.Clamp(height, 1f, MaxHeight - 2f);
        }

        private static float EvaluateEdoranLandMask(float u, float v)
        {
            float land = -1f;

            // 1. Great Northern Mass (NW Elendir -> Central -> Endesia Snowfield)
            land = SmoothMax(land, EllipseSdf(u, v, 0.43f, 0.85f, 0.42f, 0.17f), 0.05f);
            land = SmoothMax(land, EllipseSdf(u, v, 0.74f, 0.90f, 0.18f, 0.11f), 0.04f);

            // 2. Western & Central-West Mainland (Xhalleah, Xylidur, Fort Thana, Ruins of Kyeborism)
            land = SmoothMax(land, EllipseSdf(u, v, 0.27f, 0.69f, 0.23f, 0.17f), 0.05f);
            land = SmoothMax(land, EllipseSdf(u, v, 0.42f, 0.63f, 0.16f, 0.11f), 0.04f);
            land = SmoothMax(land, EllipseSdf(u, v, 0.11f, 0.64f, 0.07f, 0.08f), 0.03f); // Xylidur cape

            // 3. Northeast Peninsula (Gorgol + Seat of Aghol)
            land = SmoothMax(land, EllipseSdf(u, v, 0.82f, 0.85f, 0.075f, 0.075f), 0.03f); // Gorgol
            land = SmoothMax(land, EllipseSdf(u, v, 0.74f, 0.72f, 0.13f, 0.085f), 0.04f);  // Seat of Aghol

            // 4. Southwest Peninsula (Zoldrah + Volcanic Oeldrah)
            land = SmoothMax(land, CapsuleSdf(u, v, 0.18f, 0.56f, 0.22f, 0.29f, 0.125f), 0.04f);
            land = SmoothMax(land, EllipseSdf(u, v, 0.23f, 0.30f, 0.145f, 0.14f), 0.04f);
            land = SmoothMax(land, EllipseSdf(u, v, 0.315f, 0.125f, 0.085f, 0.075f), 0.03f); // Oeldrah

            // 5. Southeast Continent (Belagur, Golden Grove, Ferion Woods, The Barrens)
            land = SmoothMax(land, EllipseSdf(u, v, 0.75f, 0.44f, 0.21f, 0.15f), 0.05f);
            land = SmoothMax(land, EllipseSdf(u, v, 0.62f, 0.41f, 0.12f, 0.10f), 0.04f);  // Belagur / Golden Grove
            land = SmoothMax(land, EllipseSdf(u, v, 0.82f, 0.23f, 0.13f, 0.135f), 0.04f); // The Barrens

            // 6. Eastern Island Celegon
            land = SmoothMax(land, EllipseSdf(u, v, 0.935f, 0.535f, 0.048f, 0.045f), 0.02f);

            // --- Carve Waterways & Bays ---
            // Frost Sea (NE)
            land = Mathf.Min(land, -EllipseSdf(u, v, 0.96f, 0.84f, 0.10f, 0.17f));
            // Garol Bay
            land = Mathf.Min(land, -EllipseSdf(u, v, 0.785f, 0.795f, 0.048f, 0.048f));
            // Northwood Channel (horizontal strait)
            land = Mathf.Min(land, -CapsuleSdf(u, v, 0.50f, 0.56f, 0.92f, 0.605f, 0.042f));
            // Villion Bay
            land = Mathf.Min(land, -EllipseSdf(u, v, 0.37f, 0.465f, 0.155f, 0.088f));
            // Southern Tidal Flow (deep N-S strait)
            land = Mathf.Min(land, -CapsuleSdf(u, v, 0.44f, 0.45f, 0.46f, 0.01f, 0.082f));
            // Moon Bay (West coast indent)
            land = Mathf.Min(land, -EllipseSdf(u, v, 0.125f, 0.435f, 0.062f, 0.055f));
            // Ilidia Bay (separating Celegon slightly)
            land = Mathf.Min(land, -EllipseSdf(u, v, 0.885f, 0.555f, 0.032f, 0.045f));
            // O'Hima circular whirlpool sea
            land = Mathf.Min(land, -EllipseSdf(u, v, 0.61f, 0.255f, 0.105f, 0.105f));

            // --- Re-add Islands inside bays ---
            // Belegor Island Fortress in center of Villion Bay
            land = Mathf.Max(land, EllipseSdf(u, v, 0.32f, 0.48f, 0.042f, 0.040f));

            // Storm Isles crescent encircling O'Hima (West -> South -> SE)
            land = Mathf.Max(land, EllipseSdf(u, v, 0.515f, 0.245f, 0.032f, 0.055f));
            land = Mathf.Max(land, EllipseSdf(u, v, 0.555f, 0.165f, 0.045f, 0.030f));
            land = Mathf.Max(land, EllipseSdf(u, v, 0.645f, 0.145f, 0.048f, 0.028f));
            land = Mathf.Max(land, EllipseSdf(u, v, 0.600f, 0.060f, 0.038f, 0.038f)); // Southern Dragon Belt isle

            return land;
        }

        private static void ComputeBiomeWeights(float u, float v, float wx, float wz, float h, float slope, out float[] w)
        {
            // 0 Grass, 1 ForestFloor, 2 Snow, 3 MountainRock, 4 Swamp, 5 DesertSand, 6 VolcanicAsh, 7 CoastalSand
            w = new float[8];

            float grass = 0.6f;
            float forest = 0f;
            float snow = 0f;
            float rock = 0f;
            float swamp = 0f;
            float desert = 0f;
            float volcanic = 0f;
            float sand = 0f;

            // Forests (Ferion Woods, Golden Grove, Zoldrah, Seat of Aghol, NW woodlands)
            forest += EllipseMask(u, v, 0.74f, 0.41f, 0.15f, 0.11f) * 1.15f;
            forest += EllipseMask(u, v, 0.22f, 0.32f, 0.13f, 0.12f) * 1.1f;
            forest += EllipseMask(u, v, 0.78f, 0.72f, 0.10f, 0.08f) * 1.0f;
            forest += EllipseMask(u, v, 0.32f, 0.72f, 0.12f, 0.08f) * 0.6f;

            // Snow (North snowbelt + high alpine altitudes)
            float northSnow = SmoothStep(Mathf.InverseLerp(0.77f, 0.88f, v));
            float altSnow = SmoothStep(Mathf.InverseLerp(62f, 84f, h));
            snow = Mathf.Max(northSnow * 1.4f, altSnow * 1.5f);

            // Swamp (Ruins of Kyeborism)
            swamp = EllipseMask(u, v, 0.40f, 0.59f, 0.10f, 0.075f) * 1.8f;

            // Desert (The Barrens)
            desert = EllipseMask(u, v, 0.80f, 0.22f, 0.13f, 0.11f) * 2.4f;

            // Volcanic (Oeldrah)
            volcanic = EllipseMask(u, v, 0.315f, 0.12f, 0.095f, 0.085f) * 2.8f;

            // Mountain rock on steep slopes or high elevations
            float slopeRock = SmoothStep(Mathf.InverseLerp(24f, 44f, slope));
            float highRock = SmoothStep(Mathf.InverseLerp(46f, 70f, h));
            rock = Mathf.Max(slopeRock * 1.8f, highRock * 0.9f);

            // Coastal sand band near water level (except volcanic shore)
            if (h < WaterLevel + 3.6f)
            {
                float beachT = 1f - SmoothStep(Mathf.InverseLerp(WaterLevel + 0.5f, WaterLevel + 3.6f, h));
                sand = beachT * (volcanic > 0.5f ? 0.25f : 2.1f);
            }

            // Suppress grass in extreme biomes
            grass *= Mathf.Clamp01(1f - Mathf.Max(snow, Mathf.Max(desert, volcanic)) * 0.85f);

            w[0] = grass;
            w[1] = forest;
            w[2] = snow;
            w[3] = rock;
            w[4] = swamp;
            w[5] = desert;
            w[6] = volcanic;
            w[7] = sand;

            float sum = 0f;
            for (int i = 0; i < 8; i++) sum += w[i];
            if (sum <= 0.0001f)
            {
                w[0] = 1f;
                return;
            }

            for (int i = 0; i < 8; i++) w[i] /= sum;
        }

        // =====================================================================
        // WATER, LIGHTING & SKY
        // =====================================================================

        private static void CreateOceanAndWater(Transform parent, Material waterMat)
        {
            GameObject waterGo = GameObject.CreatePrimitive(PrimitiveType.Plane);
            waterGo.name = "Water_EdoranOcean";
            waterGo.layer = 4; // Water
            waterGo.transform.SetParent(parent);
            waterGo.transform.position = new Vector3(WorldSize * 0.5f, WaterLevel, WorldSize * 0.5f);
            waterGo.transform.localScale = new Vector3(130f, 1f, 130f); // 1300m x 1300m

            Collider col = waterGo.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.DestroyImmediate(col);

            MeshRenderer mr = waterGo.GetComponent<MeshRenderer>();
            mr.sharedMaterial = waterMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
        }

        private static void ConfigureLightingSkyAndPostProcessing()
        {
            GameObject sunGo = new GameObject("Directional Light");
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1.0f, 0.94f, 0.85f);
            sun.intensity = 1.45f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.72f;
            sunGo.transform.rotation = Quaternion.Euler(42f, -35f, 0f);

            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.58f, 0.72f, 0.92f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.58f, 0.54f);
            RenderSettings.ambientGroundColor = new Color(0.28f, 0.25f, 0.22f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.68f, 0.79f, 0.90f);
            RenderSettings.fogDensity = 0.0020f;

            string profilePath = $"{SettingsDir}/WorldEdoran_VolumeProfile.asset";
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }

            if (!profile.TryGet(out Tonemapping tonemapping))
            {
                tonemapping = profile.Add<Tonemapping>(true);
            }
            tonemapping.active = true;
            tonemapping.mode.overrideState = true;
            tonemapping.mode.value = TonemappingMode.ACES;

            if (!profile.TryGet(out Bloom bloom))
            {
                bloom = profile.Add<Bloom>(true);
            }
            bloom.active = true;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 1.05f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.38f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.65f;

            if (!profile.TryGet(out ColorAdjustments colorAdj))
            {
                colorAdj = profile.Add<ColorAdjustments>(true);
            }
            colorAdj.active = true;
            colorAdj.postExposure.overrideState = true;
            colorAdj.postExposure.value = 0.12f;
            colorAdj.contrast.overrideState = true;
            colorAdj.contrast.value = 8f;
            colorAdj.saturation.overrideState = true;
            colorAdj.saturation.value = 12f;

            EditorUtility.SetDirty(profile);

            GameObject volGo = new GameObject("Global Volume");
            volGo.layer = 0;
            Volume vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 1f;
            vol.sharedProfile = profile;
        }

        // =====================================================================
        // LANDMARKS, BRIDGES, DOCKS, NPCS & BIOME VEGETATION
        // =====================================================================

        private static void BuildAllLandmarks(
            Transform parent,
            Terrain terrain,
            Dictionary<string, Material> mats,
            Dictionary<string, GameObject> worldPrefabs,
            DialogueUiController dialogueUi,
            int minimapLayer,
            EdoranWorldMapRegistry registry)
        {
            const string fmt = "Assets/FantasyMedievalTown_LITE/Prefabs";
            const string palmov = "Assets/Palmov Island/Low Poly Atmospheric Locations Pack/Prefabs";

            GameObject pfBlacksmith = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Environment/Building_Blacksmith.prefab");
            GameObject pfMerchant = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Environment/Building_MerchantStall.prefab");
            GameObject pfHouseLite = AssetDatabase.LoadAssetAtPath<GameObject>($"{fmt}/House_01_LITE.prefab");
            GameObject pfLanternLite = AssetDatabase.LoadAssetAtPath<GameObject>($"{fmt}/Lantern_01_LITE.prefab");
            GameObject pfBarrelLite = AssetDatabase.LoadAssetAtPath<GameObject>($"{fmt}/Barrel_01_LITE.prefab");
            GameObject pfWinterHouse1 = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Houses/Wooden winter houses/wooden winter house.prefab");
            GameObject pfWinterHouse2 = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Houses/Wooden winter houses/wooden winter house 2.prefab");
            GameObject pfWinterHouse3 = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Houses/Wooden winter houses/wooden winter house 3.prefab");
            GameObject pfWinterWell = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Environment/Winter environment/winter well.prefab");
            GameObject pfWinterStones = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Stones/stones group winter.prefab");
            GameObject pfFountain = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Environment/fountain.prefab");
            GameObject pfWoodenPier = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Environment/wooden pier.prefab");
            GameObject pfBoat = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Vehicles/boat.prefab");
            GameObject pfCart = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Vehicles/cart.prefab");
            GameObject pfHorse = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Animals/horse brown.prefab");
            GameObject pfTentRed = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Environment/Camping environment/camping tent red.prefab");
            GameObject pfTentBlue = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Environment/Camping environment/camping tent blue.prefab");
            GameObject pfTentYellow = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Environment/Camping environment/camping tent yellow.prefab");
            GameObject pfBonfire = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Environment/Camping environment/bonfire.prefab");
            GameObject pfTemple = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Houses/japanes temple.prefab");
            GameObject pfTorii = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Environment/torii gate.prefab");
            GameObject pfPyramid1 = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Environment/Pyramids/pyramid.prefab");
            GameObject pfPyramid2 = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Environment/Pyramids/pyramid 2.prefab");
            GameObject pfSphinx = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Environment/sphinx.prefab");
            GameObject pfSkullMountain = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Mountains/skull mountain.prefab");
            GameObject pfFire = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Environment/fire.prefab");
            GameObject pfShipwreck = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Vehicles/destroyed ship.prefab");
            GameObject pfPalmLarge = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Trees/Palm trees/palm tree large.prefab");
            GameObject pfRockGrayLarge = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Stones/Stones large gray blue/stone large gray blue.prefab");

            GameObject pfEnemy = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Enemy_Dummy.prefab");

            DialogueData dlgBlacksmith = AssetDatabase.LoadAssetAtPath<DialogueData>("Assets/_Project/Data/Dialogue_Blacksmith.asset");
            DialogueData dlgMerchant = AssetDatabase.LoadAssetAtPath<DialogueData>("Assets/_Project/Data/Dialogue_Merchant.asset");
            DialogueData dlgHermit = AssetDatabase.LoadAssetAtPath<DialogueData>("Assets/_Project/Data/Dialogue_Hermit.asset");
            DialogueData dlgRanger = AssetDatabase.LoadAssetAtPath<DialogueData>("Assets/_Project/Data/Dialogue_ForestRanger.asset");

            // --- 1. XHALLEAH (Starting Town at 250, y, 750) ---
            Transform xhalleah = CreateGroup(parent, "City_Xhalleah");
            PlaceStonePlaza(xhalleah, terrain, 250f, 750f, 19f, mats["StoneRoad"]);
            PlaceRealAssetOnTerrain(pfFountain, xhalleah, terrain, 250f, 750f, 0f, 1.15f);
            PlacePrefabOnTerrain(pfBlacksmith, xhalleah, terrain, 232.5f, 752f, 90f);
            PlacePrefabOnTerrain(pfMerchant, xhalleah, terrain, 267.5f, 752f, -90f);
            PlaceRealAssetOnTerrain(pfHouseLite, xhalleah, terrain, 235f, 767f, 145f, 1.35f);
            PlaceRealAssetOnTerrain(pfHouseLite, xhalleah, terrain, 265f, 767f, -145f, 1.35f);
            PlaceRealAssetOnTerrain(pfHouseLite, xhalleah, terrain, 231f, 735f, 55f, 1.25f);
            PlaceRealAssetOnTerrain(pfHouseLite, xhalleah, terrain, 269f, 735f, -55f, 1.25f);
            PlaceRealAssetOnTerrain(pfLanternLite, xhalleah, terrain, 243.5f, 742f, 45f, 1.2f);
            PlaceRealAssetOnTerrain(pfLanternLite, xhalleah, terrain, 256.5f, 742f, -45f, 1.2f);
            PlaceRealAssetOnTerrain(pfLanternLite, xhalleah, terrain, 243.5f, 758f, 135f, 1.2f);
            PlaceRealAssetOnTerrain(pfLanternLite, xhalleah, terrain, 256.5f, 758f, -135f, 1.2f);
            PlaceRealAssetOnTerrain(pfCart, xhalleah, terrain, 260f, 744f, 32f, 1.1f);
            PlaceRealAssetOnTerrain(pfHorse, xhalleah, terrain, 262.5f, 742f, -120f, 1.15f);
            PlaceRealAssetOnTerrain(pfBarrelLite, xhalleah, terrain, 240f, 748f, 0f, 1.2f);
            PlaceRealAssetOnTerrain(pfBarrelLite, xhalleah, terrain, 241f, 749f, 25f, 1.2f);
            PlaceRealAssetOnTerrain(pfTentBlue, xhalleah, terrain, 274f, 745f, -75f, 1.2f);
            PlaceRealAssetOnTerrain(pfBonfire, xhalleah, terrain, 271f, 743f, 0f, 1.1f);

            // Starting Town Animated 3D NPCs (RPG Tiny Hero Duo)
            CreateNpc(xhalleah, terrain, "Blacksmith_Xhalleah", "Thợ Rèn Xhalleah", 238.5f, 752f, 90f, isFemale: false, dlgBlacksmith, dialogueUi);
            CreateNpc(xhalleah, terrain, "Merchant_Xhalleah", "Thương Nhân Xhalleah", 261.5f, 752f, -90f, isFemale: true, dlgMerchant, dialogueUi);
            CreateNpc(xhalleah, terrain, "QuestGuide_Xhalleah", "Trưởng Làng Edoran", 250f, 757f, 180f, isFemale: false, dlgHermit, dialogueUi);
            PlaceFastTravelWaystone(xhalleah, terrain, 245f, 738f, "xhalleah", "Đá Dịch Chuyển — Xhalleah", "", mats);

            // --- 2. ELENDIR (Northern Snow Citadel at 240, y, 945) ---
            Transform elendir = CreateGroup(parent, "City_Elendir");
            PlacePrefabOnTerrain(worldPrefabs["SnowCitadel"], elendir, terrain, 240f, 945f, 180f);
            PlaceRealAssetOnTerrain(pfWinterHouse1, elendir, terrain, 224f, 938f, 65f, 1.2f);
            PlaceRealAssetOnTerrain(pfWinterHouse2, elendir, terrain, 256f, 938f, -65f, 1.2f);
            PlaceRealAssetOnTerrain(pfWinterHouse3, elendir, terrain, 226f, 954f, 125f, 1.2f);
            PlaceRealAssetOnTerrain(pfWinterWell, elendir, terrain, 240f, 926f, 0f, 1.3f);
            PlaceRealAssetOnTerrain(pfWinterStones, elendir, terrain, 252f, 928f, 30f, 1.4f);
            PlaceFastTravelWaystone(elendir, terrain, 240f, 932f, "elendir", "Đá Dịch Chuyển — Elendir", "", mats);

            // --- 3. GORGOL (Northeast Port City at 810, y, 855) ---
            Transform gorgol = CreateGroup(parent, "City_Gorgol");
            PlaceStonePlaza(gorgol, terrain, 810f, 855f, 14f, mats["StoneRoad"]);
            PlaceRealAssetOnTerrain(pfHouseLite, gorgol, terrain, 800f, 864f, 140f, 1.3f);
            PlaceRealAssetOnTerrain(pfHouseLite, gorgol, terrain, 821f, 863f, -140f, 1.3f);
            PlaceRealAssetOnTerrain(pfWinterHouse1, gorgol, terrain, 811f, 868f, 180f, 1.15f);
            PlaceRealAssetOnTerrain(pfBarrelLite, gorgol, terrain, 805f, 852f, 10f, 1.2f);
            PlaceRealAssetOnTerrain(pfWoodenPier, gorgol, terrain, 802f, 838f, 200f, 1.6f);
            PlaceBoatInWater(pfBoat, gorgol, 796f, 829f, 115f, 1.4f);
            PlaceFastTravelWaystone(gorgol, terrain, 810f, 847f, "gorgol", "Cảng Gorgol (Dịch chuyển nhanh)", "", mats);

            // --- 4. SEAT OF AGHOL (NE Pine Stronghold at 800, y, 710) ---
            Transform aghol = CreateGroup(parent, "Fort_SeatOfAghol");
            PlacePrefabOnTerrain(worldPrefabs["IslandFortress"], aghol, terrain, 800f, 710f, -90f, 0.85f);
            PlaceRealAssetOnTerrain(pfTentRed, aghol, terrain, 785f, 703f, 45f, 1.25f);
            PlaceRealAssetOnTerrain(pfBonfire, aghol, terrain, 788f, 706f, 0f, 1.2f);
            PlaceFastTravelWaystone(aghol, terrain, 790f, 710f, "seat_of_aghol", "Đá Dịch Chuyển — Seat of Aghol", "", mats);

            // --- 5. XYLIDUR (Western Port at 85, y, 650) ---
            Transform xylidur = CreateGroup(parent, "City_Xylidur");
            PlaceStonePlaza(xylidur, terrain, 85f, 650f, 14f, mats["StoneRoad"]);
            PlaceRealAssetOnTerrain(pfHouseLite, xylidur, terrain, 93f, 659f, -120f, 1.3f);
            PlaceRealAssetOnTerrain(pfHouseLite, xylidur, terrain, 94f, 641f, -60f, 1.3f);
            PlacePrefabOnTerrain(pfMerchant, xylidur, terrain, 91f, 650f, -90f);
            PlaceRealAssetOnTerrain(pfWoodenPier, xylidur, terrain, 68f, 650f, -90f, 1.7f);
            PlaceBoatInWater(pfBoat, xylidur, 58f, 648f, 15f, 1.5f);
            PlaceFastTravelWaystone(xylidur, terrain, 82f, 650f, "xylidur", "Cảng Xylidur (Dịch chuyển nhanh)", "", mats);

            // --- 6. FORT THANA (Central-West Fort at 240, y, 580) ---
            Transform thana = CreateGroup(parent, "Fort_Thana");
            PlacePrefabOnTerrain(worldPrefabs["IslandFortress"], thana, terrain, 240f, 580f, 180f, 0.9f);
            PlaceRealAssetOnTerrain(pfLanternLite, thana, terrain, 236f, 567f, 0f, 1.2f);
            PlaceRealAssetOnTerrain(pfLanternLite, thana, terrain, 244f, 567f, 0f, 1.2f);
            PlaceFastTravelWaystone(thana, terrain, 240f, 568f, "fort_thana", "Đá Dịch Chuyển — Fort Thana", "", mats);

            // --- 7. RUINS OF KYEBORISM (Swamp Ancient Sanctuary at 400, y, 590) ---
            Transform ruins = CreateGroup(parent, "Landmark_RuinsOfKyeborism");
            PlaceRealAssetOnTerrain(pfTemple, ruins, terrain, 400f, 593f, 20f, 1.0f);
            PlaceRealAssetOnTerrain(pfTorii, ruins, terrain, 396f, 582f, 20f, 1.1f);
            PlaceRealAssetOnTerrain(pfRockGrayLarge, ruins, terrain, 412f, 588f, 45f, 1.3f);
            PlaceFastTravelWaystone(ruins, terrain, 390f, 590f, "ruins_kyeborism", "Đá Cổ — Ruins of Kyeborism", "", mats);
            SpawnEnemy(pfEnemy, ruins, terrain, "Enemy_Kyeborism_1", 408f, 581f);
            SpawnEnemy(pfEnemy, ruins, terrain, "Enemy_Kyeborism_2", 392f, 603f);

            // --- 8. BELEGOR (Island Fortress in Villion Bay at 320, y, 480) ---
            Transform belegor = CreateGroup(parent, "Fortress_Belegor");
            PlacePrefabOnTerrain(worldPrefabs["IslandFortress"], belegor, terrain, 320f, 480f, 35f, 1.15f);
            PlaceRealAssetOnTerrain(pfWoodenPier, belegor, terrain, 333f, 466f, 135f, 1.5f);
            PlaceBoatInWater(pfBoat, belegor, 340f, 460f, 45f, 1.4f);
            PlaceFastTravelWaystone(belegor, terrain, 328f, 474f, "belegor", "Pháo Đài Đảo Belegor (Dịch chuyển nhanh)", "", mats);
            SpawnEnemy(pfEnemy, belegor, terrain, "Enemy_BelegorGuard", 312f, 486f);

            // --- 9. ZOLDRAH (SW Forest City at 230, y, 310) ---
            Transform zoldrah = CreateGroup(parent, "City_Zoldrah");
            PlaceStonePlaza(zoldrah, terrain, 230f, 310f, 16f, mats["StoneRoad"]);
            PlaceRealAssetOnTerrain(pfFountain, zoldrah, terrain, 230f, 310f, 0f, 1.1f);
            PlaceRealAssetOnTerrain(pfHouseLite, zoldrah, terrain, 217f, 319f, 125f, 1.3f);
            PlaceRealAssetOnTerrain(pfHouseLite, zoldrah, terrain, 243f, 319f, -125f, 1.3f);
            PlaceRealAssetOnTerrain(pfHouseLite, zoldrah, terrain, 218f, 300f, 55f, 1.25f);
            PlacePrefabOnTerrain(pfBlacksmith, zoldrah, terrain, 244f, 301f, -65f);
            PlaceRealAssetOnTerrain(pfTentYellow, zoldrah, terrain, 224f, 296f, 25f, 1.2f);
            PlaceRealAssetOnTerrain(pfBonfire, zoldrah, terrain, 227f, 299f, 0f, 1.1f);
            PlaceFastTravelWaystone(zoldrah, terrain, 230f, 298f, "zoldrah", "Đá Dịch Chuyển — Zoldrah", "", mats);

            // --- 10. OELDRAH (Volcanic Skull & Lava Fortress at 318, y, 120) ---
            Transform oeldrah = CreateGroup(parent, "Fortress_Oeldrah");
            PlaceRealAssetOnTerrain(pfSkullMountain, oeldrah, terrain, 316f, 99f, 15f, 1.45f, 0.8f);
            PlacePrefabOnTerrain(worldPrefabs["VolcanicKeep"], oeldrah, terrain, 318f, 120f, 10f);
            PlaceRealAssetOnTerrain(pfFire, oeldrah, terrain, 311f, 129f, 0f, 1.8f);
            PlaceRealAssetOnTerrain(pfFire, oeldrah, terrain, 325f, 129f, 0f, 1.8f);
            PlaceFastTravelWaystone(oeldrah, terrain, 312f, 134f, "oeldrah", "Pháo Đài Núi Lửa Oeldrah", "", mats);
            SpawnEnemy(pfEnemy, oeldrah, terrain, "Enemy_Oeldrah_1", 328f, 130f);
            SpawnEnemy(pfEnemy, oeldrah, terrain, "Enemy_Oeldrah_2", 306f, 126f);

            // --- 11. BELAGUR (SE Coastal Capital at 600, y, 380) ---
            Transform belagur = CreateGroup(parent, "City_Belagur");
            PlaceStonePlaza(belagur, terrain, 600f, 380f, 17f, mats["StoneRoad"]);
            PlaceRealAssetOnTerrain(pfFountain, belagur, terrain, 600f, 380f, 0f, 1.15f);
            PlacePrefabOnTerrain(pfMerchant, belagur, terrain, 614f, 384f, -110f);
            PlaceRealAssetOnTerrain(pfHouseLite, belagur, terrain, 587f, 389f, 120f, 1.3f);
            PlaceRealAssetOnTerrain(pfHouseLite, belagur, terrain, 602f, 395f, 180f, 1.35f);
            PlaceRealAssetOnTerrain(pfHouseLite, belagur, terrain, 615f, 369f, -55f, 1.25f);
            PlaceRealAssetOnTerrain(pfLanternLite, belagur, terrain, 594f, 374f, 0f, 1.2f);
            PlaceRealAssetOnTerrain(pfLanternLite, belagur, terrain, 606f, 374f, 0f, 1.2f);
            PlaceRealAssetOnTerrain(pfCart, belagur, terrain, 591f, 372f, -35f, 1.1f);
            PlaceRealAssetOnTerrain(pfWoodenPier, belagur, terrain, 584f, 364f, 215f, 1.6f);
            PlaceBoatInWater(pfBoat, belagur, 577f, 358f, 135f, 1.45f);
            CreateNpc(belagur, terrain, "Ranger_Belagur", "Kiểm Lâm Belagur", 594f, 382f, 90f, isFemale: true, dlgRanger, dialogueUi);
            PlaceFastTravelWaystone(belagur, terrain, 596f, 370f, "belagur", "Cảng Belagur (Dịch chuyển nhanh)", "", mats);

            // --- 12. CELEGON (Eastern Island Outpost at 935, y, 535) ---
            Transform celegon = CreateGroup(parent, "Island_Celegon");
            PlacePrefabOnTerrain(worldPrefabs["IslandFortress"], celegon, terrain, 935f, 535f, -90f, 0.8f);
            PlaceRealAssetOnTerrain(pfTorii, celegon, terrain, 924f, 535f, -90f, 1.0f);
            PlaceRealAssetOnTerrain(pfWoodenPier, celegon, terrain, 916f, 535f, -90f, 1.5f);
            PlaceBoatInWater(pfBoat, celegon, 907f, 533f, 0f, 1.4f);
            PlaceFastTravelWaystone(celegon, terrain, 926f, 535f, "celegon", "Bến Đảo Celegon (Dịch chuyển nhanh)", "", mats);

            // --- 13. THE BARRENS (SE Arid Desert Pyramids & Sphinx at 790, y, 210) ---
            Transform barrens = CreateGroup(parent, "Outpost_TheBarrens");
            PlaceRealAssetOnTerrain(pfPyramid1, barrens, terrain, 804f, 224f, 20f, 1.4f, 0.4f);
            PlaceRealAssetOnTerrain(pfPyramid2, barrens, terrain, 774f, 198f, -15f, 1.25f, 0.4f);
            PlaceRealAssetOnTerrain(pfSphinx, barrens, terrain, 792f, 206f, -35f, 1.25f, 0.25f);
            PlaceRealAssetOnTerrain(pfPalmLarge, barrens, terrain, 780f, 219f, 40f, 1.35f);
            PlaceRealAssetOnTerrain(pfPalmLarge, barrens, terrain, 786f, 223f, -20f, 1.2f);
            PlaceFastTravelWaystone(barrens, terrain, 782f, 214f, "the_barrens", "Ốc Đảo The Barrens (Dịch chuyển nhanh)", "", mats);
            SpawnEnemy(pfEnemy, barrens, terrain, "Enemy_Barrens_1", 802f, 210f);
            SpawnEnemy(pfEnemy, barrens, terrain, "Enemy_Barrens_2", 790f, 195f);

            // --- 14. O'HIMA & STORM ISLES (Whirlpool + Shipwrecks) ---
            Transform ohima = CreateGroup(parent, "Wonder_OHimaWhirlpool");
            GameObject vortex = (GameObject)PrefabUtility.InstantiatePrefab(worldPrefabs["WhirlpoolVortex"], ohima);
            vortex.transform.position = new Vector3(610f, WaterLevel + 0.35f, 255f);
            PlaceRealAssetOnTerrain(pfShipwreck, ohima, terrain, 520f, 240f, 42f, 1.15f, 0.6f);
            PlaceRealAssetOnTerrain(pfShipwreck, ohima, terrain, 642f, 148f, -128f, 1.0f, 0.6f);

            // --- 15. Minimap-only Landmark Markers (Layer = Minimap) ---
            Transform iconsGroup = CreateGroup(parent, "MinimapLandmarkIcons");
            IReadOnlyList<WorldLocationInfo> locs = registry.Locations;
            for (int i = 0; i < locs.Count; i++)
            {
                WorldLocationInfo loc = locs[i];
                if (!loc.isFastTravelPoint && loc.id != "ohima")
                {
                    continue;
                }

                GameObject icon = (GameObject)PrefabUtility.InstantiatePrefab(worldPrefabs["MinimapIcon"], iconsGroup);
                icon.name = $"MapIcon_{loc.id}";
                icon.layer = minimapLayer;
                float y = SampleTerrain(terrain, loc.worldPosition.x, loc.worldPosition.z);
                icon.transform.position = new Vector3(loc.worldPosition.x, Mathf.Max(y, WaterLevel) + 22f, loc.worldPosition.z);
                icon.transform.localScale = loc.id == "ohima" ? new Vector3(14f, 1f, 14f) : new Vector3(9f, 1f, 9f);
                MeshRenderer mr = icon.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    mr.sharedMaterial = loc.id == "ohima"
                        ? mats["WhirlpoolGlow"]
                        : (loc.id == "oeldrah" ? mats["LavaGlow"] : mats["MinimapGold"]);
                }
            }
        }

        private static void BuildBridgesAndDocks(Transform parent, Terrain terrain, Dictionary<string, GameObject> worldPrefabs)
        {
            const string palmov = "Assets/Palmov Island/Low Poly Atmospheric Locations Pack/Prefabs";
            GameObject pfWoodenPier = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Environment/wooden pier.prefab");

            // Bridge 1: Northwood Channel grand stone bridge connecting North mainland to SE continent
            GameObject northwoodBridge = (GameObject)PrefabUtility.InstantiatePrefab(worldPrefabs["StoneBridge"], parent);
            northwoodBridge.name = "Bridge_NorthwoodChannel";
            northwoodBridge.transform.position = new Vector3(585f, WaterLevel + 5.2f, 578f);
            northwoodBridge.transform.rotation = Quaternion.Euler(0f, -8f, 0f);
            northwoodBridge.transform.localScale = new Vector3(1.1f, 1f, 2.2f);

            // Bridge 2: Villion Bay Causeway linking Western Shore -> Island Fortress Belegor
            GameObject belegorBridge = (GameObject)PrefabUtility.InstantiatePrefab(worldPrefabs["StoneBridge"], parent);
            belegorBridge.name = "Bridge_VillionToBelegor";
            belegorBridge.transform.position = new Vector3(268f, WaterLevel + 4.4f, 508f);
            belegorBridge.transform.rotation = Quaternion.Euler(0f, 122f, 0f);
            belegorBridge.transform.localScale = new Vector3(0.95f, 1f, 1.85f);

            // Ferry Dock Pair across Southern Tidal Flow (Zoldrah East Shore <-> Belagur West Shore)
            GameObject dockPrefab = pfWoodenPier != null ? pfWoodenPier : worldPrefabs["PortPier"];
            PlaceFerryPier(dockPrefab, parent, terrain, 345f, 318f, 82f, "zoldrah", "Bến Phà Zoldrah → Sang Belagur", "belagur");
            PlaceFerryPier(dockPrefab, parent, terrain, 542f, 392f, -95f, "belagur", "Bến Phà Belagur → Sang Zoldrah", "zoldrah");
        }

        private static void PlaceFerryPier(
            GameObject pierPrefab,
            Transform parent,
            Terrain terrain,
            float x,
            float z,
            float yaw,
            string localLocId,
            string label,
            string destinationId)
        {
            GameObject pier = PlaceRealAssetOnTerrain(pierPrefab, parent, terrain, x, z, yaw, 1.6f, 0.35f);
            if (pier == null) return;
            pier.name = $"FerryDock_{localLocId}_to_{destinationId}";

            FastTravelPointInteractable ft = pier.GetComponent<FastTravelPointInteractable>();
            if (ft == null) ft = pier.AddComponent<FastTravelPointInteractable>();
            ft.Configure(localLocId, label, destinationId);
        }

        private static void PopulateBiomeVegetation(Transform parent, Terrain terrain, Dictionary<string, GameObject> worldPrefabs)
        {
            const string palmov = "Assets/Palmov Island/Low Poly Atmospheric Locations Pack/Prefabs";

            GameObject[] winterFirs =
            {
                AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Trees/Fir trees winter/fir tree winter large.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Trees/Fir trees winter/fir tree winter medium.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Trees/Fir trees winter/fir tree winter small.prefab"),
            };
            GameObject[] autumnTrees =
            {
                AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Trees/Autumn trees/autumn tree.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Trees/Autumn trees/autumn tree 2.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Trees/Autumn trees/autumn tree 3.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Trees/Autumn fir trees/autumn pine tree medium.prefab"),
            };
            GameObject[] temperateTrees =
            {
                AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Trees/Fir trees/fir tree large.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Trees/Fir trees/fir tree medium.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Trees/Fir trees/pine tree large.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Trees/tree.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Trees/tree 2.prefab"),
            };
            GameObject[] cacti =
            {
                AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Plants/Cacti/cactus.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Plants/Cacti/cactus 2.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Plants/Cacti/cactus 3.prefab"),
            };
            GameObject pfDryTree = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Trees/Dry trees/dry tree.prefab");
            GameObject pfDryTree2 = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Trees/Dry trees/dry tree 2.prefab");
            GameObject pfDesertStone = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Stones/Desert stones/desert stone small.prefab");
            GameObject pfLargeStone = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Stones/Stones large/stone large.prefab");
            GameObject pfDarkStone = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Stones/Stones large gray blue/stone large gray blue.prefab");
            GameObject pfWinterStones = AssetDatabase.LoadAssetAtPath<GameObject>($"{palmov}/Stones/stones group winter.prefab");

            System.Random rng = new System.Random(20261213);
            int placed = 0;
            int attempts = 0;
            const int targetProps = 275;

            while (placed < targetProps && attempts < 2800)
            {
                attempts++;
                float wx = (float)(rng.NextDouble() * (WorldSize - 80.0) + 40.0);
                float wz = (float)(rng.NextDouble() * (WorldSize - 80.0) + 40.0);
                float u = wx / WorldSize;
                float v = wz / WorldSize;

                float h = SampleTerrain(terrain, wx, wz);
                if (h < WaterLevel + 2.4f || h > 95f)
                {
                    continue;
                }

                float slope = terrain.terrainData.GetSteepness(u, v);
                if (slope > 27f)
                {
                    continue;
                }

                if (IsInsideAnyCityPad(wx, wz, 30f))
                {
                    continue;
                }

                GameObject chosen;
                float scale;
                if (EllipseMask(u, v, 0.80f, 0.22f, 0.13f, 0.11f) > 0.25f)
                {
                    // The Barrens: cacti, dry trees & desert boulders
                    double roll = rng.NextDouble();
                    chosen = roll < 0.52 ? cacti[rng.Next(cacti.Length)] : (roll < 0.72 ? pfDryTree : pfDesertStone);
                    scale = roll < 0.52 ? 1.15f + (float)rng.NextDouble() * 0.7f : 1.3f + (float)rng.NextDouble() * 1.1f;
                }
                else if (EllipseMask(u, v, 0.315f, 0.12f, 0.095f, 0.085f) > 0.25f)
                {
                    // Oeldrah volcanic boulders & charred trees
                    chosen = rng.NextDouble() < 0.65 ? pfDarkStone : pfDryTree2;
                    scale = 1.1f + (float)rng.NextDouble() * 0.9f;
                }
                else if (v > 0.76f || EllipseMask(u, v, 0.79f, 0.72f, 0.11f, 0.09f) > 0.25f)
                {
                    // Northern snowbelt & Seat of Aghol winter pines
                    chosen = rng.NextDouble() < 0.86 ? winterFirs[rng.Next(winterFirs.Length)] : pfWinterStones;
                    scale = 1.0f + (float)rng.NextDouble() * 0.75f;
                }
                else if (EllipseMask(u, v, 0.64f, 0.44f, 0.09f, 0.07f) > 0.20f)
                {
                    // Golden Grove autumn foliage
                    chosen = autumnTrees[rng.Next(autumnTrees.Length)];
                    scale = 1.05f + (float)rng.NextDouble() * 0.65f;
                }
                else
                {
                    // Temperate green woods (Xhalleah, Zoldrah, Ferion Woods, Storm Isles)
                    chosen = rng.NextDouble() < 0.86 ? temperateTrees[rng.Next(temperateTrees.Length)] : pfLargeStone;
                    scale = 1.0f + (float)rng.NextDouble() * 0.7f;
                }

                if (chosen == null)
                {
                    continue;
                }

                PlaceRealAssetOnTerrain(chosen, parent, terrain, wx, wz, (float)(rng.NextDouble() * 360.0), scale, 0.12f);
                placed++;
            }
        }

        // =====================================================================
        // PLAYER, CAMERAS, GAMEPLAY & UI WIRING
        // =====================================================================

        private static GameObject SpawnPlayer(Vector3 position, GameObject mountPrefab)
        {
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Player.prefab");
            GameObject player = playerPrefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab)
                : new GameObject("Player");
            player.name = "Player";
            player.transform.position = position;
            player.transform.rotation = Quaternion.identity;

            FlyingMountController mountCtrl = player.GetComponent<FlyingMountController>();
            if (mountCtrl == null)
            {
                mountCtrl = player.AddComponent<FlyingMountController>();
            }
            SerializedObject mountSo = new SerializedObject(mountCtrl);
            SetObjProp(mountSo, "mountPrefab", mountPrefab);
            mountSo.ApplyModifiedPropertiesWithoutUndo();

            return player;
        }

        private static GameObject CreateMainCamera(GameObject player, int minimapLayer)
        {
            GameObject camObj = new GameObject("Main Camera");
            camObj.tag = "MainCamera";
            Camera cam = camObj.AddComponent<Camera>();
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 1200f;
            cam.cullingMask = ~(1 << minimapLayer);
            camObj.AddComponent<AudioListener>();

            UniversalAdditionalCameraData urpData = camObj.GetComponent<UniversalAdditionalCameraData>();
            if (urpData == null)
            {
                urpData = camObj.AddComponent<UniversalAdditionalCameraData>();
            }
            urpData.renderPostProcessing = true;
            urpData.volumeLayerMask = ~0;

            camObj.AddComponent<CameraShake>();
            ThirdPersonCameraController orbit = camObj.AddComponent<ThirdPersonCameraController>();

            Transform pivot = player.transform.Find("CameraPivot");
            if (pivot == null) pivot = player.transform;

            SerializedObject so = new SerializedObject(orbit);
            SetObjProp(so, "target", pivot);
            SetObjProp(so, "inputReader", player.GetComponent<PlayerInputReader>());
            so.ApplyModifiedPropertiesWithoutUndo();

            camObj.transform.position = player.transform.position + new Vector3(0f, 3.8f, -6.2f);
            camObj.transform.LookAt(player.transform.position + Vector3.up * 1.4f);
            return camObj;
        }

        private static MinimapCameraController CreateMinimapCamera(Transform player, RenderTexture rt, int minimapLayer)
        {
            GameObject camGo = new GameObject("MinimapCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 72f;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 420f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.07f, 0.16f, 0.25f, 1f);
            cam.targetTexture = rt;
            cam.depth = -10f;
            cam.cullingMask = (1 << 0) | (1 << 4) | (1 << minimapLayer);

            Type urpCamType = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            if (urpCamType != null && camGo.GetComponent(urpCamType) == null)
            {
                camGo.AddComponent(urpCamType);
            }

            MinimapCameraController ctrl = camGo.AddComponent<MinimapCameraController>();
            SerializedObject so = new SerializedObject(ctrl);
            SetObjProp(so, "target", player);
            so.ApplyModifiedPropertiesWithoutUndo();

            camGo.transform.position = new Vector3(player.position.x, 220f, player.position.z);
            camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            return ctrl;
        }

        private static T CreateSingleton<T>(string name) where T : Component
        {
            GameObject go = new GameObject(name);
            return go.AddComponent<T>();
        }

        private static QuestTrackerManager CreateQuestSystem(WorldStateManager worldState)
        {
            GameObject go = new GameObject("QuestSystem");
            QuestTrackerManager qt = go.AddComponent<QuestTrackerManager>();
            SerializedObject so = new SerializedObject(qt);
            SetObjProp(so, "worldState", worldState);
            so.ApplyModifiedPropertiesWithoutUndo();
            return qt;
        }

        private static void CreateFeedbackSystem()
        {
            GameObject go = new GameObject("FeedbackSystems");
            go.AddComponent<AudioSource>();
            go.AddComponent<AudioFeedbackManager>();
        }

        private static T CreateUiDoc<T>(string name, PanelSettings panelSettings, string uxmlPath, float sortOrder) where T : Component
        {
            GameObject go = new GameObject(name);
            UIDocument doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;
            doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(uxmlPath);
            doc.sortingOrder = sortOrder;
            return go.AddComponent<T>();
        }

        private static void WireAllUiControllers(
            GameObject player,
            ThirdPersonCameraController camCtrl,
            WorldStateManager worldState,
            QuestTrackerManager questTracker,
            EdoranWorldMapRegistry registry,
            MinimapCameraController minimapCam,
            RenderTexture minimapRt,
            Texture2D fallbackOverview,
            HudController hud,
            SkillCreatorController skillUi,
            DialogueUiController dialogueUi,
            MinimapController minimapUi,
            WorldMapController worldMapUi,
            PauseMenuController pauseUi,
            GameOverController gameOverUi)
        {
            ThirdPersonPlayerController pCtrl = player.GetComponent<ThirdPersonPlayerController>();
            PlayerStats stats = player.GetComponent<PlayerStats>();
            MovementComboDetector combo = player.GetComponent<MovementComboDetector>();
            PlayerMeleeAttack melee = player.GetComponent<PlayerMeleeAttack>();
            PlayerInteractor interactor = player.GetComponent<PlayerInteractor>();

            // HUD
            SerializedObject hudSo = new SerializedObject(hud);
            SetObjProp(hudSo, "playerStats", stats);
            SetObjProp(hudSo, "comboDetector", combo);
            SetObjProp(hudSo, "playerInteractor", interactor);
            SetObjProp(hudSo, "questTracker", questTracker);
            hudSo.ApplyModifiedPropertiesWithoutUndo();

            // SkillCreator
            SerializedObject skSo = new SerializedObject(skillUi);
            SetObjProp(skSo, "comboDetector", combo);
            SetObjProp(skSo, "playerController", pCtrl);
            SetObjProp(skSo, "cameraController", camCtrl);
            SetObjProp(skSo, "meleeAttack", melee);
            SetObjProp(skSo, "playerInteractor", interactor);
            SetObjProp(skSo, "playerStats", stats);
            SetObjProp(skSo, "pauseMenu", pauseUi);
            SetObjProp(skSo, "dialogueUi", dialogueUi);
            SetObjProp(skSo, "gameOver", gameOverUi);
            skSo.ApplyModifiedPropertiesWithoutUndo();

            // DialogueUI
            SerializedObject dlgSo = new SerializedObject(dialogueUi);
            SetObjProp(dlgSo, "worldState", worldState);
            SetObjProp(dlgSo, "playerController", pCtrl);
            SetObjProp(dlgSo, "cameraController", camCtrl);
            SetObjProp(dlgSo, "comboDetector", combo);
            SetObjProp(dlgSo, "meleeAttack", melee);
            SetObjProp(dlgSo, "playerInteractor", interactor);
            SetObjProp(dlgSo, "playerStats", stats);
            SetObjProp(dlgSo, "skillCreator", skillUi);
            SetObjProp(dlgSo, "pauseMenu", pauseUi);
            SetObjProp(dlgSo, "gameOver", gameOverUi);
            dlgSo.ApplyModifiedPropertiesWithoutUndo();

            // MinimapUI
            SerializedObject mmSo = new SerializedObject(minimapUi);
            SetObjProp(mmSo, "minimapCamera", minimapCam);
            SetObjProp(mmSo, "minimapRenderTexture", minimapRt);
            SetObjProp(mmSo, "playerTransform", player.transform);
            SetObjProp(mmSo, "worldRegistry", registry);
            SetObjProp(mmSo, "worldMapController", worldMapUi);
            SetObjProp(mmSo, "hudController", hud);
            mmSo.ApplyModifiedPropertiesWithoutUndo();

            // WorldMapUI (prioritizes MapOfEdoran.jpg, fallback to overhead terrain render)
            Texture2D mapOfEdoran = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/MapOfEdoran.jpg");
            SerializedObject wmSo = new SerializedObject(worldMapUi);
            SetObjProp(wmSo, "worldMapTexture", mapOfEdoran);
            SetObjProp(wmSo, "fallbackOverviewTexture", fallbackOverview);
            SetObjProp(wmSo, "worldRegistry", registry);
            SetObjProp(wmSo, "playerTransform", player.transform);
            SetObjProp(wmSo, "playerController", pCtrl);
            SetObjProp(wmSo, "cameraController", camCtrl);
            SetObjProp(wmSo, "comboDetector", combo);
            SetObjProp(wmSo, "meleeAttack", melee);
            SetObjProp(wmSo, "playerInteractor", interactor);
            SetObjProp(wmSo, "playerStats", stats);
            SetObjProp(wmSo, "skillCreator", skillUi);
            SetObjProp(wmSo, "dialogueUi", dialogueUi);
            SetObjProp(wmSo, "pauseMenu", pauseUi);
            SetObjProp(wmSo, "gameOver", gameOverUi);
            wmSo.ApplyModifiedPropertiesWithoutUndo();

            // PauseMenuUI
            SerializedObject pmSo = new SerializedObject(pauseUi);
            SetStrProp(pmSo, "mainMenuSceneName", "MainMenu");
            SetObjProp(pmSo, "playerController", pCtrl);
            SetObjProp(pmSo, "cameraController", camCtrl);
            SetObjProp(pmSo, "comboDetector", combo);
            SetObjProp(pmSo, "meleeAttack", melee);
            SetObjProp(pmSo, "playerInteractor", interactor);
            SetObjProp(pmSo, "playerStats", stats);
            SetObjProp(pmSo, "skillCreator", skillUi);
            SetObjProp(pmSo, "dialogueUi", dialogueUi);
            SetObjProp(pmSo, "worldMap", worldMapUi);
            SetObjProp(pmSo, "gameOver", gameOverUi);
            pmSo.ApplyModifiedPropertiesWithoutUndo();

            // GameOverUI
            SerializedObject goSo = new SerializedObject(gameOverUi);
            SetStrProp(goSo, "mainMenuSceneName", "MainMenu");
            SetObjProp(goSo, "playerStats", stats);
            SetObjProp(goSo, "playerController", pCtrl);
            SetObjProp(goSo, "cameraController", camCtrl);
            SetObjProp(goSo, "comboDetector", combo);
            SetObjProp(goSo, "meleeAttack", melee);
            SetObjProp(goSo, "playerInteractor", interactor);
            SetObjProp(goSo, "skillCreator", skillUi);
            SetObjProp(goSo, "dialogueUi", dialogueUi);
            SetObjProp(goSo, "pauseMenu", pauseUi);
            goSo.ApplyModifiedPropertiesWithoutUndo();
        }

        // =====================================================================
        // URP MATERIALS, TERRAIN LAYERS & MODULAR WORLD PREFABS
        // =====================================================================

        private static Dictionary<string, Material> CreateOrLoadWorldMaterials()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Shader urpTerrain = Shader.Find("Universal Render Pipeline/Terrain/Lit");

            Dictionary<string, Material> mats = new Dictionary<string, Material>
            {
                ["TerrainLit"] = CreateMat($"{WorldMatDir}/Mat_EdoranTerrain.mat", urpTerrain, Color.white, 0.08f, 0f, false, Color.black),
                ["SeaWater"] = CreateTransparentWaterMat($"{WorldMatDir}/Mat_EdoranSea.mat", urpLit),
                ["StoneRoad"] = CreateMat($"{WorldMatDir}/Mat_WorldStoneRoad.mat", urpLit, new Color(0.68f, 0.65f, 0.58f), 0.18f, 0f, false, Color.black),
                ["SnowStone"] = CreateMat($"{WorldMatDir}/Mat_SnowStone.mat", urpLit, new Color(0.84f, 0.89f, 0.94f), 0.25f, 0f, false, Color.black),
                ["FortStone"] = CreateMat($"{WorldMatDir}/Mat_FortStone.mat", urpLit, new Color(0.46f, 0.48f, 0.50f), 0.20f, 0f, false, Color.black),
                ["Obsidian"] = CreateMat($"{WorldMatDir}/Mat_Obsidian.mat", urpLit, new Color(0.14f, 0.12f, 0.14f), 0.45f, 0.15f, false, Color.black),
                ["LavaGlow"] = CreateMat($"{WorldMatDir}/Mat_LavaGlow.mat", urpLit, new Color(1.0f, 0.30f, 0.06f), 0.35f, 0f, true, new Color(2.6f, 0.65f, 0.08f)),
                ["RuinsMoss"] = CreateMat($"{WorldMatDir}/Mat_RuinsMoss.mat", urpLit, new Color(0.42f, 0.49f, 0.41f), 0.15f, 0f, false, Color.black),
                ["WoodBridge"] = CreateMat($"{WorldMatDir}/Mat_WoodBridge.mat", urpLit, new Color(0.44f, 0.30f, 0.18f), 0.18f, 0f, false, Color.black),
                ["SnowPine"] = CreateMat($"{WorldMatDir}/Mat_SnowPine.mat", urpLit, new Color(0.24f, 0.44f, 0.38f), 0.12f, 0f, false, Color.black),
                ["SnowCap"] = CreateMat($"{WorldMatDir}/Mat_SnowCap.mat", urpLit, new Color(0.93f, 0.96f, 1.0f), 0.30f, 0f, false, Color.black),
                ["GoldenLeaves"] = CreateMat($"{WorldMatDir}/Mat_GoldenLeaves.mat", urpLit, new Color(0.88f, 0.62f, 0.14f), 0.15f, 0f, false, Color.black),
                ["Cactus"] = CreateMat($"{WorldMatDir}/Mat_Cactus.mat", urpLit, new Color(0.26f, 0.52f, 0.24f), 0.15f, 0f, false, Color.black),
                ["WhirlpoolGlow"] = CreateMat($"{WorldMatDir}/Mat_WhirlpoolGlow.mat", urpLit, new Color(0.32f, 0.90f, 1.0f), 0.7f, 0f, true, new Color(0.55f, 1.85f, 2.2f)),
                ["WaystoneGlow"] = CreateMat($"{WorldMatDir}/Mat_WaystoneGlow.mat", urpLit, new Color(0.45f, 0.85f, 1.0f), 0.6f, 0f, true, new Color(0.4f, 1.2f, 1.8f)),
                ["MinimapGold"] = CreateMat($"{WorldMatDir}/Mat_MinimapGold.mat", urpLit, new Color(1.0f, 0.82f, 0.26f), 0.2f, 0f, true, new Color(1.1f, 0.85f, 0.2f)),
                ["MountArmor"] = CreateMat($"{WorldMatDir}/Mat_MountArmor.mat", urpLit, new Color(0.95f, 0.86f, 0.56f), 0.55f, 0.45f, false, Color.black),
                ["MountEnergy"] = CreateMat($"{WorldMatDir}/Mat_MountEnergy.mat", urpLit, new Color(0.28f, 0.88f, 1.0f), 0.72f, 0.1f, true, new Color(0.45f, 1.55f, 1.9f)),
                ["MountWing"] = CreateMat($"{WorldMatDir}/Mat_MountWing.mat", urpLit, new Color(0.18f, 0.58f, 0.92f), 0.45f, 0.15f, true, new Color(0.16f, 0.58f, 1.05f)),
                ["TrailParticle"] = CreateMat($"{WorldMatDir}/Mat_MountTrailParticle.mat", Shader.Find("Universal Render Pipeline/Particles/Unlit"), new Color(0.45f, 0.95f, 1.0f, 0.85f), 0.1f, 0f, false, Color.black),
            };

            return mats;
        }

        private static TerrainLayer[] CreateOrLoadTerrainLayers()
        {
            (string name, Color baseCol, Color accentCol, float tile)[] defs =
            {
                ("TL_Grass",        new Color(0.32f, 0.54f, 0.22f), new Color(0.40f, 0.62f, 0.26f), 18f),
                ("TL_ForestFloor",  new Color(0.20f, 0.36f, 0.16f), new Color(0.27f, 0.30f, 0.15f), 16f),
                ("TL_Snow",         new Color(0.88f, 0.92f, 0.97f), new Color(0.76f, 0.84f, 0.93f), 22f),
                ("TL_MountainRock", new Color(0.40f, 0.41f, 0.44f), new Color(0.29f, 0.30f, 0.33f), 20f),
                ("TL_Swamp",        new Color(0.25f, 0.34f, 0.26f), new Color(0.18f, 0.27f, 0.24f), 18f),
                ("TL_DesertSand",   new Color(0.80f, 0.66f, 0.39f), new Color(0.71f, 0.55f, 0.30f), 22f),
                ("TL_VolcanicAsh",  new Color(0.17f, 0.14f, 0.15f), new Color(0.36f, 0.14f, 0.10f), 18f),
                ("TL_CoastalSand",  new Color(0.79f, 0.72f, 0.54f), new Color(0.68f, 0.61f, 0.45f), 18f),
            };

            TerrainLayer[] layers = new TerrainLayer[defs.Length];
            for (int i = 0; i < defs.Length; i++)
            {
                string texPath = $"{TerrainDir}/{defs[i].name}_Albedo.png";
                Texture2D tex = CreateOrLoadProceduralTileTexture(texPath, defs[i].baseCol, defs[i].accentCol, 100 + i * 37);

                string layerPath = $"{TerrainDir}/{defs[i].name}.terrainlayer";
                TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
                if (layer == null)
                {
                    layer = new TerrainLayer();
                    AssetDatabase.CreateAsset(layer, layerPath);
                }

                layer.diffuseTexture = tex;
                layer.tileSize = new Vector2(defs[i].tile, defs[i].tile);
                layer.smoothness = i == 2 ? 0.22f : 0.08f;
                layer.metallic = 0f;
                EditorUtility.SetDirty(layer);
                layers[i] = layer;
            }

            return layers;
        }

        private static Dictionary<string, GameObject> CreateOrLoadWorldPrefabs(Dictionary<string, Material> mats, int minimapLayer)
        {
            Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>
            {
                ["SnowCitadel"] = BuildAndSavePrefab($"{WorldPrefabDir}/World_SnowCitadel.prefab", root =>
                {
                    AddBox(root, "KeepBase", new Vector3(0f, 4f, 0f), new Vector3(14f, 8f, 14f), mats["SnowStone"]);
                    AddBox(root, "KeepRoof", new Vector3(0f, 8.6f, 0f), new Vector3(15f, 1.2f, 15f), mats["SnowCap"]);
                    AddBox(root, "TowerNW", new Vector3(-7.5f, 6.5f, 7.5f), new Vector3(4f, 13f, 4f), mats["SnowStone"]);
                    AddBox(root, "TowerNE", new Vector3(7.5f, 6.5f, 7.5f), new Vector3(4f, 13f, 4f), mats["SnowStone"]);
                    AddBox(root, "TowerSW", new Vector3(-7.5f, 6.5f, -7.5f), new Vector3(4f, 13f, 4f), mats["SnowStone"]);
                    AddBox(root, "TowerSE", new Vector3(7.5f, 6.5f, -7.5f), new Vector3(4f, 13f, 4f), mats["SnowStone"]);
                    AddBox(root, "Spire", new Vector3(0f, 12.5f, 0f), new Vector3(5.5f, 7f, 5.5f), mats["SnowCap"]);
                }),

                ["IslandFortress"] = BuildAndSavePrefab($"{WorldPrefabDir}/World_IslandFortress.prefab", root =>
                {
                    AddBox(root, "CentralKeep", new Vector3(0f, 4.5f, 0f), new Vector3(10f, 9f, 10f), mats["FortStone"]);
                    AddBox(root, "WallNorth", new Vector3(0f, 2.5f, 8.5f), new Vector3(16f, 5f, 1.8f), mats["FortStone"]);
                    AddBox(root, "WallWest", new Vector3(-8.5f, 2.5f, 0f), new Vector3(1.8f, 5f, 16f), mats["FortStone"]);
                    AddBox(root, "WallEast", new Vector3(8.5f, 2.5f, 0f), new Vector3(1.8f, 5f, 16f), mats["FortStone"]);
                    AddBox(root, "GateLeft", new Vector3(-5.2f, 2.5f, -8.5f), new Vector3(6.4f, 5f, 1.8f), mats["FortStone"]);
                    AddBox(root, "GateRight", new Vector3(5.2f, 2.5f, -8.5f), new Vector3(6.4f, 5f, 1.8f), mats["FortStone"]);
                    AddBox(root, "CornerTower1", new Vector3(-8.5f, 4.2f, -8.5f), new Vector3(3.4f, 8.4f, 3.4f), mats["FortStone"]);
                    AddBox(root, "CornerTower2", new Vector3(8.5f, 4.2f, -8.5f), new Vector3(3.4f, 8.4f, 3.4f), mats["FortStone"]);
                }),

                ["VolcanicKeep"] = BuildAndSavePrefab($"{WorldPrefabDir}/World_VolcanicKeep.prefab", root =>
                {
                    AddBox(root, "ObsidianBase", new Vector3(0f, 4f, 0f), new Vector3(13f, 8f, 13f), mats["Obsidian"]);
                    AddBox(root, "SpireCenter", new Vector3(0f, 11.5f, 0f), new Vector3(5f, 11f, 5f), mats["Obsidian"]);
                    AddBox(root, "PillarL", new Vector3(-7.5f, 6.5f, 4f), new Vector3(3f, 13f, 3f), mats["Obsidian"]);
                    AddBox(root, "PillarR", new Vector3(7.5f, 6.5f, 4f), new Vector3(3f, 13f, 3f), mats["Obsidian"]);
                    AddBox(root, "LavaPool", new Vector3(0f, 0.35f, -9.5f), new Vector3(9f, 0.5f, 5.5f), mats["LavaGlow"], hasCollider: false);
                    AddBox(root, "LavaVein", new Vector3(0f, 11.5f, -2.6f), new Vector3(1.1f, 9f, 0.4f), mats["LavaGlow"], hasCollider: false);

                    GameObject lightGo = new GameObject("LavaLight");
                    lightGo.transform.SetParent(root.transform);
                    lightGo.transform.localPosition = new Vector3(0f, 5.5f, -8f);
                    Light l = lightGo.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.color = new Color(1.0f, 0.38f, 0.12f);
                    l.intensity = 18f;
                    l.range = 34f;
                }),

                ["AncientRuins"] = BuildAndSavePrefab($"{WorldPrefabDir}/World_AncientRuins.prefab", root =>
                {
                    AddBox(root, "FloorSlab", new Vector3(0f, 0.25f, 0f), new Vector3(15f, 0.5f, 15f), mats["RuinsMoss"]);
                    AddBox(root, "Pillar1", new Vector3(-5.5f, 3.5f, 5.5f), new Vector3(1.8f, 7f, 1.8f), mats["RuinsMoss"]);
                    AddBox(root, "Pillar2", new Vector3(5.5f, 3.5f, 5.5f), new Vector3(1.8f, 7f, 1.8f), mats["RuinsMoss"]);
                    AddBox(root, "ArchTop", new Vector3(0f, 7.2f, 5.5f), new Vector3(13f, 1.4f, 2f), mats["RuinsMoss"]);
                    AddBox(root, "BrokenPillarL", new Vector3(-5.5f, 2f, -4.5f), new Vector3(1.8f, 4f, 1.8f), mats["RuinsMoss"]);
                    AddBox(root, "BrokenPillarR", new Vector3(5.5f, 2.8f, -4.5f), new Vector3(1.8f, 5.6f, 1.8f), mats["RuinsMoss"]);
                    AddBox(root, "AltarCore", new Vector3(0f, 1.2f, 0f), new Vector3(2.4f, 2f, 2.4f), mats["WaystoneGlow"]);
                }),

                ["PortPier"] = BuildAndSavePrefab($"{WorldPrefabDir}/World_PortPier.prefab", root =>
                {
                    AddBox(root, "Deck", new Vector3(0f, 0.5f, 6f), new Vector3(5.5f, 0.6f, 16f), mats["WoodBridge"]);
                    AddBox(root, "PostL1", new Vector3(-2.4f, -1.5f, 1f), new Vector3(0.55f, 5.5f, 0.55f), mats["WoodBridge"]);
                    AddBox(root, "PostR1", new Vector3(2.4f, -1.5f, 1f), new Vector3(0.55f, 5.5f, 0.55f), mats["WoodBridge"]);
                    AddBox(root, "PostL2", new Vector3(-2.4f, -1.5f, 13f), new Vector3(0.55f, 5.5f, 0.55f), mats["WoodBridge"]);
                    AddBox(root, "PostR2", new Vector3(2.4f, -1.5f, 13f), new Vector3(0.55f, 5.5f, 0.55f), mats["WoodBridge"]);
                    AddBox(root, "BeaconCrystal", new Vector3(0f, 2.2f, 12.5f), new Vector3(0.9f, 1.8f, 0.9f), mats["WaystoneGlow"]);
                }),

                ["StoneBridge"] = BuildAndSavePrefab($"{WorldPrefabDir}/World_StoneBridge.prefab", root =>
                {
                    // Gentle ramp + flat deck spanning straits cleanly
                    AddBox(root, "CenterDeck", new Vector3(0f, 0f, 0f), new Vector3(6.8f, 1.0f, 26f), mats["StoneRoad"]);
                    GameObject rampN = AddBox(root, "RampNorth", new Vector3(0f, -2.1f, 18.5f), new Vector3(6.8f, 1.0f, 13f), mats["StoneRoad"]);
                    rampN.transform.localRotation = Quaternion.Euler(19f, 0f, 0f);
                    GameObject rampS = AddBox(root, "RampSouth", new Vector3(0f, -2.1f, -18.5f), new Vector3(6.8f, 1.0f, 13f), mats["StoneRoad"]);
                    rampS.transform.localRotation = Quaternion.Euler(-19f, 0f, 0f);

                    AddBox(root, "RailL", new Vector3(-3.2f, 1.0f, 0f), new Vector3(0.45f, 1.1f, 26f), mats["FortStone"]);
                    AddBox(root, "RailR", new Vector3(3.2f, 1.0f, 0f), new Vector3(0.45f, 1.1f, 26f), mats["FortStone"]);
                    AddBox(root, "Support1", new Vector3(0f, -6f, -9f), new Vector3(5.6f, 12f, 2.4f), mats["FortStone"]);
                    AddBox(root, "Support2", new Vector3(0f, -6f, 9f), new Vector3(5.6f, 12f, 2.4f), mats["FortStone"]);
                }),

                ["SnowPine"] = BuildAndSavePrefab($"{WorldPrefabDir}/World_SnowPine.prefab", root =>
                {
                    AddCyl(root, "Trunk", new Vector3(0f, 1.6f, 0f), new Vector3(0.65f, 1.6f, 0.65f), mats["WoodBridge"]);
                    AddSphere(root, "Tier1", new Vector3(0f, 3.6f, 0f), new Vector3(3.2f, 2.0f, 3.2f), mats["SnowPine"]);
                    AddSphere(root, "Tier2", new Vector3(0f, 5.2f, 0f), new Vector3(2.3f, 1.7f, 2.3f), mats["SnowPine"]);
                    AddSphere(root, "SnowCrown", new Vector3(0f, 6.4f, 0f), new Vector3(1.5f, 1.1f, 1.5f), mats["SnowCap"], hasCollider: false);
                }),

                ["GoldenTree"] = BuildAndSavePrefab($"{WorldPrefabDir}/World_GoldenTree.prefab", root =>
                {
                    AddCyl(root, "Trunk", new Vector3(0f, 1.8f, 0f), new Vector3(0.65f, 1.8f, 0.65f), mats["WoodBridge"]);
                    AddSphere(root, "Canopy1", new Vector3(0f, 4.4f, 0f), new Vector3(3.8f, 3.0f, 3.8f), mats["GoldenLeaves"]);
                    AddSphere(root, "Canopy2", new Vector3(1.1f, 3.9f, 0.6f), new Vector3(2.4f, 2.0f, 2.4f), mats["GoldenLeaves"], hasCollider: false);
                }),

                ["Cactus"] = BuildAndSavePrefab($"{WorldPrefabDir}/World_Cactus.prefab", root =>
                {
                    AddCyl(root, "Stem", new Vector3(0f, 1.7f, 0f), new Vector3(0.65f, 1.7f, 0.65f), mats["Cactus"]);
                    AddCyl(root, "ArmL", new Vector3(-0.75f, 2.0f, 0f), new Vector3(0.45f, 0.8f, 0.45f), mats["Cactus"], hasCollider: false);
                    AddCyl(root, "ArmR", new Vector3(0.75f, 1.5f, 0f), new Vector3(0.45f, 0.7f, 0.45f), mats["Cactus"], hasCollider: false);
                }),

                ["WhirlpoolVortex"] = BuildAndSavePrefab($"{WorldPrefabDir}/World_WhirlpoolVortex.prefab", root =>
                {
                    CreateVortexRing(root.transform, "OuterRing", 34f, 16, mats["WhirlpoolGlow"], 16f);
                    CreateVortexRing(root.transform, "MidRing", 20f, 12, mats["WhirlpoolGlow"], -28f);
                    CreateVortexRing(root.transform, "InnerRing", 9f, 8, mats["SnowCap"], 48f);

                    GameObject core = AddSphere(root, "VortexCore", Vector3.zero, new Vector3(9f, 1.2f, 9f), mats["WhirlpoolGlow"], hasCollider: false);
                    core.AddComponent<RotatingWhirlpool>();

                    GameObject beacon = new GameObject("WhirlpoolLight");
                    beacon.transform.SetParent(root.transform);
                    beacon.transform.localPosition = new Vector3(0f, 12f, 0f);
                    Light l = beacon.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.color = new Color(0.32f, 0.92f, 1.0f);
                    l.intensity = 22f;
                    l.range = 75f;
                }),

                ["MinimapIcon"] = BuildAndSavePrefab($"{WorldPrefabDir}/World_MinimapLandmarkIcon.prefab", root =>
                {
                    GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    UnityEngine.Object.DestroyImmediate(disc.GetComponent<Collider>());
                    MeshFilter mf = root.AddComponent<MeshFilter>();
                    mf.sharedMesh = disc.GetComponent<MeshFilter>().sharedMesh;
                    MeshRenderer mr = root.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mats["MinimapGold"];
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    root.layer = minimapLayer;
                    UnityEngine.Object.DestroyImmediate(disc);
                }),

                ["MountFlying"] = BuildAndSavePrefab(MountPrefabPath, root =>
                {
                    // Sleek Celestial Sky Phoenix / Energy Dragon (swappable 3D model)
                    AddBox(root, "TorsoCore", new Vector3(0f, 0f, 0.05f), new Vector3(0.72f, 0.48f, 2.15f), mats["MountArmor"], hasCollider: false);
                    AddBox(root, "SaddlePad", new Vector3(0f, 0.28f, -0.05f), new Vector3(0.56f, 0.14f, 0.82f), mats["MountWing"], hasCollider: false);
                    AddBox(root, "ChestKeel", new Vector3(0f, -0.08f, 1.18f), new Vector3(0.56f, 0.40f, 0.65f), mats["MountEnergy"], hasCollider: false);

                    GameObject neck = AddBox(root, "Neck", new Vector3(0f, 0.34f, 1.48f), new Vector3(0.34f, 0.34f, 0.85f), mats["MountArmor"], hasCollider: false);
                    neck.transform.localRotation = Quaternion.Euler(-22f, 0f, 0f);
                    AddBox(root, "Head", new Vector3(0f, 0.56f, 2.02f), new Vector3(0.42f, 0.32f, 0.72f), mats["MountArmor"], hasCollider: false);
                    AddBox(root, "Snout", new Vector3(0f, 0.50f, 2.48f), new Vector3(0.24f, 0.18f, 0.42f), mats["MountEnergy"], hasCollider: false);
                    GameObject crest = AddBox(root, "CrownCrest", new Vector3(0f, 0.78f, 1.88f), new Vector3(0.10f, 0.24f, 0.58f), mats["MountEnergy"], hasCollider: false);
                    crest.transform.localRotation = Quaternion.Euler(-24f, 0f, 0f);

                    GameObject tail1 = AddBox(root, "TailSeg1", new Vector3(0f, 0.04f, -1.45f), new Vector3(0.38f, 0.22f, 1.05f), mats["MountArmor"], hasCollider: false);
                    tail1.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
                    AddBox(root, "TailFin", new Vector3(0f, 0.16f, -2.25f), new Vector3(0.95f, 0.08f, 0.82f), mats["MountEnergy"], hasCollider: false);

                    CreateMountWing(root.transform, "LeftWingPivot", -1f, mats["MountArmor"], mats["MountWing"], mats["MountEnergy"], mats["TrailParticle"]);
                    CreateMountWing(root.transform, "RightWingPivot", 1f, mats["MountArmor"], mats["MountWing"], mats["MountEnergy"], mats["TrailParticle"]);

                    // Hyper-boost wind particle stream (keep velocityOverLifetime disabled to prevent curve-mode warnings)
                    GameObject windGo = new GameObject("BoostWindVFX");
                    windGo.transform.SetParent(root.transform);
                    windGo.transform.localPosition = new Vector3(0f, 0.15f, 1.8f);
                    windGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    ParticleSystem ps = windGo.AddComponent<ParticleSystem>();
                    ParticleSystem.MainModule main = ps.main;
                    main.playOnAwake = false;
                    main.loop = true;
                    main.duration = 1.0f;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.45f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(22f, 34f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.55f, 0.96f, 1f, 0.8f));
                    main.simulationSpace = ParticleSystemSimulationSpace.Local;

                    ParticleSystem.EmissionModule emission = ps.emission;
                    emission.rateOverTime = 45f;

                    ParticleSystem.ShapeModule shape = ps.shape;
                    shape.shapeType = ParticleSystemShapeType.Box;
                    shape.scale = new Vector3(2.8f, 1.0f, 0.2f);

                    ParticleSystemRenderer psr = windGo.GetComponent<ParticleSystemRenderer>();
                    psr.sharedMaterial = mats["TrailParticle"];
                    psr.renderMode = ParticleSystemRenderMode.Stretch;
                    psr.lengthScale = 5.0f;
                })
            };

            return prefabs;
        }

        private static void CreateMountWing(
            Transform mountRoot,
            string pivotName,
            float sideSign,
            Material armorMat,
            Material wingMat,
            Material energyMat,
            Material trailMat)
        {
            GameObject pivot = new GameObject(pivotName);
            pivot.transform.SetParent(mountRoot);
            pivot.transform.localPosition = new Vector3(sideSign * 0.34f, 0.14f, 0.32f);

            GameObject innerBone = AddBox(pivot, "InnerBone", new Vector3(sideSign * 0.95f, 0.04f, -0.05f), new Vector3(1.85f, 0.14f, 0.24f), armorMat, hasCollider: false);
            innerBone.transform.localRotation = Quaternion.Euler(0f, sideSign * -12f, 0f);

            GameObject innerMembrane = AddBox(pivot, "InnerMembrane", new Vector3(sideSign * 0.95f, 0f, -0.45f), new Vector3(1.85f, 0.05f, 0.95f), wingMat, hasCollider: false);
            innerMembrane.transform.localRotation = Quaternion.Euler(0f, sideSign * -12f, 0f);

            GameObject outerTip = AddBox(pivot, "OuterFeather", new Vector3(sideSign * 2.25f, 0.08f, -0.42f), new Vector3(1.35f, 0.06f, 0.65f), energyMat, hasCollider: false);
            outerTip.transform.localRotation = Quaternion.Euler(0f, sideSign * -24f, sideSign * 6f);

            GameObject trailAnchor = new GameObject("WingTipTrail");
            trailAnchor.transform.SetParent(pivot.transform);
            trailAnchor.transform.localPosition = new Vector3(sideSign * 2.85f, 0.1f, -0.6f);

            TrailRenderer tr = trailAnchor.AddComponent<TrailRenderer>();
            tr.sharedMaterial = trailMat;
            tr.time = 0.42f;
            tr.minVertexDistance = 0.18f;
            tr.startWidth = 0.24f;
            tr.endWidth = 0.02f;
            tr.emitting = false;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(0.45f, 0.95f, 1f), 0f), new GradientColorKey(new Color(1f, 0.84f, 0.36f), 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = grad;
        }

        private static void CreateVortexRing(Transform parent, string name, float radius, int segments, Material mat, float speed)
        {
            GameObject ring = new GameObject(name);
            ring.transform.SetParent(parent);
            ring.transform.localPosition = Vector3.zero;
            RotatingWhirlpool rot = ring.AddComponent<RotatingWhirlpool>();
            SerializedObject so = new SerializedObject(rot);
            SerializedProperty sp = so.FindProperty("rotationSpeedDegrees");
            if (sp != null) sp.floatValue = speed;
            so.ApplyModifiedPropertiesWithoutUndo();

            for (int i = 0; i < segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                GameObject seg = AddBox(ring, $"Arc_{i}", pos, new Vector3(radius * 0.42f, 0.55f, 1.8f), mat, hasCollider: false);
                seg.transform.localRotation = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg + 90f, 0f);
            }
        }

        // =====================================================================
        // PLACEMENT HELPERS & TEXTURE GENERATION
        // =====================================================================

        private static void PlaceStonePlaza(Transform parent, Terrain terrain, float cx, float cz, float radius, Material mat)
        {
            float y = SampleTerrain(terrain, cx, cz);
            GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "Plaza_Stone";
            disc.transform.SetParent(parent);
            disc.transform.position = new Vector3(cx, y - 0.12f, cz);
            disc.transform.localScale = new Vector3(radius * 2f, 0.25f, radius * 2f);
            MeshRenderer mr = disc.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            Collider col = disc.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.DestroyImmediate(col); // Terrain collider handles walking cleanly
        }

        private static GameObject PlacePrefabOnTerrain(GameObject prefab, Transform parent, Terrain terrain, float x, float z, float yaw, float scale = 1f)
        {
            if (prefab == null) return null;
            float y = SampleTerrain(terrain, x, z);
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            inst.transform.position = new Vector3(x, y, z);
            inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            inst.transform.localScale = Vector3.one * scale;
            return inst;
        }

        private static GameObject PlaceRealAssetOnTerrain(
            GameObject prefab,
            Transform parent,
            Terrain terrain,
            float x,
            float z,
            float yaw,
            float scale = 1f,
            float sinkOffset = 0.05f)
        {
            if (prefab == null) return null;
            float terrainY = SampleTerrain(terrain, x, z);
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            inst.transform.position = new Vector3(x, terrainY, z);
            inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            inst.transform.localScale = Vector3.one * scale;

            Renderer[] renderers = inst.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                Bounds combined = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                {
                    combined.Encapsulate(renderers[i].bounds);
                }

                float deltaY = terrainY - combined.min.y - sinkOffset;
                inst.transform.position = new Vector3(x, terrainY + deltaY, z);

                foreach (BoxCollider bc in inst.GetComponentsInChildren<BoxCollider>(true))
                {
                    Vector3 ls = bc.transform.lossyScale;
                    if (ls.x < 0f || ls.y < 0f || ls.z < 0f)
                    {
                        bc.enabled = false;
                    }
                    else if (bc.size.x < 0f || bc.size.y < 0f || bc.size.z < 0f)
                    {
                        bc.size = new Vector3(Mathf.Abs(bc.size.x), Mathf.Abs(bc.size.y), Mathf.Abs(bc.size.z));
                    }
                }

                if (inst.GetComponentsInChildren<Collider>(true).Length == 0)
                {
                    BoxCollider fallbackCol = inst.AddComponent<BoxCollider>();
                    fallbackCol.center = inst.transform.InverseTransformPoint(combined.center + Vector3.up * deltaY);
                    fallbackCol.size = new Vector3(
                        Mathf.Max(0.4f, combined.size.x / Mathf.Max(0.01f, scale)),
                        Mathf.Max(0.4f, combined.size.y / Mathf.Max(0.01f, scale)),
                        Mathf.Max(0.4f, combined.size.z / Mathf.Max(0.01f, scale)));
                }
            }

            return inst;
        }

        private static GameObject PlaceBoatInWater(GameObject prefab, Transform parent, float x, float z, float yaw, float scale = 1f)
        {
            if (prefab == null) return null;
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            inst.transform.position = new Vector3(x, WaterLevel - 0.1f, z);
            inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            inst.transform.localScale = Vector3.one * scale;
            return inst;
        }

        private static void PlaceFastTravelWaystone(
            Transform parent,
            Terrain terrain,
            float x,
            float z,
            string locId,
            string label,
            string directTargetId,
            Dictionary<string, Material> mats)
        {
            float y = SampleTerrain(terrain, x, z);
            GameObject go = new GameObject($"Waystone_{locId}");
            go.transform.SetParent(parent);
            go.transform.position = new Vector3(x, y, z);

            AddBox(go, "Base", new Vector3(0f, 0.4f, 0f), new Vector3(1.6f, 0.8f, 1.6f), mats["FortStone"]);
            AddBox(go, "Crystal", new Vector3(0f, 1.85f, 0f), new Vector3(0.75f, 2.1f, 0.75f), mats["WaystoneGlow"]);

            BoxCollider interactCol = go.AddComponent<BoxCollider>();
            interactCol.center = new Vector3(0f, 1.5f, 0f);
            interactCol.size = new Vector3(2.4f, 3f, 2.4f);

            FastTravelPointInteractable ft = go.AddComponent<FastTravelPointInteractable>();
            ft.Configure(locId, label, directTargetId);
        }

        private static void CreateNpc(
            Transform parent,
            Terrain terrain,
            string objName,
            string displayName,
            float x,
            float z,
            float yaw,
            bool isFemale,
            DialogueData dialogueData,
            DialogueUiController dialogueUi)
        {
            float y = SampleTerrain(terrain, x, z);
            GameObject npc = new GameObject(objName);
            npc.transform.SetParent(parent);
            npc.transform.position = new Vector3(x, y, z);
            npc.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            string modelPath = isFemale
                ? "Assets/RPG Tiny Hero Duo/Prefab/FemaleCharacterPolyart.prefab"
                : "Assets/RPG Tiny Hero Duo/Prefab/MaleCharacterPolyart.prefab";
            GameObject modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            RuntimeAnimatorController animCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Project/Animations/Player_Animator.controller");

            if (modelPrefab != null)
            {
                GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, npc.transform);
                model.name = "CharacterModel";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one;
                Animator anim = model.GetComponentInChildren<Animator>();
                if (anim != null && animCtrl != null)
                {
                    anim.runtimeAnimatorController = animCtrl;
                    anim.applyRootMotion = false;
                }
            }

            CapsuleCollider col = npc.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1.0f, 0f);
            col.radius = 0.6f;
            col.height = 2.0f;

            NpcDialogueInteractable interactable = npc.AddComponent<NpcDialogueInteractable>();
            SerializedObject so = new SerializedObject(interactable);
            SetStrProp(so, "npcDisplayName", displayName);
            SetObjProp(so, "dialogueData", dialogueData);
            SetObjProp(so, "dialogueUi", dialogueUi);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SpawnEnemy(GameObject prefab, Transform parent, Terrain terrain, string name, float x, float z)
        {
            if (prefab == null) return;
            GameObject enemy = PlacePrefabOnTerrain(prefab, parent, terrain, x, z, 0f);
            if (enemy != null)
            {
                enemy.name = name;
            }
        }

        private static RenderTexture CreateOrLoadMinimapRenderTexture()
        {
            string rtPath = $"{TexturesDir}/RT_Minimap.renderTexture";
            RenderTexture rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(rtPath);
            if (rt == null)
            {
                rt = new RenderTexture(512, 512, 16, RenderTextureFormat.ARGB32)
                {
                    name = "RT_Minimap",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                AssetDatabase.CreateAsset(rt, rtPath);
            }

            return rt;
        }

        private static Texture2D CaptureOverheadFallbackTexture(Terrain terrain, int minimapLayer)
        {
            string pngPath = $"{TexturesDir}/EdoranTerrainOverview.png";
            GameObject camGo = new GameObject("TempEdoranOverheadCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = WorldSize * 0.5f;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 900f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.22f, 0.34f, 1f);
            cam.cullingMask = (1 << 0) | (1 << 4);
            camGo.transform.position = new Vector3(WorldSize * 0.5f, 520f, WorldSize * 0.5f);
            camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            RenderTexture rt = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D tex = new Texture2D(512, 512, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;

            File.WriteAllBytes(pngPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(camGo);

            AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
        }

        private static Texture2D CreateOrLoadProceduralTileTexture(string assetPath, Color baseCol, Color accentCol, int seed)
        {
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (existing != null)
            {
                return existing;
            }

            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGB24, true);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = x / (float)size;
                    float ny = y / (float)size;
                    // Seamless periodic grain
                    float n1 = Mathf.Sin(nx * Mathf.PI * 2f + seed) * Mathf.Cos(ny * Mathf.PI * 2f + seed * 0.5f) * 0.5f + 0.5f;
                    float n2 = Mathf.PerlinNoise(nx * 6f + seed, ny * 6f + seed);
                    float n3 = Mathf.PerlinNoise(nx * 16f + seed * 1.7f, ny * 16f + seed * 1.3f);
                    float blend = Mathf.Clamp01(n1 * 0.2f + n2 * 0.55f + n3 * 0.25f);
                    tex.SetPixel(x, y, Color.Lerp(baseCol, accentCol, blend));
                }
            }

            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Material CreateMat(string path, Shader shader, Color color, float smoothness, float metallic, bool emissive, Color emissionColor)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);

            if (emissive && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emissionColor);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateTransparentWaterMat(string path, Shader urpLit)
        {
            Material mat = CreateMat(path, urpLit, new Color(0.08f, 0.34f, 0.50f, 0.84f), 0.88f, 0.05f, false, Color.black);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject BuildAndSavePrefab(string prefabPath, Action<GameObject> populate)
        {
            GameObject temp = new GameObject(Path.GetFileNameWithoutExtension(prefabPath));
            populate(temp);
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp, prefabPath);
            UnityEngine.Object.DestroyImmediate(temp);
            return saved;
        }

        private static GameObject AddBox(GameObject parent, string name, Vector3 localPos, Vector3 localScale, Material mat, bool hasCollider = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent.transform);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!hasCollider) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject AddCyl(GameObject parent, string name, Vector3 localPos, Vector3 localScale, Material mat, bool hasCollider = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent.transform);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!hasCollider) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static GameObject AddSphere(GameObject parent, string name, Vector3 localPos, Vector3 localScale, Material mat, bool hasCollider = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent.transform);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!hasCollider) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static Transform CreateGroup(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent);
            return go.transform;
        }

        private static float SampleTerrain(Terrain terrain, float x, float z)
        {
            return terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y;
        }

        private static bool IsInsideAnyCityPad(float wx, float wz, float extraRadius)
        {
            for (int i = 0; i < CityPads.Length; i++)
            {
                float r = CityPads[i].FlatRadius + extraRadius;
                float dx = wx - CityPads[i].X;
                float dz = wz - CityPads[i].Z;
                if (dx * dx + dz * dz < r * r)
                {
                    return true;
                }
            }

            return false;
        }

        private static int EnsureLayerExists(string layerName)
        {
            int existing = LayerMask.NameToLayer(layerName);
            if (existing >= 0)
            {
                return existing;
            }

            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0)
            {
                return 0;
            }

            SerializedObject tagManager = new SerializedObject(assets[0]);
            SerializedProperty layersProp = tagManager.FindProperty("layers");
            for (int i = 8; i < layersProp.arraySize; i++)
            {
                SerializedProperty sp = layersProp.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(sp.stringValue))
                {
                    sp.stringValue = layerName;
                    tagManager.ApplyModifiedPropertiesWithoutUndo();
                    return i;
                }
            }

            return 0;
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            List<EditorBuildSettingsScene> list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].path, scenePath, StringComparison.OrdinalIgnoreCase))
                {
                    list[i].enabled = true;
                    EditorBuildSettings.scenes = list.ToArray();
                    return;
                }
            }

            list.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }

        private static void EnsureThirdPartyAssetsUseUrpLit()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) return;

            string[] matPaths =
            {
                "Assets/FantasyMedievalTown_LITE/Materials/MedievalTownLite_MAIN.mat",
                "Assets/FantasyMedievalTown_LITE/Materials/MedievalTownLite_BG.mat",
                "Assets/FantasyMedievalTown_LITE/Materials/MedievalTownLite_Emission.mat",
                "Assets/FantasyMedievalTown_LITE/Materials/MedievalTownLite_Glass.mat",
                "Assets/FantasyMedievalTown_LITE/Materials/MedievalTownLite_Nature.mat",
                "Assets/Palmov Island/Low Poly Atmospheric Locations Pack/Materials/mat main.mat"
            };

            foreach (string p in matPaths)
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m == null || (m.shader != null && m.shader.name.StartsWith("Universal Render Pipeline/")))
                {
                    continue;
                }

                Texture mainTex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                Color col = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
                m.shader = urpLit;
                if (mainTex != null && m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", mainTex);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
                EditorUtility.SetDirty(m);
            }
        }

        private static void EnsureDirectories()
        {
            string[] dirs = { TerrainDir, WorldMatDir, WorldPrefabDir, TexturesDir, SettingsDir };
            foreach (string dir in dirs)
            {
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
            }
        }

        private static void SetObjProp(SerializedObject so, string propName, UnityEngine.Object value)
        {
            SerializedProperty p = so.FindProperty(propName);
            if (p != null) p.objectReferenceValue = value;
        }

        private static void SetStrProp(SerializedObject so, string propName, string value)
        {
            SerializedProperty p = so.FindProperty(propName);
            if (p != null) p.stringValue = value;
        }

        // =====================================================================
        // MATH & SDF NOISE UTILITIES
        // =====================================================================

        private static float EllipseSdf(float x, float y, float cx, float cy, float rx, float ry)
        {
            float dx = (x - cx) / rx;
            float dy = (y - cy) / ry;
            return (1f - Mathf.Sqrt(dx * dx + dy * dy)) * Mathf.Min(rx, ry);
        }

        private static float EllipseMask(float x, float y, float cx, float cy, float rx, float ry)
        {
            float dx = (x - cx) / rx;
            float dy = (y - cy) / ry;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            return SmoothStep(Mathf.Clamp01(1f - d));
        }

        private static float CapsuleSdf(float x, float y, float ax, float ay, float bx, float by, float r)
        {
            float pax = x - ax;
            float pay = y - ay;
            float bax = bx - ax;
            float bay = by - ay;
            float h = Mathf.Clamp01((pax * bax + pay * bay) / Mathf.Max(0.0001f, bax * bax + bay * bay));
            float dx = pax - bax * h;
            float dy = pay - bay * h;
            return r - Mathf.Sqrt(dx * dx + dy * dy);
        }

        private static float SmoothMax(float a, float b, float k)
        {
            float h = Mathf.Max(k - Mathf.Abs(a - b), 0f) / k;
            return Mathf.Max(a, b) + h * h * k * 0.25f;
        }

        private static float SmoothStep(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private static float Fbm(float x, float y, int octaves)
        {
            float value = 0f;
            float amp = 0.5f;
            float freq = 1f;
            float norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                value += Mathf.PerlinNoise(x * freq, y * freq) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2.02f;
            }
            return value / Mathf.Max(0.0001f, norm);
        }

        private static float RidgedFbm(float x, float y, int octaves)
        {
            float value = 0f;
            float amp = 0.5f;
            float freq = 1f;
            float norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                float n = 1f - Mathf.Abs(Mathf.PerlinNoise(x * freq, y * freq) * 2f - 1f);
                value += (n * n) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2.05f;
            }
            return value / Mathf.Max(0.0001f, norm);
        }
    }
}
#endif
