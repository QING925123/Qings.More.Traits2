using RimWorld;
using Verse;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// QING_ 技能消息扩展：施法时显示一条游戏内消息
    /// 
    /// 用于提升"观感"——原版 GiveHediff 静默施加，玩家无感知。
    /// 本扩展在施法后弹出消息（支持占位符与中英翻译 key）。
    /// </summary>
    public class QING_AbilityExtension_Message : QING_AbilityExtension
    {
        /// <summary>消息文本（若提供 translationKey 则优先使用翻译 key；否则直接用本文本）</summary>
        public string messageText = "";

        /// <summary>翻译 key（可选，优先使用；例如 QING_Ability_TestBuff.Applied）</summary>
        public string messageKey = "";

        /// <summary>消息类型：NeutralEvent / PositiveEvent / NegativeEvent</summary>
        public string messageType = "NeutralEvent";

        /// <summary>是否仅向玩家阵营角色显示，默认 true</summary>
        public bool showToPlayerOnly = true;

        /// <summary>显示消息的目标（Pawn=附着在施法者头上；null=仅屏幕提示）</summary>
        public bool attachToCaster = false;

        public override void Apply(QING_Ability ability, LocalTargetInfo target, LocalTargetInfo dest)
        {
            if (ability?.pawn == null)
            {
                return;
            }

            Pawn caster = ability.pawn;
            if (showToPlayerOnly && !caster.IsColonistPlayerControlled)
            {
                return;
            }

            // 组装消息文本：优先翻译 key，其次直接文本
            string text;
            if (!messageKey.NullOrEmpty())
            {
                text = messageKey.Translate(caster.LabelShort, ability.def.label);
            }
            else
            {
                text = messageText;
                if (text.NullOrEmpty())
                {
                    return;
                }
                // 支持 {PAWN} / {ABILITY} 占位符
                text = text.Replace("{PAWN}", caster.LabelShort).Replace("{ABILITY}", ability.def.label);
            }

            // 解析消息类型
            MessageTypeDef type = ResolveMessageType(messageType);

            if (attachToCaster && caster.Spawned)
            {
                Messages.Message(text, caster, type);
            }
            else
            {
                Messages.Message(text, type);
            }
        }

        /// <summary>
        /// 将字符串消息类型映射为原版 MessageTypeDef。
        /// </summary>
        private static MessageTypeDef ResolveMessageType(string type)
        {
            return type?.ToLower() switch
            {
                "positive" or "positiveevent" => MessageTypeDefOf.PositiveEvent,
                "negative" or "negativeevent" => MessageTypeDefOf.NegativeEvent,
                _ => MessageTypeDefOf.NeutralEvent
            };
        }
    }

    /// <summary>
    /// QING_ 技能音效扩展：施法成功时播放一次音效
    /// 用于强化"释放成功"的反馈感。
    /// </summary>
    public class QING_AbilityExtension_Sound : QING_AbilityExtension
    {
        /// <summary>要播放的 SoundDef（必填）</summary>
        public SoundDef soundDef;

        /// <summary>播放位置：true=在施法者身上，false=在目标处</summary>
        public bool playOnCaster = true;

        public override void Apply(QING_Ability ability, LocalTargetInfo target, LocalTargetInfo dest)
        {
            if (ability?.pawn == null || soundDef == null)
            {
                return;
            }

            try
            {
                if (playOnCaster && ability.pawn.Spawned)
                {
                    soundDef.PlayOneShot(new TargetInfo(ability.pawn.Position, ability.pawn.Map));
                }
                else if (target.IsValid)
                {
                    soundDef.PlayOneShot(new TargetInfo(target.Cell, ability.pawn.Map));
                }
            }
            catch (System.Exception ex)
            {
                LogUtil.Warning($"[QING_AbilityExtension_Sound] 播放音效异常: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// QING_ 技能视觉扩展：施法时在目标位置生成粒子/光泽特效
    /// 用于提升"释放效果"的视觉反馈（解决原版 GiveHediff 无特效的痛点）。
    /// </summary>
    public class QING_AbilityExtension_Visual : QING_AbilityExtension
    {
        /// <summary>特效类型：Glow 光晕 / MetaIcon 图标 / Sparks 火花 / Smoke 烟雾</summary>
        public string effectType = "Glow";

        /// <summary>光晕/粒子缩放（默认 1）</summary>
        public float scale = 1f;

        /// <summary>MetaIcon 类型时的图标颜色（RGBA 字符串，如 "1,1,0,1"），默认黄色</summary>
        public string metaIconColor = "1,1,0,1";

        /// <summary>是否在施法者身上也生成一份，默认 false</summary>
        public bool alsoOnCaster = false;

        public override void Apply(QING_Ability ability, LocalTargetInfo target, LocalTargetInfo dest)
        {
            if (ability?.pawn == null)
            {
                return;
            }

            Map map = ability.pawn.Map;
            if (map == null)
            {
                return;
            }

            try
            {
                // 目标处特效
                if (target.IsValid)
                {
                    SpawnEffect(map, target.Cell.ToVector3Shifted(), ability.pawn.DrawPos, scale);
                }

                // 施法者处额外特效
                if (alsoOnCaster && ability.pawn.Spawned)
                {
                    SpawnEffect(map, ability.pawn.DrawPos, ability.pawn.DrawPos, scale);
                }
            }
            catch (System.Exception ex)
            {
                LogUtil.Warning($"[QING_AbilityExtension_Visual] 生成特效异常: {ex.Message}");
            }
        }

        /// <summary>
        /// 按 effectType 在指定位置生成特效。
        /// </summary>
        private void SpawnEffect(Map map, UnityEngine.Vector3 pos, UnityEngine.Vector3 casterPos, float s)
        {
            switch (effectType?.ToLower())
            {
                case "glow":
                    FleckMaker.ThrowLightningGlow(pos, map, s);
                    break;
                case "metaicon":
                    FleckMaker.ThrowMetaIcon(pos.ToIntVec3(), map, FleckDefOf.HealingCross);
                    break;
                case "sparks":
                    FleckMaker.ThrowMicroSparks(pos, map);
                    break;
                case "smoke":
                    FleckMaker.ThrowSmoke(pos, map, s);
                    break;
                case "airpuff":
                    FleckMaker.ThrowAirPuffUp(pos, map);
                    break;
                default:
                    FleckMaker.ThrowLightningGlow(pos, map, s);
                    break;
            }
        }
    }
}
