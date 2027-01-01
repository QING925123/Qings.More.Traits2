# 残晶屏障的正常与故障对照

从 [定义](../../../../MoreTraits/1.7/Defs/ShaderDefs/QING_CrystalShield.xml)、[片元程序](../../../../MoreTraits/1.7/Shaders/Map/QING_FxCrystalShield.frag.glsl) 和 [护盾配置](../../../../MoreTraits/1.7/Defs/HediffDefs/QING_ShieldHediffs.xml) 开始。复制思路时给新程序独立名称，保留原贴图路径和开关。对照 ShaderFx.Resolve、CrystalFx.TryQueue、End 与 Release。

仅核对已有记录时，将两次运行打印的 dir 依次填入命令。工具核对状态顺序、吸收、破盾、合批采样是否存在、正常和故障两组截图头与结束标志。仍须人工检查截图，确认跟随、颜色、层次和降级外观。旧证据不能代表新构建。

~~~powershell
python -B -X utf8 tools/TraitAudit/waylith.py --evidence "<正常运行目录>" "<故障运行目录>"
~~~

需要游戏实测且已获相应授权时，先确认本机引用、工坊 Harmony 与实验副本，再依次执行。任一步失败即停止检查原因。脚本只针对残晶屏障，新增护盾先修改独立探针的目标、数值和故障注入点。

~~~powershell
dotnet build source/QING_Traits.csproj -c Release
dotnet build tools/ShaderLab/Integration/ShieldCheck.csproj -c Release
powershell -NoProfile -File .\tools\ShaderLab\Integration\Run-Check.ps1
powershell -NoProfile -File .\tools\ShaderLab\Integration\Run-Check.ps1 -Broken
~~~

[运行脚本](../../../../tools/ShaderLab/Integration/Run-Check.ps1) 在独立游戏副本中替换测试片元源码并在结束时恢复。[探针](../../../../tools/ShaderLab/Integration/ShieldCheck.cs) 预期正常组 ready、故障组 failed，两组盾能量均由 20 降至 18、角色伤害为 0，部分吸收后剩余伤害 2、盾能量 0。新设备另测首次加载与同帧多地图。
