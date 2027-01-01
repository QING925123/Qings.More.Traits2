#nullable enable
using System;
using System.Threading.Tasks;
using UnityEngine;
using Verse;
using Waylith.Rendering;

namespace QING_Traits;

/// <summary>按程序持有预检结果。只有主线程接触 Def、日志与池材质，编译期间继续绘制原贴图。</summary>
internal sealed class ShaderFx(string name)
{
    private Task? check;
    private UnityEngine.Material? material;
    private bool failed;
    internal bool Ready => !failed && material != null;

    internal UnityEngine.Material? Resolve()
    {
        if (failed || material != null) return material;
        try
        {
            if (check == null)
            {
                if (DefDatabase<ShaderDef>.GetNamedSilentFail(name) == null)
                    throw new InvalidOperationException("Missing ShaderDef");
                check = Task.Run(Validate);
                return null;
            }
            if (!check.IsCompleted) return null;
            check.GetAwaiter().GetResult();
            var shader = DefDatabase<ShaderTypeDef>.GetNamedSilentFail(name + "Type")?.Shader;
            if (shader == null || shader.name != name)
                throw new InvalidOperationException("Unresolved ShaderTypeDef");
            material = MaterialPool.MatFrom(BaseContent.WhiteTex, shader, Color.white);
            if (material == null || material.shader != shader)
                throw new InvalidOperationException("Unexpected material");
            return material;
        }
        catch (Exception ex) { Disable(ex); return null; }
    }

    // Shader.name 正常也可能回退洋红。按当前引擎的编译入口先检查地图片元程序。
    private void Validate()
    {
        string file = name + ".frag.glsl";
        var errors = ShaderSourceLoader.StageInterfaceErrors("Transparent.vert.glsl", file);
        if (errors.Length != 0) throw new InvalidOperationException(string.Join(", ", errors));
        var source = ShaderSourceLoader.ReadShaderSource(file);
        if (RuntimeShaderCompiler.Compile(source, "Mesh." + name + ".frag", "main",
            RuntimeShaderLanguage.Glsl, RuntimeShaderStage.Fragment).Length == 0)
            throw new InvalidOperationException("Empty shader module");
    }

    internal void Disable(Exception ex)
    {
        if (failed) return;
        failed = true;
        material = null;
        Log.Warning($"[QING] {name} disabled. Using original graphics. {ex.Message}");
    }

    internal static int Detail(int quality, float pixels)
    {
        if (quality <= 0 || !float.IsFinite(pixels) || pixels <= 0) return -1;
        float full = quality switch { 3 => 36, 2 => 46, _ => 64 };
        return pixels >= full ? 2 : pixels >= full * 0.5f ? 1 : 0;
    }
}
