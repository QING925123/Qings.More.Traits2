using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using Verse;
using UnityEngine;
using HarmonyLib;

namespace QING_Traits
{
    /// <summary>
    /// 青的自定义消息系统 - 独立的消息管理系统
    /// </summary>
    /// <remarks>保存数据的构造函数</remarks>
    /// <remarks>构造函数</remarks>
    public class Qing_MessageSystem(Game game) : GameComponent
    {
        /// <summary>游戏实例</summary>
        private readonly Game game = game;

        /// <summary>游戏开始时的初始化</summary>
        public override void StartedNewGame()
        {
            base.StartedNewGame();
            shownMessagePawns = [];
        }

        /// <summary>加载游戏后的初始化</summary>
        public override void LoadedGame()
        {
            base.LoadedGame();
            shownMessagePawns ??= [];
        }

        /// <summary>已显示过消息的角色ID集合</summary>
        private HashSet<string> shownMessagePawns = [];

        /// <summary>检查并显示特性消息</summary>
        /// <param name="pawn">角色</param>
        /// <param name="messageKey">消息键值</param>
        /// <param name="messageText">消息文本</param>
        /// <param name="showOnce">是否只显示一次</param>
        /// <returns>是否显示了消息</returns>
        public bool CheckAndShowMessage(Pawn pawn, string messageKey, string messageText, bool showOnce = true)
        {
            // 检查设置是否启用了特性通知
            if (!Qing_Mod.Settings.ShowTraitNotifications)
                return false;

            // 生成唯一键值：角色ID + 消息键
            string uniqueKey = $"{pawn.GetUniqueLoadID()}_{messageKey}";

            // 检查是否已经显示过（如果需要只显示一次）
            if (showOnce && shownMessagePawns.Contains(uniqueKey))
                return false;

            // 检查角色是否在当前玩家地图
            if (pawn.Map == null || pawn.Map != Find.CurrentMap)
                return false;

            // 显示消息
            Messages.Message(messageText.Translate(pawn.Named("PAWN"), pawn.Named("pawn")), pawn, MessageTypeDefOf.NeutralEvent);

            // 标记为已显示（如果需要只显示一次）
            if (showOnce)
                shownMessagePawns.Add(uniqueKey);

            return true;
        }

        /// <summary>保存游戏数据</summary>
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref shownMessagePawns, "shownMessagePawns", LookMode.Value);

            if (Scribe.mode == LoadSaveMode.PostLoadInit && shownMessagePawns == null)
                shownMessagePawns = [];
        }
    }

    /// <summary>
    /// 特性消息处理补丁
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class Qing_MessagePatcher
    {
        static Qing_MessagePatcher()
        {
            // 注册游戏组件
            if (Current.Game != null && Current.Game.GetComponent<Qing_MessageSystem>() == null)
                Current.Game.components.Add(new Qing_MessageSystem(Current.Game));
        }

        /// <summary>检查并显示特性消息</summary>
        public static void CheckTraitMessages(Pawn pawn)
        {
            // 全面的空检查
            if (pawn == null || pawn.Destroyed || pawn.Dead || pawn.Faction == null || Current.Game == null)
                return;

            // 检查pawn.story是否为null
            if (pawn.story == null || pawn.story.traits == null || pawn.story.traits.allTraits == null)
                return;

            // 获取消息系统组件，如果不存在则创建
            var messageSystem = Current.Game.GetComponent<Qing_MessageSystem>();
            if (messageSystem == null)
            {
                messageSystem = new Qing_MessageSystem(Current.Game);
                Current.Game.components.Add(messageSystem);
            }

            // 检查角色的所有特性
            foreach (var trait in pawn.story.traits.allTraits)
            {
                if (trait == null || trait.Suppressed || trait.def == null)
                    continue;

                // 获取特性的消息扩展
                var messageExt = trait.def.GetModExtension<TraitMessageExtension>();
                if (messageExt != null && !messageExt.messageText.NullOrEmpty())
                {
                    // 生成消息键值（如果未指定）
                    string messageKey = messageExt.messageKey.NullOrEmpty() ? trait.def.defName : messageExt.messageKey;

                    // 检查并显示消息，传递 showOnce 参数
                    messageSystem.CheckAndShowMessage(pawn, messageKey, messageExt.messageText, messageExt.showOnce);
                }
            }
        }

        /// <summary>当特性被添加时检查消息</summary>
        public static void OnTraitAdded(Pawn pawn, Trait trait)
        {
            if (pawn == null || pawn.Destroyed || pawn.Dead || trait?.def == null || Current.Game == null)
                return;

            var messageExt = trait.def.GetModExtension<TraitMessageExtension>();
            if (messageExt == null || messageExt.messageText.NullOrEmpty() ||
                !HasActiveTrait(pawn, trait, messageExt.showOnce))
                return;

            // 获取消息系统组件，如果不存在则创建
            var messageSystem = Current.Game.GetComponent<Qing_MessageSystem>();
            if (messageSystem == null)
            {
                messageSystem = new Qing_MessageSystem(Current.Game);
                Current.Game.components.Add(messageSystem);
            }

            string messageKey = messageExt.messageKey.NullOrEmpty() ? trait.def.defName : messageExt.messageKey;
            messageSystem.CheckAndShowMessage(pawn, messageKey, messageExt.messageText, messageExt.showOnce);
        }

        private static bool HasActiveTrait(Pawn pawn, Trait added, bool showOnce)
        {
            var traits = pawn.story?.traits?.allTraits;
            if (traits == null) return false;

            // 生成时可能先清空列表再重抽，同一 Def 的第二次添加可能被事件队列去重。
            // 一次性消息按最终持有的 Def 核验，可重复消息只认本次添加的实例。
            foreach (var current in traits)
            {
                if (current?.def == added.def && (showOnce || ReferenceEquals(current, added)) && !current.Suppressed)
                    return true;
            }
            return false;
        }
    }

    /// <summary>
    /// 角色编辑器兼容性补丁
    /// 确保当使用角色编辑器添加特性时能够正确显示消息
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class CharacterEditorCompatibilityPatch
    {
        static CharacterEditorCompatibilityPatch()
        {
            try
            {
                // 尝试获取 CharacterEditor.TraitTool 类型
                Type traitToolType = AccessTools.TypeByName("CharacterEditor.TraitTool");
                if (traitToolType != null)
                {
                    // Patch AddTrait 方法
                    var addTraitMethod = AccessTools.Method(traitToolType, "AddTrait");
                    if (addTraitMethod != null)
                    {
                        // 走总线申请分线通道：目标类型来自 Character Editor 模组，
                        // 运行时才能确定其是否在场，属于外部 Mod 兼容场景
                        QING_Traits.PatchSystem.PatchRegistry.GetFallbackChannel(
                            "QING_Traits.CharacterEditorMessagePatch",
                            QING_Traits.PatchSystem.PatchFallbackReason.ExternalModCompat,
                            "MessageSystem_消息系统.cs",
                            "CharacterEditor").Patch(
                            original: addTraitMethod,
                            postfix: new HarmonyMethod(typeof(CharacterEditorCompatibilityPatch), nameof(AddTrait_Postfix))
                        );
                    }
                }
            }
            catch (Exception ex)
            {
                // 如果角色编辑器未安装，忽略异常
                LogUtil.Message($"角色编辑器未安装或版本不兼容: {ex}");
            }
        }

        /// <summary>
        /// 角色编辑器添加特性后的补丁
        /// </summary>
        public static void AddTrait_Postfix(Pawn pawn, TraitDef traitDef, TraitDegreeData degreeData, Trait oldTraitToReplace)
        {
            _ = oldTraitToReplace;
            if (pawn == null || traitDef == null)
                return;

            // 查找新添加的特性
            if (pawn.story?.traits?.allTraits != null)
            {
                int targetDegree = degreeData?.degree ?? (traitDef?.degreeDatas?.FirstOrDefault()?.degree ?? 0);
                Trait newTrait = pawn.story.traits.allTraits.FirstOrDefault(t => t.def == traitDef && t.Degree == targetDegree);

                if (newTrait != null)
                {
                    // 调用消息系统的 OnTraitAdded 方法
                    Qing_MessagePatcher.OnTraitAdded(pawn, newTrait);
                }
            }
        }
    }
}
