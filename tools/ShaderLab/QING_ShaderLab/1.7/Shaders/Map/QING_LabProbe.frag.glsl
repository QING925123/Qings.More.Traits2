#version 450
#ifdef INSTANCED
#include "InstanceTransforms.glsl"
#endif
layout(location=0) in vec4 vColor;
layout(location=1) in vec2 vUv;
layout(location=0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color; // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _MainTex_ST; // @default = vec4(0.0, 0.0, 1.0, 1.0)
    vec4 _HitPosition; // @default = vec4(0.0, 0.0, 0.0, 0.0)
    float _Energy; // @default = 0.0
    float _Progress; // @default = 0.0
    float _QingTime; // @default = 0.0
    float _HitStrength; // @default = 0.0
    float _Dissolve; // @default = 0.0
    float _Intensity; // @default = 1.0
    float _Seed; // @default = 0.0
} m;
layout(set = 2, binding = 1) uniform sampler2D _MainTex;
void main()
{
    vec2 uv = vUv;
    // 顶部色条用于分辨源码版本。中段左侧为贴图，右侧为透明度对照。
    vec3 key = vec3(1.0, 0.0, 0.8);
    if (uv.y > 0.86) outColor = vec4(key,1.0);
    else if (uv.y > 0.46)
    {
        // 局部 UV 仍需应用原版纹理的缩放与偏移，否则运行时纹理上下颠倒。
        vec2 localUv = (uv-vec2(0.0,0.46))*vec2(2.0,2.5);
        if (uv.x < 0.5) outColor = texture(_MainTex, localUv*m._MainTex_ST.zw + m._MainTex_ST.xy);
        else outColor = vec4(1.0,1.0,1.0,uv.x < 0.75 ? 1.0 : 0.5);
    }
    else if (uv.y > 0.30) outColor = m._Color * vColor;
    else if (uv.y > 0.15) outColor = vec4(m._Energy,m._Progress,m._QingTime,1.0);
    else if (uv.x < 0.5) outColor = vec4(m._HitPosition.xy,m._HitStrength,1.0);
    else outColor = vec4(m._Dissolve,m._Intensity,m._Seed,1.0);
}
