using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    // ====================================================================
    //  行为锁（ActionLock）扩展 —— 用于 ModExtension 框架
    //  用途：给某个 TraitDef 挂上后，持有该特性的角色在"指定行为"进行期间，
    //        玩家无法对其下达"指定指令"（当前实现：进食期间禁止征兆）。
    //  消费方：source/04 Systems 通用玩法系统/StatusEffects 状态效果/Effects 状态组件/ActionLockUtility_行为锁工具.cs
    //          与 Patch_行为锁_征召.cs（拦截 Pawn_DraftController）
    //  设计意图：行为与指令都以枚举表达，日后新增只需追加枚举分支与补丁，
    //            不必为每个特性单独写一套 C#。
    // ====================================================================

    /// <summary>
    /// 行为锁类型：定义"玩家对角色下达的哪一类指令"会被锁定。
    /// </summary>
    public enum QingActionLockType
    {
        /// <summary>禁止征召 / 解除征召（拦截 Pawn_DraftController 的征召指令）</summary>
        DraftBlock = 0,
    }

    /// <summary>
    /// 行为锁目标：定义"角色处于哪一种行为中"时触发锁定。
    /// </summary>
    public enum QingActionLockTarget
    {
        /// <summary>进食（正经吃饭；是否排除药物 / 尸体 / 血包由 foodOnly 决定）</summary>
        Eating = 0,
    }

    /// <summary>
    /// 单条行为锁配置：描述"处于某行为时锁定某指令"。
    /// </summary>
    public class QingActionLockEntry
    {
        /// <summary>被锁定的指令类型，默认：禁止征召</summary>
        public QingActionLockType lockType = QingActionLockType.DraftBlock;

        /// <summary>触发锁定的行为，默认：进食</summary>
        public QingActionLockTarget target = QingActionLockTarget.Eating;

        /// <summary>
        /// 是否只认"正经吃饭"。
        /// true（默认）= 排除药物（IsDrug）、无营养物（输血包等）与吃尸体；
        /// false = 任何进食行为全程都算（含嗑药、吃尸体）。
        /// </summary>
        public bool foodOnly = true;

        /// <summary>
        /// 自定义提示文案的翻译 key，留空则使用默认 key：
        /// QING_ActionLock_EatingDraftDisabled
        /// </summary>
        public string messageKey;
    }

    /// <summary>
    /// 行为锁扩展（ModExtension 框架）
    /// 挂在 TraitDef 的 &lt;modExtensions&gt; 里即可生效：
    /// 持有该特性的角色在配置的行为期间，对应指令会被屏蔽。
    /// </summary>
    public class ModExtension_QING_ActionLock : DefModExtension
    {
        /// <summary>
        /// 行为锁清单。一个 Def 可配多条（例如同时锁"进食→征召"与"进食→移动"）。
        /// 注意：DefModExtension 的字段由 XML 直接反序列化，此处不做只读封装，
        ///       以免 Scribe / 反序列化失败。
        /// </summary>
        public List<QingActionLockEntry> locks;

        /// <summary>
        /// 查询是否命中"指定行为 + 指定指令类型"的锁。
        /// 命中时通过 out 参数返回该条配置，供调用方读取消息开关等设置。
        /// </summary>
        /// <param name="target">要查询的行为</param>
        /// <param name="lockType">要查询的指令类型</param>
        /// <param name="entry">命中的配置条目；未命中为 null</param>
        /// <returns>命中返回 true</returns>
        public bool TryGetEntry(QingActionLockTarget target, QingActionLockType lockType, out QingActionLockEntry entry)
        {
            entry = null;

            // 防御性空值检查：XML 未配置或配置为空时直接视为不生效
            if (locks == null || locks.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < locks.Count; i++)
            {
                QingActionLockEntry current = locks[i];
                if (current == null)
                {
                    continue; // 空条目跳过，避免 NullReferenceException
                }

                if (current.target == target && current.lockType == lockType)
                {
                    entry = current;
                    return true;
                }
            }

            return false;
        }
    }
}
