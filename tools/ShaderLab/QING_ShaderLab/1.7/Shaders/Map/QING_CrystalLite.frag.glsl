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
// 中景保留受击与扫光，远景仅保留双色轮廓与受击方位。
void main()
{
    vec2 p = 2.0*vUv-1.0;
    float r = length(p);
    float w = max(0.025, fwidth(r));
    float rim = 1.0-smoothstep(0.0,w*1.65,abs(r-0.84));
    float d = length(p-m._HitPosition.xy);
    float spark = m._HitStrength*(1.0-smoothstep(0.0,0.46,d));
    float glow = 0.0;
    if(m._Intensity>0.5)
    {
        float sweep = 0.5+0.5*cos(4.0*p.y-m._QingTime*3.0+m._Seed);
        glow = (0.10+0.26*sweep)*(1.0-smoothstep(0.0,0.26,abs(r-0.76)));
        spark += m._HitStrength*(1.0-smoothstep(0.0,w*2.0,abs(d-m._Progress*1.75)));
    }
    vec3 c = mix(vec3(0.35,0.35,1.0),vec3(0.15,1.0,1.0),0.5+0.5*p.y);
    float alpha = min(1.0,rim+glow+spark)*(1.0-smoothstep(0.94,1.0,r));
    outColor = vec4(mix(c,vec3(1.0),min(1.0,spark+rim*0.45)),alpha*m._Energy*(1.0-m._Dissolve))*m._Color*vColor;
}
