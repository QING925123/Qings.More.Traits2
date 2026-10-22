# 临时脚本：为 7 个特性标签生成 traitDefNames 清单
# 用法：powershell -NoProfile -File .\tools\Temp_BuildTagAssignments.ps1 [-Write]
# 不带 -Write 只做校验与统计，不碰任何文件。

param(
    [switch]$Write
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$traitRoot = Join-Path $root 'MoreTraits\1.7\Defs\TraitDefs'
$tagFile = Join-Path $root 'MoreTraits\1.7\Defs\TraitPool\Qing_TraitTagDefs.xml'

# ---------- 标签分配表：标签|特性label（逗号分隔） ----------
$assignments = @'
人格|刚愎自用,盗窃癖,伤春悲秋,心慈手软,胆小鬼,不苟言笑,玩世不恭,洁癖,不通情理,眼高手低,异类共情,眷雨者,独狼,温吞,物质主义,情绪化,任性,逆反,美食鉴赏家,性瘾,性冷淡,主流审美,非主流审美,红颜薄命,听天由命,嗜读者,破坏狂,宅居者,无情,享乐主义,刻骨铭心,幸灾乐祸,迟疑寡决,冒险者,隐入凡尘,弥达斯之心,病娇,灾星,凡人,环保主义者,嗜杀,激进思想,寡信,幸运儿,无信者,异类摈斥,完美谢幕
战斗|心慈手软,胆小鬼,火焰恐惧,机械恐惧,创伤应激,反应迟钝,空间失调,殉爆,精准弹幕,观测者,无赖,轻灵体态,硫磺水手,尸爆鼠群,无畏,坚韧不拔,部落文化,赤膊上阵,匿踪者,运动健将,快枪手,神经过载,膝行曳尾,贯甲蓄击,携盾者,殉爆：高爆,殉爆：毒爆,血猎者,幽影猎手,迅捷,鹰隼凝视,枪火艺术,铅火风暴,灵压,赏金猎人,血淬猎手,调校师,刃舞,刚毅,超视距,破城槌,缴械者,颂火者,狂战士,无暇射手,冥魂使者,唤雷者,追风逐电,擐甲执锐,没石饮羽,万无一失,密文猎手,电荷立场,相位装甲,缴械大师,重击手,先古遗血,先古裔影,帝国之御,全域感知,灵体捕手,镜影师,动物恐惧,分控核心,嗜杀,超载核心,破袭者,要塞协议,血腥宽恕,寂灭之蚀,始祖末裔,晴空猎手,暗影舞者,裹甲衔枚,熔火之拳,酸血毒囊,铁鬃,空间技师,帝国通缉犯（骑士）,军功贵胄,诞资圣武
生产|筋疲力尽,四体不勤,目不识丁,笨拙,弱智,手术恐惧,运维,眼高手低,专勤务事,专注思维,粗手粗脚,流变思维,医师学徒,园丁,驯兽师,矿工,建筑师,厨师,灵巧手腕,任性,逆反,禁忌药研师,重机依赖,潮涌范式,黑客,屠夫,智力超群,水磨功夫,采集者,荒祖巫医,佣工,桃李不言,瘟疫使者,操虫师,掘金者,破坏狂,熟能生巧,满腔热忱,实用主义,大巧若拙,镂月裁云,营建之术,烹龙绘凤,复合医疗,高压岩掘,集约范式,活体货舱,血淬猎手,天赋异禀,生体技师,调校师,朽木生花,破城槌,悬壶济世,铸山煮海,合成代谢工艺,生命之籽,笼禽牧兽,永动机,授业之师,巧夺天工,鸿图华构,洞察,灵视研究,禁忌文库,丰饶祭品,分控核心,巢都意识,细胞失衡,罐装实体,超载核心,要塞协议,物我同心,万机一枢,树灵共鸣,典狱长,空竿狂,渔夫,大副,渔猎笙歌,领航员,数字幽灵,空间技师,帝国通缉犯（军医）,帝国通缉犯（匠师）,文书贵胄,金印紫绶
社交|餐桌礼仪,囚首垢面,不修边幅,热络,不通情理,情绪辐振,温吞,毒舌,热心肠,奇谈怪论,性瘾,性冷淡,红颜薄命,庸形碌貌,桃李不言,交际花,满腔热忱,烁口金言,安乐天使,元气,心理医生,隐入凡尘,弥达斯之心,病娇,授业之师,折冲尊俎,罪孽祭品,盛装祭品,认同焦虑,奴隶主,使徒,典狱长,先知,异类摈斥,先驱,帝国通缉犯（弄臣）,帝国通缉犯（军医）,帝国通缉犯（骑士）,帝国通缉犯（匠师）,帝国通缉犯（农民）,名誉贵胄,文书贵胄,贵族子弟,星宇契约,军功贵胄,金印紫绶
精神|伤春悲秋,惧水,手术恐惧,幽闭恐惧,火焰恐惧,机械恐惧,创伤应激,情绪辐振,情绪化,禁忌药研师,心态平和,无神论,无畏,坚韧不拔,慧心灵性,心智堡垒,群体意识,听天由命,嗜读者,无情,刻骨铭心,化学极乐,灵压,死亡共鸣,安乐天使,刚毅,元气,月影面纱,曦光之冕,心理医生,颂火者,冥魂使者,唤雷者,行思坐想,谐振心智,灾星,空心人偶,冥河渡者,超凡智能,帝国之御,实体恐惧,祭祀幸存者,洞察,灵体化,灵体捕手,盛装祭品,灵视研究,牲祭,禁忌文库,丰饶祭品,亵渎恩典,镜影师,饲灵者,契约祭品,虚天同契,动物恐惧,认同焦虑,激进思想,寡信,无信者,自然之友,树灵共鸣,使徒,钢铁意志,先知,先驱,驻灵者,破碎灵纹,先天盲视,音乐共鸣,灵能容器,通灵,虔信,星宇契约,心灵超敏,灵能代谢,虚境行者,魂寄虚渊,深空眷恋,数字幽灵,星海之子,永耀星辉
生存|免疫缺陷,藏污纳垢,痛不堪忍,迁延不愈,温室花朵,吞咽障碍,筋疲力尽,四体不勤,惧水,餐桌礼仪,易碎,炎热适应,寒凉适应,轻断食,不挑食,群居本能,高效进食,强健体魄,深眠者,韧肤,海洋亲和,山脉亲和,素食主义,肉食主义,美食鉴赏家,铁胃,创口抗菌,麻木,老饕,运动健将,细嚼慢咽,采集者,膝行曳尾,酷热适应,极寒适应,健壮,四季旅者,踏波,饭桶,幽影猎手,休眠代谢,亢进代谢,自然调和,饕餮引擎,命不该绝,踏波无痕,荷负日月,悬浮,疫源体,环保主义者,污骸血脉,重力过敏,空竿狂,耀斑导体,渔夫,繁星居者,深空思维,渔猎笙歌,厌氧菌合体,星海之子,先天盲视,帝国通缉犯（农民）
体质|易碎,强健体魄,韧肤,虫蜕,异香,创口抗菌,麻木,尸爆鼠群,共生虫巢,富血者,鳞皮,晶蚀体,甲质壳,阻燃体,肉畜,群体意识,镀金血脉,死境循环,瘟疫使者,健壮,寄生虫宿主,殉爆：高爆,殉爆：毒爆,爆免体质,踏波,无痛症,休眠代谢,亢进代谢,化学极乐,不朽,饕餮引擎,活体货舱,生体技师,朽木生花,命不该绝,踏波无痕,异构体,追风逐电,荷负日月,合成代谢工艺,谐振心智,生体工厂,电荷立场,永动机,相位装甲,空心人偶,血之眷属,符文之躯,悬浮,超凡智能,先古遗血,先古裔影,超逸绝尘,全域感知,血肉裂变,尸变之躯,灵体化,牲祭,亵渎恩典,饲灵者,契约祭品,虚天同契,焕新,疫源体,枝繁叶茂,残花败柳,血仆,肉仆,细胞失衡,罐装实体,污骸血脉,变异温床,血腥宽恕,寂灭之蚀,物我同心,基因主宰,始祖末裔,万机一枢,技术融合,耀斑导体,逆重体,熔火之拳,深空思维,酸血毒囊,铁鬃,厌氧菌合体,永耀星辉,灵能代谢,魂寄虚渊,诞资圣武
'@

$tagNameMap = @{
    '人格' = 'QING_TraitTag_Personality'
    '战斗' = 'QING_TraitTag_Combat'
    '生产' = 'QING_TraitTag_Production'
    '社交' = 'QING_TraitTag_Social'
    '精神' = 'QING_TraitTag_Spiritual'
    '生存' = 'QING_TraitTag_Survival'
    '体质' = 'QING_TraitTag_Constitution'
}

# ---------- 收集全部特性：label -> defName ----------
$labelToDef = @{}
$defToLabel = @{}
$files = Get-ChildItem -Path $traitRoot -Recurse -Filter '*.xml' |
    Where-Object { $_.Name -ne 'ModExtensions示例.xml' -and $_.FullName -notmatch '\\Other\\' }

foreach ($f in $files) {
    $text = [System.Text.Encoding]::UTF8.GetString([System.IO.File]::ReadAllBytes($f.FullName)).TrimStart([char]0xFEFF)
    foreach ($b in [regex]::Matches($text, '(?s)<TraitDef[\s>].*?</TraitDef>')) {
        $dn = [regex]::Match($b.Value, '<defName>([^<]+)</defName>').Groups[1].Value
        if (-not $dn) { continue }
        foreach ($lm in [regex]::Matches($b.Value, '(?s)<label>([^<]*)</label>')) {
            $lb = $lm.Groups[1].Value.Trim()
            if (-not $lb) { continue }
            if ($labelToDef.ContainsKey($lb)) { Write-Host "WARN 重复label: $lb ($($labelToDef[$lb]) vs $dn)" }
            $labelToDef[$lb] = $dn
            $defToLabel[$dn] = $lb
        }
    }
}

Write-Host "特性总数（含 DLC）: $($labelToDef.Count)"

# ---------- 解析分配表 ----------
$tagToDefs = @{}
$allLabelUsed = New-Object System.Collections.Generic.HashSet[string]
foreach ($line in ($assignments -split "`r?`n")) {
    if (-not $line.Trim()) { continue }
    $parts = $line.Split('|')
    if ($parts.Count -ne 2) { Write-Host "WARN 行格式错误: $line"; continue }
    $tag = $parts[0].Trim()
    $labels = $parts[1].Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ }
    $defs = New-Object System.Collections.Generic.List[string]
    foreach ($lb in $labels) {
        if (-not $labelToDef.ContainsKey($lb)) {
            Write-Host "MISS 未匹配特性名: [$tag] $lb"
            continue
        }
        $null = $allLabelUsed.Add($lb)
        $d = $labelToDef[$lb]
        if (-not $defs.Contains($d)) { $defs.Add($d) }
    }
    $tagToDefs[$tag] = $defs
}

# ---------- 官方（原版 + DLC）特性：按 defName 直接归属 ----------
# 官方特性不是本模组定义的，XML 一行都不改，只通过 traitDefNames 反向引用。
# 51 个 defName 取自 1.7 游戏本体 Data\Core / Biotech / Anomaly 的 TraitDefs
# （Royalty / Ideology / Odyssey 没有新增 TraitDef）。
$vanillaAssignments = @(
    '人格|Nudist,Bloodlust,Psychopath,Cannibal,Masochist,Greedy,Jealous,Ascetic,Gay,Bisexual,Asexual,Wimp,Transhumanist,BodyPurist,DislikesMen,DislikesWomen,TorturedArtist,Gourmand,DrugDesire,Neurotic,Kind,Abrasive,Recluse',
    '战斗|Bloodlust,Brawler,Wimp,Nimble,SpeedOffset,ShootingAccuracy',
    '生产|TooSmart,FastLearner,SlowLearner,GreatMemory,Industriousness,PerfectMemory',
    '社交|Kind,Abrasive,AnnoyingVoice,CreepyBreathing,DislikesMen,DislikesWomen,Beauty,Joyous,Disturbing,Nudist,Recluse,Neurotic',
    '精神|TooSmart,Pyromaniac,TorturedArtist,NaturalMood,Nerves,Neurotic,PsychicSensitivity,Occultist,Joyous,VoidFascination',
    '生存|NightOwl,Undergrounder,Tough,Gourmand,QuickSleeper,SpeedOffset,Immunity,Delicate',
    '体质|Tough,Delicate,BodyMastery'
)

$vanillaDefs = New-Object System.Collections.Generic.HashSet[string]
foreach ($line in $vanillaAssignments) {
    if (-not $line.Trim()) { continue }
    $parts = $line.Split('|')
    if ($parts.Count -ne 2) { Write-Host "WARN 官方行格式错误: $line"; continue }
    $tag = $parts[0].Trim()
    if (-not $tagToDefs.ContainsKey($tag)) {
        $tagToDefs[$tag] = New-Object System.Collections.Generic.List[string]
    }
    foreach ($d in ($parts[1].Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })) {
        $null = $vanillaDefs.Add($d)
        if (-not $tagToDefs[$tag].Contains($d)) { $tagToDefs[$tag].Add($d) }
    }
}
Write-Host "官方特性（原版+DLC）: $($vanillaDefs.Count) 个"
# ---------- 覆盖率报告 ----------
Write-Host ''
Write-Host '=== 标签统计 ==='
foreach ($tag in @('人格','战斗','生产','社交','精神','生存','体质')) {
    Write-Host ("{0,-4} {1,4} 个特性" -f $tag, $tagToDefs[$tag].Count)
}

$unassigned = $defToLabel.Keys | Where-Object { -not $allLabelUsed.Contains($defToLabel[$_]) } | Sort-Object
Write-Host ''
Write-Host "=== 未打标签的特性（$($unassigned.Count) 个）==="
foreach ($d in $unassigned) { Write-Host "  $d = $($defToLabel[$d])" }

$total = ($tagToDefs.Values | ForEach-Object { $_.Count } | Measure-Object -Sum).Sum
Write-Host ''
Write-Host "标签归属合计: $total（平均每特性 $([math]::Round($total / $labelToDef.Count, 2)) 个）"

# ---------- 写回 XML ----------
if ($Write) {
    $xml = [System.Text.Encoding]::UTF8.GetString([System.IO.File]::ReadAllBytes($tagFile)).TrimStart([char]0xFEFF)
    $written = 0
    foreach ($tag in @('人格','战斗','生产','社交','精神','生存','体质')) {
        $defName = $tagNameMap[$tag]
        $defs = $tagToDefs[$tag]

        $sb = New-Object System.Text.StringBuilder
        $null = $sb.Append("        <traitDefNames>`r`n")
        foreach ($d in $defs) { $null = $sb.Append("            <li>$d</li>`r`n") }
        $null = $sb.Append("        </traitDefNames>")

        $defIdx = $xml.IndexOf("<defName>$defName</defName>")
        if ($defIdx -lt 0) { Write-Host "WARN 找不到 Def: $defName"; continue }
        $startTag = $xml.IndexOf('<traitDefNames', $defIdx)
        if ($startTag -lt 0) { Write-Host "WARN 找不到 traitDefNames: $defName"; continue }
        $endTag = $xml.IndexOf('</traitDefNames>', $startTag)
        if ($endTag -lt 0) { Write-Host "WARN 找不到闭合标签: $defName"; continue }
        $endTag += '</traitDefNames>'.Length

        $xml = $xml.Substring(0, $startTag) + $sb.ToString() + $xml.Substring($endTag)
        $written++
        Write-Host "写入 $defName : $($defs.Count) 个特性"
    }
    $bytes = (New-Object System.Text.UTF8Encoding($false)).GetBytes($xml)
    [System.IO.File]::WriteAllBytes($tagFile, $bytes)
    Write-Host ''
    Write-Host "已写入 $written 个标签 -> $tagFile"
}
else {
    Write-Host ''
    Write-Host '（校验模式，未写入任何文件；加 -Write 才会写）'
}