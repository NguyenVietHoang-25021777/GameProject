using UnityEngine;

namespace GameProject.Skills
{
    /// <summary>
    /// Basic movement and action inputs that compose a movement-based skill sequence.
    /// </summary>
    public enum MoveStep
    {
        Forward,   // W
        Backward,  // S
        Left,      // A
        Right,     // D
        Jump,      // Space
        Dash       // Left Shift
    }

    /// <summary>
    /// Legacy modular skill effect pieces (retained for backward compatibility with Shards, Shrines, and old saves).
    /// </summary>
    public enum SkillEffectType
    {
        ForwardLunge,
        AreaShockwave,
        HighLeap,
        HealBurst,
        FlameNova,
        FrostSlow
    }

    /// <summary>
    /// Seven elemental affinities with unique status effects, reactions, and signature URP VFX.
    /// </summary>
    public enum ElementType
    {
        Fire,       // Hỏa — Burn DoT, Melt / Overload / Swirl
        Frost,      // Băng — Slow 50% / Freeze on 2nd stack, Melt / Superconduct / Swirl
        Lightning,  // Lôi — Chain lightning up to 3 targets (8m), Overload / Superconduct / Swirl
        Wind,       // Phong — Launch/Pull & Swirl spread
        Earth,      // Thổ — Stun 1.5s & Stone Shield
        Light,      // Quang — Healing / Radiant purification
        Void        // Hư Không — Black hole pull & 20% Lifesteal
    }

    /// <summary>
    /// Seven cast geometries / delivery forms that pair with any ElementType (49 combinations).
    /// </summary>
    public enum SkillFormType
    {
        DashStrike,        // Lao nhanh xuyên mục tiêu
        NovaBurst,         // Vụ nổ 360 độ quanh Player
        ProjectileVolley,  // Bắn 3 cầu/tia hình quạt
        MeteorSlam,        // Nhảy cao rồi giáng xuống tạo chấn động lớn
        VortexZone,        // Trận pháp / lốc xoáy tồn tại 4s (tick mỗi 0.5s)
        BeamSlash,         // Luồng kiếm khí / tia năng lượng xuyên tầm xa
        AuraShield         // Vòng hộ thể 6s (hiệu ứng riêng theo nguyên tố)
    }

    public static class SkillLabelUtility
    {
        public static string GetStepShortKey(MoveStep step)
        {
            switch (step)
            {
                case MoveStep.Forward: return "W";
                case MoveStep.Backward: return "S";
                case MoveStep.Left: return "A";
                case MoveStep.Right: return "D";
                case MoveStep.Jump: return "Space";
                case MoveStep.Dash: return "Shift";
                default: return step.ToString();
            }
        }

        public static string GetStepDisplayName(MoveStep step)
        {
            switch (step)
            {
                case MoveStep.Forward: return "Tiến (W)";
                case MoveStep.Backward: return "Lùi (S)";
                case MoveStep.Left: return "Trái (A)";
                case MoveStep.Right: return "Phải (D)";
                case MoveStep.Jump: return "Nhảy (Space)";
                case MoveStep.Dash: return "Lướt (Shift)";
                default: return step.ToString();
            }
        }

        public static string GetEffectDisplayName(SkillEffectType effect)
        {
            switch (effect)
            {
                case SkillEffectType.ForwardLunge: return "Lao tới";
                case SkillEffectType.AreaShockwave: return "Sóng xung kích";
                case SkillEffectType.HighLeap: return "Bật nhảy cao";
                case SkillEffectType.HealBurst: return "Hồi HP";
                case SkillEffectType.FlameNova: return "FlameNova (Hỏa Bộc)";
                case SkillEffectType.FrostSlow: return "FrostSlow (Băng Giá)";
                default: return effect.ToString();
            }
        }

        public static string GetElementDisplayName(ElementType element)
        {
            switch (element)
            {
                case ElementType.Fire: return "Hỏa";
                case ElementType.Frost: return "Băng";
                case ElementType.Lightning: return "Lôi";
                case ElementType.Wind: return "Phong";
                case ElementType.Earth: return "Thổ";
                case ElementType.Light: return "Quang";
                case ElementType.Void: return "Hư Không";
                default: return element.ToString();
            }
        }

        public static string GetElementShortTrait(ElementType element)
        {
            switch (element)
            {
                case ElementType.Fire: return "Thiêu đốt (Burn) • Tan Chảy / Quá Tải";
                case ElementType.Frost: return "Làm chậm 50% / Đóng băng 1.5s • Siêu Dẫn";
                case ElementType.Lightning: return "Sét dây chuyền 3 mục tiêu (8m) • Quá Tải";
                case ElementType.Wind: return "Hút/Hất tung • Khuếch Tán lan nguyên tố";
                case ElementType.Earth: return "Làm choáng 1.5s • Tạo Giáp Đá chặn sát thương";
                case ElementType.Light: return "Hồi HP liên tục • Sát thương Quang Minh";
                case ElementType.Void: return "Hút hố đen • Hút máu 20% (Lifesteal)";
                default: return string.Empty;
            }
        }

        public static string GetFormDisplayName(SkillFormType form)
        {
            switch (form)
            {
                case SkillFormType.DashStrike: return "Chém Lướt";
                case SkillFormType.NovaBurst: return "Bộc Phá 360°";
                case SkillFormType.ProjectileVolley: return "Loạt Cầu 3 Tia";
                case SkillFormType.MeteorSlam: return "Thiên Thạch Giáng";
                case SkillFormType.VortexZone: return "Trận Pháp (4s)";
                case SkillFormType.BeamSlash: return "Kiếm Khí Xuyên";
                case SkillFormType.AuraShield: return "Vòng Hộ Thể (6s)";
                default: return form.ToString();
            }
        }

        public static string GetFormDescription(SkillFormType form)
        {
            switch (form)
            {
                case SkillFormType.DashStrike: return "Lao nhanh xuyên mục tiêu, để lại vệt nguyên tố";
                case SkillFormType.NovaBurst: return "Vụ nổ 360° diện rộng quanh nhân vật";
                case SkillFormType.ProjectileVolley: return "Bắn 3 quả cầu năng lượng hình quạt phía trước";
                case SkillFormType.MeteorSlam: return "Nhảy vọt lên không trung rồi giáng đòn chấn động";
                case SkillFormType.VortexZone: return "Triệu hồi vùng lốc/trận pháp 4s (gây DMG mỗi 0.5s)";
                case SkillFormType.BeamSlash: return "Phóng tia kiếm khí xuyên thấu tầm xa thẳng phía trước";
                case SkillFormType.AuraShield: return "Vòng hộ thể 6s (Quang: hồi HP, Thổ: giáp, Phong: +40% tốc, Hỏa/Lôi: giật gần)";
                default: return string.Empty;
            }
        }

        public static Color GetElementColor(ElementType element)
        {
            switch (element)
            {
                case ElementType.Fire: return new Color(1.0f, 0.36f, 0.12f, 1f);
                case ElementType.Frost: return new Color(0.32f, 0.86f, 1.0f, 1f);
                case ElementType.Lightning: return new Color(0.58f, 0.44f, 1.0f, 1f);
                case ElementType.Wind: return new Color(0.28f, 0.94f, 0.66f, 1f);
                case ElementType.Earth: return new Color(0.92f, 0.66f, 0.24f, 1f);
                case ElementType.Light: return new Color(1.0f, 0.92f, 0.48f, 1f);
                case ElementType.Void: return new Color(0.72f, 0.22f, 0.96f, 1f);
                default: return Color.white;
            }
        }

        public static Color GetElementHdrColor(ElementType element, float intensity = 3.4f)
        {
            Color c = GetElementColor(element);
            return new Color(c.r * intensity, c.g * intensity, c.b * intensity, 1f);
        }
    }
}
