using HarmonyLib;
using RimWorld;
using Verse;

namespace QING_Storytellers.Patches
{
    /// <summary>
    /// 无泪之眼特性补丁
    /// 拥有此特性的Pawn受到的所有心情效果减半(x50%)
    /// </summary>
    [StaticConstructorOnStartup]
    public static class Patch_无泪之眼
    {
        private static TraitDef _traitDef;
        private static TraitDef _emotionalTraitDef;
        private static bool _defsInitialized = false;

        static Patch_无泪之眼()
        {
            // 尝试使用主模组的事件系统
            try
            {
                var eventSystemType = System.Type.GetType("QING_Traits.Qing_PatchManager+Qing_EventSystem, QING_Traits");
                if (eventSystemType != null)
                {
                    var onMoodOffsetCalculatedField = eventSystemType.GetField("OnMoodOffsetCalculated");
                    if (onMoodOffsetCalculatedField != null)
                    {
                        // 获取当前的事件处理程序
                        var value = onMoodOffsetCalculatedField.GetValue(null);
                        
                        // 检查事件处理程序的类型
                        if (value is System.Func<Pawn, Thought, float, float?> funcHandler)
                        {
                            // 如果是Func类型，直接添加
                            funcHandler += OnMoodOffsetCalculated;
                            onMoodOffsetCalculatedField.SetValue(null, funcHandler);
                        }
                        else
                        {
                            // 如果是其他类型，尝试直接创建一个新的Func委托
                            System.Func<Pawn, Thought, float, float?> newHandler = OnMoodOffsetCalculated;
                            onMoodOffsetCalculatedField.SetValue(null, newHandler);
                        }
                    }
                }
            }
            catch (System.Exception ex)
            {
                Log.Warning($"[QING_Storytellers] 无法注册无泪之眼补丁事件: {ex}");
            }
        }

        private static float? OnMoodOffsetCalculated(Pawn pawn, Thought thought, float moodOffset)
        {
            try
            {
                if (moodOffset == 0f)
                {
                    return null;
                }

                if (!_defsInitialized)
                {
                    InitializeDefs();
                }

                if (_traitDef == null)
                {
                    return null;
                }

                // 检查角色是否同时具有情绪化特性，如果是，则无泪之眼不生效
                if (pawn?.story?.traits != null && _emotionalTraitDef != null && pawn.story.traits.HasTrait(_emotionalTraitDef))
                {
                    return null;
                }

                if (pawn?.story?.traits?.HasTrait(_traitDef) == true)
                {
                    return moodOffset * 0.5f;
                }
            }
            catch (System.Exception ex)
            {
                Log.Error($"[QING_Storytellers] 无泪之眼特性补丁错误: {ex}");
            }

            return null;
        }

        private static void InitializeDefs()
        {
            try
            {
                // 直接从DefDatabase获取特性定义
                _traitDef = DefDatabase<TraitDef>.GetNamed("QING_WLZX", false);
                // 验证特性是否存在
                if (_traitDef == null)
                {
                    Log.Warning("[QING_Storytellers] QING_WLZX 特性未找到，无泪之眼补丁将被禁用");
                }

                // 获取情绪化特性定义
                _emotionalTraitDef = DefDatabase<TraitDef>.GetNamed("QING_QXH", false);
                if (_emotionalTraitDef == null)
                {
                    Log.Warning("[QING_Storytellers] QING_QXH 特性未找到，无法处理与情绪化特性的交互");
                }
            }
            catch (System.Exception ex)
            {
                Log.Warning($"[QING_Storytellers] 初始化特性时出错: {ex}");
                _traitDef = null;
                _emotionalTraitDef = null;
            }
            finally
            {
                _defsInitialized = true;
            }
        }
    }
}