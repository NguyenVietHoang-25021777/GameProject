using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using GameProject.Combat;
using GameProject.Enemies;
using GameProject.Feedback;
using GameProject.Stats;

namespace GameProject.Skills
{
    /// <summary>
    /// Flying elemental orb/bolt spawned by ProjectileVolley (3-way fan).
    /// Collides with enemies or terrain/environment and detonates with elemental status & reactions.
    /// </summary>
    public class ElementalProjectile : MonoBehaviour
    {
        private ElementType _element;
        private float _damage;
        private float _speed = 24f;
        private float _maxDistance = 16f;
        private float _explosionRadius = 2.4f;
        private Transform _caster;
        private PlayerStats _casterStats;
        private Vector3 _direction;
        private float _traveled;
        private bool _detonated;

        public static ElementalProjectile Spawn(
            ElementType element,
            Vector3 origin,
            Vector3 direction,
            float damage,
            float range,
            Transform caster,
            PlayerStats casterStats)
        {
            GameObject go = new GameObject($"Projectile_{element}");
            go.transform.position = origin;
            go.transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);

            // Core glowing orb
            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "OrbCore";
            Destroy(orb.GetComponent<Collider>());
            orb.transform.SetParent(go.transform);
            orb.transform.localPosition = Vector3.zero;
            orb.transform.localScale = Vector3.one * 0.45f;
            MeshRenderer mr = orb.GetComponent<MeshRenderer>();
            mr.sharedMaterial = element == ElementType.Void
                ? ElementalVFXFactory.GetVoidBlackMat()
                : ElementalVFXFactory.GetParticleMat(element, SkillVFXController.Resolve()?.TexSoftGlow, additive: true, hdrIntensity: 4.0f);
            mr.shadowCastingMode = ShadowCastingMode.Off;

            // HDR elemental trail
            TrailRenderer tr = go.AddComponent<TrailRenderer>();
            tr.sharedMaterial = ElementalVFXFactory.GetParticleMat(element, SkillVFXController.Resolve()?.TexSoftGlow, additive: true, hdrIntensity: 3.6f);
            tr.time = 0.28f;
            tr.startWidth = 0.42f;
            tr.endWidth = 0.02f;
            tr.minVertexDistance = 0.08f;
            tr.shadowCastingMode = ShadowCastingMode.Off;

            // Point light along flight
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = SkillLabelUtility.GetElementColor(element);
            l.intensity = 7f;
            l.range = 6f;
            l.shadows = LightShadows.None;

            ElementalProjectile proj = go.AddComponent<ElementalProjectile>();
            proj._element = element;
            proj._damage = damage;
            proj._maxDistance = Mathf.Max(6f, range);
            proj._caster = caster;
            proj._casterStats = casterStats;
            proj._direction = direction.normalized;
            return proj;
        }

        private void Update()
        {
            if (_detonated || Time.deltaTime <= 0f) return;

            float step = _speed * Time.deltaTime;
            Vector3 currentPos = transform.position;

            if (Physics.SphereCast(currentPos, 0.36f, _direction, out RaycastHit hit, step, ~0, QueryTriggerInteraction.Ignore))
            {
                if (_caster == null || (hit.transform != _caster && !hit.transform.IsChildOf(_caster)))
                {
                    transform.position = hit.point;
                    Detonate();
                    return;
                }
            }

            transform.position = currentPos + _direction * step;
            _traveled += step;
            if (_traveled >= _maxDistance)
            {
                Detonate();
            }
        }

        private void Detonate()
        {
            if (_detonated) return;
            _detonated = true;

            Vector3 pos = transform.position;
            ElementalVFXFactory.SpawnElementalNova(_element, pos - Vector3.up * 0.4f, 0.52f);

            Collider[] hits = Physics.OverlapSphere(pos, _explosionRadius, ~0, QueryTriggerInteraction.Ignore);
            HashSet<IDamageable> damaged = new HashSet<IDamageable>();
            int enemyHits = 0;

            for (int i = 0; i < hits.Length; i++)
            {
                Transform ht = hits[i].transform;
                if (_caster != null && (ht == _caster || ht.IsChildOf(_caster))) continue;

                IDamageable dmg = ht.GetComponentInParent<IDamageable>();
                if (dmg == null || !dmg.IsAlive || !damaged.Add(dmg)) continue;

                Vector3 push = (ht.position - pos);
                push.y = 0f;
                push = push.sqrMagnitude > 0.01f ? push.normalized * 5.5f : _direction * 5.5f;

                ElementalStatusHandler handler = ElementalStatusHandler.ResolveFor(ht);
                if (handler != null)
                {
                    handler.ApplyElementalHit(_element, _damage, push, pos, _casterStats);
                    enemyHits++;
                }
                else
                {
                    dmg.TakeDamage(_damage, push);
                }
            }

            if (enemyHits > 0)
            {
                FindAnyObjectByType<CameraShake>()?.Shake(0.12f, 0.09f);
            }

            Destroy(gameObject);
        }
    }
}
