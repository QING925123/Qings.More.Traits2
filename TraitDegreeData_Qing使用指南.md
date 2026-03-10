# TraitDegreeData_Qing 使用指南

本模组通过 `TraitDegreeData_Qing` 类扩展了环世界原生的特性数据定义，支持通过 XML 配置复杂的健康状态（Hediff）赋予逻辑、技能绑定以及环境判定。

## 1. 基础结构

在 `TraitDef` 的 `degreeDatas` 中，必须指定 `Class="QING_Traits.TraitDegreeData_Qing"`。

```xml
<li Class="QING_Traits.TraitDegreeData_Qing">
    <label>特性名称</label>
    <description>特性描述</description>
    <hediffApplications>
        <!-- 这里配置具体的效果 -->
    </hediffApplications>
</li>
```

---

## 2. 健康状态应用配置 (HediffApplication)

每个 `<li>` 代表一个独立的效果判定。

### 核心参数
- **`<hediffDef>`**: (必填) 要施加的健康状态名称（如 `LearningBoost`）。
- **`<mtbDays>`**: 触发间隔（天）。
    - **未设置 (默认)**: 如果不写此项，逻辑将完全依赖**环境条件**判定。如果连环境条件也没写（空配置），则**不会赋予**任何状态。
    - `-1`: **显式常驻/立即模式**。只要环境条件满足（或无条件），立即赋予。
    - `> 0`: **计时器模式**。满足条件后进入倒计时。初始化时会随机分配一个 0 到最大值之间的时长（模拟原版 MTB）。
- **`<checkIntervalOverride>`**: 检查间隔（Tick）。默认 180 刻检查一次。
- **`<durationTicks>`**: 仅用于击杀触发模式。定义击杀后，该状态允许被赋予的有效持续时间（Tick）。

### 消息提示
- **`<customHediffAddedMessage>`**: 获得状态时的自定义弹出消息。支持 `{PAWN}` 占位符。
- **`<showMessageOnce>`**: `true` 表示该小人终身只提示一次；`false` 则每次获得都提示。

---

### 目标过滤条件 (针对接收者)
- **`<affectSelf>`**: 是否影响特性持有者自身。默认 `true`。
- **`<affectAllies>`**: 是否影响盟友或中立派系成员。
- **`<affectEnemies>`**: 是否影响敌对派系成员。
- **`<affectAnimals>`**: 是否影响动物。默认 `false`。
- **`<affectEveryone>`**: 是否无视派系影响所有人。
- **`<onlyAffectMechanoids>`**: 是否仅对机械族生效。
- **`<developmentalStageStrings>`**: 生命阶段过滤列表。支持 `Baby`, `Child`, `Adult`。
    - *示例：* `<li>Child</li>` 仅对儿童生效（如：桃李不言）。

---

### 作用范围
- **`<effectRadius>`**: 影响半径（格）。设置后变为光环模式。
- **`<affectWholeMap>`**: 是否影响当前地图上的所有符合条件的单位。

---

### 触发/硬性环境条件 (针对提供者)
- **`<onlyWhenDrafted>`**: 是否仅在特性持有者处于**征召**状态时才激活效果。
- **`<requiredWeathers>`**: 仅在特定天气下激活。
    - *示例：* `<li>Rain</li>`
- **`<onlyDuringRain>`**: 仅在雨天/雷雨天激活。
- **`<onlyDuringClearWeather>`**: 仅在晴天（降水率 < 0.01）激活。

---

### 击杀触发逻辑
- **`<activateOnKill>`**: 是否通过击杀触发。
- **`<killMustBeHumanlike>`**: 击杀目标必须是人类。
- **`<killMustBeAnimal>`**: 击杀目标必须是动物。
- **`<killMustBeMechanoid>`**: 击杀目标必须是机械族。

---

### 身体部位应用
- **`<targetBodyPart>`**: 指定应用到的身体部位（如 `Heart`, `Brain`）。如果小人缺失该部位，则**不会**应用到全身，而是直接跳过。
- **`<randomBodyPart>`**: 是否随机应用到一个身体部位。
- **注意**: 若两者都不写，默认应用到“全身”。

### 生命周期管理
- **`<removeAfterDeath>`**: 如果特性持有者死亡，是否立即移除其产生的所有效果（包括发给别人的光环）。

---

## 3. 技能绑定 (TraitAbilityExtension)

在 `TraitDef` 根节点下使用 `ModExtensions`。

```xml
<modExtensions>
    <li Class="QING_Traits.TraitAbilityExtension">
        <abilities>
            <li>Ability_Name</li>
        </abilities>
        <customAddedMessage>获得技能时的提示</customAddedMessage>
    </li>
</modExtensions>
```

- **引用计数系统**：若多个特性提供相同技能，移除其中一个特性时，只要计数不为 0，技能就不会消失。
- **基因保护**：逻辑会自动识别基因赋予的技能，防止误删。

---

## 4. 完整示例 (桃李不言)

```xml
<li Class="QING_Traits.TraitDegreeData_Qing">
    <label>桃李不言</label>
    <hediffApplications>
        <li>
            <hediffDef>LearningBoost</hediffDef>
            <mtbDays>-1</mtbDays> <!-- 立即触发 -->
            <affectWholeMap>true</affectWholeMap> <!-- 全图光环 -->
            <affectSelf>false</affectSelf> <!-- 不给自己 -->
            <affectAllies>true</affectAllies> <!-- 仅盟友 -->
            <developmentalStageStrings>
                <li>Child</li> <!-- 仅限儿童 -->
            </developmentalStageStrings>
            <removeAfterDeath>true</removeAfterDeath> <!-- 死了光环消失 -->
        </li>
    </hediffApplications>
</li>
```
