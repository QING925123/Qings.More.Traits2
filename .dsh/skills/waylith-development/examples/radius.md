# 范围光环的距离快照

[可执行样例](../../../../tools/TraitAudit/tests/probe_waylith.cs) 使用 RadiusGrid.Distances.Compute。主线程提供中心 (20,30)，半径 5。点 (23,34) 的距离平方为 25，应命中。重复坐标保留各自名单序号，避免按距离重排。

~~~powershell
python -B -X utf8 tools/TraitAudit/waylith.py --profile radius
~~~

复用时分别创建阈值减一、等于阈值、阈值加一组输入。串行参照独立计算，工作线程每次只写 squared[i]，最后按原序号取出。该探针用 Parallel.For 检验内核，不会测到游戏调度开销。游戏中额外覆盖同刻传送、跨图、死亡、边缘和大体型目标，应用时重新核验。总耗时包含快照复制、等待和结果回写。
