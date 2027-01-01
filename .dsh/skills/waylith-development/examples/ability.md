# 连锁技能策划与配置示例

假设需求为蓄力后在多个目标间传递闪电。复用 [现有技能定义](../../../../MoreTraits/1.7/Defs/AbilityDefs/Abilities.xml) 中的 QING_AbilityExtension_ContinuousFx。下列片段用于有前摇的能力，已有同类扩展时只合并 warmup 列表项。它只给出施法提示，实际跳转和伤害须由玩法事件确认。

~~~xml
<li Class="QING_Traits.QING_AbilityExtension_ContinuousFx">
  <warmup>
    <li>
      <visual>Ticks</visual>
      <caster>true</caster>
      <at>0</at>
      <until>100</until>
      <divisions>12</divisions>
      <spin>90</spin>
      <radius>0.7</radius>
    </li>
  </warmup>
</li>
~~~

| 策划项 | 示例决定 |
|---|---|
| 不变量 | 每跳按玩法选出的目标和顺序结算，远镜头与关闭高级特效也相同 |
| 复用 | 前摇走现有时间轴，每跳确认后沿现有连接表现传入两端坐标 |
| 退出 | 取消施法清理蓄力提示，目标消失终止对应连线，禁止绘制层重选目标 |
| 降级 | 先减次要火花和弧段，保留必要预警，普通几何足够时不新增 Shader |
| 验收 | 固定同组目标，对照近远、关闭、落空、中断和读档，核对命中序列和伤害记录 |

~~~powershell
python -B -X utf8 tools/TraitAudit/waylith.py --profile ability effects
~~~

命令覆盖公共框架。为真实新技能另加定向断言和游戏内场景。
