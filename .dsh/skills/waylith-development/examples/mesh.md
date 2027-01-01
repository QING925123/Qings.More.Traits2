# 法阵与网格

先看 [可执行容量用例](../../../../tools/TraitAudit/tests/probe_waylith.cs) 和 [特效用例](../../../../tools/TraitAudit/tests/probe_ability_fx.py)。运行下方命令，逐项对照 AbilityFxGeometry.Fits 与当前模板预算。

~~~powershell
python -B -X utf8 tools/TraitAudit/waylith.py --profile effects
~~~

以每批 2048 个四边形为例。让普通几何写到 2047、2048、2049，第三次应扩容。再令容量剩一个，申请两个应整组拒绝，已写顶点保持不变。这里验证缓冲预算，GPU 提交还需游戏测量。模板自身预算可能先限制粒子数量。

水晶护盾走另一套合批逻辑。隔离副本对比 31、32、33 个可见护盾，保持镜头固定，依次静止、移动、触发命中。记录 ShieldDraw、FxUploads、FxVertices。静止时只改变时间应复用网格，移动后位置应刷新。检查同帧第二张地图是否覆盖前一次提交。
