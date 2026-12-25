using HarmonyLib;
using RimWorld;
using System;
using Verse;

namespace QING_Traits.PatchSystem.Message;

/// <summary>
/// 消息管理模块 - 处理与消息系统相关的补丁
/// </summary>
public class PatchManager_Message_消息管理 : IPatchModule
{
    public string ModuleName => "Message";

    /// <summary>
    /// 模块描述：返回类型名作为英文标识（原中文描述属于死数据，已清理）
    /// </summary>
    public string ModuleDescription => GetType().Name;

    /// <summary>
    /// 应用补丁
    /// </summary>
    /// <param name="harmony">Harmony实例</param>
    public void Patch(Harmony harmony)
    {
        // ⚠️ 此模块不再注册任何补丁！
        // 
        // 历史变更记录：
        // 1. 原来在 SpawnSetup 上注册 postfix（消息+健康状态）
        //    → 与VTE冲突导致 Collection modified 异常 → 已移除
        // 2. 尝试用 Transpiler 修补 Notify_Spawned 的 IL
        //    → 无法找到必要的成员信息（RimWorld内部API不匹配）→ 已移除  
        // 3. 尝试用 Finalizer 吞掉 Notify_Spawned 的异常
        //    → IL代码生成失败（方法内部结构特殊）→ 已移除
        //
        // 当前方案：
        // - 所有功能（消息检查 + 健康状态注册 + 技能管理）
        //   已完全移至 GameComponent_HediffExtension.GameComponentTick()
        //   通过 DetectAndRegisterNewPawns() 每60tick检测一次新Pawn
        //
        // 关于 VTE 的 Collection modified 异常：
        // 这是 VTE 自身的 bug（SpawnSetup_Patch.Postfix 在 Notify_Spawned 遍历时调用 AddHediff）
        // 我们已从 SpawnSetup 调用链中完全退出，不再贡献此问题
        // 由于 Notify_Spawned 方法的特殊性，无法通过 Harmony 安全地修补它
        // 此异常的后果仅限于"部分Hediff的Spawned回调未被调用"，不影响核心游戏功能
    }

    public void Unpatch(Harmony harmony)
    {
        // 无需移除任何补丁（当前不注册任何补丁）
    }
}
