using System;
using Verse;
using RimWorld;
using System.Collections.Generic;
using Verse.AI.Group;
using UnityEngine;
using System.Linq;

namespace QING_Traits
{
    /// <summary>
    /// 死亡效果管理器配置属性
    /// </summary>
    public class HediffCompProperties_DeathEffectManager : HediffCompProperties
    {
        /// <summary>
        /// 死亡效果列表
        /// </summary>
        public List<DeathEffectBase> deathEffects = new List<DeathEffectBase>();
        
        /// <summary>
        /// 状态显示文本（可选，如果为空则自动生成）
        /// </summary>
        public string statusLabel = null;
        
        public HediffCompProperties_DeathEffectManager()
        {
            compClass = typeof(HediffComp_DeathEffectManager);
        }
        
        /// <summary>
        /// 解析引用
        /// </summary>
        public void ResolveReferences()
        {
            // 调用所有效果的ResolveReferences方法
            foreach (var effect in deathEffects)
            {
                if (effect is DeathEffect_Explosion explosionEffect)
                {
                    explosionEffect.ResolveReferences();
                }
                else if (effect is DeathEffect_Status statusEffect)
                {
                    statusEffect.ResolveReferences();
                }
                else if (effect is DeathEffect_Mood moodEffect)
                {
                    moodEffect.ResolveReferences();
                }
                else if (effect is DeathEffect_Visual visualEffect)
                {
                    visualEffect.ResolveReferences();
                }
            }
        }
        
        /// <summary>
        /// 获取状态显示文本
        /// </summary>
        public string GetStatusLabel()
        {
            if (!statusLabel.NullOrEmpty())
            {
                return statusLabel;
            }
            
            // 自动生成状态文本
            if (deathEffects.Count == 0) return "";
            
            var labels = new List<string>();
            foreach (var effect in deathEffects)
            {
                var label = effect.GetStatusLabel();
                if (!label.NullOrEmpty())
                {
                    labels.Add(label);
                }
            }
            
            return labels.Count > 0 ? string.Join(" + ", labels) : "";
        }
    }
    
    /// <summary>
    /// 死亡效果基类
    /// </summary>
    public abstract class DeathEffectBase
    {
        /// <summary>
        /// 效果类型标签（用于状态显示）
        /// </summary>
        public string label = "";
        
        /// <summary>
        /// 执行死亡效果
        /// </summary>
        /// <param name="pawn">死亡的pawn</param>
        public abstract void Execute(Pawn pawn);
        
        /// <summary>
        /// 获取状态显示文本
        /// </summary>
        public abstract string GetStatusLabel();
    }
    
    /// <summary>
    /// 爆炸死亡效果
    /// </summary>
    public class DeathEffect_Explosion : DeathEffectBase
    {
        /// <summary>
        /// 爆炸半径
        /// </summary>
        public float radius = 3f;
        
        /// <summary>
        /// 爆炸伤害
        /// </summary>
        public int damage = 30;
        
        /// <summary>
        /// 起火概率
        /// </summary>
        public float fireChance = 0f;
        
        /// <summary>
        /// 爆炸音效
        /// </summary>
        public SoundDef explosionSound = null;
        
        /// <summary>
        /// 伤害类型
        /// </summary>
        public DamageDef damageType = null;
        
        public DeathEffect_Explosion()
        {
            // 延迟初始化，避免DefOf未初始化问题
        }
        
        /// <summary>
        /// 解析引用
        /// </summary>
        public void ResolveReferences()
        {
            if (damageType == null)
            {
                damageType = DamageDefOf.Bomb;
            }
            label = "QING_DeathEffect_Explosion".Translate();
        }
        
        public override void Execute(Pawn pawn)
        {
            Log.Message($"[QING_Traits] 爆炸效果：开始执行，pawn={pawn?.Name}, 位置={pawn?.PositionHeld}, 半径={radius}, 伤害={damage}");
            
            // 检查pawn是否为null（死亡效果在pawn死亡时执行，此时pawn可能还未被销毁）
            if (pawn == null)
            {
                Log.Message($"[QING_Traits] 爆炸效果：pawn为null，跳过");
                return;
            }
            
            // 使用Held属性获取位置和地图，这些属性在pawn死亡后仍然可用
            var position = pawn.PositionHeld;
            var map = pawn.MapHeld;
            
            if (map == null)
            {
                Log.Message($"[QING_Traits] 爆炸效果：map为null，跳过");
                return;
            }
            
            // 防止重复爆炸
            if (ExplosionTracker.IsExploding(pawn.thingIDNumber))
            {
                Log.Message($"[QING_Traits] 爆炸效果：正在爆炸中，跳过");
                return;
            }
                
            ExplosionTracker.StartExplosion(pawn.thingIDNumber);
            Log.Message($"[QING_Traits] 爆炸效果：已标记为爆炸中");
            
            try
            {
                Log.Message($"[QING_Traits] 爆炸效果：准备创建爆炸，位置={position}, 地图={map}");
                GenExplosion.DoExplosion(
                    center: position,
                    map: map,
                    radius: radius,
                    damType: damageType,
                    instigator: pawn,
                    damAmount: damage,
                    armorPenetration: 0f,
                    explosionSound: explosionSound,
                    weapon: null,
                    projectile: null,
                    intendedTarget: null,
                    postExplosionSpawnThingDef: null,
                    postExplosionSpawnChance: 0f,
                    postExplosionSpawnThingCount: 0,
                    applyDamageToExplosionCellsNeighbors: false,
                    preExplosionSpawnThingDef: null,
                    preExplosionSpawnChance: 0f,
                    preExplosionSpawnThingCount: 0,
                    chanceToStartFire: fireChance,
                    damageFalloff: false
                );
                Log.Message($"[QING_Traits] 爆炸效果：爆炸创建成功");
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] 爆炸效果执行错误: {ex}");
            }
            finally
            {
                ExplosionTracker.EndExplosion(pawn.thingIDNumber);
                Log.Message($"[QING_Traits] 爆炸效果：已清除爆炸标记");
            }
        }
        
        public override string GetStatusLabel()
        {
            return "QING_DeathEffect_Explosion_Label".Translate(radius.ToString("F1"), damage.ToString());
        }
    }
    
    /// <summary>
    /// 状态效果死亡效果
    /// </summary>
    public class DeathEffect_Status : DeathEffectBase
    {
        /// <summary>
        /// 要添加的健康状态定义
        /// </summary>
        public HediffDef hediffDef;
        
        /// <summary>
        /// 效果半径
        /// </summary>
        public float radius = 5f;
        
        /// <summary>
        /// 状态严重程度
        /// </summary>
        public float severity = 0.5f;
        
        /// <summary>
        /// 是否只影响敌人
        /// </summary>
        public bool affectEnemiesOnly = false;
        
        /// <summary>
        /// 是否只影响友方
        /// </summary>
        public bool affectAlliesOnly = false;
        
        public DeathEffect_Status()
        {
            // 延迟初始化，避免语言系统未初始化问题
        }
        
        /// <summary>
        /// 解析引用
        /// </summary>
        public void ResolveReferences()
        {
            label = "QING_DeathEffect_Status".Translate();
        }
        
        public override void Execute(Pawn pawn)
        {
            Log.Message($"[QING_Traits] 状态效果：开始执行，pawn={pawn?.Name}, 半径={radius}, 状态={hediffDef?.label}");
            
            // 检查pawn是否为null或hediffDef为null（死亡效果在pawn死亡时执行，此时pawn可能还未被销毁）
            if (pawn == null || hediffDef == null)
            {
                Log.Message($"[QING_Traits] 状态效果：pawn为null或hediffDef为null，跳过");
                return;
            }
            
            // 使用Held属性获取位置和地图，这些属性在pawn死亡后仍然可用
            var position = pawn.PositionHeld;
            var map = pawn.MapHeld;
            
            if (map == null)
            {
                Log.Message($"[QING_Traits] 状态效果：map为null，跳过");
                return;
            }
            
            Log.Message($"[QING_Traits] 状态效果：开始扫描半径{radius}格内的pawn");
            var cells = GenRadial.RadialCellsAround(position, radius, true);
            int affectedCount = 0;
            
            foreach (var cell in cells)
            {
                if (!cell.InBounds(map)) continue;
                
                var things = map.thingGrid.ThingsListAt(cell);
                foreach (var thing in things)
                {
                    if (thing is Pawn targetPawn && targetPawn != pawn)
                    {
                        // 检查影响条件 - 基于玩家派系判断
                        bool shouldAffect = true;
                        if (targetPawn.Faction != null)
                        {
                            bool isEnemyToPlayer = targetPawn.Faction.HostileTo(Faction.OfPlayer);
                            
                            if (affectEnemiesOnly)
                            {
                                if (!isEnemyToPlayer)
                                {
                                    Log.Message($"[QING_Traits] 状态效果：跳过友方pawn {targetPawn.Name}");
                                    shouldAffect = false;
                                }
                            }
                            else if (affectAlliesOnly)
                            {
                                if (isEnemyToPlayer)
                                {
                                    Log.Message($"[QING_Traits] 状态效果：跳过敌方pawn {targetPawn.Name}");
                                    shouldAffect = false;
                                }
                            }
                        }
                        else
                        {
                            // 如果目标没有派系，根据设置决定是否跳过
                            if (affectEnemiesOnly || affectAlliesOnly)
                            {
                                Log.Message($"[QING_Traits] 状态效果：跳过无派系pawn {targetPawn.Name}");
                                shouldAffect = false;
                            }
                        }
                        
                        if (shouldAffect)
                        {
                            // 添加健康状态
                            var hediff = HediffMaker.MakeHediff(hediffDef, targetPawn);
                            if (severity > 0)
                            {
                                hediff.Severity = severity;
                            }
                            targetPawn.health.AddHediff(hediff);
                            affectedCount++;
                            Log.Message($"[QING_Traits] 状态效果：为pawn {targetPawn.Name}添加了状态 {hediffDef.label}");
                        }
                    }
                }
            }
            
            Log.Message($"[QING_Traits] 状态效果：执行完成，影响了{affectedCount}个pawn");
        }
        
        public override string GetStatusLabel()
        {
            var hediffLabel = hediffDef?.label ?? "Unknown";
            return "QING_DeathEffect_Status_Label".Translate(hediffLabel, radius.ToString("F1"));
        }
    }
    
    /// <summary>
    /// 心情效果死亡效果
    /// </summary>
    public class DeathEffect_Mood : DeathEffectBase
    {
        /// <summary>
        /// 心情效果定义
        /// </summary>
        public ThoughtDef thoughtDef;
        
        /// <summary>
        /// 心情偏移值
        /// </summary>
        public int moodOffset = 10;
        
        /// <summary>
        /// 影响半径
        /// </summary>
        public float radius = 10f;
        
        /// <summary>
        /// 是否只影响友方
        /// </summary>
        public bool affectFriendlyOnly = true;
        
        /// <summary>
        /// 心情持续时间（天）
        /// </summary>
        public int durationDays = 1;
        
        public DeathEffect_Mood()
        {
            // 延迟初始化，避免语言系统未初始化问题
        }
        
        /// <summary>
        /// 解析引用
        /// </summary>
        public void ResolveReferences()
        {
            label = "QING_DeathEffect_Mood".Translate();
        }
        
        public override void Execute(Pawn pawn)
        {
            try
            {
                Log.Message($"[QING_Traits] 心情效果：开始执行，pawn={pawn?.Name}, 心情={thoughtDef?.label}, 偏移={moodOffset}, 半径={radius}");
                
                // 检查pawn是否为null或thoughtDef为null（死亡效果在pawn死亡时执行，此时pawn可能还未被销毁）
                if (pawn == null || thoughtDef == null)
                {
                    Log.Message($"[QING_Traits] 心情效果：pawn为null或thoughtDef为null，跳过");
                    return;
                }
                
                var position = pawn.PositionHeld;
                var map = pawn.MapHeld;
                
                if (map == null)
                {
                    Log.Message($"[QING_Traits] 心情效果：map为null，跳过");
                    return;
                }
                
                Log.Message($"[QING_Traits] 心情效果：开始影响半径{radius}内的pawn");
                int affectedCount = 0;
                
                // 寻找范围内的所有pawn
                foreach (var targetPawn in map.mapPawns.AllPawns)
                {
                    try
                    {
                        if (targetPawn == null || targetPawn.Dead)
                            continue;
                        
                        // 检查距离
                        float distance = position.DistanceTo(targetPawn.Position);
                        if (distance > radius)
                            continue;
                        
                        // 检查派系关系
                        if (affectFriendlyOnly)
                        {
                            if (pawn.Faction == null || targetPawn.Faction != pawn.Faction)
                                continue;
                        }
                        
                        // 应用心情效果
                        if (targetPawn.needs?.mood != null)
                        {
                            targetPawn.needs.mood.thoughts.memories.TryGainMemory(thoughtDef);
                            affectedCount++;
                            Log.Message($"[QING_Traits] 心情效果：已影响{targetPawn.Name}，应用了{thoughtDef.label}");
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Error($"[QING_Traits] 心情效果影响pawn错误: {ex}");
                    }
                }
                
                Log.Message($"[QING_Traits] 心情效果：执行完成，成功影响了{affectedCount}个pawn");
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] 心情效果总体执行错误: {ex}");
            }
        }
        
        public override string GetStatusLabel()
        {
            var thoughtLabel = thoughtDef?.label ?? "Unknown";
            string label = "QING_DeathEffect_Mood_Label".Translate(thoughtLabel, moodOffset);
            if (affectFriendlyOnly)
            {
                label += " (仅友方)";
            }
            return label;
        }
    }
    
    /// <summary>
    /// 视觉效果死亡效果
    /// 可在XML中配置具体的效果实现方式
    /// </summary>
    public class DeathEffect_Visual : DeathEffectBase
    {
        /// <summary>
        /// 效果类型 - 决定使用哪种预设效果
        /// Gas: 毒气效果，使用Effecter或Filth
        /// Foam: 泡沫效果，使用Filth
        /// Explosion: 爆炸效果，使用Effecter
        /// Smoke: 烟雾效果，使用Effecter或Filth
        /// Custom: 自定义效果，使用effecterDef或filthDef指定
        /// </summary>
        public string effectType = "Gas";
        
        /// <summary>
        /// 效果半径（格）
        /// </summary>
        public float radius = 3f;
        
        /// <summary>
        /// 效果持续时间（秒）- 仅对Effecter有效
        /// </summary>
        public float duration = 5f;
        
        /// <summary>
        /// 效果强度 - 影响粒子数量或filth数量
        /// </summary>
        public float intensity = 1f;
        
        /// <summary>
        /// 效果颜色（R,G,B,A格式，如"0.0,1.0,0.0,0.6"）
        /// </summary>
        public string color = "1.0,1.0,1.0,1.0";
        
        /// <summary>
        /// 是否启用效果
        /// </summary>
        public bool enabled = false;
        
        /// <summary>
        /// 自定义Effecter定义名称 - 当effectType为Custom时使用
        /// 例如："ToxGasReleasing", "Smoke", "Explosion"
        /// </summary>
        public string effecterDef = "";
        
        /// <summary>
        /// 自定义Filth定义名称 - 当effectType为Custom时使用
        /// 例如："Filth_Slime", "Filth_Ash", "Filth_Dirt"
        /// </summary>
        public string filthDef = "";
        
        /// <summary>
        /// 是否使用Filth（地面污渍）效果
        /// true: 创建filth，持久但静态
        /// false: 创建Effecter，动态但短暂
        /// </summary>
        public bool useFilth = false;
        
        public DeathEffect_Visual()
        {
            // 延迟初始化，避免语言系统未初始化问题
        }
        
        /// <summary>
        /// 解析引用
        /// </summary>
        public void ResolveReferences()
        {
            label = "QING_DeathEffect_Visual".Translate();
        }
        
        public override void Execute(Pawn pawn)
        {
            try
            {
                Log.Message($"[QING_Traits] 视觉效果：开始执行，pawn={pawn?.Name}, 类型={effectType}, 半径={radius}, 持续时间={duration}, 启用状态={enabled}");
                
                // 检查pawn是否为null或效果未启用（死亡效果在pawn死亡时执行，此时pawn可能还未被销毁）
                if (pawn == null || !enabled)
                {
                    Log.Message($"[QING_Traits] 视觉效果：pawn为null或效果未启用，跳过");
                    return;
                }
                
                var position = pawn.PositionHeld;
                var map = pawn.MapHeld;
                
                if (map == null)
                {
                    Log.Message($"[QING_Traits] 视觉效果：map为null，跳过");
                    return;
                }
                
                Log.Message($"[QING_Traits] 视觉效果：开始创建{effectType}效果，位置={position}");
                
                // 创建视觉效果
                CreateVisualEffect(position, map);
                
                Log.Message($"[QING_Traits] 视觉效果：{effectType}效果执行完成");
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] 视觉效果总体执行错误: {ex}");
            }
        }
        
        /// <summary>
        /// 创建视觉效果 - 根据配置选择实现方式
        /// </summary>
        private void CreateVisualEffect(IntVec3 position, Map map)
        {
            try
            {
                Log.Message($"[QING_Traits] 视觉效果：配置信息 - 类型={effectType}, 半径={radius}, 持续时间={duration}, 使用Filth={useFilth}, effecterDef={effecterDef}, filthDef={filthDef}");
                
                switch (effectType.ToLower())
                {
                    case "gas":
                        // 毒气效果：默认使用Effecter，可通过useFilth切换
                        if (useFilth)
                            CreateFilthEffect(position, map, string.IsNullOrEmpty(filthDef) ? "Filth_Slime" : filthDef);
                        else
                            CreateEffecterRange(position, map, string.IsNullOrEmpty(effecterDef) ? "ToxGasReleasing" : effecterDef);
                        break;
                    case "foam":
                        // 泡沫效果：默认使用Filth
                        CreateFilthEffect(position, map, string.IsNullOrEmpty(filthDef) ? "Filth_Slime" : filthDef);
                        break;
                    case "explosion":
                        // 爆炸效果：使用Effecter
                        CreateEffecterSingle(position, map, string.IsNullOrEmpty(effecterDef) ? "Explosion" : effecterDef);
                        break;
                    case "smoke":
                        // 烟雾效果：默认使用Effecter，可通过useFilth切换
                        if (useFilth)
                            CreateFilthEffect(position, map, string.IsNullOrEmpty(filthDef) ? "Filth_Ash" : filthDef);
                        else
                            CreateEffecterRange(position, map, string.IsNullOrEmpty(effecterDef) ? "Smoke" : effecterDef);
                        break;
                    case "custom":
                        // 自定义效果：根据配置选择
                        if (!string.IsNullOrEmpty(filthDef))
                            CreateFilthEffect(position, map, filthDef);
                        else if (!string.IsNullOrEmpty(effecterDef))
                            CreateEffecterRange(position, map, effecterDef);
                        else
                            Log.Warning("[QING_Traits] 视觉效果：Custom类型需要指定effecterDef或filthDef");
                        break;
                    default:
                        Log.Message($"[QING_Traits] 视觉效果：未知效果类型: {effectType}");
                        break;
                }
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] 创建视觉效果错误: {ex}");
            }
        }
        
        /// <summary>
        /// 在范围内创建Effecter效果
        /// </summary>
        private void CreateEffecterRange(IntVec3 position, Map map, string effecterDefName)
        {
            try
            {
                Log.Message($"[QING_Traits] 视觉效果：在范围 {radius} 内创建 Effecter '{effecterDefName}'");
                
                EffecterDef effecterDef = DefDatabase<EffecterDef>.GetNamed(effecterDefName, false);
                if (effecterDef == null)
                {
                    Log.Warning($"[QING_Traits] 视觉效果：未找到 Effecter '{effecterDefName}'，使用粒子效果替代");
                    // 使用粒子效果作为备选
                    CreateParticleEffect(position, map);
                    return;
                }
                
                int effectCount = 0;
                int maxEffects = Mathf.Min(50, (int)(radius * radius * 3.14f * intensity));
                
                foreach (IntVec3 cell in GenRadial.RadialCellsAround(position, radius, true))
                {
                    if (!cell.InBounds(map))
                        continue;
                    
                    // 在每个位置创建Effecter
                    Effecter effect = effecterDef.Spawn();
                    effect.Trigger(new TargetInfo(cell, map), new TargetInfo(cell, map));
                    // 添加到维护器中，让系统管理其生命周期
                    map.effecterMaintainer.AddEffecterToMaintain(effect, cell, (int)(duration * 60));
                    effectCount++;
                    
                    // 限制效果数量
                    if (effectCount >= maxEffects)
                        break;
                }
                
                Log.Message($"[QING_Traits] 视觉效果：成功创建 {effectCount} 个 Effecter 效果");
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] 创建 Effecter 范围效果错误: {ex}");
            }
        }
        
        /// <summary>
        /// 在单个位置创建Effecter效果
        /// </summary>
        private void CreateEffecterSingle(IntVec3 position, Map map, string effecterDefName)
        {
            try
            {
                Log.Message($"[QING_Traits] 视觉效果：在位置 {position} 创建 Effecter '{effecterDefName}'");
                
                EffecterDef effecterDef = DefDatabase<EffecterDef>.GetNamed(effecterDefName, false);
                if (effecterDef == null)
                {
                    Log.Warning($"[QING_Traits] 视觉效果：未找到 Effecter '{effecterDefName}'，使用粒子效果替代");
                    CreateParticleEffect(position, map);
                    return;
                }
                
                // 创建并触发Effecter，添加到维护器中
                Effecter effect = effecterDef.Spawn();
                effect.Trigger(new TargetInfo(position, map), new TargetInfo(position, map));
                map.effecterMaintainer.AddEffecterToMaintain(effect, position, (int)(duration * 60));
                
                Log.Message($"[QING_Traits] 视觉效果：成功创建 Effecter 效果");

            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] 创建 Effecter 单点效果错误: {ex}");
            }
        }
        
        /// <summary>
        /// 在范围内创建Filth（地面污渍）效果
        /// </summary>
        private void CreateFilthEffect(IntVec3 position, Map map, string filthDefName)
        {
            try
            {
                Log.Message($"[QING_Traits] 视觉效果：在范围 {radius} 内创建 Filth '{filthDefName}'");
                
                ThingDef filthDef = DefDatabase<ThingDef>.GetNamed(filthDefName, false);
                if (filthDef == null)
                {
                    Log.Warning($"[QING_Traits] 视觉效果：未找到 Filth '{filthDefName}'，使用粒子效果替代");
                    CreateParticleEffect(position, map);
                    return;
                }
                
                int effectCount = 0;
                int maxEffects = Mathf.Min(30, (int)(radius * radius * 3.14f * intensity * 0.5f));
                
                foreach (IntVec3 cell in GenRadial.RadialCellsAround(position, radius, true))
                {
                    if (!cell.InBounds(map))
                        continue;
                    
                    // 创建filth
                    FilthMaker.TryMakeFilth(cell, map, filthDef, (int)(1 + intensity));
                    effectCount++;
                    
                    // 限制效果数量
                    if (effectCount >= maxEffects)
                        break;
                }
                
                Log.Message($"[QING_Traits] 视觉效果：成功创建 {effectCount} 个 Filth 效果");
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] 创建 Filth 效果错误: {ex}");
            }
        }
        
        /// <summary>
        /// 创建粒子效果作为备选方案
        /// </summary>
        private void CreateParticleEffect(IntVec3 position, Map map)
        {
            try
            {
                int particleCount = Mathf.Min(20, (int)(radius * 5 * intensity));
                
                for (int i = 0; i < particleCount; i++)
                {
                    IntVec3 particlePosition = position + GenRadial.RadialPattern[i % GenRadial.RadialPattern.Length];
                    if (particlePosition.InBounds(map))
                    {
                        FleckMaker.ThrowDustPuff(particlePosition.ToVector3(), map, 1f + intensity * 0.5f);
                    }
                }
                
                Log.Message($"[QING_Traits] 视觉效果：创建了 {particleCount} 个粒子效果作为备选");
            }
            catch (Exception ex)
            {
                Log.Error($"[QING_Traits] 创建粒子效果错误: {ex}");
            }
        }
        
        public override string GetStatusLabel()
        {
            string label = "QING_DeathEffect_Visual_Label".Translate(effectType, radius.ToString("F1"));
            if (!enabled)
            {
                label += " (未启用)";
            }
            return label;
        }
    }
}