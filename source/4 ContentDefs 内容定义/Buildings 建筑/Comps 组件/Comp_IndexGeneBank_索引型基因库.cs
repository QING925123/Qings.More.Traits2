using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace QING_Traits
{
    /// <summary>
    /// 索引型基因库核心组件
    /// 继承原版 <see cref="CompGenepackContainer"/>：
    /// 内容物、自动搬运、基因组装器联动、通电防老化等行为全部继承原版，
    /// 本类只追加「可升级容量」机制：
    ///   1. level 字段记录当前等级（1~MaxLevel），随存档保存；
    ///   2. gizmo 下单（自定义 Designation 标记）→ 小人搬料 → 小人施工 → 等级提升；
    ///   3. 动态容量通过 Harmony 补丁 Full / CanLoadMore 生效（这两个属性原版非虚，无法直接重写）；
    ///   4. 取消订单或建筑消失时，已交付材料全额掉落在建筑旁，绝不吞材料。
    /// </summary>
    public class Comp_QING_IndexGeneBank : CompGenepackContainer
    {
        #region 常量与缓存

        /// <summary>升级标记 Def 名称（在 XML 的 DesignationDef 中定义）</summary>
        private const string UpgradeDesignationDefName = "QING_UpgradeIndexGeneBank";

        /// <summary>升级 gizmo 图标（借用原版基因库南侧贴图，语义直观）</summary>
        private static readonly CachedTexture UpgradeTex =
            new CachedTexture("Things/Building/Misc/Genebank/Genebank_south");

        /// <summary>取消升级 gizmo 图标（原版取消标记）</summary>
        private static readonly CachedTexture CancelTex =
            new CachedTexture("UI/Designators/Cancel");

        #endregion

        #region 存档字段

        /// <summary>当前等级（1 级起步）</summary>
        private int level = 1;

        /// <summary>
        /// 已由小人交付到建筑的材料（订单进行中才有内容）
        /// 用途：取消订单 / 建筑被拆除时全额退还，保证不吞玩家材料
        /// </summary>
        private List<ThingDefCountClass> deliveredMaterials = new List<ThingDefCountClass>();

        #endregion

        #region 属性快捷方式

        /// <summary>强类型属性（隐藏基类同名属性）</summary>
        public new CompProperties_QING_IndexGeneBank Props =>
            (CompProperties_QING_IndexGeneBank)props;

        /// <summary>当前等级</summary>
        public int Level => level;

        /// <summary>是否已达最高等级</summary>
        public bool IsMaxLevel => level >= Props.MaxLevel;

        /// <summary>
        /// 下一等级的升级配置；已满级时返回 null
        /// upgrades[0] 对应「1级→2级」，故当前等级 level 对应索引 level-1
        /// </summary>
        public QING_IndexGeneBankUpgrade NextUpgrade =>
            !IsMaxLevel && Props.upgrades != null && level - 1 < Props.upgrades.Count
                ? Props.upgrades[level - 1]
                : null;

        /// <summary>当前等级实际生效的基因包容量</summary>
        public int CurrentCapacity =>
            level <= 1 ? Props.baseCapacity : Props.upgrades[level - 2].capacity;

        /// <summary>
        /// 当前等级实际生效的电力消耗（W）：基础消耗每级翻倍
        /// 1级=base，2级=2×base，3级=4×base ……
        /// </summary>
        public float CurrentPowerConsumption =>
            Props.basePowerConsumption * Mathf.Pow(2f, level - 1);

        /// <summary>升级标记 Def（带空值防御）</summary>
        public static DesignationDef UpgradeDesignation =>
            DefDatabase<DesignationDef>.GetNamedSilentFail(UpgradeDesignationDefName);

        /// <summary>是否存在正在进行的升级订单（建筑上有升级标记）</summary>
        public bool HasUpgradeOrder
        {
            get
            {
                DesignationDef def = UpgradeDesignation;
                if (def == null || parent?.MapHeld == null)
                {
                    return false;
                }
                return parent.MapHeld.designationManager.DesignationOn(parent, def) != null;
            }
        }

        #endregion

        #region 存档读写

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref level, "QING_indexGeneBank_level", 1);
            Scribe_Collections.Look(ref deliveredMaterials, "QING_indexGeneBank_deliveredMaterials",
                LookMode.Deep);
            // 防御：旧存档/异常读档导致 null 时补一个空列表
            deliveredMaterials ??= new List<ThingDefCountClass>();
        }

        #endregion

        #region 材料核算

        /// <summary>某材料在本次升级中的总需求量</summary>
        public int GetRequiredCount(ThingDef def)
        {
            if (NextUpgrade?.cost == null || def == null)
            {
                return 0;
            }
            return NextUpgrade.cost.FirstOrDefault(c => c.thingDef == def)?.count ?? 0;
        }

        /// <summary>某材料已经交付的数量</summary>
        public int GetDeliveredCount(ThingDef def)
        {
            if (def == null)
            {
                return 0;
            }
            return deliveredMaterials.FirstOrDefault(c => c.thingDef == def)?.count ?? 0;
        }

        /// <summary>某材料仍需小人搬运交付的数量</summary>
        public int StillNeed(ThingDef def)
        {
            return Mathf.Max(0, GetRequiredCount(def) - GetDeliveredCount(def));
        }

        /// <summary>全部升级材料是否都已交付到位</summary>
        public bool AllMaterialsDelivered()
        {
            if (NextUpgrade?.cost == null)
            {
                return false;
            }
            foreach (ThingDefCountClass req in NextUpgrade.cost)
            {
                if (GetDeliveredCount(req.thingDef) < req.count)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// 小人每趟交付材料时调用：登记已交付数量（材料本身的销毁在 JobDriver 中完成）
        /// </summary>
        public void Notify_MaterialDelivered(ThingDef def, int count)
        {
            if (def == null || count <= 0)
            {
                return;
            }
            ThingDefCountClass existing = deliveredMaterials.FirstOrDefault(c => c.thingDef == def);
            if (existing != null)
            {
                existing.count += count;
            }
            else
            {
                deliveredMaterials.Add(new ThingDefCountClass(def, count));
            }
        }

        /// <summary>
        /// 下单前检查：当前地图上库存不足的材料列表
        /// （注意：用全地图资源计数，尚未交付的散料也算作可用库存）
        /// </summary>
        public List<ThingDefCountClass> GetMissingMaterialsForOrder()
        {
            List<ThingDefCountClass> result = new List<ThingDefCountClass>();
            if (NextUpgrade?.cost == null || parent?.Map == null)
            {
                return result;
            }
            foreach (ThingDefCountClass req in NextUpgrade.cost)
            {
                if (req.thingDef == null)
                {
                    continue;
                }
                int have = parent.Map.resourceCounter.GetCount(req.thingDef);
                if (have < req.count)
                {
                    result.Add(new ThingDefCountClass(req.thingDef, req.count - have));
                }
            }
            return result;
        }

        #endregion

        #region 订单生命周期

        /// <summary>玩家点击 gizmo：下达升级订单</summary>
        private void OrderUpgrade()
        {
            if (IsMaxLevel || HasUpgradeOrder || parent?.MapHeld == null)
            {
                return;
            }

            // 二次校验材料，材料不足时拒绝并提示
            List<ThingDefCountClass> missing = GetMissingMaterialsForOrder();
            if (missing.Count > 0)
            {
                Messages.Message(
                    "QING_IndexGeneBank_RejectNoMaterials".Translate(BuildMissingListString(missing)),
                    parent, MessageTypeDefOf.RejectInput);
                return;
            }

            DesignationDef def = UpgradeDesignation;
            if (def == null)
            {
                LogUtil.Error("[索引型基因库] 找不到 DesignationDef QING_UpgradeIndexGeneBank，无法下单升级。");
                return;
            }

            parent.MapHeld.designationManager.AddDesignation(new Designation(parent, def));
            Messages.Message(
                "QING_IndexGeneBank_OrderPlaced".Translate(level + 1),
                parent, MessageTypeDefOf.NeutralEvent);
        }

        /// <summary>玩家取消 / 系统终止升级订单：移除标记并退还全部已交付材料</summary>
        public void CancelUpgrade()
        {
            RemoveUpgradeDesignation();
            ReturnDeliveredMaterials();
        }

        /// <summary>仅移除升级标记（升级完成时使用，材料作为升级消耗不退还）</summary>
        private void RemoveUpgradeDesignation()
        {
            DesignationDef def = UpgradeDesignation;
            if (def != null && parent?.MapHeld != null)
            {
                parent.MapHeld.designationManager.TryRemoveDesignationOn(parent, def);
            }
        }

        /// <summary>把已交付材料全部掉落在建筑交互格旁</summary>
        private void ReturnDeliveredMaterials()
        {
            if (deliveredMaterials.Count == 0)
            {
                return;
            }

            // 建筑可能已脱离地图（拆除/打包），尽量定位一个可掉落的位置
            Map map = parent.MapHeld;
            IntVec3 dropCell = parent.Spawned
                ? (parent.def.hasInteractionCell ? parent.InteractionCell : parent.Position)
                : IntVec3.Invalid;
            bool canDrop = map != null && dropCell.IsValid;

            foreach (ThingDefCountClass c in deliveredMaterials)
            {
                if (c.thingDef == null || c.count <= 0)
                {
                    continue;
                }
                if (!canDrop)
                {
                    // 极端情况下没有可掉落的地图（不应该发生），放弃实物以防更严重的状态错误
                    continue;
                }
                Thing thing = ThingMaker.MakeThing(c.thingDef);
                thing.stackCount = c.count;
                GenPlace.TryPlaceThing(thing, dropCell, map, ThingPlaceMode.Near);
            }
            deliveredMaterials.Clear();
        }

        /// <summary>施工完成：结算升级</summary>
        public void CompleteUpgrade(Pawn worker)
        {
            if (IsMaxLevel)
            {
                return;
            }

            level++;
            deliveredMaterials.Clear();
            RemoveUpgradeDesignation();

            // 立即按新等级刷新电力消耗（不必等下一次 Rare tick）
            ApplyPowerConsumption();

            // 视觉与音效反馈
            if (parent.Spawned)
            {
                // 按名加载原版「建造完成」音，避免不同版本 DefOf 命名差异；取不到时静默跳过
                DefDatabase<SoundDef>.GetNamedSilentFail("Blueprint_Complete")
                    ?.PlayOneShot(new TargetInfo(parent.Position, parent.Map));
                MoteMaker.ThrowText(
                    parent.DrawPos + new Vector3(0f, 1.5f, 0f),
                    parent.Map,
                    "QING_IndexGeneBank_UpgradeMote".Translate(level),
                    Color.cyan);
            }
            Messages.Message(
                "QING_IndexGeneBank_UpgradeComplete".Translate(level, CurrentCapacity),
                parent, MessageTypeDefOf.PositiveEvent);
        }

        #endregion

        #region 生命周期回调（退地图/被毁时保护材料）

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            // 建筑首次放置 / 读档恢复 / 搬迁重放后，按当前等级刷新电力消耗。
            // 注意：此时 CompPowerTrader 的 SetUpPowerVars 可能尚未/已经执行，
            // 这里先写一次，CompTickRare 中还会持续兜底校正。
            ApplyPowerConsumption();
        }

        public override void CompTickRare()
        {
            // 必须保留基类调用：基类负责 tick 库内基因包（通电修复老化等核心行为）
            base.CompTickRare();

            // 兜底校正电力消耗：
            // 组件初始化顺序、电网重连、其他系统重置功率等情况都可能让数值回到 XML 默认值，
            // 每次稀有 tick（250tick≈4秒）发现不一致就按当前等级重写，开销可忽略。
            CompPowerTrader power = parent.TryGetComp<CompPowerTrader>();
            if (power != null &&
                !Mathf.Approximately(-power.PowerOutput, CurrentPowerConsumption))
            {
                ApplyPowerConsumption();
            }
        }

        /// <summary>
        /// 将当前等级对应的电力消耗写入原版电力组件。
        /// CompPowerTrader.PowerOutput 为负数表示耗电；该属性有公开 setter，
        /// 写入后电网结算立即按新数值计算。
        /// </summary>
        public void ApplyPowerConsumption()
        {
            CompPowerTrader power = parent?.TryGetComp<CompPowerTrader>();
            if (power == null)
            {
                return;
            }
            power.PowerOutput = -CurrentPowerConsumption;
        }

        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            // 基类会弹出基因包（WillReplace 除外）
            base.PostDeSpawn(map, mode);

            // 建筑离开地图（拆除、销毁、打包搬迁等）时：
            // 取消升级订单并退还已交付材料，避免材料随建筑消失
            if (mode != DestroyMode.WillReplace && map != null)
            {
                RemoveUpgradeDesignation();
                ReturnDeliveredMaterials();
            }
        }

        #endregion

        #region Gizmo

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            // 保留原版基因库的 gizmo（弹出全部基因包、DEV 填充等）
            foreach (Gizmo g in base.CompGetGizmosExtra())
            {
                yield return g;
            }

            if (parent.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            if (IsMaxLevel)
            {
                // 满级：显示一个置灰的信息按钮，明确告知无法继续升级
                Command_Action maxCmd = new Command_Action
                {
                    defaultLabel = "QING_IndexGeneBank_UpgradeGizmoMax".Translate(level),
                    icon = UpgradeTex.Texture
                };
                maxCmd.Disable("QING_IndexGeneBank_MaxLevel".Translate(level));
                yield return maxCmd;
                yield break;
            }

            if (HasUpgradeOrder)
            {
                // 订单进行中：提供取消按钮
                yield return new Command_Action
                {
                    defaultLabel = "QING_IndexGeneBank_CancelGizmo".Translate(),
                    defaultDesc = "QING_IndexGeneBank_CancelGizmoDesc".Translate(),
                    icon = CancelTex.Texture,
                    action = CancelUpgrade
                };
                yield break;
            }

            // 未下单：升级按钮（材料不足时置灰，tooltip 内列出明细）
            List<ThingDefCountClass> missing = GetMissingMaterialsForOrder();
            QING_IndexGeneBankUpgrade next = NextUpgrade;
            Command_Action upgradeCmd = new Command_Action
            {
                defaultLabel = "QING_IndexGeneBank_UpgradeGizmo".Translate(level + 1),
                defaultDesc = BuildUpgradeDescription(next, missing),
                icon = UpgradeTex.Texture,
                action = OrderUpgrade
            };
            if (missing.Count > 0)
            {
                upgradeCmd.Disable("QING_IndexGeneBank_MissingMaterials".Translate());
            }
            yield return upgradeCmd;
        }

        #endregion

        #region 面板与提示文本

        /// <summary>
        /// 重写检视面板字符串：原版直接读 Props.maxCapacity（满级兜底值），
        /// 这里改为显示当前等级的真实容量，并追加等级与升级进度信息
        /// </summary>
        public override string CompInspectStringExtra()
        {
            StringBuilder sb = new StringBuilder();

            // 基因包存量行（与原版格式保持一致，但数字用动态容量）
            sb.Append("GenepacksStored".Translate());
            sb.Append(": ");
            sb.Append(innerContainer.Count);
            sb.Append(" / ");
            sb.Append(CurrentCapacity);

            // 当前等级行
            sb.AppendLine();
            sb.Append("QING_IndexGeneBank_CurrentLevel".Translate(level, Props.MaxLevel));

            // 升级订单进度行
            if (HasUpgradeOrder && NextUpgrade?.cost != null)
            {
                sb.AppendLine();
                sb.Append("QING_IndexGeneBank_WaitingMaterials".Translate());
                foreach (ThingDefCountClass req in NextUpgrade.cost)
                {
                    sb.AppendLine();
                    sb.Append("    ");
                    sb.Append(req.thingDef.LabelCap);
                    sb.Append(": ");
                    int delivered = GetDeliveredCount(req.thingDef);
                    // 已交齐绿色、未交齐黄色，方便一眼判断进度
                    string color = delivered >= req.count ? "#00FF00" : "#FFCC00";
                    sb.Append($"<color={color}>{delivered}/{req.count}</color>");
                }
            }

            // 内容物清单（与原版一致）
            sb.AppendLine();
            sb.Append("CasketContains".Translate());
            sb.Append(": ");
            sb.Append(innerContainer.ContentsString.CapitalizeFirst());

            return sb.ToString();
        }

        /// <summary>构造升级按钮的详细 tooltip（容量变化、技能要求、材料明细、工时）</summary>
        private string BuildUpgradeDescription(QING_IndexGeneBankUpgrade next, List<ThingDefCountClass> missing)
        {
            if (next == null)
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("QING_IndexGeneBank_UpgradeDescCapacity".Translate(CurrentCapacity, next.capacity));
            sb.AppendLine();
            // 下一级电力 = 当前 ×2
            sb.Append("QING_IndexGeneBank_UpgradeDescPower".Translate(
                CurrentPowerConsumption.ToString("#####0"),
                (CurrentPowerConsumption * 2f).ToString("#####0")));
            sb.AppendLine();
            sb.Append("QING_IndexGeneBank_UpgradeDescSkill".Translate(next.constructionSkill));

            if (next.cost != null && next.cost.Count > 0)
            {
                sb.AppendLine();
                sb.Append("QING_IndexGeneBank_UpgradeDescCost".Translate());
                sb.Append(BuildMaterialListString(next, missing));
            }
            return sb.ToString();
        }

        /// <summary>材料明细文本（地图库存不足的条目标红）</summary>
        private string BuildMaterialListString(QING_IndexGeneBankUpgrade next, List<ThingDefCountClass> missing)
        {
            StringBuilder sb = new StringBuilder();
            foreach (ThingDefCountClass req in next.cost)
            {
                sb.AppendLine();
                sb.Append("    ");
                int have = parent.Map != null ? parent.Map.resourceCounter.GetCount(req.thingDef) : 0;
                bool lack = missing.Any(m => m.thingDef == req.thingDef);
                string color = lack ? "#FF6666" : "#FFFFFF";
                sb.Append($"<color={color}>");
                sb.Append(req.thingDef.LabelCap);
                sb.Append(": ");
                sb.Append(have);
                sb.Append(" / ");
                sb.Append(req.count);
                sb.Append("</color>");
            }
            return sb.ToString();
        }

        /// <summary>缺失材料列表（用于拒绝下单的消息）</summary>
        private string BuildMissingListString(List<ThingDefCountClass> missing)
        {
            StringBuilder sb = new StringBuilder();
            foreach (ThingDefCountClass m in missing)
            {
                sb.AppendLine();
                sb.Append("    ");
                sb.Append(m.thingDef.LabelCap);
                sb.Append(" ×");
                sb.Append(m.count);
            }
            return sb.ToString();
        }

        #endregion
    }
}
