"""从本地 JSON 生成离线档案及策划报告，无联网依赖。"""
import json,os,re
from pathlib import Path
from xml.etree import ElementTree as ET
root=Path(__file__).resolve().parents[1]
os.chdir(root)
def write(p,s):Path(p).write_text(s,encoding='utf8')
d={k:json.loads(Path('data/'+k+'.json').read_text(encoding='utf8')) for k in ['mods','ideas','principles','sources','mechanisms']}
m,i,k=d['mods'],d['ideas'],d['mechanisms']
assert len(m)==30 and len(i)==60 and len({x['id'] for x in m})==30
for group in (m,i):
 assert [x['n'] for x in group]==list(range(1,len(group)+1))
 assert len(set(x['name'] for x in group))==len(group)
 assert all(x['mech'] in k and all(x[v] for v in x if v not in ('deps','code')) for x in group)
for x in m:
 assert x['id'] in x['url'] and (not x['code'] or re.search('/blob/[a-f0-9]{40}/',x['code']))
 assert d['principles'][x['n']-1]['text']==x['principle']
 assert d['sources'][x['n']-1]['url']==x['url']
assert sum(bool(x['code']) for x in m)==13
for x in i:
 assert len(set(x['refs']))==2 and all(1<=n<=len(m) for n in x['refs'])
 assert len(x['scores'])==4 and all(1<=s<=5 for s in x['scores'])
repo=root.parents[1]
if (repo/'source/QING_Traits.csproj').exists():
 files=list((repo/'source').rglob('*.cs'))+list((repo/'MoreTraits/1.7/Defs/TraitPool').glob('*.xml'))+[repo/'MoreTraits/1.7/Defs/EventDefs/QING_EventDefs.xml']
 for a in k.values():
  for f in a[3:]:assert any(p.name==f and p.exists() for p in files),f
 labels={x.text for p in (repo/'MoreTraits/1.7/Defs/TraitDefs').rglob('*.xml') for x in ET.parse(p).iter('label')}
 print('exact name matches:',[x['name'] for x in i if x['name'] in labels])
d['road']=[
 ['01　候选与反馈','先验证只拓宽候选、不增加实得数量。回归候选不足、取消、保存后重新加载。',[4,20,50]],
 ['02　行为与兑现','试做事件后续。一次有效行为只能兑现一次，移除参与者、禁用事件或读档后都能退出。',[5,14,45,43]],
 ['03　关系与代际','只有短链稳定后才加入长期合约。测试离队、复生、跨图、外部定义缺失和多年存档体积。',[13,56,59]]]
d['method']='''<div class="box"><h3>如何读这些档案</h3>
<p>按机制差异、公开说明、社区关注和可核查性目的抽样。含历史条目、续作与工具型对照。VE 系列偏多，样本不代表全工坊排名。中文索引是检索别名，可能与汉化包不同。署名取工坊首位可读创建者，依赖仅摘页面列项，更新日期按页面原样保留。评分人数不是好评率，标签不是安装建议。</p>
<p>A 对应固定提交的单个源码观察，仓库与订阅包可能不同。B 为作者工坊说明或开发资料。C 为页面可见讨论的个案转述，未经复现，不代表共识。M12 缺文字评论。D 为作者之外的实现建议。循环、成本曲线、交互、风险、原则和原创设计均含研究判断，不是性能测试或已实现功能。</p>
<p>开发难度从配置、局部状态、跨事件、跨图到体系重写递增。趣味看决策张力，兼容看对外部系统侵入程度，长线看重玩与扩展。1 最低，5 最高。评分是首版设计判断，未经过玩家盲测。默认权重按难度反向、趣味、兼容、长线依次为 15、35、20、30。相同总分时路线页优先低难度。</p>
<p>机制图谱基于本地项目源码。设计以核心游戏与 Biotech 为默认边界，其他 DLC 需条件启用。外部模组仅是启发来源，不要求安装。开发文档帮助区分 Def 配置、角色逻辑与生成系统，不能证明某个模组使用了相关接口。</p>'''+ '　'.join('<a href="'+x['url']+'" target="_blank" rel="noopener">'+x['name']+' ↗</a>' for x in d['sources'][-2:])+'</div>'
template=Path('tools/template.html').read_text(encoding='utf8')
assert template.count('__DATA__')==1
write('index.html',template.replace('__DATA__',json.dumps(d,ensure_ascii=False).replace('</','<\\/')))
def score(x):
 a,b,c,e=x['scores']
 return (6-a)*3+b*7+c*4+e*6
order=sorted(i,key=lambda x:(-score(x),x['scores'][0],x['n']))
write('reports/原创设计优先级.md','# 默认权重下的设计优先级\n\n同分先看难度，再按编号。四维依次为难度、趣味、兼容、长线。\n\n|顺位|编号与设计|分数|四维|判断依据|\n|---|---|---|---|---|\n'+''.join(f"|{j}|I{x['n']} {x['name']}|{score(x)}|{' / '.join(map(str,x['scores']))}|{x['why']}|\n" for j,x in enumerate(order,1)))
write('reports/推荐开发路线图.md','# 试制顺序\n\n优先验证可撤回、低侵入的决策，再承担长期状态成本。此处为提案，未修改游戏。\n'+''.join('## '+t+'\n\n'+s+'\n\n'+''.join(f"- I{n} {i[n-1]['name']}。{i[n-1]['mvp']} {i[n-1]['guard']}\n" for n in ns)+'\n' for t,s,ns in d['road']))
assert {n for x in i for n in x['refs']}==set(range(1,31))
print(len(m),len(i),'unlinked:',set(range(1,31))-set(n for x in i for n in x['refs']))

