#nullable enable
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace QING_Traits;

/// <summary>
/// 仅在绘制线程借用 MaterialPool 的材质。纹理按对象身份分组，透明度固定为三档，
/// 不把角色、地图或每帧颜色放入键。只清本地引用，不销毁或改写共享材质。
/// </summary>
[StaticConstructorOnStartup]
internal static class AbilityFxMaterials
{
    private static Material? glow;
    private static Dictionary<Texture2D, Material?[]>? ghosts;
    private const int TextureLimit = 32;

    internal static Material Glow
    {
        get
        {
            if (glow == null)
                glow = MaterialPool.MatFrom(Texture2D.whiteTexture, ShaderDatabase.MoteGlow, Color.white);
            return glow;
        }
    }

    internal static Material Ghost(Texture2D texture, int step)
    {
        ghosts ??= new(ReferenceEqualityComparer.Instance);
        if (!ghosts.TryGetValue(texture, out var levels))
        {
            // 高于软上限的纹理仍可绘制，避免轮流淘汰后反复分配数组。
            if (ghosts.Count >= TextureLimit) return ResolveGhost(texture, step);
            ghosts.Add(texture, levels = new Material?[3]);
        }
        int index = step - 1;
        if (levels[index] == null) levels[index] = ResolveGhost(texture, step);
        return levels[index]!;
    }

    private static Material ResolveGhost(Texture2D texture, int step) =>
        MaterialPool.MatFrom(texture, ShaderDatabase.Transparent, new Color(.31f, .84f, 1f, (4 - step) * .15f));

    internal static void Clear()
    {
        glow = null;
        ghosts?.Clear();
    }
}
