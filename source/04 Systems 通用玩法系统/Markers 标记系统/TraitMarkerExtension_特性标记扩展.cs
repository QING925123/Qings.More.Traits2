#nullable enable
using Verse;

namespace QING_Traits;

/// <summary>挂在 TraitDef 上。图标路径相对 Textures，省略扩展名。</summary>
public sealed class TraitMarkerExtension : DefModExtension
{
    public string iconPath = "";
    public int priority = 0;
    public bool defaultEnabled = true;
    public bool pulse = false;
}
