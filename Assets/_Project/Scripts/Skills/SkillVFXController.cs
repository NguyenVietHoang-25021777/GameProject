using System.Collections.Generic;
using UnityEngine;
using GameProject.Feedback;

namespace GameProject.Skills
{
    /// <summary>
    /// Centralized multi-layer URP HDR VFX spawner attached to Player alongside MovementComboDetector.
    /// Supports all 6 SkillEffectType prefabs, persistent Burn/Frost enemy debuffs, melee HDR slash trails,
    /// upgraded hit sparks, and 2-effect Combo Synergy tinting + landing/dash climax impacts.
    /// </summary>
    public class SkillVFXController : MonoBehaviour
    {
        public static SkillVFXController Instance { get; private set; }

        [Header("6 Core Skill Multi-Layer VFX Prefabs")]
        [SerializeField] private GameObject vfxForwardLunge;
        [SerializeField] private GameObject vfxAreaShockwave;
        [SerializeField] private GameObject vfxHighLeap;
        [SerializeField] private GameObject vfxHealBurst;
        [SerializeField] private GameObject vfxFlameNova;
        [SerializeField] private GameObject vfxFrostSlow;

        [Header("Combat & Status Debuff VFX Prefabs")]
        [SerializeField] private GameObject vfxHitSpark;
        [SerializeField] private GameObject vfxBurnDebuff;
        [SerializeField] private GameObject vfxFrostDebuff;
        [SerializeField] private GameObject vfxMeleeSlashTrail;

        [Header("Shared VFX Textures & Meshes (Used by ElementalVFXFactory)")]
        [SerializeField] private Texture2D texSoftGlow;
        [SerializeField] private Texture2D texSparkStreak;
        [SerializeField] private Texture2D texMagicRing;
        [SerializeField] private Texture2D texSmokePuff;
        [SerializeField] private Mesh meshCrystalSpire;

        private bool _flipNextMeleeSlash;

        public GameObject BurnDebuffPrefab => vfxBurnDebuff;
        public GameObject FrostDebuffPrefab => vfxFrostDebuff;
        public GameObject HitSparkPrefab => vfxHitSpark;
        public Texture2D TexSoftGlow => texSoftGlow;
        public Texture2D TexSparkStreak => texSparkStreak;
        public Texture2D TexMagicRing => texMagicRing;
        public Texture2D TexSmokePuff => texSmokePuff;
        public Mesh MeshCrystalSpire => meshCrystalSpire;

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public static SkillVFXController Resolve()
        {
            return Instance != null ? Instance : FindAnyObjectByType<SkillVFXController>();
        }

        public bool HasAllCoreSkillPrefabs =>
            vfxForwardLunge != null &&
            vfxAreaShockwave != null &&
            vfxHighLeap != null &&
            vfxHealBurst != null &&
            vfxFlameNova != null &&
            vfxFrostSlow != null;

        public static Color? GetSynergyElementColor(IReadOnlyList<SkillEffectType> effects)
        {
            if (effects == null || effects.Count < 2)
            {
                return null;
            }

            for (int i = 0; i < effects.Count; i++)
            {
                if (effects[i] == SkillEffectType.FlameNova)
                {
                    return new Color(3.8f, 1.05f, 0.18f, 1f);
                }
            }

            for (int i = 0; i < effects.Count; i++)
            {
                if (effects[i] == SkillEffectType.FrostSlow)
                {
                    return new Color(0.35f, 2.3f, 3.8f, 1f);
                }
            }

            for (int i = 0; i < effects.Count; i++)
            {
                if (effects[i] == SkillEffectType.AreaShockwave)
                {
                    return new Color(3.4f, 2.6f, 0.75f, 1f);
                }
            }

            for (int i = 0; i < effects.Count; i++)
            {
                if (effects[i] == SkillEffectType.HealBurst)
                {
                    return new Color(0.45f, 3.2f, 1.35f, 1f);
                }
            }

            return null;
        }

        public GameObject SpawnForwardLunge(Transform caster, Color? synergyHdrColor = null)
        {
            if (caster == null) return null;
            if (vfxForwardLunge == null)
            {
                SkillVisualEffect.SpawnLungeBurst(caster);
                return null;
            }

            Quaternion facing = caster.rotation;
            GameObject instance = Instantiate(vfxForwardLunge, caster.position + Vector3.up * 0.85f, facing, caster);

            // Detach takeoff back shockwave ring so it stays anchored at launch position
            Transform takeoffRing = instance.transform.Find("Layer1_BackShockRing");
            if (takeoffRing != null)
            {
                takeoffRing.SetParent(null, worldPositionStays: true);
                VfxAutoDestroy ringCleanup = takeoffRing.gameObject.AddComponent<VfxAutoDestroy>();
                ringCleanup.SetLifetime(1.2f);
            }

            if (synergyHdrColor.HasValue)
            {
                ApplySynergyTint(instance, synergyHdrColor.Value);
                if (takeoffRing != null)
                {
                    ApplySynergyTint(takeoffRing.gameObject, synergyHdrColor.Value);
                }
            }

            PlayAllParticles(instance);
            return instance;
        }

        public GameObject SpawnAreaShockwave(Vector3 origin, float scaleMultiplier = 1f)
        {
            if (vfxAreaShockwave == null)
            {
                SkillVisualEffect.SpawnShockwave(origin, 4.5f * scaleMultiplier);
                return null;
            }

            GameObject instance = Instantiate(vfxAreaShockwave, origin + new Vector3(0f, 0.08f, 0f), Quaternion.identity);
            if (!Mathf.Approximately(scaleMultiplier, 1f))
            {
                instance.transform.localScale = Vector3.one * scaleMultiplier;
            }

            PlayAllParticles(instance);
            return instance;
        }

        public GameObject SpawnHighLeapTakeoff(Transform caster, Color? synergyHdrColor = null)
        {
            if (caster == null) return null;
            if (vfxHighLeap == null)
            {
                SkillVisualEffect.SpawnHighLeapRing(caster.position);
                return null;
            }

            GameObject instance = Instantiate(vfxHighLeap, caster.position + new Vector3(0f, 0.08f, 0f), caster.rotation);
            if (synergyHdrColor.HasValue)
            {
                ApplySynergyTint(instance, synergyHdrColor.Value);
            }

            PlayAllParticles(instance);
            return instance;
        }

        public GameObject SpawnLeapLanding(Vector3 origin, float scaleMultiplier = 0.82f)
        {
            if (vfxAreaShockwave == null)
            {
                SkillVisualEffect.SpawnHighLeapRing(origin);
                return null;
            }

            GameObject instance = Instantiate(vfxAreaShockwave, origin + new Vector3(0f, 0.06f, 0f), Quaternion.identity);
            instance.transform.localScale = Vector3.one * Mathf.Max(0.45f, scaleMultiplier);
            PlayAllParticles(instance);
            return instance;
        }

        public GameObject SpawnHealBurst(Transform caster)
        {
            if (caster == null) return null;
            if (vfxHealBurst == null)
            {
                SkillVisualEffect.SpawnHealBurst(caster);
                return null;
            }

            GameObject instance = Instantiate(vfxHealBurst, caster.position + new Vector3(0f, 0.08f, 0f), Quaternion.identity, caster);
            PlayAllParticles(instance);
            return instance;
        }

        public GameObject SpawnFlameNova(Vector3 origin, float scaleMultiplier = 1f)
        {
            if (vfxFlameNova == null)
            {
                SkillVisualEffect.SpawnFlameNova(origin, 4.8f * scaleMultiplier);
                return null;
            }

            GameObject instance = Instantiate(vfxFlameNova, origin + new Vector3(0f, 0.1f, 0f), Quaternion.identity);
            if (!Mathf.Approximately(scaleMultiplier, 1f))
            {
                instance.transform.localScale = Vector3.one * scaleMultiplier;
            }

            PlayAllParticles(instance);
            return instance;
        }

        public GameObject SpawnFrostSlow(Vector3 origin, float scaleMultiplier = 1f)
        {
            if (vfxFrostSlow == null)
            {
                SkillVisualEffect.SpawnFrostSlow(origin, 5.0f * scaleMultiplier);
                return null;
            }

            GameObject instance = Instantiate(vfxFrostSlow, origin + new Vector3(0f, 0.08f, 0f), Quaternion.identity);
            if (!Mathf.Approximately(scaleMultiplier, 1f))
            {
                instance.transform.localScale = Vector3.one * scaleMultiplier;
            }

            PlayAllParticles(instance);
            return instance;
        }

        public GameObject SpawnMeleeSlash(Transform caster)
        {
            if (caster == null) return null;
            if (vfxMeleeSlashTrail == null)
            {
                SkillVisualEffect.SpawnMeleeSlash(caster);
                return null;
            }

            GameObject instance = Instantiate(vfxMeleeSlashTrail, caster.position + Vector3.up * 1.05f, caster.rotation);
            MeleeSlashTrailEffect slash = instance.GetComponent<MeleeSlashTrailEffect>();
            if (slash != null)
            {
                slash.Launch(caster, _flipNextMeleeSlash);
                _flipNextMeleeSlash = !_flipNextMeleeSlash;
            }

            PlayAllParticles(instance);
            return instance;
        }

        public GameObject SpawnHitSpark(Vector3 worldPos)
        {
            if (vfxHitSpark == null)
            {
                SkillVisualEffect.SpawnHitSpark(worldPos);
                return null;
            }

            GameObject instance = Instantiate(vfxHitSpark, worldPos, Quaternion.identity);
            PlayAllParticles(instance);
            return instance;
        }

        public GameObject SpawnBurnDebuff(Transform target)
        {
            if (target == null || vfxBurnDebuff == null) return null;
            GameObject instance = Instantiate(vfxBurnDebuff, target.position + Vector3.up * 0.75f, Quaternion.identity, target);
            PlayAllParticles(instance);
            return instance;
        }

        public GameObject SpawnFrostDebuff(Transform target)
        {
            if (target == null || vfxFrostDebuff == null) return null;
            GameObject instance = Instantiate(vfxFrostDebuff, target.position + Vector3.up * 0.1f, Quaternion.identity, target);
            PlayAllParticles(instance);
            return instance;
        }

        private static void ApplySynergyTint(GameObject root, Color hdrColor)
        {
            Color sdrColor = NormalizeHdrToSdr(hdrColor);

            TrailRenderer[] trails = root.GetComponentsInChildren<TrailRenderer>(true);
            for (int i = 0; i < trails.Length; i++)
            {
                TrailRenderer tr = trails[i];
                Gradient grad = new Gradient();
                grad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(Color.Lerp(sdrColor, Color.white, 0.45f), 0f),
                        new GradientColorKey(sdrColor, 0.55f),
                        new GradientColorKey(sdrColor * 0.65f, 1f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(0.95f, 0f),
                        new GradientAlphaKey(0.75f, 0.5f),
                        new GradientAlphaKey(0f, 1f)
                    });
                tr.colorGradient = grad;

                Material instMat = tr.material;
                if (instMat != null && instMat.HasProperty("_BaseColor"))
                {
                    instMat.SetColor("_BaseColor", hdrColor);
                }
            }

            ParticleSystem[] systems = root.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                string n = systems[i].gameObject.name;
                if (n.IndexOf("Dust", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Smoke", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                ParticleSystem.MainModule main = systems[i].main;
                main.startColor = new ParticleSystem.MinMaxGradient(hdrColor);
            }

            Light[] lights = root.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                lights[i].color = sdrColor;
            }
        }

        private static Color NormalizeHdrToSdr(Color hdr)
        {
            float maxC = Mathf.Max(hdr.r, Mathf.Max(hdr.g, hdr.b));
            if (maxC <= 1f) return new Color(hdr.r, hdr.g, hdr.b, 1f);
            return new Color(hdr.r / maxC, hdr.g / maxC, hdr.b / maxC, 1f);
        }

        private static void PlayAllParticles(GameObject root)
        {
            if (root == null) return;
            ParticleSystem[] systems = root.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                if (!systems[i].isPlaying)
                {
                    systems[i].Play(withChildren: false);
                }
            }
        }
    }
}
