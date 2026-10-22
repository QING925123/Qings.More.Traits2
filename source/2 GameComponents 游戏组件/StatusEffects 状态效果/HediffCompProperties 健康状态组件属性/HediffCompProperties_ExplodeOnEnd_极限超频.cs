using System;
using Verse;
using RimWorld;

namespace QING_Traits
{
    /// <summary>
    /// 爆炸结束组件属性类
    /// 当状态结束时对目标造成伤害
    /// </summary>
    public class HediffCompProperties_ExplodeOnEnd : HediffCompProperties
    {
        public HediffCompProperties_ExplodeOnEnd()
        {
            this.compClass = typeof(HediffComp_ExplodeOnEnd);
        }

        // 可配置属性
        public float damageAmount = 9999f;

        // 使用字符串引用而不是直接的DefOf引用
        public string damageDefName = "Burn";

        // 延迟解析的DamageDef引用
        [Unsaved]
        private DamageDef resolvedDamageDef;

        // 翻译键
        public string descriptionKey = "HediffExplodeOnEnd_Description";
        public string warningKey = "HediffExplodeOnEndWarning";

        /// <summary>
        /// 获取解析后的伤害类型定义
        /// </summary>
        public DamageDef DamageDef
        {
            get
            {
                if (resolvedDamageDef == null && !string.IsNullOrEmpty(damageDefName))
                {
                    resolvedDamageDef = DefDatabase<DamageDef>.GetNamedSilentFail(damageDefName);
                    if (resolvedDamageDef == null)
                    {
                        LogUtil.Warning($"HediffCompProperties_ExplodeOnEnd: 无法找到DamageDef '{damageDefName}'，使用默认的Burn");
                        resolvedDamageDef = DamageDefOf.Burn;
                    }
                }
                return resolvedDamageDef;
            }
        }

        /// <summary>
        /// 解析引用 - 在Def加载完成后调用
        /// 1.7 实测（DecompilerServer qing17）：HediffCompProperties.ResolveReferences
        /// 仍只有 ResolveReferences(HediffDef parent) 单一签名，与 1.6 一致，无需改写法
        /// </summary>
        public override void ResolveReferences(HediffDef parent)
        {
            base.ResolveReferences(parent);

            // 在ResolveReferences中安全地解析DamageDef
            if (!string.IsNullOrEmpty(damageDefName))
            {
                resolvedDamageDef = DefDatabase<DamageDef>.GetNamedSilentFail(damageDefName);
                if (resolvedDamageDef == null)
                {
                    LogUtil.Warning($"HediffCompProperties_ExplodeOnEnd: 无法找到DamageDef '{damageDefName}'，使用默认的Burn");
                    resolvedDamageDef = DamageDefOf.Burn;
                }
            }
            else
            {
                resolvedDamageDef = DamageDefOf.Burn;
            }
        }
    }
}