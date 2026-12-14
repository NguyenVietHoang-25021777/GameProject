using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace GameProject.Skills
{
    /// <summary>
    /// Runtime-editable data definition for a movement-combo skill.
    /// Supports the 7-Element x 7-Form multi-elemental system while remaining 100% backward-compatible
    /// with legacy SkillEffectType skills from old JSON saves or shrines.
    /// </summary>
    [Serializable]
    public class CustomSkillData
    {
        public string skillName = "Chiêu thức mới";
        public List<MoveStep> comboSteps = new List<MoveStep>();

        // Multi-elemental fields (v2)
        public bool isElementalSkill;
        public ElementType element = ElementType.Fire;
        public SkillFormType form = SkillFormType.NovaBurst;
        [Min(0f)] public float baseDamage = 32f;
        [Min(1f)] public float range = 5.0f;

        // Legacy modular effects list (kept for backward compatibility with old saves / SecretSkillShrine)
        public List<SkillEffectType> effects = new List<SkillEffectType>();

        [Min(0f)] public float staminaCost = 25f;
        [Min(0.1f)] public float cooldown = 2.5f;

        public CustomSkillData()
        {
        }

        /// <summary>
        /// Multi-elemental constructor: automatically computes balanced Damage, Stamina, Cooldown, and Range.
        /// </summary>
        public CustomSkillData(
            string name,
            IEnumerable<MoveStep> steps,
            ElementType skillElement,
            SkillFormType skillForm)
        {
            skillName = name;
            comboSteps = steps != null ? new List<MoveStep>(steps) : new List<MoveStep>();
            isElementalSkill = true;
            element = skillElement;
            form = skillForm;
            ComputeStats(skillElement, skillForm, out baseDamage, out staminaCost, out cooldown, out range);
            effects = new List<SkillEffectType>();
        }

        /// <summary>
        /// Legacy constructor (kept for SecretSkillShrine and old code paths) — auto-maps onto Elemental + Form.
        /// </summary>
        public CustomSkillData(
            string name,
            IEnumerable<MoveStep> steps,
            IEnumerable<SkillEffectType> skillEffects,
            float cost,
            float cd)
        {
            skillName = name;
            comboSteps = steps != null ? new List<MoveStep>(steps) : new List<MoveStep>();
            effects = skillEffects != null ? new List<SkillEffectType>(skillEffects) : new List<SkillEffectType>();
            staminaCost = Mathf.Max(0f, cost);
            cooldown = Mathf.Max(0.1f, cd);
            MigrateLegacyIfNeeded();
        }

        public static void ComputeStats(
            ElementType element,
            SkillFormType form,
            out float damage,
            out float stamina,
            out float cooldown,
            out float range)
        {
            switch (form)
            {
                case SkillFormType.DashStrike:
                    damage = 32f; stamina = 22f; cooldown = 2.4f; range = 7.5f;
                    break;
                case SkillFormType.NovaBurst:
                    damage = 36f; stamina = 26f; cooldown = 3.0f; range = 5.4f;
                    break;
                case SkillFormType.ProjectileVolley:
                    damage = 22f; stamina = 24f; cooldown = 2.6f; range = 16.0f;
                    break;
                case SkillFormType.MeteorSlam:
                    damage = 46f; stamina = 32f; cooldown = 4.0f; range = 6.2f;
                    break;
                case SkillFormType.VortexZone:
                    damage = 14f; stamina = 30f; cooldown = 5.0f; range = 5.0f; // per 0.5s tick x 8 ticks
                    break;
                case SkillFormType.BeamSlash:
                    damage = 40f; stamina = 28f; cooldown = 3.2f; range = 14.0f;
                    break;
                case SkillFormType.AuraShield:
                    damage = 12f; stamina = 26f; cooldown = 6.0f; range = 3.6f;
                    break;
                default:
                    damage = 30f; stamina = 25f; cooldown = 3.0f; range = 5.0f;
                    break;
            }

            // Elemental flavor multipliers
            switch (element)
            {
                case ElementType.Fire:
                    damage *= 1.12f;
                    break;
                case ElementType.Frost:
                    range *= 1.08f;
                    break;
                case ElementType.Lightning:
                    cooldown *= 0.90f;
                    break;
                case ElementType.Wind:
                    stamina *= 0.88f;
                    cooldown *= 0.92f;
                    break;
                case ElementType.Earth:
                    damage *= 1.15f;
                    stamina *= 1.08f;
                    break;
                case ElementType.Light:
                    stamina *= 0.92f;
                    break;
                case ElementType.Void:
                    damage *= 1.08f;
                    stamina *= 1.06f;
                    break;
            }

            damage = Mathf.Round(damage);
            stamina = Mathf.Round(stamina);
            cooldown = Mathf.Round(cooldown * 10f) * 0.1f;
            range = Mathf.Round(range * 10f) * 0.1f;
        }

        public void MigrateLegacyIfNeeded()
        {
            if (isElementalSkill)
            {
                if (baseDamage <= 0.01f || range <= 0.1f)
                {
                    ComputeStats(element, form, out float d, out float s, out float c, out float r);
                    if (baseDamage <= 0.01f) baseDamage = d;
                    if (range <= 0.1f) range = r;
                    if (staminaCost <= 0f) staminaCost = s;
                    if (cooldown <= 0.05f) cooldown = c;
                }
                return;
            }

            // Convert legacy SkillEffectType list cleanly into an equivalent (Element, Form)
            isElementalSkill = true;
            if (effects == null || effects.Count == 0)
            {
                element = ElementType.Fire;
                form = SkillFormType.NovaBurst;
            }
            else
            {
                if (effects.Contains(SkillEffectType.FlameNova)) element = ElementType.Fire;
                else if (effects.Contains(SkillEffectType.FrostSlow)) element = ElementType.Frost;
                else if (effects.Contains(SkillEffectType.HealBurst)) element = ElementType.Light;
                else if (effects.Contains(SkillEffectType.HighLeap)) element = ElementType.Earth;
                else if (effects.Contains(SkillEffectType.ForwardLunge)) element = ElementType.Wind;
                else element = ElementType.Lightning;

                if (effects.Contains(SkillEffectType.HighLeap)) form = SkillFormType.MeteorSlam;
                else if (effects.Contains(SkillEffectType.ForwardLunge)) form = SkillFormType.DashStrike;
                else if (effects.Contains(SkillEffectType.HealBurst)) form = SkillFormType.AuraShield;
                else form = SkillFormType.NovaBurst;
            }

            ComputeStats(element, form, out float dmg, out float stam, out float cd, out float rng);
            baseDamage = dmg;
            range = rng;
            if (staminaCost <= 0f) staminaCost = stam;
            if (cooldown <= 0.05f) cooldown = cd;
        }

        public CustomSkillData Clone()
        {
            CustomSkillData copy = new CustomSkillData
            {
                skillName = skillName,
                comboSteps = comboSteps != null ? new List<MoveStep>(comboSteps) : new List<MoveStep>(),
                isElementalSkill = isElementalSkill,
                element = element,
                form = form,
                baseDamage = baseDamage,
                range = range,
                effects = effects != null ? new List<SkillEffectType>(effects) : new List<SkillEffectType>(),
                staminaCost = staminaCost,
                cooldown = cooldown
            };
            copy.MigrateLegacyIfNeeded();
            return copy;
        }

        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(skillName)
                && comboSteps != null && comboSteps.Count >= 3 && comboSteps.Count <= 4
                && (isElementalSkill || (effects != null && effects.Count >= 1));
        }

        public bool HasSameCombo(List<MoveStep> otherSteps)
        {
            if (comboSteps == null || otherSteps == null || comboSteps.Count != otherSteps.Count)
            {
                return false;
            }

            for (int i = 0; i < comboSteps.Count; i++)
            {
                if (comboSteps[i] != otherSteps[i])
                {
                    return false;
                }
            }

            return true;
        }

        public string FormatComboString()
        {
            if (comboSteps == null || comboSteps.Count == 0)
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < comboSteps.Count; i++)
            {
                if (i > 0) sb.Append(" → ");
                sb.Append(SkillLabelUtility.GetStepShortKey(comboSteps[i]));
            }

            return sb.ToString();
        }

        public string FormatEffectsString()
        {
            if (isElementalSkill)
            {
                return $"{SkillLabelUtility.GetElementDisplayName(element)} • {SkillLabelUtility.GetFormDisplayName(form)}";
            }

            if (effects == null || effects.Count == 0)
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < effects.Count; i++)
            {
                if (i > 0) sb.Append(" + ");
                sb.Append(SkillLabelUtility.GetEffectDisplayName(effects[i]));
            }

            return sb.ToString();
        }
    }
}
