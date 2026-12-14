using System;
using System.Collections.Generic;
using UnityEngine;
using GameProject.Enemies;
using GameProject.Feedback;
using GameProject.Skills;
using GameProject.Stats;

namespace GameProject.Combat
{
    public enum ElementalReactionType
    {
        None,
        Melt,         // Fire + Frost -> 1.8x damage + steam explosion
        Overload,     // Fire + Lightning -> AoE blast + knockback
        Superconduct, // Frost + Lightning -> -35% armor (1.35x damage taken for 5s)
        Swirl         // Wind + (Fire/Frost/Lightning) -> spread element & splash damage
    }

    /// <summary>
    /// Attached to EnemyController. Tracks active elemental aura (5s), executes per-element status effects
    /// (Fire Burn, Frost Slow/Freeze, Lightning 3-target Chain, Wind Launch/Pull, Earth 1.5s Stun, Void Pull + 20% Lifesteal),
    /// and triggers all 4 Elemental Reactions (TAN CHẢY!, QUÁ TẢI!, SIÊU DẪN!, KHUẾCH TÁN!) with floating text & URP VFX.
    /// </summary>
    [RequireComponent(typeof(EnemyController))]
    public class ElementalStatusHandler : MonoBehaviour
    {
        [Header("Elemental Aura & Reaction Tuning")]
        [SerializeField] private float auraDuration = 5.0f;
        [SerializeField] private float fireBurnDuration = 4.0f;
        [SerializeField] private float fireBurnDps = 8.0f;
        [SerializeField] private float frostSlowDuration = 4.0f;
        [SerializeField] private float frostFreezeDuration = 1.5f;
        [SerializeField] private float earthStunDuration = 1.5f;
        [SerializeField] private float lightningChainRadius = 8.0f;
        [SerializeField] private int lightningMaxChains = 3;
        [SerializeField] private float superconductDuration = 5.0f;
        [SerializeField] private float superconductDamageMult = 1.35f;
        [SerializeField] private float meltDamageMult = 1.8f;
        [SerializeField] private float overloadRadius = 5.0f;
        [SerializeField] private float overloadBonusDamage = 28.0f;
        [SerializeField] private float swirlRadius = 6.0f;
        [SerializeField] private float voidLifestealRatio = 0.20f;

        private EnemyController _enemy;
        private bool _hasActiveAura;
        private ElementType _activeElement;
        private float _auraTimer;
        private float _superconductTimer;
        private int _frostStacks;
        private GameObject _freezeVfx;
        private GameObject _stunVfx;

        public bool HasActiveAura => _hasActiveAura && _auraTimer > 0f;
        public ElementType ActiveElement => _activeElement;
        public float AuraRemainingTime => _auraTimer;
        public bool IsSuperconducted => _superconductTimer > 0f;
        public float DamageTakenMultiplier => _superconductTimer > 0f ? superconductDamageMult : 1f;
        public ElementalReactionType LastTriggeredReaction { get; private set; } = ElementalReactionType.None;

        public static event Action<ElementalStatusHandler, ElementalReactionType> OnAnyReactionTriggered;

        private void Awake()
        {
            _enemy = GetComponent<EnemyController>();
        }

        private void Update()
        {
            if (Time.deltaTime <= 0f) return;

            if (_hasActiveAura)
            {
                _auraTimer -= Time.deltaTime;
                if (_auraTimer <= 0f)
                {
                    _hasActiveAura = false;
                    _auraTimer = 0f;
                    _frostStacks = 0;
                }
            }

            if (_superconductTimer > 0f)
            {
                _superconductTimer = Mathf.Max(0f, _superconductTimer - Time.deltaTime);
            }
        }

        public static ElementalStatusHandler ResolveFor(Component target)
        {
            if (target == null) return null;
            EnemyController enemy = target.GetComponentInParent<EnemyController>();
            if (enemy == null) return null;

            ElementalStatusHandler handler = enemy.GetComponent<ElementalStatusHandler>();
            if (handler == null)
            {
                handler = enemy.gameObject.AddComponent<ElementalStatusHandler>();
            }
            return handler;
        }

        public void ClearAllOnDeath()
        {
            _hasActiveAura = false;
            _auraTimer = 0f;
            _superconductTimer = 0f;
            _frostStacks = 0;
            if (_freezeVfx != null) { Destroy(_freezeVfx); _freezeVfx = null; }
            if (_stunVfx != null) { Destroy(_stunVfx); _stunVfx = null; }
        }

        /// <summary>
        /// Applies elemental damage, checks & executes Elemental Reactions against existing aura,
        /// applies per-element status effects (Burn, Slow/Freeze, Chain Lightning, Wind, Stun, Void Lifesteal),
        /// and updates the 5s elemental aura.
        /// </summary>
        public ElementalReactionType ApplyElementalHit(
            ElementType incomingElement,
            float rawDamage,
            Vector3 knockback,
            Vector3 skillOrigin,
            PlayerStats casterStats = null,
            bool allowChain = true,
            bool allowReaction = true)
        {
            if (_enemy == null) _enemy = GetComponent<EnemyController>();
            if (_enemy == null || !_enemy.IsAlive) return ElementalReactionType.None;

            float finalDamage = Mathf.Max(1f, rawDamage) * DamageTakenMultiplier;
            ElementalReactionType reaction = ElementalReactionType.None;
            ElementType swirlCarriedElement = incomingElement;

            // 1. Check Elemental Reactions when hitting an enemy with an active aura
            if (allowReaction && HasActiveAura && _activeElement != incomingElement)
            {
                reaction = DetectReaction(_activeElement, incomingElement, out swirlCarriedElement);
            }

            Vector3 headPos = transform.position + Vector3.up * 2.1f;

            if (reaction == ElementalReactionType.Melt)
            {
                finalDamage *= meltDamageMult;
                ConsumeAura();
                FloatingReactionText.Spawn(headPos, "TAN CHẢY!", new Color(1.0f, 0.56f, 0.22f, 1f), 1.25f);
                ElementalVFXFactory.SpawnReactionBurst(ElementalReactionType.Melt, transform.position + Vector3.up * 0.8f, ElementType.Fire);
                HitStopManager.Trigger(0.055f, 0.04f);
            }
            else if (reaction == ElementalReactionType.Overload)
            {
                ConsumeAura();
                FloatingReactionText.Spawn(headPos, "QUÁ TẢI!", new Color(1.0f, 0.34f, 0.86f, 1f), 1.3f);
                ElementalVFXFactory.SpawnReactionBurst(ElementalReactionType.Overload, transform.position + Vector3.up * 0.8f, ElementType.Lightning);
                HitStopManager.Trigger(0.06f, 0.04f);
                TriggerOverloadExplosion(casterStats);
            }
            else if (reaction == ElementalReactionType.Superconduct)
            {
                _superconductTimer = superconductDuration;
                ConsumeAura();
                FloatingReactionText.Spawn(headPos, "SIÊU DẪN!", new Color(0.55f, 0.88f, 1.0f, 1f), 1.2f);
                ElementalVFXFactory.SpawnReactionBurst(ElementalReactionType.Superconduct, transform.position + Vector3.up * 0.8f, ElementType.Frost);
                HitStopManager.Trigger(0.045f, 0.05f);
            }
            else if (reaction == ElementalReactionType.Swirl)
            {
                ConsumeAura();
                FloatingReactionText.Spawn(headPos, "KHUẾCH TÁN!", SkillLabelUtility.GetElementColor(swirlCarriedElement), 1.25f);
                ElementalVFXFactory.SpawnReactionBurst(ElementalReactionType.Swirl, transform.position + Vector3.up * 0.8f, swirlCarriedElement);
                TriggerSwirlSpread(swirlCarriedElement, finalDamage * 0.7f, casterStats);
            }

            if (reaction != ElementalReactionType.None)
            {
                LastTriggeredReaction = reaction;
                OnAnyReactionTriggered?.Invoke(this, reaction);
            }

            // 2. Apply actual damage + knockback to EnemyController
            _enemy.TakeDamage(finalDamage, knockback);

            // 3. Apply Void Lifesteal (20% of damage healed to Player)
            if (incomingElement == ElementType.Void && casterStats != null && casterStats.IsAlive)
            {
                casterStats.Heal(finalDamage * voidLifestealRatio);
            }

            // 4. Refresh elemental aura (if not consumed by a reaction) and trigger element-specific status
            if (_enemy.IsAlive)
            {
                if (reaction == ElementalReactionType.None)
                {
                    if (_hasActiveAura && _activeElement == ElementType.Frost && incomingElement == ElementType.Frost)
                    {
                        _frostStacks++;
                    }
                    else
                    {
                        _frostStacks = incomingElement == ElementType.Frost ? 1 : 0;
                    }

                    _hasActiveAura = true;
                    _activeElement = incomingElement;
                    _auraTimer = auraDuration;
                }

                ApplyElementStatusEffect(incomingElement, finalDamage, skillOrigin, casterStats, allowChain);
            }

            return reaction;
        }

        private void ApplyElementStatusEffect(
            ElementType element,
            float dealtDamage,
            Vector3 skillOrigin,
            PlayerStats casterStats,
            bool allowChain)
        {
            switch (element)
            {
                case ElementType.Fire:
                    _enemy.ApplyBurn(fireBurnDuration, fireBurnDps);
                    break;

                case ElementType.Frost:
                    _enemy.ApplySlow(frostSlowDuration, 0.5f);
                    if (_frostStacks >= 2)
                    {
                        _frostStacks = 0;
                        _enemy.ApplyStunOrFreeze(frostFreezeDuration);
                        FloatingReactionText.Spawn(transform.position + Vector3.up * 1.9f, "ĐÓNG BĂNG!", new Color(0.45f, 0.94f, 1f), 1.05f);
                        if (_freezeVfx != null) Destroy(_freezeVfx);
                        _freezeVfx = ElementalVFXFactory.SpawnFreezeBlock(transform, frostFreezeDuration);
                    }
                    break;

                case ElementType.Lightning:
                    if (allowChain)
                    {
                        TriggerChainLightning(dealtDamage * 0.6f, casterStats);
                    }
                    break;

                case ElementType.Wind:
                    // Pull lightly toward skill center & lift upward
                    Vector3 toCenter = skillOrigin - transform.position;
                    toCenter.y = 0f;
                    Vector3 pullVec = toCenter.sqrMagnitude > 0.25f ? toCenter.normalized * 5.5f : Vector3.zero;
                    _enemy.ApplyExternalImpulse(pullVec + Vector3.up * 4.2f);
                    break;

                case ElementType.Earth:
                    _enemy.ApplyStunOrFreeze(earthStunDuration);
                    FloatingReactionText.Spawn(transform.position + Vector3.up * 1.9f, "CHOÁNG!", new Color(0.98f, 0.76f, 0.26f), 1.0f);
                    if (_stunVfx != null) Destroy(_stunVfx);
                    _stunVfx = ElementalVFXFactory.SpawnStunRing(transform, earthStunDuration);
                    break;

                case ElementType.Void:
                    Vector3 toHole = skillOrigin - transform.position;
                    toHole.y = 0f;
                    if (toHole.sqrMagnitude > 0.2f)
                    {
                        _enemy.ApplyExternalImpulse(toHole.normalized * 7.5f);
                    }
                    break;
            }
        }

        private void TriggerChainLightning(float chainDamage, PlayerStats casterStats)
        {
            Vector3 origin = transform.position + Vector3.up * 1.0f;
            Collider[] hits = Physics.OverlapSphere(origin, lightningChainRadius, ~0, QueryTriggerInteraction.Ignore);

            HashSet<EnemyController> visited = new HashSet<EnemyController> { _enemy };
            List<EnemyController> targets = new List<EnemyController>();

            for (int i = 0; i < hits.Length; i++)
            {
                EnemyController other = hits[i].GetComponentInParent<EnemyController>();
                if (other == null || !other.IsAlive || !visited.Add(other)) continue;
                targets.Add(other);
            }

            targets.Sort((a, b) =>
                (a.transform.position - transform.position).sqrMagnitude
                    .CompareTo((b.transform.position - transform.position).sqrMagnitude));

            Vector3 prevPos = origin;
            int count = Mathf.Min(lightningMaxChains, targets.Count);
            for (int i = 0; i < count; i++)
            {
                EnemyController next = targets[i];
                Vector3 nextPos = next.transform.position + Vector3.up * 1.0f;
                ElementalVFXFactory.SpawnLightningChain(prevPos, nextPos);

                ElementalStatusHandler nextHandler = ResolveFor(next);
                nextHandler?.ApplyElementalHit(
                    ElementType.Lightning,
                    chainDamage,
                    Vector3.zero,
                    origin,
                    casterStats,
                    allowChain: false,
                    allowReaction: true);

                prevPos = nextPos;
            }
        }

        private void TriggerOverloadExplosion(PlayerStats casterStats)
        {
            Vector3 center = transform.position + Vector3.up * 0.6f;
            Collider[] hits = Physics.OverlapSphere(center, overloadRadius, ~0, QueryTriggerInteraction.Ignore);
            HashSet<IDamageable> damaged = new HashSet<IDamageable>();

            for (int i = 0; i < hits.Length; i++)
            {
                EnemyController enemy = hits[i].GetComponentInParent<EnemyController>();
                if (enemy == null || !enemy.IsAlive || !damaged.Add(enemy)) continue;

                Vector3 outDir = enemy.transform.position - transform.position;
                outDir.y = 0f;
                outDir = outDir.sqrMagnitude > 0.01f ? outDir.normalized : Vector3.forward;
                enemy.TakeDamage(overloadBonusDamage, outDir * 12f + Vector3.up * 4.5f);
            }
        }

        private void TriggerSwirlSpread(ElementType carriedElement, float splashDamage, PlayerStats casterStats)
        {
            Vector3 center = transform.position + Vector3.up * 0.8f;
            Collider[] hits = Physics.OverlapSphere(center, swirlRadius, ~0, QueryTriggerInteraction.Ignore);
            HashSet<EnemyController> visited = new HashSet<EnemyController> { _enemy };

            for (int i = 0; i < hits.Length; i++)
            {
                EnemyController other = hits[i].GetComponentInParent<EnemyController>();
                if (other == null || !other.IsAlive || !visited.Add(other)) continue;

                ElementalStatusHandler otherHandler = ResolveFor(other);
                otherHandler?.ApplyElementalHit(
                    carriedElement,
                    splashDamage,
                    Vector3.zero,
                    center,
                    casterStats,
                    allowChain: false,
                    allowReaction: false);
            }
        }

        private void ConsumeAura()
        {
            _hasActiveAura = false;
            _auraTimer = 0f;
            _frostStacks = 0;
        }

        public static ElementalReactionType DetectReaction(ElementType existing, ElementType incoming, out ElementType swirlCarried)
        {
            swirlCarried = incoming;
            if (existing == incoming) return ElementalReactionType.None;

            // Fire + Frost -> Melt
            if ((existing == ElementType.Fire && incoming == ElementType.Frost) ||
                (existing == ElementType.Frost && incoming == ElementType.Fire))
            {
                return ElementalReactionType.Melt;
            }

            // Fire + Lightning -> Overload
            if ((existing == ElementType.Fire && incoming == ElementType.Lightning) ||
                (existing == ElementType.Lightning && incoming == ElementType.Fire))
            {
                return ElementalReactionType.Overload;
            }

            // Frost + Lightning -> Superconduct
            if ((existing == ElementType.Frost && incoming == ElementType.Lightning) ||
                (existing == ElementType.Lightning && incoming == ElementType.Frost))
            {
                return ElementalReactionType.Superconduct;
            }

            // Wind + (Fire / Frost / Lightning) -> Swirl
            if (incoming == ElementType.Wind && IsSwirlable(existing))
            {
                swirlCarried = existing;
                return ElementalReactionType.Swirl;
            }

            if (existing == ElementType.Wind && IsSwirlable(incoming))
            {
                swirlCarried = incoming;
                return ElementalReactionType.Swirl;
            }

            return ElementalReactionType.None;
        }

        private static bool IsSwirlable(ElementType e)
        {
            return e == ElementType.Fire || e == ElementType.Frost || e == ElementType.Lightning;
        }
    }
}
