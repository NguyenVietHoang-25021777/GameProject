using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using GameProject.Combat;
using GameProject.Feedback;

namespace GameProject.Skills
{
    /// <summary>
    /// Flickers a jagged multi-segment HDR LineRenderer lightning bolt between two world points.
    /// </summary>
    public class LightningBoltFlicker : MonoBehaviour
    {
        private LineRenderer _line;
        private Vector3 _start;
        private Vector3 _end;
        private int _segments = 9;
        private float _jitter = 0.55f;
        private float _lifetime = 0.28f;
        private float _elapsed;
        private float _nextRegenTime;
        private float _startWidth = 0.24f;

        public void Initialize(LineRenderer line, Vector3 start, Vector3 end, float duration, float width = 0.24f, float jitter = 0.55f)
        {
            _line = line;
            _start = start;
            _end = end;
            _lifetime = Mathf.Max(0.08f, duration);
            _startWidth = width;
            _jitter = jitter;
            _segments = Mathf.Clamp(Mathf.RoundToInt(Vector3.Distance(start, end) * 1.4f), 6, 16);
            RegeneratePoints();
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            if (_elapsed >= _lifetime)
            {
                Destroy(gameObject);
                return;
            }

            if (Time.time >= _nextRegenTime)
            {
                _nextRegenTime = Time.time + 0.04f;
                RegeneratePoints();
            }

            if (_line != null)
            {
                float remain = 1f - (_elapsed / _lifetime);
                _line.widthMultiplier = _startWidth * Mathf.Max(0.05f, remain);
            }
        }

        private void RegeneratePoints()
        {
            if (_line == null) return;
            _line.positionCount = _segments + 1;
            Vector3 dir = (_end - _start);
            Vector3 up = Vector3.Cross(dir.normalized, Vector3.up);
            if (up.sqrMagnitude < 0.01f) up = Vector3.right;
            up.Normalize();
            Vector3 side = Vector3.Cross(dir.normalized, up).normalized;

            for (int i = 0; i <= _segments; i++)
            {
                float t = i / (float)_segments;
                Vector3 pos = Vector3.Lerp(_start, _end, t);
                if (i > 0 && i < _segments)
                {
                    float envelope = Mathf.Sin(t * Mathf.PI);
                    pos += up * (Random.Range(-_jitter, _jitter) * envelope);
                    pos += side * (Random.Range(-_jitter, _jitter) * envelope);
                }
                _line.SetPosition(i, pos);
            }
        }
    }

    /// <summary>
    /// Simple lightweight rotator for Wind funnels, Aura shields, and Void halos.
    /// </summary>
    public class SpinVisualBehaviour : MonoBehaviour
    {
        public Vector3 eulerSpeed = new Vector3(0f, 180f, 0f);

        private void Update()
        {
            transform.Rotate(eulerSpeed * Time.deltaTime, Space.Self);
        }
    }

    /// <summary>
    /// Runtime URP HDR VFX factory generating distinct signature visuals for all 7 Elements
    /// (Fire, Frost, Lightning, Wind, Earth, Light, Void), 7 Skill Forms, and 4 Elemental Reactions.
    /// Strictly uses URP Particles/Unlit, URP Lit/Unlit, LineRenderer, and uniform Constant particle velocity modes.
    /// </summary>
    public static class ElementalVFXFactory
    {
        private static readonly Dictionary<string, Material> MaterialCache = new Dictionary<string, Material>();
        private static Mesh _cachedCubeMesh;
        private static Mesh _cachedSphereMesh;

        private static SkillVFXController ResolveVfxCtrl() => SkillVFXController.Resolve();

        private static Texture2D GetTexGlow() => ResolveVfxCtrl()?.TexSoftGlow;
        private static Texture2D GetTexStreak() => ResolveVfxCtrl()?.TexSparkStreak;
        private static Texture2D GetTexRing() => ResolveVfxCtrl()?.TexMagicRing;
        private static Texture2D GetTexSmoke() => ResolveVfxCtrl()?.TexSmokePuff;
        private static Mesh GetSpireMesh()
        {
            Mesh m = ResolveVfxCtrl()?.MeshCrystalSpire;
            if (m != null) return m;
            return GetCubeMesh();
        }

        private static Mesh GetCubeMesh()
        {
            if (_cachedCubeMesh == null)
            {
                GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _cachedCubeMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(tmp);
            }
            return _cachedCubeMesh;
        }

        private static Mesh GetSphereMesh()
        {
            if (_cachedSphereMesh == null)
            {
                GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _cachedSphereMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(tmp);
            }
            return _cachedSphereMesh;
        }

        // =====================================================================
        // SIGNATURE ELEMENTAL BURSTS (NOVA / SLAM / IMPACT)
        // =====================================================================

        public static GameObject SpawnElementalNova(ElementType element, Vector3 origin, float scaleMultiplier = 1f)
        {
            SkillVFXController vfx = ResolveVfxCtrl();
            if (element == ElementType.Fire && vfx != null)
            {
                return vfx.SpawnFlameNova(origin, scaleMultiplier);
            }
            if (element == ElementType.Frost && vfx != null)
            {
                return vfx.SpawnFrostSlow(origin, scaleMultiplier);
            }
            if (element == ElementType.Light && vfx != null)
            {
                GameObject shock = vfx.SpawnAreaShockwave(origin, scaleMultiplier);
                return shock;
            }

            GameObject root = new GameObject($"VFX_Nova_{element}");
            root.transform.position = origin + new Vector3(0f, 0.1f, 0f);
            root.transform.localScale = Vector3.one * Mathf.Max(0.4f, scaleMultiplier);
            root.AddComponent<VfxAutoDestroy>().SetLifetime(2.6f);

            Color hdr = SkillLabelUtility.GetElementHdrColor(element, 3.6f);
            Color sdr = SkillLabelUtility.GetElementColor(element);

            // Ground magic rune ring for all elements
            SpawnGroundRing(root.transform, element, 9.6f, 0.72f, 125f);
            AddFlashLight(root.transform, sdr, 18f, 15f, 0.55f);

            switch (element)
            {
                case ElementType.Lightning:
                    // 5 jagged sky-to-ground electric bolts + crackling spark shower
                    for (int i = 0; i < 5; i++)
                    {
                        float a = (i / 5f) * Mathf.PI * 2f;
                        Vector3 groundPt = origin + new Vector3(Mathf.Cos(a) * 3.4f * scaleMultiplier, 0.15f, Mathf.Sin(a) * 3.4f * scaleMultiplier);
                        Vector3 skyPt = origin + new Vector3(Mathf.Cos(a) * 1.4f, 8.5f, Mathf.Sin(a) * 1.4f);
                        SpawnLightningChain(skyPt, groundPt, 0.34f, 0.28f);
                    }
                    SpawnSparkBurst(root.transform, element, 45, 7f, 14f, 0.22f, 0.45f, 3.2f);
                    break;

                case ElementType.Earth:
                    // 10 erupting 3D stone pillars + rock debris + golden dust ring
                    SpawnEruptingPillars(root.transform, GetEarthRockMat(), 10, 2.2f, 3.9f, 2.1f, 0.55f);
                    SpawnRockDebris(root.transform, 28);
                    SpawnDustRing(root.transform, new Color(0.76f, 0.62f, 0.36f, 0.75f), 32);
                    break;

                case ElementType.Wind:
                    // Spinning tornado funnel + crescent wind blades + updraft streaks
                    BuildWindFunnelVisual(root.transform, 1.0f);
                    SpawnSparkBurst(root.transform, element, 40, 6f, 12f, 0.25f, 0.48f, 3.4f);
                    SpawnDustRing(root.transform, new Color(0.78f, 0.94f, 0.86f, 0.55f), 24);
                    break;

                case ElementType.Void:
                    // Pitch-black singularity core + violet HDR rim + inward-sucking gravitational particles
                    BuildVoidCoreVisual(root.transform, 1.4f);
                    SpawnInwardGravityParticles(root.transform, element, 4.8f, 55, 1.1f);
                    break;

                default:
                    SpawnSparkBurst(root.transform, element, 36, 5f, 11f, 0.22f, 0.42f, 2.5f);
                    break;
            }

            return root;
        }

        public static GameObject SpawnDashEffect(ElementType element, Transform caster)
        {
            SkillVFXController vfx = ResolveVfxCtrl();
            if (vfx != null)
            {
                return vfx.SpawnForwardLunge(caster, SkillLabelUtility.GetElementHdrColor(element, 3.8f));
            }
            return null;
        }

        public static GameObject SpawnLeapTakeoff(ElementType element, Transform caster)
        {
            SkillVFXController vfx = ResolveVfxCtrl();
            if (vfx != null)
            {
                return vfx.SpawnHighLeapTakeoff(caster, SkillLabelUtility.GetElementHdrColor(element, 3.6f));
            }
            return null;
        }

        public static GameObject SpawnBeamSlash(ElementType element, Vector3 origin, Vector3 forward, float range)
        {
            GameObject root = new GameObject($"VFX_BeamSlash_{element}");
            Vector3 start = origin + Vector3.up * 1.05f + forward * 0.6f;
            Vector3 end = start + forward * range;
            root.transform.position = start;
            root.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            root.AddComponent<VfxAutoDestroy>().SetLifetime(0.95f);

            Color sdr = SkillLabelUtility.GetElementColor(element);
            AddFlashLight(root.transform, sdr, 16f, 12f, 0.35f);

            if (element == ElementType.Lightning)
            {
                // Double crackling railgun bolts
                SpawnLightningChain(start, end, 0.36f, 0.42f);
                SpawnLightningChain(start + Vector3.up * 0.15f, end - Vector3.up * 0.15f, 0.32f, 0.24f);
            }
            else
            {
                // Piercing HDR beam LineRenderer + sweeping crescent blade wave
                GameObject lineGo = new GameObject("BeamCoreLine");
                lineGo.transform.SetParent(root.transform);
                LineRenderer lr = lineGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.SetPosition(0, start);
                lr.SetPosition(1, end);
                lr.sharedMaterial = GetParticleMat(element, GetTexGlow(), additive: true, hdrIntensity: 4.2f);
                lr.startWidth = 0.85f;
                lr.endWidth = 0.42f;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                LightningBoltFlicker fade = lineGo.AddComponent<LightningBoltFlicker>();
                fade.Initialize(lr, start, end, 0.36f, 0.9f, jitter: element == ElementType.Wind ? 0.18f : 0.05f);
            }

            // Directional streak burst rushing forward along the beam
            ParticleSystem ps = AddPs(root.transform, "BeamStreaks", Vector3.zero, Quaternion.identity,
                GetParticleMat(element, GetTexStreak(), additive: true, hdrIntensity: 4.0f));
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.45f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.38f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(20f, 34f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
            main.startColor = Color.white;
            ParticleSystem.EmissionModule em = ps.emission;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 34) });
            ParticleSystem.ShapeModule sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(1.4f, 0.45f, 0.4f);
            ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 3.8f;
            ps.Play();

            return root;
        }

        public static GameObject SpawnLightningChain(Vector3 fromPos, Vector3 toPos, float duration = 0.28f, float width = 0.26f)
        {
            GameObject go = new GameObject("VFX_LightningBolt");
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.sharedMaterial = GetParticleMat(ElementType.Lightning, GetTexGlow(), additive: true, hdrIntensity: 4.4f);
            lr.startColor = Color.white;
            lr.endColor = new Color(0.65f, 0.52f, 1f, 1f);
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;

            LightningBoltFlicker flicker = go.AddComponent<LightningBoltFlicker>();
            flicker.Initialize(lr, fromPos, toPos, duration, width, 0.52f);

            // Bright electric pop at impact end
            AddFlashLight(go.transform, new Color(0.55f, 0.55f, 1f), 10f, 7f, duration);
            go.transform.position = toPos;
            return go;
        }

        public static GameObject SpawnReactionBurst(ElementalReactionType reaction, Vector3 pos, ElementType accentElement)
        {
            GameObject root = new GameObject($"VFX_Reaction_{reaction}");
            root.transform.position = pos;
            root.AddComponent<VfxAutoDestroy>().SetLifetime(1.8f);

            switch (reaction)
            {
                case ElementalReactionType.Melt:
                    // Blazing steam + fire/frost clash
                    SpawnSparkBurst(root.transform, ElementType.Fire, 28, 5f, 11f, 0.25f, 0.48f, 2.2f);
                    SpawnDustRing(root.transform, new Color(0.95f, 0.96f, 1f, 0.65f), 20);
                    AddFlashLight(root.transform, new Color(1f, 0.62f, 0.28f), 18f, 12f, 0.4f);
                    break;

                case ElementalReactionType.Overload:
                    // Fiery electric shock explosion
                    SpawnGroundRing(root.transform, ElementType.Fire, 8.8f, 0.5f, 180f);
                    SpawnSparkBurst(root.transform, ElementType.Lightning, 42, 8f, 16f, 0.22f, 0.44f, 3.2f);
                    SpawnSparkBurst(root.transform, ElementType.Fire, 30, 6f, 13f, 0.35f, 0.7f, 1.8f);
                    AddFlashLight(root.transform, new Color(1f, 0.36f, 0.82f), 22f, 16f, 0.48f);
                    break;

                case ElementalReactionType.Superconduct:
                    // Icy violet shock ring
                    SpawnGroundRing(root.transform, ElementType.Frost, 7.2f, 0.65f, 110f);
                    SpawnSparkBurst(root.transform, ElementType.Lightning, 30, 5f, 11f, 0.2f, 0.38f, 2.8f);
                    AddFlashLight(root.transform, new Color(0.55f, 0.85f, 1f), 15f, 12f, 0.45f);
                    break;

                case ElementalReactionType.Swirl:
                    // Tinted whirlwind spread ring
                    SpawnGroundRing(root.transform, accentElement, 10.5f, 0.65f, 220f);
                    SpawnSparkBurst(root.transform, accentElement, 38, 6f, 12f, 0.24f, 0.45f, 3.0f);
                    AddFlashLight(root.transform, SkillLabelUtility.GetElementColor(accentElement), 15f, 13f, 0.45f);
                    break;
            }

            return root;
        }

        public static GameObject SpawnFreezeBlock(Transform target, float duration)
        {
            if (target == null) return null;
            GameObject go = new GameObject("VFX_FreezeCage");
            go.transform.SetParent(target);
            go.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            go.AddComponent<VfxAutoDestroy>().SetLifetime(duration);

            GameObject shell = new GameObject("IceBlock");
            shell.transform.SetParent(go.transform);
            shell.transform.localPosition = Vector3.zero;
            shell.transform.localRotation = Quaternion.Euler(0f, 30f, 0f);
            shell.transform.localScale = new Vector3(1.25f, 1.75f, 1.25f);
            shell.AddComponent<MeshFilter>().sharedMesh = GetSpireMesh();
            MeshRenderer mr = shell.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetTranslucentIceMat();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        public static GameObject SpawnStunRing(Transform target, float duration)
        {
            if (target == null) return null;
            GameObject go = new GameObject("VFX_EarthStunHalo");
            go.transform.SetParent(target);
            go.transform.localPosition = new Vector3(0f, 2.0f, 0f);
            go.AddComponent<VfxAutoDestroy>().SetLifetime(duration);
            go.AddComponent<SpinVisualBehaviour>().eulerSpeed = new Vector3(0f, 240f, 0f);

            Material rockMat = GetEarthRockMat();
            for (int i = 0; i < 4; i++)
            {
                float a = (i / 4f) * Mathf.PI * 2f;
                GameObject orb = new GameObject($"StunRock_{i}");
                orb.transform.SetParent(go.transform);
                orb.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.55f, 0f, Mathf.Sin(a) * 0.55f);
                orb.transform.localScale = Vector3.one * 0.22f;
                orb.AddComponent<MeshFilter>().sharedMesh = GetCubeMesh();
                MeshRenderer mr = orb.AddComponent<MeshRenderer>();
                mr.sharedMaterial = rockMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }
            return go;
        }

        // =====================================================================
        // COMPOSABLE VISUAL BUILDERS (REUSED BY PROJECTILES, VORTEX, AURA)
        // =====================================================================

        public static void BuildWindFunnelVisual(Transform parent, float scale)
        {
            GameObject funnel = new GameObject("WindFunnelSpin");
            funnel.transform.SetParent(parent);
            funnel.transform.localPosition = Vector3.zero;
            funnel.AddComponent<SpinVisualBehaviour>().eulerSpeed = new Vector3(0f, 340f, 0f);

            Material bladeMat = GetParticleMat(ElementType.Wind, GetTexStreak(), additive: true, hdrIntensity: 3.6f);
            float[] heights = { 0.45f, 1.6f, 2.9f };
            float[] radii = { 0.85f * scale, 1.55f * scale, 2.25f * scale };

            for (int tier = 0; tier < 3; tier++)
            {
                for (int i = 0; i < 4; i++)
                {
                    float a = (i / 4f) * Mathf.PI * 2f + tier * 0.55f;
                    GameObject blade = new GameObject($"WindBlade_{tier}_{i}");
                    blade.transform.SetParent(funnel.transform);
                    blade.transform.localPosition = new Vector3(Mathf.Cos(a) * radii[tier], heights[tier], Mathf.Sin(a) * radii[tier]);
                    blade.transform.localRotation = Quaternion.Euler(14f, -a * Mathf.Rad2Deg, 0f);
                    blade.transform.localScale = new Vector3(1.45f * scale, 0.14f, 0.28f * scale);
                    blade.AddComponent<MeshFilter>().sharedMesh = GetCubeMesh();
                    MeshRenderer mr = blade.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = bladeMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
        }

        public static void BuildVoidCoreVisual(Transform parent, float radius)
        {
            GameObject core = new GameObject("VoidBlackCore");
            core.transform.SetParent(parent);
            core.transform.localPosition = Vector3.up * 1.25f;
            core.transform.localScale = Vector3.one * (radius * 1.15f);
            core.AddComponent<MeshFilter>().sharedMesh = GetSphereMesh();
            MeshRenderer mr = core.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetVoidBlackMat();
            mr.shadowCastingMode = ShadowCastingMode.Off;

            // HDR violet accretion halo ring rotating around black hole
            GameObject halo = new GameObject("VoidAccretionHalo");
            halo.transform.SetParent(core.transform);
            halo.transform.localPosition = Vector3.zero;
            halo.transform.localRotation = Quaternion.Euler(24f, 0f, 18f);
            halo.AddComponent<SpinVisualBehaviour>().eulerSpeed = new Vector3(0f, 180f, 45f);

            ParticleSystem ringPs = AddPs(halo.transform, "HaloGlow", Vector3.zero, Quaternion.Euler(90f, 0f, 0f),
                GetParticleMat(ElementType.Void, GetTexRing(), additive: true, hdrIntensity: 4.3f));
            ParticleSystem.MainModule main = ringPs.main;
            main.loop = true;
            main.duration = 2.0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0f);
            main.startSize = new ParticleSystem.MinMaxCurve(radius * 2.5f);
            ParticleSystem.EmissionModule em = ringPs.emission;
            em.rateOverTime = 1.5f;
            ParticleSystemRenderer ren = ringPs.GetComponent<ParticleSystemRenderer>();
            ren.alignment = ParticleSystemRenderSpace.Local;
            ringPs.Play();
        }

        public static void SpawnInwardGravityParticles(Transform parent, ElementType element, float outerRadius, int burstCount, float duration, bool loop = false)
        {
            ParticleSystem ps = AddPs(parent, "VoidInwardPull", Vector3.up * 1.2f, Quaternion.identity,
                GetParticleMat(element, GetTexGlow(), additive: true, hdrIntensity: 3.8f));
            ParticleSystem.MainModule main = ps.main;
            main.loop = loop;
            main.duration = duration;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.36f);

            ParticleSystem.EmissionModule em = ps.emission;
            if (loop) em.rateOverTime = burstCount;
            else em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burstCount) });

            ParticleSystem.ShapeModule sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = outerRadius;
            sh.radiusThickness = 0.25f;

            // Uniform Constant velocity axes: negative radial pulls particles directly INTO the Void core!
            ParticleSystem.VelocityOverLifetimeModule vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.space = ParticleSystemSimulationSpace.Local;
            vol.x = new ParticleSystem.MinMaxCurve(0f);
            vol.y = new ParticleSystem.MinMaxCurve(0f);
            vol.z = new ParticleSystem.MinMaxCurve(0f);
            vol.orbitalX = new ParticleSystem.MinMaxCurve(0f);
            vol.orbitalY = new ParticleSystem.MinMaxCurve(2.2f);
            vol.orbitalZ = new ParticleSystem.MinMaxCurve(0f);
            vol.radial = new ParticleSystem.MinMaxCurve(-outerRadius * 1.45f);
            vol.speedModifier = new ParticleSystem.MinMaxCurve(1f);
            ps.Play();
        }

        public static void SpawnGroundRing(Transform parent, ElementType element, float size, float duration, float spinDegPerSec, bool loop = false)
        {
            ParticleSystem ring = AddPs(parent, $"GroundRing_{element}", new Vector3(0f, 0.12f, 0f), Quaternion.Euler(90f, 0f, 0f),
                GetParticleMat(element, GetTexRing(), additive: true, hdrIntensity: 3.5f));
            ParticleSystem.MainModule main = ring.main;
            main.loop = loop;
            main.duration = duration;
            main.startLifetime = new ParticleSystem.MinMaxCurve(duration);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0f);
            main.startSize = new ParticleSystem.MinMaxCurve(size);
            ParticleSystem.EmissionModule em = ring.emission;
            if (loop) em.rateOverTime = 1f / Mathf.Max(0.25f, duration * 0.7f);
            else em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });

            if (!loop)
            {
                ParticleSystem.SizeOverLifetimeModule sol = ring.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(1f, 1.05f)));
            }

            ParticleSystem.RotationOverLifetimeModule rol = ring.rotationOverLifetime;
            rol.enabled = true;
            rol.z = new ParticleSystem.MinMaxCurve(spinDegPerSec * Mathf.Deg2Rad);

            ParticleSystemRenderer r = ring.GetComponent<ParticleSystemRenderer>();
            r.alignment = ParticleSystemRenderSpace.Local;
            ring.Play();
        }

        public static void SpawnEruptingPillars(Transform parent, Material mat, int count, float innerR, float outerR, float height, float width)
        {
            GameObject holder = new GameObject("EarthStonePillars");
            holder.transform.SetParent(parent);
            holder.transform.localPosition = Vector3.zero;
            holder.AddComponent<IceSpikeEruptAnimator>();
            Mesh spire = GetSpireMesh();

            for (int i = 0; i < count; i++)
            {
                float a = (i / (float)count) * Mathf.PI * 2f;
                float r = (i % 2 == 0) ? innerR : outerR;
                float h = (i % 2 == 0) ? height : height * 0.74f;
                Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));

                GameObject pillar = new GameObject($"StonePillar_{i}");
                pillar.transform.SetParent(holder.transform);
                pillar.transform.localPosition = outward * r + new Vector3(0f, -0.06f, 0f);
                pillar.transform.localRotation = Quaternion.LookRotation(outward, Vector3.up) * Quaternion.Euler(14f, 0f, 0f);
                pillar.transform.localScale = new Vector3(width, h, width);
                pillar.AddComponent<MeshFilter>().sharedMesh = spire;
                MeshRenderer mr = pillar.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        public static void SpawnRockDebris(Transform parent, int count)
        {
            ParticleSystem ps = AddPs(parent, "EarthRockDebris", new Vector3(0f, 0.25f, 0f), Quaternion.Euler(-90f, 0f, 0f), GetEarthRockMat());
            ParticleSystem.MainModule main = ps.main;
            main.duration = 1.2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 12f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.36f);
            main.gravityModifier = new ParticleSystem.MinMaxCurve(2.4f);
            ParticleSystem.EmissionModule em = ps.emission;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            ParticleSystem.ShapeModule sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 55f;
            sh.radius = 0.9f;
            ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = GetCubeMesh();
            ps.Play();
        }

        public static void SpawnDustRing(Transform parent, Color dustColor, int count)
        {
            ParticleSystem ps = AddPs(parent, "DustRing", new Vector3(0f, 0.2f, 0f), Quaternion.Euler(90f, 0f, 0f),
                GetAlphaSmokeMat(dustColor));
            ParticleSystem.MainModule main = ps.main;
            main.duration = 1.1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(5.5f, 8.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.85f, 1.65f);
            ParticleSystem.EmissionModule em = ps.emission;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            ParticleSystem.ShapeModule sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = 0.6f;
            ps.Play();
        }

        public static void SpawnSparkBurst(Transform parent, ElementType element, int count, float minSpeed, float maxSpeed, float minSize, float maxSize, float stretchLen)
        {
            ParticleSystem ps = AddPs(parent, $"Sparks_{element}", Vector3.up * 0.45f, Quaternion.identity,
                GetParticleMat(element, GetTexStreak(), additive: true, hdrIntensity: 4.1f));
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.8f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.58f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            ParticleSystem.EmissionModule em = ps.emission;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            ParticleSystem.ShapeModule sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.45f;
            ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = stretchLen;
            ps.Play();
        }

        public static void AddFlashLight(Transform parent, Color color, float intensity, float range, float duration)
        {
            GameObject go = new GameObject("DynamicElementLight");
            go.transform.SetParent(parent);
            go.transform.localPosition = Vector3.up * 1.2f;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.shadows = LightShadows.None;
            LightFlashFade fade = go.AddComponent<LightFlashFade>();
            fade.Configure(intensity, duration, color, range);
        }

        public static ParticleSystem AddPs(Transform parent, string name, Vector3 localPos, Quaternion localRot, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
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

        // =====================================================================
        // CACHED URP MATERIALS (ZERO PINK SHADERS)
        // =====================================================================

        public static Material GetParticleMat(ElementType element, Texture2D map, bool additive, float hdrIntensity = 3.5f)
        {
            string key = $"P_{element}_{(map != null ? map.name : "none")}_{additive}_{hdrIntensity:F1}";
            if (MaterialCache.TryGetValue(key, out Material cached) && cached != null)
            {
                return cached;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Material mat = new Material(shader);
            Color c = additive ? SkillLabelUtility.GetElementHdrColor(element, hdrIntensity) : SkillLabelUtility.GetElementColor(element);
            if (map != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", map);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            if (mat.HasProperty("_ColorMode")) mat.SetFloat("_ColorMode", 0f);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);

            if (additive)
            {
                if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f);
                if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.One);
                if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            }
            else
            {
                if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            }

            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            MaterialCache[key] = mat;
            return mat;
        }

        public static Material GetAlphaSmokeMat(Color color)
        {
            string key = $"Smoke_{color.r:F2}_{color.g:F2}_{color.b:F2}_{color.a:F2}";
            if (MaterialCache.TryGetValue(key, out Material cached) && cached != null)
            {
                return cached;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Material mat = new Material(shader);
            Texture2D smokeTex = GetTexSmoke();
            if (smokeTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", smokeTex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            MaterialCache[key] = mat;
            return mat;
        }

        public static Material GetEarthRockMat()
        {
            if (MaterialCache.TryGetValue("EarthRock", out Material cached) && cached != null) return cached;
            Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetColor("_BaseColor", new Color(0.54f, 0.44f, 0.30f, 1f));
            mat.SetFloat("_Smoothness", 0.16f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(0.45f, 0.28f, 0.06f));
            MaterialCache["EarthRock"] = mat;
            return mat;
        }

        public static Material GetTranslucentIceMat()
        {
            if (MaterialCache.TryGetValue("FreezeIce", out Material cached) && cached != null) return cached;
            Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetColor("_BaseColor", new Color(0.42f, 0.90f, 1f, 0.58f));
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Smoothness", 0.9f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(0.4f, 1.25f, 1.8f));
            mat.renderQueue = (int)RenderQueue.Transparent;
            MaterialCache["FreezeIce"] = mat;
            return mat;
        }

        public static Material GetVoidBlackMat()
        {
            if (MaterialCache.TryGetValue("VoidBlack", out Material cached) && cached != null) return cached;
            Shader s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Universal Render Pipeline/Lit");
            Material mat = new Material(s);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.02f, 0.0f, 0.04f, 1f));
            MaterialCache["VoidBlack"] = mat;
            return mat;
        }
    }
}
