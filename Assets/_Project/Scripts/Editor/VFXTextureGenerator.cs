#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using GameProject.Combat;
using GameProject.Enemies;
using GameProject.Feedback;
using GameProject.Skills;

namespace GameProject.EditorTools
{
    /// <summary>
    /// Generates crisp 512x512 transparent VFX textures, URP HDR Particle/Lit materials,
    /// 6 multi-layer skill VFX prefabs + 2 status debuff prefabs + upgraded HitSpark & MeleeSlashTrail,
    /// tunes Global Volume Bloom, and wires everything cleanly onto Player.prefab, Enemy_Dummy.prefab, and active scene.
    /// </summary>
    public static class VFXTextureGenerator
    {
        private const string VfxTexDir = "Assets/_Project/Textures/VFX";
        private const string VfxMatDir = "Assets/_Project/Materials/VFX";
        private const string VfxPrefabDir = "Assets/_Project/Prefabs/VFX";
        private const string VolumeProfilePath = "Assets/_Project/Settings/WorldEdoran_VolumeProfile.asset";
        private const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";
        private const string EnemyPrefabPath = "Assets/_Project/Prefabs/Enemy_Dummy.prefab";

        private const int TexSize = 512;

        [MenuItem("Tools/GameProject/Generate Skill VFX Suite (Textures + Materials + Prefabs)")]
        public static void GenerateAllVfxMenu()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[VFXTextureGenerator] Exit Play Mode before generating VFX assets.");
                return;
            }

            GenerateAllVfx();
        }

        public static void GenerateAllVfx()
        {
            EnsureDirs();

            // 1. Generate 4 high-res 512x512 RGBA transparent VFX textures
            Dictionary<string, Texture2D> textures = GenerateAllTextures();

            // 2. Create URP Particle (Additive HDR 2.5-4.5 & Alpha Blended) + Lit 3D mesh materials
            Dictionary<string, Material> mats = CreateAllVfxMaterials(textures);

            // 3. Build 6 multi-layer skill VFX prefabs + 2 debuffs + upgraded HitSpark + MeleeSlashTrail
            Dictionary<string, GameObject> prefabs = BuildAllVfxPrefabs(mats);

            // 4. Tune Bloom in Global Volume Profile (Threshold ~0.9, Intensity ~0.68)
            TuneVolumeBloom();

            // 5. Wire prefabs cleanly onto Player.prefab, Enemy_Dummy.prefab, and active scene
            WirePlayerPrefab(prefabs);
            WireEnemyPrefab(prefabs);
            WireActiveScene(prefabs);

            AssetDatabase.SaveAssets();
            Debug.Log("[VFXTextureGenerator] Successfully generated 4 VFX textures (512x512), URP HDR materials, 10 VFX prefabs, tuned Bloom, and wired Player/Enemy prefabs.");
        }

        // =====================================================================
        // PART 1: 512x512 PROCEDURAL TRANSPARENT VFX TEXTURES
        // =====================================================================

        private static Dictionary<string, Texture2D> GenerateAllTextures()
        {
            return new Dictionary<string, Texture2D>
            {
                ["SoftGlow"] = CreateAndImportPng($"{VfxTexDir}/Tex_VFX_SoftGlow.png", GenerateSoftGlowPixels),
                ["SparkStreak"] = CreateAndImportPng($"{VfxTexDir}/Tex_VFX_SparkStreak.png", GenerateSparkStreakPixels),
                ["MagicRing"] = CreateAndImportPng($"{VfxTexDir}/Tex_VFX_MagicRing.png", GenerateMagicRingPixels),
                ["SmokePuff"] = CreateAndImportPng($"{VfxTexDir}/Tex_VFX_SmokePuff.png", GenerateSmokePuffPixels),
            };
        }

        private static Color[] GenerateSoftGlowPixels(int size)
        {
            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    if (r >= 1f)
                    {
                        pixels[y * size + x] = new Color(1f, 1f, 1f, 0f);
                        continue;
                    }

                    float edgeFade = SmoothStep(1f, 0.78f, r);
                    float softHalo = Mathf.Exp(-r * r * 4.2f);
                    float hotCore = Mathf.Exp(-r * r * 26.0f);
                    float alpha = Mathf.Clamp01((softHalo * 0.72f + hotCore * 0.55f) * edgeFade);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return pixels;
        }

        private static Color[] GenerateSparkStreakPixels(int size)
        {
            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half; // length axis (-1..1)
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half; // width axis (-1..1)
                    float absY = Mathf.Abs(ny);
                    float absX = Mathf.Abs(nx);
                    if (absY >= 0.98f || absX >= 0.98f)
                    {
                        pixels[y * size + x] = new Color(1f, 1f, 1f, 0f);
                        continue;
                    }

                    // Razor-sharp diamond/lance taper: wider near center, needle sharp at tips
                    float taperWidth = Mathf.Pow(Mathf.Clamp01(1f - absY), 1.45f) * 0.24f + 0.015f;
                    float radialX = absX / taperWidth;
                    float spine = Mathf.Exp(-radialX * radialX * 2.2f);
                    float coreLine = Mathf.Exp(-(absX / 0.055f) * (absX / 0.055f)) * Mathf.Pow(Mathf.Clamp01(1f - absY), 0.75f);
                    float tipFade = SmoothStep(0.98f, 0.75f, absY) * SmoothStep(0.95f, 0.65f, absX);
                    float alpha = Mathf.Clamp01((spine * 0.75f + coreLine * 0.70f) * tipFade);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return pixels;
        }

        private static Color[] GenerateMagicRingPixels(int size)
        {
            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    if (r >= 0.98f)
                    {
                        pixels[y * size + x] = new Color(1f, 1f, 1f, 0f);
                        continue;
                    }

                    float angle = Mathf.Atan2(ny, nx);

                    // Sharp outer double ring + mid rune ring
                    float outerRing = Mathf.Exp(-Mathf.Pow((r - 0.86f) / 0.022f, 2f));
                    float outerGlow = Mathf.Exp(-Mathf.Pow((r - 0.86f) / 0.075f, 2f)) * 0.42f;
                    float midRing = Mathf.Exp(-Mathf.Pow((r - 0.72f) / 0.015f, 2f)) * 0.85f;
                    float innerRing = Mathf.Exp(-Mathf.Pow((r - 0.50f) / 0.013f, 2f)) * 0.55f;

                    // 8-fold symmetric rune notches between midRing and outerRing
                    float sector = Mathf.Abs(Mathf.Cos(angle * 4f)); // 8 peaks
                    float runeBand = Mathf.Exp(-Mathf.Pow((r - 0.79f) / 0.036f, 2f));
                    float runeTicks = Mathf.Pow(sector, 14f) * runeBand * 0.95f;

                    // 16 subtle glyph pips along the band
                    float fineSector = Mathf.Abs(Mathf.Sin(angle * 8f));
                    float glyphPips = Mathf.Pow(fineSector, 10f) * Mathf.Exp(-Mathf.Pow((r - 0.79f) / 0.016f, 2f)) * 0.70f;

                    // 8-pointed arcane inner star geometry (two rotated squares)
                    float sq1 = Mathf.Max(Mathf.Abs(nx), Mathf.Abs(ny));
                    float c45 = 0.70710678f;
                    float rx = nx * c45 - ny * c45;
                    float ry = nx * c45 + ny * c45;
                    float sq2 = Mathf.Max(Mathf.Abs(rx), Mathf.Abs(ry));
                    float star1 = Mathf.Exp(-Mathf.Pow((sq1 - 0.51f) / 0.014f, 2f)) * (r <= 0.73f ? 0.75f : 0f);
                    float star2 = Mathf.Exp(-Mathf.Pow((sq2 - 0.51f) / 0.014f, 2f)) * (r <= 0.73f ? 0.75f : 0f);

                    float softInnerAura = Mathf.Exp(-Mathf.Pow((r - 0.65f) / 0.25f, 2f)) * 0.12f;
                    float edgeClamp = SmoothStep(0.97f, 0.91f, r);

                    float alpha = Mathf.Clamp01((outerRing + outerGlow + midRing + innerRing + runeTicks + glyphPips + star1 + star2 + softInnerAura) * edgeClamp);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            return pixels;
        }

        private static Color[] GenerateSmokePuffPixels(int size)
        {
            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    if (r >= 0.98f)
                    {
                        pixels[y * size + x] = new Color(1f, 1f, 1f, 0f);
                        continue;
                    }

                    // Multi-octave FBM noise for organic soft cloud puffs
                    float n = Fbm(nx * 2.6f + 7.3f, ny * 2.6f + 13.1f, 4);
                    float detail = Fbm(nx * 6.5f + 2.1f, ny * 6.5f + 5.7f, 3);
                    float radial = SmoothStep(0.95f, 0.18f, r + (n - 0.5f) * 0.34f);
                    float shade = Mathf.Lerp(0.74f, 1.0f, detail);
                    float alpha = Mathf.Clamp01(radial * (0.68f + n * 0.45f));
                    pixels[y * size + x] = new Color(shade, shade, shade, alpha);
                }
            }
            return pixels;
        }

        private static Texture2D CreateAndImportPng(string assetPath, Func<int, Color[]> pixelBuilder)
        {
            Texture2D tex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, false);
            tex.SetPixels(pixelBuilder(TexSize));
            tex.Apply();

            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = true;
                importer.sRGBTexture = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = true;
                importer.maxTextureSize = TexSize;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        // =====================================================================
        // PART 2: URP PARTICLE (ADDITIVE HDR + ALPHA BLENDED) & 3D LIT MATERIALS
        // =====================================================================

        private static Dictionary<string, Material> CreateAllVfxMaterials(Dictionary<string, Texture2D> tex)
        {
            Shader urpParticles = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");

            return new Dictionary<string, Material>
            {
                // Additive HDR materials (Intensity 2.5 - 4.5 for rich URP Bloom)
                ["WindGlow"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_WindGlow_Add.mat", urpParticles, tex["SoftGlow"], Hdr(new Color(0.22f, 0.92f, 1.0f), 3.2f), additive: true),
                ["WindStreak"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_WindStreak_Add.mat", urpParticles, tex["SparkStreak"], Hdr(new Color(0.30f, 0.96f, 1.0f), 3.8f), additive: true),
                ["WindTrail"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_WindTrail_Add.mat", urpParticles, tex["SoftGlow"], Hdr(new Color(0.25f, 0.95f, 0.88f), 3.5f), additive: true),
                ["WindRing"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_WindRing_Add.mat", urpParticles, tex["MagicRing"], Hdr(new Color(0.28f, 0.96f, 0.92f), 3.2f), additive: true),

                ["ShockRing"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_ShockRing_Add.mat", urpParticles, tex["MagicRing"], Hdr(new Color(1.0f, 0.82f, 0.34f), 3.6f), additive: true),
                ["GoldBeam"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_GoldBeam_Add.mat", urpParticles, tex["SoftGlow"], Hdr(new Color(1.0f, 0.90f, 0.55f), 4.0f), additive: true),

                ["LeapRing"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_LeapRing_Add.mat", urpParticles, tex["MagicRing"], Hdr(new Color(0.75f, 0.94f, 1.0f), 3.4f), additive: true),
                ["LeapStreak"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_LeapStreak_Add.mat", urpParticles, tex["SparkStreak"], Hdr(new Color(1.0f, 0.88f, 0.42f), 3.8f), additive: true),

                ["HealRing"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_HealRing_Add.mat", urpParticles, tex["MagicRing"], Hdr(new Color(0.22f, 1.0f, 0.52f), 3.1f), additive: true),
                ["HealGlow"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_HealGlow_Add.mat", urpParticles, tex["SoftGlow"], Hdr(new Color(0.32f, 1.0f, 0.62f), 3.4f), additive: true),
                ["HealSpark"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_HealSpark_Add.mat", urpParticles, tex["SparkStreak"], Hdr(new Color(0.68f, 1.0f, 0.78f), 4.0f), additive: true),

                ["FlameRing"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_FlameRing_Add.mat", urpParticles, tex["MagicRing"], Hdr(new Color(1.0f, 0.34f, 0.08f), 4.2f), additive: true),
                ["FireCore"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_FireCore_Add.mat", urpParticles, tex["SoftGlow"], Hdr(new Color(1.0f, 0.48f, 0.12f), 4.5f), additive: true),
                ["Ember"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_Ember_Add.mat", urpParticles, tex["SparkStreak"], Hdr(new Color(1.0f, 0.55f, 0.14f), 4.2f), additive: true),

                ["FrostRing"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_FrostRing_Add.mat", urpParticles, tex["MagicRing"], Hdr(new Color(0.35f, 0.86f, 1.0f), 3.4f), additive: true),
                ["FrostSpark"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_FrostSpark_Add.mat", urpParticles, tex["SparkStreak"], Hdr(new Color(0.62f, 0.95f, 1.0f), 3.8f), additive: true),

                ["HitSpark"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_HitSpark_Add.mat", urpParticles, tex["SparkStreak"], Hdr(new Color(1.0f, 0.74f, 0.28f), 4.5f), additive: true),
                ["HitGlow"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_HitGlow_Add.mat", urpParticles, tex["SoftGlow"], Hdr(new Color(1.0f, 0.86f, 0.52f), 4.2f), additive: true),
                ["MeleeTrail"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_MeleeTrail_Add.mat", urpParticles, tex["SoftGlow"], Hdr(new Color(1.0f, 0.90f, 0.54f), 3.9f), additive: true),

                // Alpha Blended materials for smoke, ground dust & cold frost mist
                ["DustSmoke"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_DustSmoke_Alpha.mat", urpParticles, tex["SmokePuff"], new Color(0.66f, 0.58f, 0.48f, 0.65f), additive: false),
                ["DarkSmoke"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_DarkSmoke_Alpha.mat", urpParticles, tex["SmokePuff"], new Color(0.16f, 0.14f, 0.14f, 0.72f), additive: false),
                ["FrostMist"] = CreateUrpParticleMat($"{VfxMatDir}/Mat_VFX_FrostMist_Alpha.mat", urpParticles, tex["SmokePuff"], new Color(0.78f, 0.94f, 1.0f, 0.58f), additive: false),

                // 3D URP Lit materials for rock debris & crystalline ice spikes
                ["RockDebris"] = CreateUrpLitMat($"{VfxMatDir}/Mat_VFX_RockDebris_Lit.mat", urpLit, new Color(0.42f, 0.39f, 0.35f, 1f), 0.15f, false, Color.black),
                ["IceCrystal"] = CreateUrpLitMat($"{VfxMatDir}/Mat_VFX_IceCrystal_Lit.mat", urpLit, new Color(0.45f, 0.90f, 1.0f, 0.92f), 0.85f, true, Hdr(new Color(0.28f, 0.78f, 1.0f), 2.4f)),
            };
        }

        private static Material CreateUrpParticleMat(string path, Shader shader, Texture2D map, Color baseColor, bool additive)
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

            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", map);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            if (mat.HasProperty("_ColorMode")) mat.SetFloat("_ColorMode", 0f); // Multiply
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);     // Transparent
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);           // Two-sided
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);

            if (additive)
            {
                if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f); // Additive
                if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.One);
                if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            }
            else
            {
                if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f); // Alpha
                if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            }

            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateUrpLitMat(string path, Shader shader, Color color, float smoothness, bool emissive, Color emissionColor)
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
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.12f);

            if (emissive && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emissionColor);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        // =====================================================================
        // PART 3: 6 MULTI-LAYER SKILL PREFABS + 2 DEBUFFS + HITSPARK + MELEE TRAIL
        // =====================================================================

        private static Dictionary<string, GameObject> BuildAllVfxPrefabs(Dictionary<string, Material> m)
        {
            Mesh cubeMesh = GetPrimitiveMesh(PrimitiveType.Cube);
            Mesh iceSpireMesh = CreateOrLoadIceCrystalMesh();

            return new Dictionary<string, GameObject>
            {
                ["ForwardLunge"] = SavePrefab($"{VfxPrefabDir}/VFX_ForwardLunge.prefab", root => BuildForwardLunge(root, m)),
                ["AreaShockwave"] = SavePrefab($"{VfxPrefabDir}/VFX_AreaShockwave.prefab", root => BuildAreaShockwave(root, m, cubeMesh)),
                ["HighLeap"] = SavePrefab($"{VfxPrefabDir}/VFX_HighLeap.prefab", root => BuildHighLeap(root, m)),
                ["HealBurst"] = SavePrefab($"{VfxPrefabDir}/VFX_HealBurst.prefab", root => BuildHealBurst(root, m)),
                ["FlameNova"] = SavePrefab($"{VfxPrefabDir}/VFX_FlameNova.prefab", root => BuildFlameNova(root, m)),
                ["FrostSlow"] = SavePrefab($"{VfxPrefabDir}/VFX_FrostSlow.prefab", root => BuildFrostSlow(root, m, iceSpireMesh)),

                ["BurnDebuff"] = SavePrefab($"{VfxPrefabDir}/VFX_BurnDebuff.prefab", root => BuildBurnDebuff(root, m)),
                ["FrostDebuff"] = SavePrefab($"{VfxPrefabDir}/VFX_FrostDebuff.prefab", root => BuildFrostDebuff(root, m, iceSpireMesh)),
                ["HitSpark"] = SavePrefab($"{VfxPrefabDir}/VFX_HitSpark.prefab", root => BuildHitSpark(root, m)),
                ["MeleeSlashTrail"] = SavePrefab($"{VfxPrefabDir}/VFX_MeleeSlashTrail.prefab", root => BuildMeleeSlashTrail(root, m)),
            };
        }

        private static void BuildForwardLunge(GameObject root, Dictionary<string, Material> m)
        {
            root.AddComponent<VfxAutoDestroy>().SetLifetime(1.6f);

            // Layer 1: Back air-compression shockwave ring at takeoff
            ParticleSystem ring = AddPs(root.transform, "Layer1_BackShockRing", new Vector3(0f, 0f, -0.35f), Quaternion.identity, m["WindRing"]);
            ConfigureOneShot(ring, 0.45f, 0.38f, 0f, 2.8f, Color.white, burstCount: 1);
            SetSizeOverLifetime(ring, 0.25f, 1.35f);
            SetAlphaFadeOut(ring, 1f, 0f);
            ParticleSystemRenderer ringR = ring.GetComponent<ParticleSystemRenderer>();
            ringR.renderMode = ParticleSystemRenderMode.Billboard;
            ringR.alignment = ParticleSystemRenderSpace.Local;

            // Layer 2: Crisp tapering HDR jade-cyan wind TrailRenderer following Player
            GameObject trailGo = new GameObject("Layer2_WindTrail");
            trailGo.transform.SetParent(root.transform);
            trailGo.transform.localPosition = Vector3.zero;
            TrailRenderer tr = trailGo.AddComponent<TrailRenderer>();
            tr.sharedMaterial = m["WindTrail"];
            tr.time = 0.34f;
            tr.minVertexDistance = 0.1f;
            tr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.85f), new Keyframe(0.55f, 0.42f), new Keyframe(1f, 0.02f));
            tr.colorGradient = MakeGradient(
                new[] { (0f, new Color(0.6f, 1f, 1f)), (0.5f, new Color(0.2f, 0.95f, 0.9f)), (1f, new Color(0.08f, 0.55f, 0.8f)) },
                new[] { (0f, 0.95f), (0.6f, 0.65f), (1f, 0f) });
            tr.shadowCastingMode = ShadowCastingMode.Off;

            // Layer 3: Backward streaming ground dust puffs
            ParticleSystem dust = AddPs(root.transform, "Layer3_GroundDustStream", new Vector3(0f, -0.65f, -0.3f), Quaternion.Euler(0f, 180f, 0f), m["DustSmoke"]);
            ConfigureStream(dust, 0.32f, 0.45f, 0.72f, 3.5f, 6.5f, 0.55f, 1.05f, rate: 55f, Color.white);
            ConfigureConeShape(dust, 22f, 0.35f);
            SetSizeOverLifetime(dust, 0.55f, 1.5f);
            SetAlphaFadeOut(dust, 0.65f, 0f);

            // Layer 4: High-speed stretched cyan streaks rushing around Player
            ParticleSystem streaks = AddPs(root.transform, "Layer4_SpeedStreaks", new Vector3(0f, 0.1f, 0.6f), Quaternion.Euler(0f, 180f, 0f), m["WindStreak"]);
            ConfigureStream(streaks, 0.32f, 0.18f, 0.28f, 14f, 22f, 0.22f, 0.42f, rate: 85f, Color.white);
            ConfigureBoxShape(streaks, new Vector3(1.4f, 1.2f, 0.4f));
            SetAlphaFadeOut(streaks, 1f, 0f);
            ParticleSystemRenderer stR = streaks.GetComponent<ParticleSystemRenderer>();
            stR.renderMode = ParticleSystemRenderMode.Stretch;
            stR.lengthScale = 3.2f;

            // Layer 5: Dynamic cyan flash Point Light
            AddFlashLight(root.transform, "Layer5_LungeLight", new Vector3(0f, 0.3f, 0f), new Color(0.32f, 0.96f, 1f), 12f, 10f, 0.42f);
        }

        private static void BuildAreaShockwave(GameObject root, Dictionary<string, Material> m, Mesh rockMesh)
        {
            root.AddComponent<VfxAutoDestroy>().SetLifetime(2.4f);

            // Layer 1: Ground-aligned expanding & fast-spinning arcane rune ring
            ParticleSystem ring = AddPs(root.transform, "Layer1_MagicRuneRing", new Vector3(0f, 0.12f, 0f), Quaternion.Euler(90f, 0f, 0f), m["ShockRing"]);
            ConfigureOneShot(ring, 0.65f, 0.62f, 0f, 9.4f, Color.white, burstCount: 1);
            SetSizeOverLifetime(ring, 0.18f, 1.0f);
            SetRotationZ(ring, 140f);
            SetAlphaFadeOut(ring, 1f, 0f);
            ParticleSystemRenderer ringR = ring.GetComponent<ParticleSystemRenderer>();
            ringR.renderMode = ParticleSystemRenderMode.Billboard;
            ringR.alignment = ParticleSystemRenderSpace.Local;

            // Layer 2: Central erupting gold-white energy pillar
            ParticleSystem pillar = AddPs(root.transform, "Layer2_CenterEnergyPillar", new Vector3(0f, 0.35f, 0f), Quaternion.Euler(-90f, 0f, 0f), m["GoldBeam"]);
            ConfigureOneShot(pillar, 0.45f, 0.42f, 6.5f, 2.2f, Color.white, burstCount: 8);
            ConfigureConeShape(pillar, 8f, 0.45f);
            SetAlphaFadeOut(pillar, 1f, 0f);
            ParticleSystemRenderer pilR = pillar.GetComponent<ParticleSystemRenderer>();
            pilR.renderMode = ParticleSystemRenderMode.Stretch;
            pilR.lengthScale = 2.8f;

            // Layer 3: 3D flying rock debris chunks with gravity & tumble rotation
            ParticleSystem debris = AddPs(root.transform, "Layer3_FlyingRockDebris", new Vector3(0f, 0.2f, 0f), Quaternion.Euler(-90f, 0f, 0f), m["RockDebris"]);
            ConfigureBurstRange(debris, 1.3f, 0.75f, 1.25f, 6.5f, 12.5f, 0.14f, 0.34f, burstCount: 28, Color.white, gravity: 2.3f);
            ConfigureConeShape(debris, 58f, 0.7f);
            SetSizeOverLifetime(debris, 1f, 0.15f);
            ParticleSystem.RotationOverLifetimeModule rotMod = debris.rotationOverLifetime;
            rotMod.enabled = true;
            rotMod.separateAxes = true;
            rotMod.x = new ParticleSystem.MinMaxCurve(-360f * Mathf.Deg2Rad, 360f * Mathf.Deg2Rad);
            rotMod.y = new ParticleSystem.MinMaxCurve(-360f * Mathf.Deg2Rad, 360f * Mathf.Deg2Rad);
            rotMod.z = new ParticleSystem.MinMaxCurve(-360f * Mathf.Deg2Rad, 360f * Mathf.Deg2Rad);
            ParticleSystemRenderer debR = debris.GetComponent<ParticleSystemRenderer>();
            debR.renderMode = ParticleSystemRenderMode.Mesh;
            debR.mesh = rockMesh;

            // Layer 4: Expanding ground-hugging dust smoke ring
            ParticleSystem dust = AddPs(root.transform, "Layer4_GroundDustRing", new Vector3(0f, 0.25f, 0f), Quaternion.Euler(90f, 0f, 0f), m["DustSmoke"]);
            ConfigureBurstRange(dust, 1.2f, 0.65f, 1.15f, 6.5f, 9.5f, 0.9f, 1.7f, burstCount: 34, Color.white, gravity: -0.05f);
            ParticleSystem.ShapeModule dustShape = dust.shape;
            dustShape.shapeType = ParticleSystemShapeType.Circle;
            dustShape.radius = 0.6f;
            SetSizeOverLifetime(dust, 0.5f, 1.65f);
            SetAlphaFadeOut(dust, 0.75f, 0f);

            // Layer 5: Bright gold-white impact flash Point Light
            AddFlashLight(root.transform, "Layer5_ImpactLight", new Vector3(0f, 1.4f, 0f), new Color(1f, 0.88f, 0.50f), 18f, 15f, 0.48f);
        }

        private static void BuildHighLeap(GameObject root, Dictionary<string, Material> m)
        {
            root.AddComponent<VfxAutoDestroy>().SetLifetime(2.0f);

            // Layer 1: Double concentric air-compression rings at launch
            ParticleSystem rings = AddPs(root.transform, "Layer1_DoubleAirRing", new Vector3(0f, 0.1f, 0f), Quaternion.Euler(90f, 0f, 0f), m["LeapRing"]);
            ConfigureOneShot(rings, 0.55f, 0.52f, 0f, 5.2f, Color.white, burstCount: 1);
            ParticleSystem.EmissionModule rEm = rings.emission;
            rEm.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.0f, 1),
                new ParticleSystem.Burst(0.08f, 1)
            });
            SetSizeOverLifetime(rings, 0.22f, 1.15f);
            SetRotationZ(rings, 95f);
            SetAlphaFadeOut(rings, 1f, 0f);
            ParticleSystemRenderer rRen = rings.GetComponent<ParticleSystemRenderer>();
            rRen.renderMode = ParticleSystemRenderMode.Billboard;
            rRen.alignment = ParticleSystemRenderSpace.Local;

            // Layer 2: Rising spiral energy/feather streaks shooting skyward (uniform Constant velocity axes!)
            ParticleSystem spiral = AddPs(root.transform, "Layer2_SpiralFeatherStreaks", new Vector3(0f, 0.2f, 0f), Quaternion.Euler(-90f, 0f, 0f), m["LeapStreak"]);
            ConfigureBurstRange(spiral, 0.9f, 0.55f, 0.85f, 8f, 14f, 0.24f, 0.46f, burstCount: 30, Color.white, gravity: -0.2f);
            ParticleSystem.ShapeModule spShape = spiral.shape;
            spShape.shapeType = ParticleSystemShapeType.Circle;
            spShape.radius = 0.85f;
            SetUniformOrbitalVelocity(spiral, 0f, 0f, 0f, 0f, 5.5f, 0f);
            SetAlphaFadeOut(spiral, 1f, 0f);
            ParticleSystemRenderer spR = spiral.GetComponent<ParticleSystemRenderer>();
            spR.renderMode = ParticleSystemRenderMode.Stretch;
            spR.lengthScale = 3.0f;

            // Layer 3: Radial takeoff dust ring
            ParticleSystem dust = AddPs(root.transform, "Layer3_TakeoffDustPuff", new Vector3(0f, 0.15f, 0f), Quaternion.Euler(90f, 0f, 0f), m["DustSmoke"]);
            ConfigureBurstRange(dust, 0.9f, 0.5f, 0.85f, 3.8f, 6.0f, 0.65f, 1.15f, burstCount: 22, Color.white);
            ParticleSystem.ShapeModule dShape = dust.shape;
            dShape.shapeType = ParticleSystemShapeType.Circle;
            dShape.radius = 0.4f;
            SetSizeOverLifetime(dust, 0.5f, 1.45f);
            SetAlphaFadeOut(dust, 0.65f, 0f);

            // Layer 4: Updraft bright core glow
            ParticleSystem glow = AddPs(root.transform, "Layer4_CoreUpdraftGlow", new Vector3(0f, 0.6f, 0f), Quaternion.Euler(-90f, 0f, 0f), m["GoldBeam"]);
            ConfigureOneShot(glow, 0.45f, 0.42f, 4.5f, 2.5f, Color.white, burstCount: 4);
            SetSizeOverLifetime(glow, 0.5f, 1.3f);
            SetAlphaFadeOut(glow, 0.9f, 0f);

            // Layer 5: Sky-gold flash Point Light
            AddFlashLight(root.transform, "Layer5_LeapLight", new Vector3(0f, 1.0f, 0f), new Color(0.85f, 0.95f, 1f), 12f, 11f, 0.45f);
        }

        private static void BuildHealBurst(GameObject root, Dictionary<string, Material> m)
        {
            root.AddComponent<VfxAutoDestroy>().SetLifetime(2.6f);

            // Layer 1: Slow-rotating emerald magic circle under Player's feet
            ParticleSystem ring = AddPs(root.transform, "Layer1_EmeraldRuneCircle", new Vector3(0f, 0.08f, 0f), Quaternion.Euler(90f, 0f, 0f), m["HealRing"]);
            ConfigureOneShot(ring, 1.7f, 1.65f, 0f, 3.6f, Color.white, burstCount: 1);
            SetSizeOverLifetime(ring, 0.65f, 1.05f);
            SetRotationZ(ring, 48f);
            SetFadeInOut(ring, 0.15f, 0.72f, 1f);
            ParticleSystemRenderer rRen = ring.GetComponent<ParticleSystemRenderer>();
            rRen.renderMode = ParticleSystemRenderMode.Billboard;
            rRen.alignment = ParticleSystemRenderSpace.Local;

            // Layer 2: Soft translucent emerald light pillar descending from above
            ParticleSystem pillar = AddPs(root.transform, "Layer2_LightPillar", new Vector3(0f, 3.2f, 0f), Quaternion.Euler(90f, 0f, 0f), m["HealGlow"]);
            ConfigureStream(pillar, 1.25f, 0.75f, 1.0f, 2.2f, 3.0f, 1.6f, 2.2f, rate: 10f, new Color(0.75f, 1f, 0.85f, 0.45f));
            ConfigureConeShape(pillar, 2f, 0.35f);
            SetFadeInOut(pillar, 0.2f, 0.75f, 0.48f);
            ParticleSystemRenderer pilR = pillar.GetComponent<ParticleSystemRenderer>();
            pilR.renderMode = ParticleSystemRenderMode.Stretch;
            pilR.lengthScale = 3.2f;

            // Layer 3: Swirling emerald fireflies rising around Player (uniform Constant velocity axes!)
            ParticleSystem flies = AddPs(root.transform, "Layer3_SwirlFireflies", new Vector3(0f, 0.25f, 0f), Quaternion.Euler(-90f, 0f, 0f), m["HealGlow"]);
            ConfigureStream(flies, 1.35f, 0.9f, 1.4f, 1.8f, 3.0f, 0.18f, 0.36f, rate: 36f, Color.white);
            ParticleSystem.ShapeModule fShape = flies.shape;
            fShape.shapeType = ParticleSystemShapeType.Circle;
            fShape.radius = 1.15f;
            SetUniformOrbitalVelocity(flies, 0f, 0f, 0f, 0f, 3.6f, 0f);
            SetFadeInOut(flies, 0.15f, 0.75f, 1f);

            // Layer 4: Rising crisp white-emerald spark rays
            ParticleSystem sparks = AddPs(root.transform, "Layer4_RisingSparkRays", new Vector3(0f, 0.2f, 0f), Quaternion.Euler(-90f, 0f, 0f), m["HealSpark"]);
            ConfigureStream(sparks, 1.2f, 0.65f, 1.05f, 2.6f, 4.4f, 0.22f, 0.42f, rate: 26f, Color.white);
            ParticleSystem.ShapeModule sShape = sparks.shape;
            sShape.shapeType = ParticleSystemShapeType.Circle;
            sShape.radius = 1.0f;
            SetFadeInOut(sparks, 0.12f, 0.75f, 1f);
            ParticleSystemRenderer sRen = sparks.GetComponent<ParticleSystemRenderer>();
            sRen.renderMode = ParticleSystemRenderMode.Stretch;
            sRen.lengthScale = 2.2f;

            // Layer 5: Warm emerald healing Point Light
            AddFlashLight(root.transform, "Layer5_HealLight", new Vector3(0f, 1.3f, 0f), new Color(0.28f, 1f, 0.56f), 11f, 10f, 1.45f);
        }

        private static void BuildFlameNova(GameObject root, Dictionary<string, Material> m)
        {
            root.AddComponent<VfxAutoDestroy>().SetLifetime(3.0f);

            // Layer 1: Fast-expanding HDR orange-red fire rune ring hugging ground
            ParticleSystem ring = AddPs(root.transform, "Layer1_FireRingExpand", new Vector3(0f, 0.12f, 0f), Quaternion.Euler(90f, 0f, 0f), m["FlameRing"]);
            ConfigureOneShot(ring, 0.65f, 0.62f, 0f, 10.2f, Color.white, burstCount: 1);
            SetSizeOverLifetime(ring, 0.16f, 1.05f);
            SetRotationZ(ring, 120f);
            SetAlphaFadeOut(ring, 1f, 0f);
            ParticleSystemRenderer rRen = ring.GetComponent<ParticleSystemRenderer>();
            rRen.renderMode = ParticleSystemRenderMode.Billboard;
            rRen.alignment = ParticleSystemRenderSpace.Local;

            // Layer 2: Explosive fireball core transitioning white-yellow -> blazing orange -> deep crimson -> fade
            ParticleSystem fireCore = AddPs(root.transform, "Layer2_FireballCore", new Vector3(0f, 0.45f, 0f), Quaternion.Euler(-90f, 0f, 0f), m["FireCore"]);
            ConfigureBurstRange(fireCore, 1.0f, 0.45f, 0.85f, 4.5f, 9.5f, 1.1f, 2.2f, burstCount: 38, Color.white, gravity: -0.35f);
            ConfigureConeShape(fireCore, 72f, 0.65f);
            SetSizeOverLifetime(fireCore, 0.45f, 1.45f);
            ParticleSystem.ColorOverLifetimeModule fcCol = fireCore.colorOverLifetime;
            fcCol.enabled = true;
            fcCol.color = MakeGradient(
                new[]
                {
                    (0.0f, new Color(1.0f, 0.98f, 0.78f)),
                    (0.25f, new Color(1.0f, 0.54f, 0.10f)),
                    (0.65f, new Color(0.82f, 0.12f, 0.04f)),
                    (1.0f, new Color(0.25f, 0.05f, 0.03f))
                },
                new[] { (0.0f, 1.0f), (0.6f, 0.85f), (1.0f, 0.0f) });

            // Layer 3: Billowing charred dark smoke plume following the flame burst
            ParticleSystem smoke = AddPs(root.transform, "Layer3_DarkSmokePlume", new Vector3(0f, 0.35f, 0f), Quaternion.Euler(-90f, 0f, 0f), m["DarkSmoke"]);
            ConfigureBurstRange(smoke, 1.7f, 1.0f, 1.65f, 3.2f, 6.2f, 1.2f, 2.3f, burstCount: 28, Color.white, gravity: -0.18f);
            ConfigureConeShape(smoke, 68f, 0.8f);
            SetSizeOverLifetime(smoke, 0.55f, 1.75f);
            SetFadeInOut(smoke, 0.15f, 0.65f, 0.75f);

            // Layer 4: Slow-drifting rising embers floating high above the blast
            ParticleSystem embers = AddPs(root.transform, "Layer4_RisingEmbers", new Vector3(0f, 0.35f, 0f), Quaternion.Euler(-90f, 0f, 0f), m["Ember"]);
            ConfigureBurstRange(embers, 2.4f, 1.3f, 2.35f, 1.8f, 4.8f, 0.12f, 0.28f, burstCount: 65, Color.white, gravity: -0.22f);
            ParticleSystem.ShapeModule emShape = embers.shape;
            emShape.shapeType = ParticleSystemShapeType.Circle;
            emShape.radius = 3.8f;
            SetUniformOrbitalVelocity(embers, 0f, 0f, 0f, 0f, 0.8f, 0f);
            SetFadeInOut(embers, 0.08f, 0.72f, 1f);

            // Layer 5: Fierce flickering orange-red Point Light
            AddFlashLight(root.transform, "Layer5_FlameLight", new Vector3(0f, 1.6f, 0f), new Color(1f, 0.42f, 0.10f), 22f, 16f, 0.78f, flicker: 0.22f);
        }

        private static void BuildFrostSlow(GameObject root, Dictionary<string, Material> m, Mesh iceSpireMesh)
        {
            root.AddComponent<VfxAutoDestroy>().SetLifetime(2.8f);

            // Layer 1: Expanding crystalline frost rune ring hugging ground
            ParticleSystem ring = AddPs(root.transform, "Layer1_FrostHexRing", new Vector3(0f, 0.10f, 0f), Quaternion.Euler(90f, 0f, 0f), m["FrostRing"]);
            ConfigureOneShot(ring, 1.2f, 1.15f, 0f, 10.6f, Color.white, burstCount: 1);
            SetSizeOverLifetime(ring, 0.22f, 1.02f);
            SetRotationZ(ring, 45f);
            SetAlphaFadeOut(ring, 1f, 0f);
            ParticleSystemRenderer rRen = ring.GetComponent<ParticleSystemRenderer>();
            rRen.renderMode = ParticleSystemRenderMode.Billboard;
            rRen.alignment = ParticleSystemRenderSpace.Local;

            // Layer 2: Ring of 10 erupting 3D tapered hexagonal ice crystal spires rooted cleanly into ground
            GameObject spikesParent = new GameObject("Layer2_IceSpikes3D");
            spikesParent.transform.SetParent(root.transform);
            spikesParent.transform.localPosition = Vector3.zero;
            spikesParent.AddComponent<IceSpikeEruptAnimator>();
            for (int i = 0; i < 10; i++)
            {
                float angle = (i / 10f) * Mathf.PI * 2f;
                float radius = (i % 2 == 0) ? 2.1f : 3.5f;
                float height = (i % 2 == 0) ? 1.85f : 1.35f;
                float width = (i % 2 == 0) ? 0.42f : 0.34f;
                Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));

                GameObject spike = new GameObject($"IceSpike_{i}");
                spike.transform.SetParent(spikesParent.transform);
                spike.transform.localPosition = outward * radius + new Vector3(0f, -0.06f, 0f);
                spike.transform.localRotation = Quaternion.LookRotation(outward, Vector3.up) * Quaternion.Euler(16f, 0f, 0f);
                spike.transform.localScale = new Vector3(width, height, width);
                spike.AddComponent<MeshFilter>().sharedMesh = iceSpireMesh;
                MeshRenderer mr = spike.AddComponent<MeshRenderer>();
                mr.sharedMaterial = m["IceCrystal"];
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }

            // Layer 3: Ground-hugging freezing white-blue mist layer
            ParticleSystem mist = AddPs(root.transform, "Layer3_ColdMistLayer", new Vector3(0f, 0.25f, 0f), Quaternion.Euler(90f, 0f, 0f), m["FrostMist"]);
            ConfigureBurstRange(mist, 1.9f, 1.2f, 1.85f, 2.8f, 5.2f, 1.3f, 2.4f, burstCount: 34, Color.white);
            ParticleSystem.ShapeModule mShape = mist.shape;
            mShape.shapeType = ParticleSystemShapeType.Circle;
            mShape.radius = 1.2f;
            SetSizeOverLifetime(mist, 0.6f, 1.65f);
            SetFadeInOut(mist, 0.15f, 0.65f, 0.65f);

            // Layer 4: Shimmering diamond frost glitter sparks
            ParticleSystem glitter = AddPs(root.transform, "Layer4_IceGlitterSparks", new Vector3(0f, 0.4f, 0f), Quaternion.Euler(-90f, 0f, 0f), m["FrostSpark"]);
            ConfigureBurstRange(glitter, 1.7f, 0.8f, 1.6f, 1.5f, 4.2f, 0.16f, 0.34f, burstCount: 50, Color.white, gravity: 0.15f);
            ParticleSystem.ShapeModule gShape = glitter.shape;
            gShape.shapeType = ParticleSystemShapeType.Circle;
            gShape.radius = 4.4f;
            SetFadeInOut(glitter, 0.1f, 0.72f, 1f);

            // Layer 5: Icy cyan dynamic Point Light
            AddFlashLight(root.transform, "Layer5_FrostLight", new Vector3(0f, 1.5f, 0f), new Color(0.32f, 0.88f, 1f), 16f, 14f, 0.95f);
        }

        private static void BuildBurnDebuff(GameObject root, Dictionary<string, Material> m)
        {
            // Looping flame aura clinging to burning enemy for 3 seconds
            ParticleSystem flames = AddPs(root.transform, "Layer1_BodyFlames", Vector3.zero, Quaternion.Euler(-90f, 0f, 0f), m["FireCore"]);
            ConfigureStream(flames, 1.0f, 0.38f, 0.62f, 1.2f, 2.4f, 0.42f, 0.78f, rate: 26f, Color.white, loop: true);
            ConfigureConeShape(flames, 25f, 0.42f);
            SetSizeOverLifetime(flames, 0.75f, 0.2f);
            SetAlphaFadeOut(flames, 0.95f, 0f);

            ParticleSystem embers = AddPs(root.transform, "Layer2_RisingEmbers", Vector3.zero, Quaternion.Euler(-90f, 0f, 0f), m["Ember"]);
            ConfigureStream(embers, 1.0f, 0.55f, 0.95f, 1.8f, 3.2f, 0.10f, 0.22f, rate: 20f, Color.white, loop: true);
            ConfigureConeShape(embers, 32f, 0.48f);
            SetAlphaFadeOut(embers, 1f, 0f);

            GameObject lightGo = new GameObject("Layer3_BurnGlowLight");
            lightGo.transform.SetParent(root.transform);
            lightGo.transform.localPosition = Vector3.up * 0.4f;
            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.42f, 0.08f);
            l.intensity = 4.5f;
            l.range = 4.5f;
        }

        private static void BuildFrostDebuff(GameObject root, Dictionary<string, Material> m, Mesh iceSpireMesh)
        {
            // 6 glowing mini tapered ice crystal spires encircling the slowed enemy's feet
            GameObject crystals = new GameObject("Layer1_FootIceCrystals");
            crystals.transform.SetParent(root.transform);
            crystals.transform.localPosition = Vector3.zero;
            for (int i = 0; i < 6; i++)
            {
                float a = (i / 6f) * Mathf.PI * 2f;
                Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                GameObject shard = new GameObject($"FrostCrystal_{i}");
                shard.transform.SetParent(crystals.transform);
                shard.transform.localPosition = outward * 0.58f;
                shard.transform.localRotation = Quaternion.LookRotation(outward, Vector3.up) * Quaternion.Euler(18f, 0f, 0f);
                shard.transform.localScale = new Vector3(0.24f, 0.72f, 0.24f);
                shard.AddComponent<MeshFilter>().sharedMesh = iceSpireMesh;
                MeshRenderer mr = shard.AddComponent<MeshRenderer>();
                mr.sharedMaterial = m["IceCrystal"];
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }

            ParticleSystem mist = AddPs(root.transform, "Layer2_ChillMist", new Vector3(0f, 0.25f, 0f), Quaternion.Euler(-90f, 0f, 0f), m["FrostMist"]);
            ConfigureStream(mist, 1.0f, 0.65f, 1.0f, 0.4f, 0.9f, 0.55f, 0.95f, rate: 12f, Color.white, loop: true);
            ParticleSystem.ShapeModule mShape = mist.shape;
            mShape.shapeType = ParticleSystemShapeType.Circle;
            mShape.radius = 0.6f;
            SetFadeInOut(mist, 0.2f, 0.7f, 0.55f);

            ParticleSystem glitter = AddPs(root.transform, "Layer3_FrostGlitter", new Vector3(0f, 0.65f, 0f), Quaternion.Euler(-90f, 0f, 0f), m["FrostSpark"]);
            ConfigureStream(glitter, 1.0f, 0.5f, 0.85f, 0.5f, 1.3f, 0.10f, 0.20f, rate: 14f, Color.white, loop: true);
            ConfigureBoxShape(glitter, new Vector3(0.9f, 0.9f, 0.9f));
            SetAlphaFadeOut(glitter, 1f, 0f);
        }

        private static void BuildHitSpark(GameObject root, Dictionary<string, Material> m)
        {
            root.AddComponent<VfxAutoDestroy>().SetLifetime(0.85f);

            // Sharp stretched HDR sparks
            ParticleSystem sparks = AddPs(root.transform, "Layer1_SharpSparks", Vector3.zero, Quaternion.identity, m["HitSpark"]);
            ConfigureBurstRange(sparks, 0.45f, 0.16f, 0.34f, 5.5f, 12.5f, 0.12f, 0.28f, burstCount: 22, Color.white, gravity: 0.9f);
            ParticleSystem.ShapeModule sh = sparks.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.12f;
            SetAlphaFadeOut(sparks, 1f, 0f);
            ParticleSystemRenderer spR = sparks.GetComponent<ParticleSystemRenderer>();
            spR.renderMode = ParticleSystemRenderMode.Stretch;
            spR.lengthScale = 2.6f;

            // Hot white-gold flash core
            ParticleSystem flash = AddPs(root.transform, "Layer2_ImpactFlashCore", Vector3.zero, Quaternion.identity, m["HitGlow"]);
            ConfigureOneShot(flash, 0.22f, 0.18f, 0f, 1.65f, Color.white, burstCount: 1);
            SetSizeOverLifetime(flash, 0.4f, 1.1f);
            SetAlphaFadeOut(flash, 1f, 0f);

            // Crisp micro-puff
            ParticleSystem puff = AddPs(root.transform, "Layer3_ImpactDust", Vector3.zero, Quaternion.identity, m["DustSmoke"]);
            ConfigureBurstRange(puff, 0.45f, 0.25f, 0.4f, 1.2f, 2.6f, 0.32f, 0.55f, burstCount: 6, Color.white);
            SetSizeOverLifetime(puff, 0.5f, 1.35f);
            SetAlphaFadeOut(puff, 0.55f, 0f);

            AddFlashLight(root.transform, "Layer4_HitFlashLight", Vector3.zero, new Color(1f, 0.78f, 0.32f), 10f, 6.5f, 0.14f);
        }

        private static void BuildMeleeSlashTrail(GameObject root, Dictionary<string, Material> m)
        {
            MeleeSlashTrailEffect ctrl = root.AddComponent<MeleeSlashTrailEffect>();

            GameObject tip = new GameObject("BladeTip");
            tip.transform.SetParent(root.transform);
            tip.transform.localPosition = new Vector3(-1.2f, 0f, 0.8f);

            TrailRenderer tr = tip.AddComponent<TrailRenderer>();
            tr.sharedMaterial = m["MeleeTrail"];
            tr.time = 0.18f;
            tr.minVertexDistance = 0.06f;
            tr.emitting = false;
            tr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.42f), new Keyframe(0.45f, 0.28f), new Keyframe(1f, 0.01f));
            tr.colorGradient = MakeGradient(
                new[] { (0f, new Color(1f, 0.98f, 0.82f)), (0.5f, new Color(1f, 0.78f, 0.28f)), (1f, new Color(0.95f, 0.42f, 0.10f)) },
                new[] { (0f, 1f), (0.65f, 0.65f), (1f, 0f) });
            tr.shadowCastingMode = ShadowCastingMode.Off;

            // Crisp tiny spark burst along slash edge
            ParticleSystem edgeSparks = AddPs(tip.transform, "SlashEdgeSparks", Vector3.zero, Quaternion.identity, m["HitSpark"]);
            ConfigureStream(edgeSparks, 0.15f, 0.14f, 0.24f, 1.2f, 2.8f, 0.08f, 0.16f, rate: 90f, Color.white);
            SetAlphaFadeOut(edgeSparks, 1f, 0f);
            ParticleSystemRenderer r = edgeSparks.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 2.0f;

            SerializedObject so = new SerializedObject(ctrl);
            SerializedProperty prop = so.FindProperty("bladeTip");
            if (prop != null) prop.objectReferenceValue = tip.transform;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // =====================================================================
        // PART 4: BLOOM TUNING & PREFAB / SCENE WIRING
        // =====================================================================

        private static void TuneVolumeBloom()
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                return;
            }

            if (!profile.TryGet(out Bloom bloom))
            {
                bloom = profile.Add<Bloom>(true);
            }

            bloom.active = true;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 0.90f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.68f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.68f;

            EditorUtility.SetDirty(profile);
        }

        private static void WirePlayerPrefab(Dictionary<string, GameObject> prefabs)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath) == null)
            {
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                SkillVFXController vfxCtrl = root.GetComponent<SkillVFXController>();
                if (vfxCtrl == null) vfxCtrl = root.AddComponent<SkillVFXController>();
                AssignSkillVfxFields(vfxCtrl, prefabs);

                MovementComboDetector combo = root.GetComponent<MovementComboDetector>();
                if (combo != null)
                {
                    SerializedObject cso = new SerializedObject(combo);
                    SetObjProp(cso, "skillVfx", vfxCtrl);
                    ClearLegacyEquippedSkillsIfNeeded(cso);
                    cso.ApplyModifiedPropertiesWithoutUndo();
                }

                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void WireEnemyPrefab(Dictionary<string, GameObject> prefabs)
        {
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs" });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(path)) continue;

                GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset == null || asset.GetComponent<EnemyController>() == null) continue;

                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    EnemyController enemy = root.GetComponent<EnemyController>();
                    if (enemy != null)
                    {
                        if (prefabs != null && prefabs.ContainsKey("BurnDebuff") && prefabs.ContainsKey("FrostDebuff"))
                        {
                            SerializedObject eso = new SerializedObject(enemy);
                            SetObjProp(eso, "burnDebuffPrefab", prefabs["BurnDebuff"]);
                            SetObjProp(eso, "frostDebuffPrefab", prefabs["FrostDebuff"]);
                            eso.ApplyModifiedPropertiesWithoutUndo();
                        }

                        if (root.GetComponent<ElementalStatusHandler>() == null)
                        {
                            root.AddComponent<ElementalStatusHandler>();
                        }
                    }

                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
        }

        private static void WireActiveScene(Dictionary<string, GameObject> prefabs)
        {
            GameObject player = GameObject.Find("Player");
            if (player != null)
            {
                SkillVFXController vfxCtrl = player.GetComponent<SkillVFXController>();
                if (vfxCtrl == null) vfxCtrl = player.AddComponent<SkillVFXController>();
                AssignSkillVfxFields(vfxCtrl, prefabs);

                MovementComboDetector combo = player.GetComponent<MovementComboDetector>();
                if (combo != null)
                {
                    SerializedObject cso = new SerializedObject(combo);
                    SetObjProp(cso, "skillVfx", vfxCtrl);
                    ClearLegacyEquippedSkillsIfNeeded(cso);
                    cso.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            // Ensure every EnemyController in the active scene has ElementalStatusHandler
            EnemyController[] enemies = UnityEngine.Object.FindObjectsByType<EnemyController>(FindObjectsInactive.Include);
            for (int i = 0; i < enemies.Length; i++)
            {
                if (enemies[i] != null && enemies[i].GetComponent<ElementalStatusHandler>() == null)
                {
                    enemies[i].gameObject.AddComponent<ElementalStatusHandler>();
                    EditorUtility.SetDirty(enemies[i].gameObject);
                }
            }

            // Ensure VfxFeedbackManager & HitStopManager exist on FeedbackSystems in open scene
            GameObject feedbackGo = GameObject.Find("FeedbackSystems");
            if (feedbackGo == null)
            {
                feedbackGo = new GameObject("FeedbackSystems");
            }

            VfxFeedbackManager vfxMgr = feedbackGo.GetComponent<VfxFeedbackManager>();
            if (vfxMgr == null) vfxMgr = feedbackGo.AddComponent<VfxFeedbackManager>();
            if (prefabs != null && prefabs.ContainsKey("HitSpark"))
            {
                SerializedObject vso = new SerializedObject(vfxMgr);
                SetObjProp(vso, "hitSparkPrefab", prefabs["HitSpark"]);
                SetObjProp(vso, "shockwavePrefab", prefabs["AreaShockwave"]);
                SetObjProp(vso, "lungeDashPrefab", prefabs["ForwardLunge"]);
                SetObjProp(vso, "healPrefab", prefabs["HealBurst"]);
                vso.ApplyModifiedPropertiesWithoutUndo();
            }

            if (feedbackGo.GetComponent<HitStopManager>() == null)
            {
                feedbackGo.AddComponent<HitStopManager>();
            }

            // Ensure active scene's Global Volume references the tuned profile
            Volume vol = UnityEngine.Object.FindAnyObjectByType<Volume>();
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (vol != null && profile != null)
            {
                vol.sharedProfile = profile;
                EditorUtility.SetDirty(vol);
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
        }

        public static void WireMultiElementalAssets()
        {
            Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>
            {
                ["ForwardLunge"] = AssetDatabase.LoadAssetAtPath<GameObject>($"{VfxPrefabDir}/VFX_ForwardLunge.prefab"),
                ["AreaShockwave"] = AssetDatabase.LoadAssetAtPath<GameObject>($"{VfxPrefabDir}/VFX_AreaShockwave.prefab"),
                ["HighLeap"] = AssetDatabase.LoadAssetAtPath<GameObject>($"{VfxPrefabDir}/VFX_HighLeap.prefab"),
                ["HealBurst"] = AssetDatabase.LoadAssetAtPath<GameObject>($"{VfxPrefabDir}/VFX_HealBurst.prefab"),
                ["FlameNova"] = AssetDatabase.LoadAssetAtPath<GameObject>($"{VfxPrefabDir}/VFX_FlameNova.prefab"),
                ["FrostSlow"] = AssetDatabase.LoadAssetAtPath<GameObject>($"{VfxPrefabDir}/VFX_FrostSlow.prefab"),
                ["BurnDebuff"] = AssetDatabase.LoadAssetAtPath<GameObject>($"{VfxPrefabDir}/VFX_BurnDebuff.prefab"),
                ["FrostDebuff"] = AssetDatabase.LoadAssetAtPath<GameObject>($"{VfxPrefabDir}/VFX_FrostDebuff.prefab"),
                ["HitSpark"] = AssetDatabase.LoadAssetAtPath<GameObject>($"{VfxPrefabDir}/VFX_HitSpark.prefab"),
                ["MeleeSlashTrail"] = AssetDatabase.LoadAssetAtPath<GameObject>($"{VfxPrefabDir}/VFX_MeleeSlashTrail.prefab")
            };

            WirePlayerPrefab(prefabs);
            WireEnemyPrefab(prefabs);
            WireActiveScene(prefabs);
            AssetDatabase.SaveAssets();
        }

        private static void ClearLegacyEquippedSkillsIfNeeded(SerializedObject comboSo)
        {
            SerializedProperty prop = comboSo.FindProperty("equippedSkills");
            if (prop == null || !prop.isArray || prop.arraySize == 0) return;

            bool hasLegacy = false;
            for (int i = 0; i < prop.arraySize; i++)
            {
                SerializedProperty elem = prop.GetArrayElementAtIndex(i);
                SerializedProperty isElem = elem.FindPropertyRelative("isElementalSkill");
                if (isElem == null || !isElem.boolValue)
                {
                    hasLegacy = true;
                    break;
                }
            }

            if (hasLegacy)
            {
                prop.ClearArray();
            }
        }

        private static void AssignSkillVfxFields(SkillVFXController ctrl, Dictionary<string, GameObject> p)
        {
            SerializedObject so = new SerializedObject(ctrl);
            if (p != null)
            {
                if (p.TryGetValue("ForwardLunge", out GameObject g0) && g0 != null) SetObjProp(so, "vfxForwardLunge", g0);
                if (p.TryGetValue("AreaShockwave", out GameObject g1) && g1 != null) SetObjProp(so, "vfxAreaShockwave", g1);
                if (p.TryGetValue("HighLeap", out GameObject g2) && g2 != null) SetObjProp(so, "vfxHighLeap", g2);
                if (p.TryGetValue("HealBurst", out GameObject g3) && g3 != null) SetObjProp(so, "vfxHealBurst", g3);
                if (p.TryGetValue("FlameNova", out GameObject g4) && g4 != null) SetObjProp(so, "vfxFlameNova", g4);
                if (p.TryGetValue("FrostSlow", out GameObject g5) && g5 != null) SetObjProp(so, "vfxFrostSlow", g5);
                if (p.TryGetValue("HitSpark", out GameObject g6) && g6 != null) SetObjProp(so, "vfxHitSpark", g6);
                if (p.TryGetValue("BurnDebuff", out GameObject g7) && g7 != null) SetObjProp(so, "vfxBurnDebuff", g7);
                if (p.TryGetValue("FrostDebuff", out GameObject g8) && g8 != null) SetObjProp(so, "vfxFrostDebuff", g8);
                if (p.TryGetValue("MeleeSlashTrail", out GameObject g9) && g9 != null) SetObjProp(so, "vfxMeleeSlashTrail", g9);
            }

            SetObjProp(so, "texSoftGlow", AssetDatabase.LoadAssetAtPath<Texture2D>($"{VfxTexDir}/Tex_VFX_SoftGlow.png"));
            SetObjProp(so, "texSparkStreak", AssetDatabase.LoadAssetAtPath<Texture2D>($"{VfxTexDir}/Tex_VFX_SparkStreak.png"));
            SetObjProp(so, "texMagicRing", AssetDatabase.LoadAssetAtPath<Texture2D>($"{VfxTexDir}/Tex_VFX_MagicRing.png"));
            SetObjProp(so, "texSmokePuff", AssetDatabase.LoadAssetAtPath<Texture2D>($"{VfxTexDir}/Tex_VFX_SmokePuff.png"));
            SetObjProp(so, "meshCrystalSpire", AssetDatabase.LoadAssetAtPath<Mesh>($"{VfxPrefabDir}/Mesh_IceCrystalSpire.asset"));

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(ctrl);
        }

        // =====================================================================
        // PARTICLE BUILDER HELPERS (STRICTLY UNIFORM CURVE MODES)
        // =====================================================================

        private static ParticleSystem AddPs(Transform parent, string name, Vector3 localPos, Quaternion localRot, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = true;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 0f;

            ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        private static void ConfigureOneShot(ParticleSystem ps, float duration, float life, float speed, float size, Color color, short burstCount)
        {
            ParticleSystem.MainModule main = ps.main;
            main.duration = duration;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size);
            main.startColor = new ParticleSystem.MinMaxGradient(color);

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, burstCount) });
        }

        private static void ConfigureBurstRange(
            ParticleSystem ps,
            float duration,
            float lifeMin,
            float lifeMax,
            float speedMin,
            float speedMax,
            float sizeMin,
            float sizeMax,
            short burstCount,
            Color color,
            float gravity = 0f)
        {
            ParticleSystem.MainModule main = ps.main;
            main.duration = duration;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = new ParticleSystem.MinMaxGradient(color);
            main.gravityModifier = new ParticleSystem.MinMaxCurve(gravity);

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, burstCount) });
        }

        private static void ConfigureStream(
            ParticleSystem ps,
            float duration,
            float lifeMin,
            float lifeMax,
            float speedMin,
            float speedMax,
            float sizeMin,
            float sizeMax,
            float rate,
            Color color,
            bool loop = false)
        {
            ParticleSystem.MainModule main = ps.main;
            main.duration = duration;
            main.loop = loop;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = new ParticleSystem.MinMaxGradient(color);

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = rate;
        }

        private static void ConfigureConeShape(ParticleSystem ps, float angle, float radius)
        {
            ParticleSystem.ShapeModule s = ps.shape;
            s.enabled = true;
            s.shapeType = ParticleSystemShapeType.Cone;
            s.angle = angle;
            s.radius = radius;
        }

        private static void ConfigureBoxShape(ParticleSystem ps, Vector3 scale)
        {
            ParticleSystem.ShapeModule s = ps.shape;
            s.enabled = true;
            s.shapeType = ParticleSystemShapeType.Box;
            s.scale = scale;
        }

        private static void SetUniformOrbitalVelocity(ParticleSystem ps, float vx, float vy, float vz, float ox, float oy, float oz)
        {
            // Keep EVERY axis in Constant mode so Unity never throws 'Particle Velocity curves must all be in the same mode'
            ParticleSystem.VelocityOverLifetimeModule vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.space = ParticleSystemSimulationSpace.Local;
            vol.x = new ParticleSystem.MinMaxCurve(vx);
            vol.y = new ParticleSystem.MinMaxCurve(vy);
            vol.z = new ParticleSystem.MinMaxCurve(vz);
            vol.orbitalX = new ParticleSystem.MinMaxCurve(ox);
            vol.orbitalY = new ParticleSystem.MinMaxCurve(oy);
            vol.orbitalZ = new ParticleSystem.MinMaxCurve(oz);
            vol.radial = new ParticleSystem.MinMaxCurve(0f);
            vol.speedModifier = new ParticleSystem.MinMaxCurve(1f);
        }

        private static void SetSizeOverLifetime(ParticleSystem ps, float startMult, float endMult)
        {
            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, startMult), new Keyframe(1f, endMult)));
        }

        private static void SetRotationZ(ParticleSystem ps, float degPerSec)
        {
            ParticleSystem.RotationOverLifetimeModule rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.z = new ParticleSystem.MinMaxCurve(degPerSec * Mathf.Deg2Rad);
        }

        private static void SetAlphaFadeOut(ParticleSystem ps, float startAlpha, float endAlpha)
        {
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeGradient(
                new[] { (0f, Color.white), (1f, Color.white) },
                new[] { (0f, startAlpha), (0.65f, startAlpha * 0.72f), (1f, endAlpha) });
        }

        private static void SetFadeInOut(ParticleSystem ps, float fadeInEnd, float fadeOutStart, float peakAlpha)
        {
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeGradient(
                new[] { (0f, Color.white), (1f, Color.white) },
                new[] { (0f, 0f), (fadeInEnd, peakAlpha), (fadeOutStart, peakAlpha), (1f, 0f) });
        }

        private static void AddFlashLight(Transform parent, string name, Vector3 localPos, Color color, float peakIntensity, float range, float duration, float flicker = 0f)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent);
            go.transform.localPosition = localPos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = peakIntensity;
            l.range = range;
            l.shadows = LightShadows.None;

            LightFlashFade fade = go.AddComponent<LightFlashFade>();
            fade.Configure(peakIntensity, duration, color, range, flicker);
        }

        private static Gradient MakeGradient((float t, Color c)[] colorKeys, (float t, float a)[] alphaKeys)
        {
            Gradient g = new Gradient();
            GradientColorKey[] ck = new GradientColorKey[colorKeys.Length];
            for (int i = 0; i < colorKeys.Length; i++) ck[i] = new GradientColorKey(colorKeys[i].c, colorKeys[i].t);
            GradientAlphaKey[] ak = new GradientAlphaKey[alphaKeys.Length];
            for (int i = 0; i < alphaKeys.Length; i++) ak[i] = new GradientAlphaKey(alphaKeys[i].a, alphaKeys[i].t);
            g.SetKeys(ck, ak);
            return g;
        }

        private static GameObject SavePrefab(string path, Action<GameObject> build)
        {
            GameObject temp = new GameObject(Path.GetFileNameWithoutExtension(path));
            build(temp);
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp, path);
            UnityEngine.Object.DestroyImmediate(temp);
            return saved;
        }

        private static Mesh CreateOrLoadIceCrystalMesh()
        {
            string meshPath = $"{VfxPrefabDir}/Mesh_IceCrystalSpire.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null)
            {
                return existing;
            }

            // Faceted 6-sided tapered crystal spire with base at y=0 and razor tip at y=1
            const int sides = 6;
            List<Vector3> verts = new List<Vector3>();
            List<int> tris = new List<int>();
            Vector3 tip = new Vector3(0f, 1.0f, 0f);
            Vector3 baseCenter = Vector3.zero;

            for (int i = 0; i < sides; i++)
            {
                float a0 = (i / (float)sides) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)sides) * Mathf.PI * 2f;
                Vector3 b0 = new Vector3(Mathf.Cos(a0) * 0.5f, 0f, Mathf.Sin(a0) * 0.5f);
                Vector3 b1 = new Vector3(Mathf.Cos(a1) * 0.5f, 0f, Mathf.Sin(a1) * 0.5f);
                Vector3 m0 = new Vector3(Mathf.Cos(a0) * 0.34f, 0.55f, Mathf.Sin(a0) * 0.34f);
                Vector3 m1 = new Vector3(Mathf.Cos(a1) * 0.34f, 0.55f, Mathf.Sin(a1) * 0.34f);

                // Lower facet quad (flat-shaded per face for sharp crystalline glints)
                int idx = verts.Count;
                verts.Add(b0); verts.Add(m0); verts.Add(m1); verts.Add(b1);
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);

                // Upper pyramid facet to razor tip
                int idx2 = verts.Count;
                verts.Add(m0); verts.Add(tip); verts.Add(m1);
                tris.Add(idx2); tris.Add(idx2 + 1); tris.Add(idx2 + 2);

                // Bottom cap
                int idx3 = verts.Count;
                verts.Add(baseCenter); verts.Add(b0); verts.Add(b1);
                tris.Add(idx3); tris.Add(idx3 + 1); tris.Add(idx3 + 2);
            }

            Mesh mesh = new Mesh { name = "Mesh_IceCrystalSpire" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, meshPath);
            return mesh;
        }

        private static Mesh GetPrimitiveMesh(PrimitiveType type)
        {
            GameObject tmp = GameObject.CreatePrimitive(type);
            Mesh mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            UnityEngine.Object.DestroyImmediate(tmp);
            return mesh;
        }

        private static Color Hdr(Color sdr, float intensity)
        {
            return new Color(sdr.r * intensity, sdr.g * intensity, sdr.b * intensity, 1f);
        }

        private static void EnsureDirs()
        {
            string[] dirs = { VfxTexDir, VfxMatDir, VfxPrefabDir };
            foreach (string d in dirs)
            {
                if (!Directory.Exists(d)) Directory.CreateDirectory(d);
            }
        }

        private static void SetObjProp(SerializedObject so, string propName, UnityEngine.Object val)
        {
            SerializedProperty p = so.FindProperty(propName);
            if (p != null) p.objectReferenceValue = val;
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float Fbm(float x, float y, int octaves)
        {
            float v = 0f;
            float amp = 0.5f;
            float freq = 1f;
            float norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                v += Mathf.PerlinNoise(x * freq, y * freq) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2.04f;
            }
            return v / Mathf.Max(0.0001f, norm);
        }
    }
}
#endif
