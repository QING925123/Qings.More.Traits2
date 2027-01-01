# 英文翻译第四轮复核 · 2.7.3

本次按 [审计范围](README.md) 核对最初的 4,872 个键和随后新增的探险家键。期间寻路者改为世界漫游者，新增 12 键后移除 6 键，再新增 2 键，按最后保留的文本计数。最终 4,880 个键中有 1,980 个 Keyed 和 2,900 个 DefInjected。修改 1,452 条英文和 177 条中文，同一键可能两边都改。

旧注释 164 条均已同步，其中 146 条同时修订英文。原数字提示 42 条有 13 条已消除，29 条保留。新增 15 条提示中，14 条来自共享英文标出的适用版本，1 条来自每点伤害的英文单数写法。最终 [44 条提示](TranslationReport.md) 均保留在检查结果中，未添加豁免。原清单有两键同时涉及旧注释和数字。

7 条仅中文变化已复核。星尘的持续时间原英文已写明 10 秒。另外 6 条为中文代词或重字，英文含义正确。这里只记录静态核对结果。14 个继承字段仍需游戏内确认，4 个人工补充的心情名称按定义定位。

## 复核依据

- 在 `MoreTraits/1.7/Defs/AbilityDefs/Abilities.xml` 及旧版对应定义核对基因剥离的 150000 刻、心理干预的 10 格和 600000 刻。
- 在 `QING_DamageTrigger.xml` 和 `HediffComp_DamageTrigger_伤害触发器.cs` 对照最低伤害和延长时长。在 `QING_EventCounter.xml` 核对自然醒计数和赏金。
- 在 `ThoughtWorker_BJ_Proximity_执念距离.cs`、`ThoughtWorker_WZZY_Silver_物质主义.cs` 和 `GameComponent_QXFZManager_情绪辐振管理器.cs` 核对分档边界。
- 在 `RitualOutcomeEffectWorker_HumanSacrifice_人祭结果.cs` 核对市场价值折算比例。交易物品名参照本机原版语言包。

## 逐键记录

使用完整键在 [位置索引](TranslationMap.json) 查询两侧文件和行号。下表的“保留”表示两种写法已核对，文本变化后仍需重新判断。

| 键 | 原提示 | 本轮英文 | 最终数字提示 | 核对结论 |
|---|---|---|---|---|
| `AbilityDef:QING_Ability_Obsession.description` | 旧注释 | 修订 | 保留 | 按执念选取逻辑补明不能选自己或已被锁定者。共享译文标明适用版本。 |
| `HediffDef:QING_CrossfireNetwork.comps.0.stages.1.message` | 数字 | 修订 | 无 | 交叉火力第一档需3人。 |
| `HediffDef:QING_CrossfireNetwork.comps.0.stages.2.message` | 数字 | 修订 | 无 | 交叉火力第二档需6人。 |
| `HediffDef:QING_CrossfireNetwork.comps.0.stages.3.message` | 数字 | 修订 | 无 | 交叉火力第三档需9人。 |
| `HediffDef:QING_Hediff_PhaseSegregation.description` | 无 | 修订 | 保留 | per point 表示每1点。单次伤害达到15时触发，时长2秒加每点1秒，冷却30秒。 |
| `HediffDef:QING_Hediff_DivideFleshbeast.description` | 旧注释 | 修订 | 无 | 死亡后生成1至2只实体阵营血肉兽，攻击其敌人。 |
| `HediffDef:QING_Hediff_MoonShadowVeil.description` | 数字 | 修订 | 保留 | 夜间23点到次日5点，英文按24小时制补零。 |
| `HediffDef:QING_Hediff_CrownOfDawn.description` | 数字 | 修订 | 保留 | 白天6点到22点，英文按24小时制补零。 |
| `HediffDef:QING_Hediff_CrossRewardBattle.label` | 旧注释 | 修订 | 无 | 保留测试标记，区别于正常状态。 |
| `HediffDef:QING_Hediff_SoulFerry.description` | 数字 | 修订 | 保留 | first corpse 对应第1具，30格内首具加1%意识，后续递减。 |
| `QING_Traits.QING_GuardTeamDef:QING_GuardTeam_PsychicPlague.description` | 数字 | 沿用 | 保留 | 两处约两成都写作约20%，两种效果可同时出现。 |
| `QuestScriptDef:QING_Quest_GiftedPrisoner.description` | 旧注释 | 修订 | 保留 | SR监狱有自动机枪、尖刺陷阱，牢房居中。共享侦察文案标明适用版本。 |
| `QuestScriptDef:QING_Quest_GiftedPrisoner.questDescriptionRules.rulesStrings.0` | 旧注释 | 修订 | 保留 | SR监狱有自动机枪、尖刺陷阱，牢房居中。共享侦察文案标明适用版本。 |
| `QuestScriptDef:QING_Quest_GiftedPrisoner.questDescriptionRules.rulesStrings.1` | 旧注释 | 修订 | 保留 | SR监狱有自动机枪、尖刺陷阱，牢房居中。共享侦察文案标明适用版本。 |
| `QuestScriptDef:QING_Quest_GiftedPrisoner.questDescriptionRules.rulesStrings.2` | 旧注释 | 修订 | 保留 | SR监狱有自动机枪、尖刺陷阱，牢房居中。共享侦察文案标明适用版本。 |
| `QuestScriptDef:QING_Quest_GiftedPrisoner_SSR.description` | 旧注释 | 修订 | 保留 | SSR要塞四角有自动加农炮，南门有陷阱，囚犯位于内城中央。共享侦察文案标明适用版本。 |
| `QuestScriptDef:QING_Quest_GiftedPrisoner_SSR.questDescriptionRules.rulesStrings.0` | 旧注释 | 修订 | 保留 | SSR要塞四角有自动加农炮，南门有陷阱，囚犯位于内城中央。共享侦察文案标明适用版本。 |
| `QuestScriptDef:QING_Quest_GiftedPrisoner_SSR.questDescriptionRules.rulesStrings.1` | 旧注释 | 修订 | 保留 | SSR要塞四角有自动加农炮，南门有陷阱，囚犯位于内城中央。共享侦察文案标明适用版本。 |
| `QuestScriptDef:QING_Quest_GiftedPrisoner_SSR.questDescriptionRules.rulesStrings.2` | 旧注释 | 修订 | 保留 | SSR要塞四角有自动加农炮，南门有陷阱，囚犯位于内城中央。共享侦察文案标明适用版本。 |
| `QuestScriptDef:QING_Quest_GiftedPrisoner_UR.description` | 旧注释 | 修订 | 保留 | UR设施有铀弹炮塔和自动加农炮，四区独立供电，中央为玻璃钢牢房。共享侦察文案标明适用版本。 |
| `QuestScriptDef:QING_Quest_GiftedPrisoner_UR.questDescriptionRules.rulesStrings.0` | 旧注释 | 修订 | 保留 | UR设施有铀弹炮塔和自动加农炮，四区独立供电，中央为玻璃钢牢房。共享侦察文案标明适用版本。 |
| `QuestScriptDef:QING_Quest_GiftedPrisoner_UR.questDescriptionRules.rulesStrings.1` | 旧注释 | 修订 | 保留 | UR设施有铀弹炮塔和自动加农炮，四区独立供电，中央为玻璃钢牢房。共享侦察文案标明适用版本。 |
| `QuestScriptDef:QING_Quest_GiftedPrisoner_UR.questDescriptionRules.rulesStrings.2` | 旧注释 | 修订 | 保留 | UR设施有铀弹炮塔和自动加农炮，四区独立供电，中央为玻璃钢牢房。共享侦察文案标明适用版本。 |
| `QuestScriptDef:QING_Quest_ProtectVIP.description` | 旧注释 | 修订 | 无 | 贵宾暂住期间不属于玩家阵营，可能加入，离开后有空投谢礼。 |
| `ResearchProjectDef:QING_TraitTech_T2.description` | 旧注释 | 修订 | 保留 | 共享说明标明新版备料柜，容量50堆，附近工作台提速15%。 |
| `ResearchProjectDef:QING_TraitTech_T6.description` | 旧注释、数字 | 修订 | 保留 | 共享说明标明新版超频模块，通电时每个减1天，每台最多4个。 |
| `ThingDef:QING_MolecularReassemblyGun.description` | 旧注释 | 修订 | 无 | 首次封存非基因特性，成功注入才给技能与热情，未成功的特性留在枪内。 |
| `TraitDef:QING_STKJ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 补明实体恐慌范围10格。 |
| `TraitDef:QING_FR.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 中文改用动态代词，英文保留动态主语。 |
| `TraitDef:QING_SBZQ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 补明约5秒、原尸可转化及成功后移除状态和特性。 |
| `TraitDef:QING_LTH.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 补明伤口自愈与缺失部位再生。 |
| `TraitDef:QING_LTBS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 保留击杀心情，明确阻止植入及实体猎手平均60天。 |
| `TraitDef:QING_LSYJ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 核对 Spirit Sight 技能名及目标格居中7×7。 |
| `TraitDef:QING_SJ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | RevenantSpine 原版名 revenant spine，核对自然生成、全技能+1、20伤害、3次及护盾穿透。 |
| `TraitDef:QING_SLZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 保留每10天，补明持续12游戏小时。 |
| `TraitDef:QING_XTTQ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 分清征召15格+50%与常驻不叠加心情光环，限定放弃殖民地。 |
| `TraitDef:QING_HX.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 15天重置为1层，覆盖已有层数。 |
| `TraitDef:QING_DWKJ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 核对野生动物恐慌半径10格。 |
| `TraitDef:QING_RP.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 明确须产下活婴才额外生一名。 |
| `TraitDef:QING_XBSH.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 现版无三倍工作量说法，保留癌症高风险及随机部位。 |
| `TraitDef:QING_WHXM.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 保留2%饱食与休息恢复，核对每秒一次上限。 |
| `TraitDef:QING_BYWC.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 明确殖民者条件及每10天1个随机基因。 |
| `TraitDef:QING_SS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 明确非动物3杀恢复10、仅近战填满、低于30%额外扣4至18心情。 |
| `TraitDef:QING_CZHX.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 未沿用旧100%及10倍；核对羁绊与 Extreme Overclocking 结束重创。 |
| `TraitDef:QING_JMZS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 核对 Acid Erosion 名称，补全衣物、伤害、护甲及致死效果。 |
| `TraitDef:QING_JYZZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 明确35杀、3研究、50次进食独立计数，排除外貌，Gene Strip 永久自选。 |
| `TraitDef:QING_SZMY.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 仅近战命中敌人，3加伤害25%上限25，活跃血原质基因另得1点。 |
| `TraitDef:QING_ZRZY.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 每35次采收给800种植经验。 |
| `TraitDef:QING_SLGM.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 原版产树精的母树是 Gauranlen tree，核对技能 Breath of Spirit Wood。 |
| `TraitDef:QING_NLZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 按同地图 Slave Driver 人数，每人20%最多5层。 |
| `TraitDef:QING_QKLS.degreeDatas.0.description` | 数字 | 修订 | 保留 | 数字误报，11:00至18:00前及23:00至次日06:00前为整点表示，清醒时分别+6和−6。 |
| `TraitDef:QING_AYWZ.degreeDatas.0.description` | 数字 | 修订 | 保留 | 数字误报，23:00至次日06:00前为整点表示，清醒时+6。 |
| `TraitDef:QING_ST.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 30%仅尝试触发流浪者加入事件。 |
| `TraitDef:QING_JSRH.degreeDatas.0.description` | 旧注释 | 修订 | 无 | EMP仅明确免疫眩晕及仿生体失效，未沿用旧版全面免疫。 |
| `TraitDef:QING_DYZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 核对 Torture Interrogation 及死忠囚犯限制。 |
| `TraitDef:QING_XZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 仪式自身随机灵感，其他同地图角色坚定度更易降低。 |
| `TraitDef:QING_XQ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 演进模式补足改革点数，同一敌人远程命中8次对单体25爆炸伤害。 |
| `TraitDef:QING_ZLZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 核对2天、每日15%、1点上限、10次与耗尽移除及魂灵消散，未沿用旧5天冷却。 |
| `TraitDef:QING_ZLGM.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 区分逐星+0.35与+15%、地表−0.3与−10%。 |
| `TraitDef:QING_NZT.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 核对殖民者每3天5块，原版 GravlitePanel 为 gravlite panel。 |
| `TraitDef:QING_RHZQ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 近战命中敌人15%尝试点燃，未承诺必燃。 |
| `TraitDef:QING_SXDN.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 受击限有机攻击者，毒性累积5%，冷却3秒。 |
| `TraitDef:QING_TZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 随机部位豪猪刺及3秒冷却，消除错误代词拼接。 |
| `TraitDef:QING_YLSG.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 核对 Chorus of the Shoal 名、3秒、8格、25%进一、10%、鱼群和毒鱼限制及6小时不叠加。 |
| `TraitDef:QING_XHZZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 自身及同地图友方均获意识+20%。 |
| `TraitDef:QING_GBZY.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 删掉旧稿傲慢形成屏障的隐喻，按现稿改自我中心。 |
| `TraitDef:QING_JPLJ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 保留一人顶俩、午前想睡，未沿用旧稿倒地。 |
| `TraitDef:QING_MYQX.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 明确平均30天随机患病，不写固定间隔。 |
| `TraitDef:QING_STBQ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 随机患病平均5天一次。 |
| `TraitDef:QING_FYCD.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 明确冷热睡眠、糟糕乏味演讲与部分麻醉心情。 |
| `TraitDef:QING_TBKR.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 核对易痛休克及四档−12、−24、−36、−48。 |
| `TraitDef:QING_SCBQ.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 现稿常驻低心情、开局无希望和乐观、部分文化观念豁免，未沿用30天归零。 |
| `TraitDef:QING_XCSR.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 限定人类及类人目标、可叠加及后续阴影。 |
| `TraitDef:QING_CSYJ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 距离严格小于15格，每次检查10%。 |
| `TraitDef:QING_DXG.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 明确征召减速及非征召加速。 |
| `TraitDef:QING_JXKJ.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 15格内双命中−2、工作−30%、移速+0.5，平时工作+3%。 |
| `TraitDef:QING_DQP.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 每日3%概率，偷20%白银并向上取整。 |
| `TraitDef:QING_YS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 低于3按3计算，无次数限制。 |
| `TraitDef:QING_WSBG.degreeDatas.0.description` | 数字 | 修订 | 保留 | 数字误报，23:00至次日06:00前为整点，清醒时+6。 |
| `TraitDef:QING_BTS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 补无桌、生食、饲料、尸体及虫肉等心情豁免。 |
| `TraitDef:QING_YLGQ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 本地图威胁，12游戏小时心情+8、操作移动各−30%，仅心情最多5层。 |
| `TraitDef:QING_JYZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 明示雨中移动、工作和愈合加速，无雨减速，雨雪好心情。 |
| `TraitDef:QING_DL.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 15格内不计自身，无其他自由殖民者+15，否则−8。 |
| `TraitDef:QING_GSCC.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 补殖民者条件，每天5份虫胶。 |
| `TraitDef:QING_SMZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 补露天、合床、睡眠打扰等豁免。 |
| `TraitDef:QING_FXZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 血液循环与过滤各+20%。 |
| `TraitDef:QING_CSCJ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 恢复拆机零件笑点，核对羁绊、每轮一次及单件70%。 |
| `TraitDef:QING_WL.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 核对 Blown Sand、近战命中视觉减半10秒。 |
| `TraitDef:QING_YSXT.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 核对 Medical Mastery、累计照料300次及治疗速度、质量和手术成功率。 |
| `TraitDef:QING_DS.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 现稿明确自身心情提高、对方可能变差及熟人看法降低。 |
| `TraitDef:QING_XSS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 按现稿以动态姓名替换旧代词，核对 Nature Spirit。 |
| `TraitDef:QING_MSJSJ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 限定奢华餐、精致餐、营养膏、生食和食尸，使用原版 lavish meal。 |
| `TraitDef:QING_CT.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 限伤3，超过才耗次，每天重置2次不结转，另免疫肌肉寄生虫。 |
| `TraitDef:QING_YX.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 免疫范围明确为肠道蠕虫和肌肉寄生虫。 |
| `TraitDef:QING_XTPH.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 按现文列受辱、打架、宣泄等例外及坚韧不拔联动。 |
| `TraitDef:QING_WW.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 受击20至50点，疗伤并提高疼痛休克阈值5秒，冷却20秒。 |
| `TraitDef:QING_LP.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 仅殖民者，每3天10份蜥蜴皮。 |
| `TraitDef:QING_JZK.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 指定伤害上限6，超限才消耗，共5次，耗尽后冷却3天，另免疫肌肉寄生虫。 |
| `TraitDef:QING_CBSZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 包括帽子在内须全部脱下，列明四项增减。 |
| `TraitDef:QING_RC.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 每天尝试再生缺失部位，不直接治疗普通伤口。 |
| `TraitDef:QING_ZLCQ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 当前地图在场自由殖民者各计一次，5项后翻倍12游戏小时。 |
| `TraitDef:QING_YDJJ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 按现文列全六种免疫疾病。 |
| `TraitDef:QING_XXYW.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 采用现有切换姿势机制，技能名与统稿同步为Crawl。 |
| `TraitDef:QING_YG.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 采用新版故事，明确可做照料、清洁、搬运及部位生命值上限提高。 |
| `TraitDef:QING_XZBL.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 按免疫列表核对四种状态，保留心情例外及虚空灵媒的异象限制。 |
| `TraitDef:QING_SJXH.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 随机特性排除自身和空白特性，列全三项复活免疫。 |
| `TraitDef:QING_SDZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 每日2小时与连续3天两项均保留，已对照对应心情名。 |
| `TraitDef:QING_XDZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 按残晶屏障显示名补足吸收量、充能和破盾溢出。 |
| `TraitDef:QING_CCS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 始源驯化仅限一只非敌对虫族。 |
| `TraitDef:QING_JJZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 每次采矿完成额外1份黄金。 |
| `TraitDef:QING_PHK.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 依新版使用角色代词，去除固定性别。 |
| `TraitDef:QING_JJH.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 每8天尝试招来访客，不保证成功。 |
| `TraitDef:QING_JSCSZ.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 死亡时3.5格内的其他有机生物，另有尸体迷恋。 |
| `TraitDef:QING_ZJZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 连续1.5小时、离开超过30分钟重计、连续10小时憋闷均保留。 |
| `TraitDef:QING_SJLZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 按四季分别列增益，恒定季节不切换。 |
| `TraitDef:QING_XLZY.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 娱乐需求、聚会、娱乐室相关心情×1.5。 |
| `TraitDef:QING_BMTZ.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 仅免疫炸伤，保留烧伤等例外。 |
| `TraitDef:QING_TB.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 限可通行水域，按SoakingWet核对湿身心情。 |
| `TraitDef:QING_LYCY.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 仅身穿服装，每天恢复10%耐久。 |
| `TraitDef:QING_PLHF.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 每完成12次烹饪，额外1份奢华餐。 |
| `TraitDef:QING_XMDX.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 两种对应共鸣状态可并存，灵能代谢注明皇权。 |
| `TraitDef:QING_KJDX.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 两种对应共鸣状态可并存，灵能代谢注明皇权。 |
| `TraitDef:QING_GYYJ.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 保留8倍速度、零产出和关闭后1天冷却。 |
| `TraitDef:QING_XJ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 8格内冲刺，途中远程闪避+80%，最多2次，每30秒恢复1次，耗尽减速30%持续3秒。 |
| `TraitDef:QING_SKJY.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 随机友好商队，数量一支。 |
| `TraitDef:QING_LY.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 同地图敌对持有者每人−20，最多3人，心智堡垒免疫。 |
| `TraitDef:QING_BX.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 基因赋予特性，痛楚嫁接逐项转移自身符合条件的伤势且会加重。 |
| `TraitDef:QING_TTYQ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 狼吞虎咽期间免除三项需求，移速×1.75，承伤减半。 |
| `TraitDef:QING_HTHC.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 单次至少15点恢复15并包扎，随后虚弱5秒，冷却10秒。 |
| `TraitDef:QING_SWGM.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 其他友方30格内心情+50持续10天，保留尸体数量影响及尸体迷恋。 |
| `TraitDef:QING_SJLR.degreeDatas.0.description` | 数字 | 修订 | 保留 | 计数器Kill、maxCount=1、Silver=50。英文per non-animal kill已表达每1个，无数值遗漏。 |
| `TraitDef:QING_XCLS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 每75个非动物目标提升装备武器品质1级，最高传奇。 |
| `TraitDef:QING_TJS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 仅装备的武器，每天恢复5%耐久。 |
| `TraitDef:QING_GY.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 单次至少10点免伤2秒，冷却10秒。 |
| `TraitDef:QING_CSJ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 远程击杀敌人后装填加速30%持续5秒，再次远程击杀敌人刷新。 |
| `TraitDef:QING_YQ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 5格内其他自由殖民者与殖民地囚犯心情+6，他人看法+8。 |
| `TraitDef:QING_XLYS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 采用现文与结束精神崩溃效果，技能名同步为Crisis Intervention。 |
| `TraitDef:QING_PCC.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 相邻四边分别按各自最大耐久20%，不连锁，关闭冷却1天并保留建筑伤害加成。 |
| `TraitDef:QING_SHZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 指定伤害上限12，不限次数，反灼按拦截量，另有命中烧伤和纵火狂。 |
| `TraitDef:QING_KZS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 狂暴与技能分列，近战+50%，持续期间每击至少承伤4，不限次数。 |
| `TraitDef:QING_MHSZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 30格每5具尸体提升一级，最高五级，列三项变化。 |
| `TraitDef:QING_ZSZH.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 采矿命令随施放者移动，持续24游戏小时，注明文化。 |
| `TraitDef:QING_HJZR.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 区分免疫失血状态与伤口仍流血。 |
| `TraitDef:QING_WWYS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 每3个非动物目标获得Precision Shot。 |
| `TraitDef:QING_SMZZ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 保留自然之灵，农耕命令随施放者移动24游戏小时，注明文化。 |
| `TraitDef:QING_LQMS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 保留自然之灵，安抚一只发狂动物，注明文化。 |
| `TraitDef:QING_STGC.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 任一特性满足即可，殖民者每天随机产出100人肉或50人皮。 |
| `TraitDef:QING_MWLS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 每10天尝试生成随机任务，不保证生成。 |
| `TraitDef:QING_DHLC.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 区分普通受击立即充能与破盾溢出、长冷却，恢复精神力注明皇权。 |
| `TraitDef:QING_BJ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 核对执念标记组件为MurderousRage，已纠正旧译Berserk。保留锁定、距离、受伤和死亡刷新。 |
| `TraitDef:QING_YDJ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 玩家强制工作时降至原来的10%，不是降低10%。 |
| `TraitDef:QING_XWZJ.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 至少15点，基础2秒，每点延长1秒，冷却30秒。 |
| `TraitDef:QING_ZX.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 每8天尝试招来袭击，提前1天预警。 |
| `TraitDef:QING_ZJS.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 近战命中敌人15%击退1格并眩晕1秒。 |
| `TraitDef:QING_FWZQ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 上限7，6次，超限消耗，未耗尽每2游戏小时恢复1次，耗尽冷却5天。 |
| `TraitDef:QING_SYZS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 自己或友方，按状态名Artisan's Path，制作30件后推进。 |
| `TraitDef:QING_XGYX.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 10格内敌人数影响近战伤害、承伤与崩溃临界值，最高6级。 |
| `TraitDef:QING_XGYY.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 击杀后强化5秒，保留三项提高及两项降低。 |
| `TraitDef:QING_DGZY.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 大容量，停止受击后充能，破盾伤害溢出并长冷却。 |
| `TraitDef:QING_CYJC.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 按显示名核对完美循环、完整的人、万象归墟和空白特性。保留7次上限、5秒保护、5天冷却与每次3选1。 |
| `TraitDef:QING_XTMS.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 保留黑暗、部分外貌心情、失明及致盲仪式思想豁免。 |
| `TraitDef:QING_DGTJF_NM.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 改为私运军粮资敌指控，羁绊按Imperial Exiles。 |
| `TraitDef:QING_TL.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 四种常规灵媒、异象虚空灵媒与艺术童年限制分列。 |
| `TraitDef:QING_WMXM.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 降衔全技能+2。 |
| `TraitDef:QING_GZZD.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 每次获帝国荣誉额外+2。 |
| `TraitDef:QING_XLCM.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 约每33秒恢复0.5%精神力。 |
| `TraitDef:QING_LNDX.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 低于15%每2秒恢复1%，两种对应共鸣可并存。 |
| `TraitDef:QING_JYZS.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 晋衔清除自身能力冷却并补满精神力，另增交易价值。 |
| `Keyed:QING.MechanistNetwork.EMPImmunityTooltip` | 数字 | 修订 | 保留 | 五级网络对应 tier 5，羁绊定义确认该级免疫 EMP。 |
| `Keyed:QING.NatureSpiritResonance.Desc.Stage0` | 数字 | 沿用 | 保留 | 第一阶段对应 Stage 1，键名 Stage0 从零计数。 |
| `Keyed:QING.NatureSpiritResonance.Desc.Stage1` | 数字 | 沿用 | 保留 | 第二阶段对应 Stage 2，键名 Stage1 从零计数。 |
| `Keyed:QING.NatureSpiritResonance.Desc.Stage2` | 数字 | 沿用 | 保留 | 第三阶段对应 Stage 3，键名 Stage2 从零计数。 |
| `Keyed:QING_Perf_ReportColumns` | 数字 | 沿用 | 保留 | 每千刻对应 per 1k ticks，PerfMonitor 的耗时、分配均按 1000 刻换算。 |
| `Keyed:QING_Perf_Per1kTime` | 数字 | 沿用 | 保留 | 每千刻耗时对应 Time per 1k ticks。 |
| `Keyed:QING_Perf_Per1kAlloc` | 数字 | 沿用 | 保留 | 每千刻分配对应 Allocation per 1k ticks。 |
| `Keyed:QING_Perf_Steady` | 数字 | 修订 | 保留 | PerfMonitor 的 WarmTicks 为 600，剩余区间耗时和字节数按 1k 刻折算。 |
| `Keyed:QING_Perf_RenderSplit` | 数字 | 沿用 | 保留 | 其余模块和地图护盾绘制均按每千刻（1k ticks）换算。 |
| `Keyed:QING_Settings_Category` | 数字 | 沿用 | 保留 | 中文名称与括号英文名各有一个 2，英文单一模组名保留一个 2。 |
| `Keyed:QING_Star_ConsumeTip` | 数字 | 修订 | 无 | StarPowers 核实 15 秒、12 格和视线，StarArchive 成功后增加一天冷却，英文改用 1 day。 |
| `Keyed:QING_TraitSortButton_Tooltip` | 数字 | 修订 | 无 | 保留模组名中的2，按当前设置页定位显示特性排序按钮。 |
| `Keyed:QING_Glossary_Ch1_Welcome` | 数字 | 沿用 | 保留 | 中文章节一对应英文编号 1。 |
| `Keyed:QING_Glossary_Ch2_Traits` | 数字 | 沿用 | 保留 | 中文章节二对应英文编号 2。 |
| `Keyed:QING_Glossary_Ch3_Glossary` | 数字 | 修订 | 保留 | 中文章节三对应英文编号 3。 |
| `Keyed:QING_Glossary_Ch4_Lore` | 数字 | 沿用 | 保留 | 中文章节四对应英文编号 4。 |
| `Keyed:QING_Glossary_Ch5_Gameplay` | 数字 | 修订 | 保留 | 中文章节五对应英文编号 5。 |
| `Keyed:QING_Glossary_Ch6_Updates` | 数字 | 沿用 | 保留 | 中文章节六对应英文编号 6。 |
| `Keyed:QING_Glossary_Ch7_Feedback` | 数字 | 沿用 | 保留 | 中文章节七对应英文编号 7。 |
| `AbilityDef:QING_HighPressureDrill.description` | 数字 | 修订 | 无 | 关闭后冷却1天，8倍采矿速度，产出归零。 |
| `AbilityDef:QING_BreachShockwave.description` | 数字 | 修订 | 无 | 关闭后冷却1天，保留建筑伤害加成，冲击波不连锁。 |
| `HediffDef:QING_Hediff_Cradle_of_Souls.description` | 数字 | 修订 | 保留 | doubles 表示研究速度变为2倍，按当地20点至次日6点计算。 |
| `HediffDef:QING_Hediff_QuestProgress.description` | 数字 | 修订 | 无 | 每完成5项任务升一阶，英文改用数字5。 |
| `QING_Traits.EventSystem.QING_EventDef:QING_Event_ParentsBothDied.description` | 数字 | 修订 | 无 | 父母双亡必定触发，always 对应100%，每人一次。 |
| `QING_Traits.EventSystem.QING_EventDef:QING_Event_LegendaryCrafted.description` | 数字 | 修订 | 无 | 亲手制作传奇物品必定触发，always 对应100%，每人一次。 |
| `QING_Traits.EventSystem.QING_EventDef:QING_Event_PsychicBonded.description` | 旧注释、数字 | 修订 | 无 | 心灵链接必定触发，每人一次。DLC条件由事件定义保留。 |
| `QING_Traits.EventSystem.QING_EventDef:QING_Event_WitnessedFleshShaping.description` | 旧注释 | 修订 | 无 | 目睹血肉塑形有10%机会触发，每人一次，DLC条件由事件定义保留。 |
| `QING_Traits.QING_AbilityDef:QING_Ability_SelfSacrifice.description` | 数字 | 修订 | 无 | 一次扣除饱食与休息上限各50%，与包扎人数无关。 |
| `QING_Traits.TraitPool.QING_TraitTagDef:QING_TraitTag_Industrial.description` | 旧注释 | 修订 | 无 | 补齐在特性列表按池筛选工业标签后逐个禁用的操作。 |
| `ThingDef:QING_ResonanceOverclockModule.description` | 数字 | 修订 | 无 | 每个通电模块缩短1天，最多4个，冷却下限1天。 |
| `TraitDef:QING_JB.degreeDatas.0.description` | 旧注释 | 沿用 | 无 | 旧注释为错字，适用范围仍限原版和本模组特性护盾。 |
| `TraitDef:QING_JC.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 旧注释转义及列表格式过时，保留善待×1.5、加害×1.8和悬停信息。 |
| `TraitDef:QING_DKQH.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 旧注释无绿字标签，按现文为崩溃期间承伤仅为15%，清醒后心情大幅降低。 |
| `TraitDef:QING_YYMS.degreeDatas.0.description` | 数字 | 修订 | 保留 | 英文24小时制补零产生差异。约23至5点+3、近战+10%，其余−3，另计清醒11至18点−6和23至6点+6。 |
| `TraitDef:QING_XGZM.degreeDatas.0.description` | 数字 | 修订 | 保留 | 英文24小时制补零产生差异。约23至5点−3，其余+3，清醒11至18点+6和23至6点−6。日间提高疼痛休克阈值。 |
| `TraitDef:QING_LEMJ.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 旧注释误用方括号。现文用角色姓名占位符，保留年龄与聊天差异及种族例外。 |
| `TraitDef:QING_CLPT.degreeDatas.0.description` | 旧注释 | 修订 | 无 | 技能经验不再直接提升技能，80%入池，重置退70%，重置和失去特性均保留已获等级。 |

## 变更文件

以下路径相对项目根，含本轮调整的 210 份游戏 XML、索引、报告、复核记录与公告。

- `MoreTraits/1.7/Defs/HediffDefs/Hediffs.xml`
- `MoreTraits/1.7/Defs/HediffDefs/QING_Bonds.xml`
- `MoreTraits/1.7/Defs/HediffDefs/QING_DamageTrigger.xml`
- `MoreTraits/1.7/Defs/HediffDefs/QING_EventCounter.xml`
- `MoreTraits/1.7/Defs/HediffDefs/QING_LevelStack.xml`
- `MoreTraits/1.7/Defs/HediffDefs/QING_ShieldHediffs.xml`
- `MoreTraits/1.7/Defs/HediffDefs/QING_SimpleHealing.xml`
- `MoreTraits/1.7/Defs/Items/Trait_Item.xml`
- `MoreTraits/1.7/Defs/ResearchProjectDefs/QING_Research_Anomaly.xml`
- `MoreTraits/1.7/Defs/ResearchProjectDefs/Qing_ResearchProjects.xml`
- `MoreTraits/1.7/Defs/ThoughtDefs/QING_Thoughts_Default.xml`
- `MoreTraits/1.7/Defs/ThoughtDefs/QING_Thoughts_Memory.xml`
- `MoreTraits/1.7/Defs/ThoughtDefs/QING_Thoughts_Situational.xml`
- `MoreTraits/1.7/Defs/TradeEntryDefs/Qing_TradeEntries.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Anomaly/B.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Anomaly/N.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Anomaly/R.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Anomaly/SR.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Anomaly/SSR.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Biotech/N.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Biotech/R.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Biotech/UR.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Ideology/B.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Ideology/R.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Ideology/SR.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Odyssey/B.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Odyssey/N.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Odyssey/R.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Odyssey/SR.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Odyssey/SSR.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Qing_Traits_B.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Qing_Traits_N.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Qing_Traits_R.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Qing_Traits_SR.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Qing_Traits_SSR.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Qing_Traits_UR.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Royalty/B.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Royalty/N.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Royalty/R.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Royalty/SR.xml`
- `MoreTraits/1.7/Defs/TraitDefs/Royalty/SSR.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/AbilityDefs/Abilities_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/AbilityDefs/QING_SilenceField.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/HediffDefs/QING_DynamicTrigger_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/HediffDefs/QING_Exploration.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/HediffDefs/QING_LevelStack_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/HediffDefs/QING_PerfectCycle_完美循环.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/HediffDefs/QING_QuestProgress_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/HediffDefs/QING_ShieldHediffs_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/HediffDefs/QING_TraitActions_特性技能.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/InteractionDefs/QING_BestFriend.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/InteractionDefs/QING_Tsundere.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/QING_Traits.EventSystem.QING_EventDef/QING_EventDefs_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/QING_Traits.QING_AbilityDef/Abilities_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/QING_Traits.QING_DeathFxDef/QING_DeathFx.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/QING_Traits.TraitPool.QING_PoolDef/Qing_TraitPoolDefs.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/QING_Traits.TraitPool.QING_PoolDef/Qing_TraitRarityPools.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/QING_Traits.TraitPool.QING_TraitTagDef/Qing_TraitTagDefs.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/SitePartDef/Qing_PrisonFortress_SiteParts.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/StatDefs/QING_StatDefs_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/ThingDefs/Qing_ResonanceOverclockModule_超频模块.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/ThoughtDefs/QING_BestFriend.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/ThoughtDefs/QING_CatLover.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/ThoughtDefs/QING_StarAbyss_万象归墟.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/ThoughtDefs/QING_Thoughts_Default_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/ThoughtDefs/QING_Thoughts_Enmity.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/ThoughtDefs/QING_Thoughts_Memory_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/ThoughtDefs/QING_Thoughts_SituationalCombo.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/ThoughtDefs/QING_Thoughts_SituationalSocial_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/ThoughtDefs/QING_Thoughts_SituationalStatus.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/ThoughtDefs/QING_Tsundere.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/ThoughtDefs/Qing_Thoughts_SituationalExtended.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/TraitDefs/Anomaly/SSR_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/TraitDefs/Ideology/SSR_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/TraitDefs/Odyssey/UR_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/TraitDefs/Qing_Traits_N_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/TraitDefs/Qing_Traits_R_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/TraitDefs/Qing_Traits_SR_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/TraitDefs/Qing_Traits_SSR_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/TraitDefs/Qing_Traits_UR_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/TraitDefs/Royalty/SSR_Version.xml`
- `MoreTraits/1.7/Languages/English/DefInjected/TraitDefs/Royalty/UR_Version.xml`
- `MoreTraits/1.7/Languages/English/Keyed/QING_Explorer.xml`
- `MoreTraits/About/Notices/2.7.3.md`
- `MoreTraits/Languages/ChineseSimplified (简体中文)/Keyed/QING_Abilities.xml`
- `MoreTraits/Languages/ChineseSimplified (简体中文)/Keyed/QING_Items.xml`
- `MoreTraits/Languages/ChineseSimplified (简体中文)/Keyed/QING_RitualSacrifice.xml`
- `MoreTraits/Languages/ChineseSimplified (简体中文)/Keyed/QING_Settings.xml`
- `MoreTraits/Languages/ChineseSimplified (简体中文)/Keyed/QING_UI.xml`
- `MoreTraits/Languages/English/DefInjected/AbilityDefs/Abilities.xml`
- `MoreTraits/Languages/English/DefInjected/GeneDefs/Qing_Gene.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/Hediffs.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_AutoRepair.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_Bonds.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_DamageDefs.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_DamageTrigger.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_DeathEffect.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_DynamicTrigger.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_EventCounter.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_HealthRegen.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_Hover.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_LevelStack.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_LimitDamage.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_OtherComps.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_PeriodicEffect.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_PsychicRegen.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_QuestProgress.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_RangeCounter.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_ShieldHediffs.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_SimpleHealing.xml`
- `MoreTraits/Languages/English/DefInjected/HediffDefs/QING_WaterStriding.xml`
- `MoreTraits/Languages/English/DefInjected/InteractionDefs/QING_Interactions.xml`
- `MoreTraits/Languages/English/DefInjected/JobDefs/Qing_Jobs.xml`
- `MoreTraits/Languages/English/DefInjected/KeyBindingCategoryDef/QING_KeyBindingCategories.xml`
- `MoreTraits/Languages/English/DefInjected/MentalStateDefs/MentalStateDefs.xml`
- `MoreTraits/Languages/English/DefInjected/QING_Traits.EventSystem.QING_EventDef/QING_EventDefs.xml`
- `MoreTraits/Languages/English/DefInjected/QING_Traits.PsychicRitualDef_HumanSacrifice/Sacrifice/PsychicRitual_HumanSacrifice.xml`
- `MoreTraits/Languages/English/DefInjected/QING_Traits.QING_AbilityDef/Abilities.xml`
- `MoreTraits/Languages/English/DefInjected/QING_Traits.QING_GuardTeamDef/Qing_GuardTeams.xml`
- `MoreTraits/Languages/English/DefInjected/QING_Traits.QING_TradeCurrencyDef/Qing_TradeCurrencies.xml`
- `MoreTraits/Languages/English/DefInjected/QING_Traits.QING_TradeEntryDef/Qing_TradeEntries.xml`
- `MoreTraits/Languages/English/DefInjected/QING_Traits.QING_TradeTabDef/Qing_TradeTabs.xml`
- `MoreTraits/Languages/English/DefInjected/QING_Traits.TraitRaritySystem.TraitRarityDef/Qing_TraitRarityDefs.xml`
- `MoreTraits/Languages/English/DefInjected/QuestScriptDefs/Qing_Quests.xml`
- `MoreTraits/Languages/English/DefInjected/QuestScriptDefs/Qing_Quests_ProtectVIP.xml`
- `MoreTraits/Languages/English/DefInjected/RecipeDefs/Qing_Recipes.xml`
- `MoreTraits/Languages/English/DefInjected/RecipeDefs/Qing_Recipes_DataPacks.xml`
- `MoreTraits/Languages/English/DefInjected/ResearchProjectDefs/QING_Research_Anomaly.xml`
- `MoreTraits/Languages/English/DefInjected/ResearchProjectDefs/QING_Research_Glossary.xml`
- `MoreTraits/Languages/English/DefInjected/ResearchProjectDefs/Qing_ResearchProjects.xml`
- `MoreTraits/Languages/English/DefInjected/SitePartDef/Qing_Quests_SiteParts.xml`
- `MoreTraits/Languages/English/DefInjected/StatDefs/QING_StatDefs.xml`
- `MoreTraits/Languages/English/DefInjected/ThingDefs/Apparel_NeuralInterfaceSlot.xml`
- `MoreTraits/Languages/English/DefInjected/ThingDefs/Item.xml`
- `MoreTraits/Languages/English/DefInjected/ThingDefs/Qing_Buildings.xml`
- `MoreTraits/Languages/English/DefInjected/ThingDefs/Trait_Item.xml`
- `MoreTraits/Languages/English/DefInjected/ThoughtDefs/QING_Thoughts_Default.xml`
- `MoreTraits/Languages/English/DefInjected/ThoughtDefs/QING_Thoughts_Memory.xml`
- `MoreTraits/Languages/English/DefInjected/ThoughtDefs/QING_Thoughts_Situational.xml`
- `MoreTraits/Languages/English/DefInjected/ThoughtDefs/QING_Thoughts_SituationalSocial.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Anomaly/B.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Anomaly/N.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Anomaly/R.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Anomaly/SR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Anomaly/SSR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Anomaly/UR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Biotech/B.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Biotech/N.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Biotech/R.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Biotech/SR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Biotech/SSR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Biotech/UR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Ideology/B.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Ideology/N.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Ideology/R.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Ideology/SR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Ideology/SSR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Ideology/UR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Odyssey/B.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Odyssey/N.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Odyssey/R.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Odyssey/SR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Odyssey/SSR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Odyssey/UR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Other/Qing_Traits_Other.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Qing_Traits_B.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Qing_Traits_N.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Qing_Traits_R.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Qing_Traits_SR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Qing_Traits_SSR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Qing_Traits_UR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Royalty/B.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Royalty/N.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Royalty/R.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Royalty/SR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Royalty/SSR.xml`
- `MoreTraits/Languages/English/DefInjected/TraitDefs/Royalty/UR.xml`
- `MoreTraits/Languages/English/DefInjected/WorkGiverDefs/WorkGivers.xml`
- `MoreTraits/Languages/English/Keyed/QING_Abilities.xml`
- `MoreTraits/Languages/English/Keyed/QING_AbilityAudio_技能音效.xml`
- `MoreTraits/Languages/English/Keyed/QING_Adventurer.xml`
- `MoreTraits/Languages/English/Keyed/QING_CLPT.xml`
- `MoreTraits/Languages/English/Keyed/QING_CheckProgress_检测进度.xml`
- `MoreTraits/Languages/English/Keyed/QING_DamageLimiter.xml`
- `MoreTraits/Languages/English/Keyed/QING_DamageTrigger.xml`
- `MoreTraits/Languages/English/Keyed/QING_EventCounter.xml`
- `MoreTraits/Languages/English/Keyed/QING_EventTags.xml`
- `MoreTraits/Languages/English/Keyed/QING_HealthRegen.xml`
- `MoreTraits/Languages/English/Keyed/QING_Hediff_Bonds.xml`
- `MoreTraits/Languages/English/Keyed/QING_IndexGeneBank.xml`
- `MoreTraits/Languages/English/Keyed/QING_Items.xml`
- `MoreTraits/Languages/English/Keyed/QING_LevelSystem.xml`
- `MoreTraits/Languages/English/Keyed/QING_MentalImmunity.xml`
- `MoreTraits/Languages/English/Keyed/QING_Notice.xml`
- `MoreTraits/Languages/English/Keyed/QING_Perf.xml`
- `MoreTraits/Languages/English/Keyed/QING_PerfectCycle_完美循环.xml`
- `MoreTraits/Languages/English/Keyed/QING_PeriodicEffect.xml`
- `MoreTraits/Languages/English/Keyed/QING_PeriodicEvent.xml`
- `MoreTraits/Languages/English/Keyed/QING_QuestProtectVIP.xml`
- `MoreTraits/Languages/English/Keyed/QING_RangeCounter.xml`
- `MoreTraits/Languages/English/Keyed/QING_RewardLabels.xml`
- `MoreTraits/Languages/English/Keyed/QING_RitualSacrifice.xml`
- `MoreTraits/Languages/English/Keyed/QING_Settings.xml`
- `MoreTraits/Languages/English/Keyed/QING_SilenceField.xml`
- `MoreTraits/Languages/English/Keyed/QING_Soulforger.xml`
- `MoreTraits/Languages/English/Keyed/QING_StarAbyss.xml`
- `MoreTraits/Languages/English/Keyed/QING_TraitPool.xml`
- `MoreTraits/Languages/English/Keyed/QING_Traits_Components.xml`
- `MoreTraits/Languages/English/Keyed/QING_Tsundere.xml`
- `MoreTraits/Languages/English/Keyed/QING_UI.xml`
- `MoreTraits/Languages/English/Keyed/QING_YWZ.xml`
- `tools/Translations/Review_2.7.3.md`
- `tools/Translations/TranslationMap.json`
- `tools/Translations/TranslationReport.md`
