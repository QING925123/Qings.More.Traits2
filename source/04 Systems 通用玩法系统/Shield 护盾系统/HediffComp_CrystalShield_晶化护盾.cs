using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// 晶化护盾效果组件
    /// </summary>
    public class HediffComp_CrystalShield : HediffComp
    {
        /// <summary>
        /// 当前晶化值
        /// </summary>
        public float crystalEnergy;

        /// <summary>
        /// 晶化值最大值
        /// </summary>
        public float crystalEnergyMax;

        /// <summary>
        /// 施法者
        /// </summary>
        public Pawn caster;

        /// <summary>
        /// 组件属性
        /// </summary>
        public HediffCompProperties_CrystalShield Props =>
            (HediffCompProperties_CrystalShield)this.props;

        /// <summary>
        /// 组件标签
        /// </summary>
        public override string CompLabelInBracketsExtra => "QING_CrystalShield_Status".Translate(crystalEnergy.ToString("F0"), crystalEnergyMax.ToString("F0"));

        /// <summary>
        /// 初始化
        /// </summary>
        public override void CompPostMake()
        {
            base.CompPostMake();

            // 初始化晶化值为最大值
            crystalEnergy = Props.crystalEnergyMax;
            crystalEnergyMax = Props.crystalEnergyMax;
        }

        // 初次授予和读档、转图后的生成都要登记。按组件去重，特效被接管时不建持有记录。
        public override void CompPostPostAdd(DamageInfo? dinfo)
        {
            base.CompPostPostAdd(dinfo);
            NotifyVisual(false, null);
        }

        public override void Notify_Spawned()
        {
            base.Notify_Spawned();
            NotifyVisual(false, null);
        }

        public override void CompPostPostRemoved()
        {
            base.CompPostPostRemoved();
            Pawn.Map?.GetComponent<TraitDraftVisualDrawer>()?.AbilityEffects?.RemoveShield(this);
        }

        private void NotifyVisual(bool damaged, Thing attacker)
        {
            if (!Pawn.Spawned || Pawn.Map == null) return;
            try
            {
                Pawn.Map.GetComponent<TraitDraftVisualDrawer>()?.EnsureAbilityEffects().TrackShield(this, damaged, attacker);
            }
            catch (Exception e)
            {
                // 即使绘制不可用，也不能打断扣能、治疗与移除。
                Log.ErrorOnce("[QING] 晶化护盾视觉登记失败：" + e, 1904558);
            }
        }

        /// <summary>
        /// 每刻更新
        /// </summary>
        public override void CompPostTick(ref float severityAdjustment)
        {
            base.CompPostTick(ref severityAdjustment);

            // 晶化护盾不会自然消逝，保持severity为1
            severityAdjustment = 0f;
        }

        /// <summary>
        /// 处理伤害后应用 - 核心机制：晶化值归零后治愈全部非永久伤口
        /// </summary>
        public override void Notify_PawnPostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
        {
            base.Notify_PawnPostApplyDamage(dinfo, totalDamageDealt);

            // 计算晶化值消耗
            float energyConsumed = Math.Min(totalDamageDealt, crystalEnergy);
            crystalEnergy -= energyConsumed;

            // 离图角色（远行队/世界 Pawn）没有可用的 Map：MoteMaker.ThrowText 内部
            // 会直接访问 map.info，必须先跳过全部飘字/音效，否则 NRE 会打断下方的治愈流程。
            bool hasMap = this.Pawn.Spawned && this.Pawn.Map != null;

            // 显示晶化值消耗效果（使用翻译key）
            if (energyConsumed > 0 && hasMap)
            {
                NotifyVisual(true, dinfo.Instigator);
                string energyText = "QING_CrystalShield.EnergyConsumed".Translate(energyConsumed.ToString("F0"));
                MoteMaker.ThrowText(this.Pawn.DrawPos, this.Pawn.Map,
                    energyText, ColorLibrary.LightBlue, 1.5f);

                // 播放护盾吸收音效
                SoundDefOf.EnergyShield_AbsorbDamage.PlayOneShot(
                    new TargetInfo(this.Pawn.Position, this.Pawn.Map));
            }

            // 核心机制：晶化值归零后治愈角色全部非永久伤口
            if (crystalEnergy <= 0)
            {
                // 治愈全部非永久伤口
                HealAllInjuries();

                if (hasMap)
                {
                    // 显示治愈效果（使用翻译key）
                    string healText = "QING_CrystalShield_Broken".Translate();
                    MoteMaker.ThrowText(this.Pawn.DrawPos, this.Pawn.Map,
                        healText, ColorLibrary.Green, 2.5f);

                    // 播放治愈音效
                    SoundDefOf.PsychicSootheGlobal.PlayOneShot(
                        new TargetInfo(this.Pawn.Position, this.Pawn.Map));
                }

                // 移除护盾效果
                this.Pawn.health.RemoveHediff(this.parent);
            }
        }

        /// <summary>
        /// 治愈目标所有非永久伤口
        /// </summary>
        private void HealAllInjuries()
        {
            // 播放治愈特效 - 使用原版的复活闪光特效（离图无 Map，跳过；治愈本身不受影响）
            if (this.Pawn.Spawned && this.Pawn.Map != null && QingAbilityFxAPI.Active("QING_CrystalShield"))
            {
                MoteMaker.MakeAttachedOverlay(this.Pawn, DefDatabase<ThingDef>.GetNamed("Mote_ResurrectFlash"), Vector3.zero, 2f, -1f);
            }

            // 获取所有非永久伤口hediff
            List<Hediff> injuries = [.. this.Pawn.health.hediffSet.hediffs.Where(h => h is Hediff_Injury && !h.IsPermanent())];

            foreach (var injury in injuries)
            {
                this.Pawn.health.RemoveHediff(injury);
            }
        }

        /// <summary>
        /// 保存/加载数据
        /// </summary>
        public override void CompExposeData()
        {
            base.CompExposeData();
            Scribe_Values.Look(ref crystalEnergy, "crystalEnergy", 100f);
            Scribe_Values.Look(ref crystalEnergyMax, "crystalEnergyMax", 100f);
            
            // 旧存档省略值为 100 的字段，保留上面的读取默认值，载入后按比例迁移一次。
            if (Scribe.mode == LoadSaveMode.PostLoadInit && crystalEnergyMax == 100f &&
                parent.def.defName == "QING_CrystalShield")
            {
                crystalEnergy = Math.Clamp(crystalEnergy / crystalEnergyMax, 0f, 1f) * Props.crystalEnergyMax;
                crystalEnergyMax = Props.crystalEnergyMax;
            }

            // 保存前检查引用的有效性
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                // 只保存仍然有效的 Pawn 引用
                if (caster == null || caster.Destroyed || caster.Dead || caster.Map == null)
                {
                    // 如果引用无效，不保存
                    caster = null;
                }
            }
            
            Scribe_References.Look(ref caster, "caster");
        }

        /// <summary>
        /// 获取提示文本
        /// </summary>
        public override string CompTipStringExtra
        {
            get
            {
                // 使用翻译key
                string tip = "QING_CrystalShield.TipString".Translate(
                    crystalEnergy.ToString("F0"),
                    crystalEnergyMax.ToString("F0"));
                tip += "\n" + "QING_CrystalShield_HealOnBreak".Translate().ToString();
                return tip;
            }
        }
    }
}
