using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using GameProject.Combat;
using GameProject.Player;
using GameProject.Stats;

namespace GameProject.Skills
{
    /// <summary>
    /// 6-second orbiting elemental barrier attached to the Player for AuraShield:
    /// - Light: continuous HP regen (+8 HP/s)
    /// - Earth: Stone Shield absorbing 65 damage
    /// - Wind: +40% movement speed boost
    /// - Fire / Lightning / Frost / Void: periodic elemental pulses damaging nearby enemies (3.6m)
    /// </summary>
    public class ElementalAuraShield : MonoBehaviour
    {
        private ElementType _element;
        private float _pulseDamage;
        private float _radius = 3.6f;
        private float _duration = 6.0f;
        private float _elapsed;
        private float _tickTimer;

        private PlayerStats _stats;
        private ThirdPersonPlayerController _playerCtrl;
        private bool _appliedWindBuff;

        public static ElementalAuraShield ActivateOn(
            Transform player,
            ElementType element,
            float pulseDamage,
            float radius)
        {
            if (player == null) return null;

            // Replace existing shield cleanly so buffs never stack endlessly
            ElementalAuraShield existing = player.GetComponentInChildren<ElementalAuraShield>();
            if (existing != null)
            {
                existing.CleanupBuffs();
                Destroy(existing.gameObject);
            }

            GameObject go = new GameObject($"AuraShield_{element}");
            go.transform.SetParent(player);
            go.transform.localPosition = Vector3.zero;

            // Rotating ground rune ring + orbiting shields/sparks
            ElementalVFXFactory.SpawnGroundRing(go.transform, element, 3.2f, 1.2f, 95f, loop: true);
            ElementalVFXFactory.AddFlashLight(go.transform, SkillLabelUtility.GetElementColor(element), 9f, 7f, 6.0f);

            GameObject orbit = new GameObject("OrbitShieldNodes");
            orbit.transform.SetParent(go.transform);
            orbit.transform.localPosition = Vector3.up * 1.05f;
            orbit.AddComponent<SpinVisualBehaviour>().eulerSpeed = new Vector3(0f, 145f, 0f);

            Material nodeMat = element == ElementType.Earth
                ? ElementalVFXFactory.GetEarthRockMat()
                : ElementalVFXFactory.GetParticleMat(element, SkillVFXController.Resolve()?.TexSoftGlow, additive: true, hdrIntensity: 3.4f);

            for (int i = 0; i < 4; i++)
            {
                float a = (i / 4f) * Mathf.PI * 2f;
                GameObject plate = GameObject.CreatePrimitive(element == ElementType.Earth ? PrimitiveType.Cube : PrimitiveType.Sphere);
                plate.name = $"ShieldNode_{i}";
                Destroy(plate.GetComponent<Collider>());
                plate.transform.SetParent(orbit.transform);
                plate.transform.localPosition = new Vector3(Mathf.Cos(a) * 1.15f, 0f, Mathf.Sin(a) * 1.15f);
                plate.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                plate.transform.localScale = element == ElementType.Earth
                    ? new Vector3(0.18f, 0.72f, 0.55f)
                    : Vector3.one * 0.28f;
                MeshRenderer mr = plate.GetComponent<MeshRenderer>();
                mr.sharedMaterial = nodeMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }

            ElementalAuraShield shield = go.AddComponent<ElementalAuraShield>();
            shield._element = element;
            shield._pulseDamage = pulseDamage;
            shield._radius = Mathf.Max(2.8f, radius);
            shield._stats = player.GetComponent<PlayerStats>();
            shield._playerCtrl = player.GetComponent<ThirdPersonPlayerController>();
            shield.ApplyInitialBuff();
            return shield;
        }

        private void ApplyInitialBuff()
        {
            if (_element == ElementType.Earth && _stats != null)
            {
                _stats.AddShield(65f, _duration);
            }
            else if (_element == ElementType.Wind && _playerCtrl != null)
            {
                _playerCtrl.MoveSpeedMultiplier = 1.4f;
                _appliedWindBuff = true;
            }
            else if (_element == ElementType.Light && _stats != null)
            {
                _stats.Heal(16f); // immediate heal burst + ongoing regen
            }
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f) return;

            _elapsed += Time.deltaTime;
            if (_elapsed >= _duration)
            {
                CleanupBuffs();
                Destroy(gameObject);
                return;
            }

            if (_element == ElementType.Light && _stats != null && _stats.IsAlive)
            {
                _stats.Heal(8f * Time.deltaTime);
            }

            // Fire / Lightning / Frost / Void (and mild shock on others) zap nearby enemies every 0.6s
            if (_element == ElementType.Fire || _element == ElementType.Lightning ||
                _element == ElementType.Frost || _element == ElementType.Void)
            {
                _tickTimer -= Time.deltaTime;
                if (_tickTimer <= 0f)
                {
                    _tickTimer = 0.6f;
                    PulseOffensiveAura();
                }
            }
        }

        private void OnDestroy()
        {
            CleanupBuffs();
        }

        private void CleanupBuffs()
        {
            if (_appliedWindBuff && _playerCtrl != null)
            {
                _playerCtrl.MoveSpeedMultiplier = 1f;
                _appliedWindBuff = false;
            }
        }

        private void PulseOffensiveAura()
        {
            Transform caster = transform.parent;
            Vector3 center = caster != null ? caster.position : transform.position;
            Collider[] hits = Physics.OverlapSphere(center + Vector3.up * 0.9f, _radius, ~0, QueryTriggerInteraction.Ignore);
            HashSet<IDamageable> hitSet = new HashSet<IDamageable>();

            for (int i = 0; i < hits.Length; i++)
            {
                Transform ht = hits[i].transform;
                if (caster != null && (ht == caster || ht.IsChildOf(caster))) continue;

                IDamageable dmg = ht.GetComponentInParent<IDamageable>();
                if (dmg == null || !dmg.IsAlive || !hitSet.Add(dmg)) continue;

                if (_element == ElementType.Lightning)
                {
                    ElementalVFXFactory.SpawnLightningChain(center + Vector3.up * 1.1f, ht.position + Vector3.up * 1.0f, 0.22f, 0.18f);
                }

                ElementalStatusHandler handler = ElementalStatusHandler.ResolveFor(ht);
                if (handler != null)
                {
                    handler.ApplyElementalHit(_element, _pulseDamage, Vector3.zero, center, _stats, allowChain: false);
                }
                else
                {
                    dmg.TakeDamage(_pulseDamage, Vector3.zero);
                }
            }
        }
    }
}
