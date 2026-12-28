#nullable enable
namespace QING_Traits;

/// <summary>效果定义只存配置。全局同类效果取最高值，个人效果由受益者查询来源。</summary>
public abstract class BondEffect
{
    public virtual bool Valid => true;
    public virtual float GlobalValue => 0f;
}

/// <summary>全局植物生长倍率，多个持有者不会重复相乘。</summary>
public sealed class BondEffect_PlantGrowth : BondEffect
{
    public float factor = 1f;
    public override bool Valid => float.IsFinite(factor) && factor >= 1f;
    public override float GlobalValue => factor;
}

/// <summary>全局制造与建造共用的品质提升一级概率。</summary>
public sealed class BondEffect_Quality : BondEffect
{
    public float chance;
    public override bool Valid => chance is >= 0f and <= 1f;
    public override float GlobalValue => chance;
}

/// <summary>成员个人免疫。由伤害、眩晕和健康状态入口共同查询。</summary>
public sealed class BondEffect_EmpImmunity : BondEffect { }
