using System.Collections.Generic;
using UnityEngine;
using GameProject.Combat;
using GameProject.Feedback;
using GameProject.Stats;

namespace GameProject.Skills
{
    /// <summary>
    /// Persistent 4-second elemental zone / tornado / black hole spawned by VortexZone.
    /// Deals elemental damage and status ticks every 0.5s while displaying signature per-element visuals.
    /// </summary>
    public class ElementalVortexZone : MonoBehaviour
    {
        private ElementType _element;
        private float _tickDamage;
        private float _radius;
        private float _duration = 4.0f;
        private float _tickInterval = 0.5f;
        private Transform _caster;
        private PlayerStats _casterStats;
        private float _elapsed;
        private float _tickTimer;

        public static ElementalVortexZone Spawn(
            ElementType element,
            Vector3 centerPos,
            float tickDamage,
            float radius,
            Transform caster,
            PlayerStats casterStats)
        {
            GameObject go = new GameObject($"VortexZone_{element}");
            go.transform.position = centerPos;

            // Signature ground circle + per-element centerpiece
            ElementalVFXFactory.SpawnGroundRing(go.transform, element, radius * 2.1f, 1.4f, 140f, loop: true);
            ElementalVFXFactory.AddFlashLight(go.transform, SkillLabelUtility.GetElementColor(element), 15f, radius * 2.4f, 4.1f);

            switch (element)
            {
                case ElementType.Wind:
                    ElementalVFXFactory.BuildWindFunnelVisual(go.transform, 1.15f);
                    break;
                case ElementType.Void:
                    ElementalVFXFactory.BuildVoidCoreVisual(go.transform, 1.35f);
                    ElementalVFXFactory.SpawnInwardGravityParticles(go.transform, ElementType.Void, radius, 32, 4.0f, loop: true);
                    break;
                case ElementType.Earth:
                    ElementalVFXFactory.SpawnEruptingPillars(go.transform, ElementalVFXFactory.GetEarthRockMat(), 8, radius * 0.55f, radius * 0.85f, 1.7f, 0.45f);
                    break;
                default:
                    ParticleSystem swirl = ElementalVFXFactory.AddPs(go.transform, $"ZoneParticles_{element}", Vector3.up * 0.25f, Quaternion.Euler(-90f, 0f, 0f),
                        ElementalVFXFactory.GetParticleMat(element, SkillVFXController.Resolve()?.TexSoftGlow, additive: true, hdrIntensity: 3.4f));
                    ParticleSystem.MainModule main = swirl.main;
                    main.loop = true;
                    main.duration = 4.0f;
                    main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.5f);
                    main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.55f);
                    ParticleSystem.EmissionModule em = swirl.emission;
                    em.rateOverTime = 28f;
                    ParticleSystem.ShapeModule sh = swirl.shape;
                    sh.shapeType = ParticleSystemShapeType.Circle;
                    sh.radius = radius * 0.8f;
                    swirl.Play();
                    break;
            }

            ElementalVortexZone zone = go.AddComponent<ElementalVortexZone>();
            zone._element = element;
            zone._tickDamage = tickDamage;
            zone._radius = Mathf.Max(2.5f, radius);
            zone._caster = caster;
            zone._casterStats = casterStats;
            zone._tickTimer = 0.05f; // immediate first pulse
            return zone;
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f) return;

            _elapsed += Time.deltaTime;
            if (_elapsed >= _duration)
            {
                Destroy(gameObject);
                return;
            }

            _tickTimer -= Time.deltaTime;
            if (_tickTimer <= 0f)
            {
                _tickTimer = _tickInterval;
                PulseZone();
            }
        }

        private void PulseZone()
        {
            Vector3 center = transform.position;
            if (_element == ElementType.Lightning)
            {
                Vector3 strikePt = center + new Vector3(Random.Range(-_radius * 0.6f, _radius * 0.6f), 0.1f, Random.Range(-_radius * 0.6f, _radius * 0.6f));
                ElementalVFXFactory.SpawnLightningChain(strikePt + Vector3.up * 7.5f, strikePt, 0.22f, 0.22f);
            }

            // Light zone heals Player if standing inside
            if (_element == ElementType.Light && _casterStats != null && _casterStats.IsAlive && _caster != null)
            {
                if (Vector3.Distance(_caster.position, center) <= _radius)
                {
                    _casterStats.Heal(5f);
                }
            }

            Collider[] hits = Physics.OverlapSphere(center + Vector3.up * 0.8f, _radius, ~0, QueryTriggerInteraction.Ignore);
            HashSet<IDamageable> hitSet = new HashSet<IDamageable>();

            for (int i = 0; i < hits.Length; i++)
            {
                Transform ht = hits[i].transform;
                if (_caster != null && (ht == _caster || ht.IsChildOf(_caster))) continue;

                IDamageable dmg = ht.GetComponentInParent<IDamageable>();
                if (dmg == null || !dmg.IsAlive || !hitSet.Add(dmg)) continue;

                Vector3 toCenter = center - ht.position;
                toCenter.y = 0f;
                Vector3 impulse = (_element == ElementType.Wind || _element == ElementType.Void)
                    ? (toCenter.sqrMagnitude > 0.25f ? toCenter.normalized * 6.0f : Vector3.zero)
                    : Vector3.zero;

                ElementalStatusHandler handler = ElementalStatusHandler.ResolveFor(ht);
                if (handler != null)
                {
                    handler.ApplyElementalHit(_element, _tickDamage, impulse, center, _casterStats);
                }
                else
                {
                    dmg.TakeDamage(_tickDamage, impulse);
                }
            }
        }
    }
}
