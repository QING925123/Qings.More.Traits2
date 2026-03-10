using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace QING_Traits
{
    [StaticConstructorOnStartup]
    public static class TraitWorkerManager
    {
        private static readonly Dictionary<TraitDef, TraitWorker> _workers = [];
        private static readonly Dictionary<string, Type> _workerTypesCache = [];

        static TraitWorkerManager()
        {
            // 1. 预缓存所有TraitWorker子类
            CacheWorkerTypes();

            // 2. 自动注册特性处理器
            AutoRegisterWorkers();

            // 3. 打印最终注册报告（新增关键提示）
            LogFinalRegistrationReport();
        }

        /// <summary> 缓存所有TraitWorker子类类型 </summary>
        private static void CacheWorkerTypes()
        {
            foreach (Type type in GenTypes.AllSubclassesNonAbstract(typeof(TraitWorker)))
            {
                string defName = type.Name.Replace("Worker_", "");
                if (!_workerTypesCache.ContainsKey(defName))
                {
                    _workerTypesCache.Add(defName, type);
                }
            }
        }

        /// <summary> 自动注册所有匹配的特性处理器 </summary>
        private static void AutoRegisterWorkers()
        {
            int totalDefs = DefDatabase<TraitDef>.DefCount;
            int registeredCount = 0;

            foreach (TraitDef traitDef in DefDatabase<TraitDef>.AllDefs)
            {
                if (_workerTypesCache.TryGetValue(traitDef.defName, out Type workerType))
                {
                    try
                    {
                        RegisterWorker(traitDef, (TraitWorker)Activator.CreateInstance(workerType), "自动注册");
                        registeredCount++;
                    }
                    catch (Exception ex)
                    {
                        LogUtil.Error($"创建 {workerType.Name} 实例失败: {ex}");
                    }
                }
            }

            // 新增：打印匹配进度（实时反馈）
            LogUtil.Message($"[QING特性] 特性匹配进度: {registeredCount}/{totalDefs} (已找到处理器/总特性数)");
        }

        /// <summary> 注册处理器 </summary>
        public static void RegisterWorker(TraitDef def, TraitWorker worker, string source = "手动注册")
        {
            if (def == null || worker == null)
            {
                LogUtil.Warning($"注册失败: {(def == null ? "特性Def为空" : "处理器为空")}");
                return;
            }

            if (_workers.ContainsKey(def))
            {
                LogUtil.Warning($"覆盖注册: {def.defName} | 原: {_workers[def].GetType().Name} | 新: {worker.GetType().Name} | 来源: {source}");
                _workers[def] = worker;
            }
            else
            {
                _workers.Add(def, worker);
                LogUtil.Message($"已注册: {def.defName} => {worker.GetType().Name} | 来源: {source}");
            }
        }

        /// <summary> 打印最终注册报告（新增方法） </summary>
        private static void LogFinalRegistrationReport()
        {
            // 统计信息
            int totalWorkers = _workerTypesCache.Count;
            int registeredWorkers = _workers.Count;
            int totalTraits = DefDatabase<TraitDef>.DefCount;

            // 详细日志
            LogUtil.Message("=== [QING特性] 注册报告 ===");
            LogUtil.Message($"• 已缓存的工作器类型: {totalWorkers} 种");
            LogUtil.Message($"• 已注册的特性处理器: {registeredWorkers}/{totalTraits} 条");
            LogUtil.Message($"• 未匹配的特性Def: {totalTraits - registeredWorkers} 条（可能缺少对应的Worker_类）");
            LogUtil.Message("==========================");
        }

        // 其他原有方法...
        public static TraitWorker GetWorker(TraitDef def) =>
            def != null && _workers.TryGetValue(def, out var worker) ? worker : null;

        public static bool HasWorker(TraitDef def) => def != null && _workers.ContainsKey(def);
    }
}