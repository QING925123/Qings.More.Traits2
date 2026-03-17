using System.Text;
using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Traits.Patches
{
    // 技能描述补丁，用于在技能悬浮窗中显示遗忘速度
    [StaticConstructorOnStartup]
    public static class Patch_技能描述补丁
    {
        // 检查是否存在原版技能拓展（VSE）模组
        private static bool HasVSEMod => ModsConfig.IsActive("OskarPotocki.VanillaSkillsExpanded");

        // 静态构造函数，注册补丁
        static Patch_技能描述补丁()
        {
            // 创建Harmony实例
            var harmony = new Harmony("QING_Traits.SkillUI");
            
            // 获取GetSkillDescription方法
            var method = AccessTools.Method(typeof(SkillUI), "GetSkillDescription", null, null);
            
            // 注册后置补丁
            harmony.Patch(method, null, new HarmonyMethod(typeof(Patch_技能描述补丁), "AddForgetRateDescription"), null, null);
        }

        // 后置补丁，在技能描述中添加遗忘速度信息
        public static void AddForgetRateDescription(SkillRecord sk, ref string __result)
        {
            // 检查设置是否启用显示
            if (Qing_Mod.Settings == null || !Qing_Mod.Settings.ShowSkillForgetRate)
            {
                return;
            }

            // 检查pawn是否存在
            Pawn pawn = Traverse.Create(sk).Field("pawn").GetValue<Pawn>();
            if (pawn == null)
            {
                return;
            }

            // 获取遗忘速度倍率
            float forgetRateFactor = pawn.GetStatValue(QING_TraitsDefOf.QING_SkillForgetRateFactor, true);

            // 无论遗忘速度是否为默认值，都添加到描述中（用于调试）
            StringBuilder stringBuilder = new StringBuilder();
            stringBuilder.AppendLine();
            stringBuilder.AppendLine();
            
            // 检查是否有VSE模组
            if (HasVSEMod)
            {
                // 如果有VSE，按照VSE的风格显示
                stringBuilder.AppendLine("QING_ForgetRate_VSE".Translate().AsTipTitle() + ": " + forgetRateFactor.ToStringPercent());
            }
            else
            {
                // 如果没有VSE，按照我们自己的风格显示
                stringBuilder.AppendLine("QING_ForgetRate".Translate().AsTipTitle() + ": " + forgetRateFactor.ToStringPercent());
            }
            
            // 添加详细信息
            stringBuilder.AppendLine("  - " + "QING_BaseValue".Translate() + ": 100%");
            stringBuilder.AppendLine("  - " + "QING_TraitEffect".Translate() + ": " + (forgetRateFactor - 1f).ToStringPercent());
            
            // 解释遗忘速度的影响
            if (forgetRateFactor > 1f)
            {
                stringBuilder.AppendLine("  - " + "QING_Effect_Faster".Translate());
            }
            else if (forgetRateFactor < 1f)
            {
                stringBuilder.AppendLine("  - " + "QING_Effect_Slower".Translate());
            }
            else
            {
                stringBuilder.AppendLine("  - " + "QING_Effect_Normal".Translate());
            }

            __result += stringBuilder.ToString();
        }
    }
}
