# 图鉴滚动与失效

修改 MarkdownRenderer 时先在 [可执行样例](../../../../tools/TraitAudit/tests/probe_waylith.cs) 搜索 FirstVisible。块底边为 10、20、20、35 时，滚动到 19 应返回序号 1，20 返回 3，35 返回 4。相同底边模拟并排图片。单独计量预热后的查找分配。

~~~powershell
python -B -X utf8 tools/TraitAudit/waylith.py --profile interface
~~~

窗口中缓存解析列表，正文变动时整体替换。复测顺序为首次打开、同页连续滚动、相同行数替换正文、缩窄窗口、切语言、关窗再开。核对目录跳转、链接点击区域与新行高。只有滚动时复用原布局，其余输入变化时按缓存键重建。
