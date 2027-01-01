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
// 六边形在球面投影上向边缘收缩。局部坐标也用于计算各晶面的独立消散次序。
vec2 crystalCell(vec2 p)
{
    vec2 size = vec2(1.0,1.732051);
    vec2 a = mod(p + size*0.5,size) - size*0.5;
    vec2 b = mod(p,size) - size*0.5;
    return dot(a,a)<dot(b,b) ? a : b;
}
float shine(float x,float width)
{
    float u = x/width;
    return 1.0/(1.0+u*u);
}
void main()
{
    // 与单盾共享视觉公式。顶点 RG 存局部命中点，B 存进度，A 存随机相位。
    float strength = (1.0-vColor.z)*(1.0-vColor.z);
    vec2 p = 2.0*vUv-1.0;
    float r = length(p);
    float aa = max(fwidth(r),0.001);
    if(r>0.995 || m._Dissolve>=1.0 || m._Energy<=0.0) discard;
    float t = m._QingTime;
    float phase = t*1.65 + vColor.w*6.28;
    float power = clamp(m._Energy,0.0,1.0);
    float z = sqrt(max(0.0,1.0-dot(p,p)/0.81));
    vec2 grid = p*(5.8-1.9*z) + vec2(vColor.w,0.0);
    vec2 q = crystalCell(grid);
    vec2 id = grid-q;
    float seed = fract(52.982*fract(dot(id,vec2(0.06711,0.00584))));
    vec2 a = abs(q);
    float edge = 0.5-max(a.x,dot(a,vec2(0.5,0.8660254)));
    float seam = 1.0-smoothstep(0.0,0.021+aa*3.0,edge);
    float facet = dot(q,vec2(0.55,0.83)) + 0.5;
    float wave = shine(dot(p,vec2(0.42,0.91))-1.35*sin(phase*0.58),0.13);
    // 受击坐标相对盾心，正 Y 朝上。波前向背面扩散并随时间衰减。
    vec2 h = p-(vColor.xy*2.0-1.0);
    float d = length(h);
    float pulse = strength*shine(d-1.75*vColor.z,0.048+aa);
    float flash = strength*shine(d,0.19);
    float star = flash*(shine(h.x,0.011+aa)+shine(h.y,0.011+aa));
    float rim = shine(r-0.886,0.008+aa);
    float halo = shine(r-0.866,0.054);
    vec2 axis = vec2(cos(phase),sin(phase));
    float arc = smoothstep(0.38,0.98,abs(dot(p,axis)));
    float orbit = shine(r-0.944,0.004+aa)*arc;
    float shell = 1.0-smoothstep(0.88,0.89+aa,r);
    float side = smoothstep(0.2,0.89,r);
    float light = (0.10+0.65*side+0.4*wave)*(0.72+0.28*cos(phase+seed*5.0));
    float lines = seam*(light+1.5*pulse+flash);
    float glass = light*(0.25+0.54*seed+0.35*facet);
    // 按晶格点亮及剥落，保留透明盾心，避免盖住角色。
    float order = seed*0.63+0.34*r;
    float ready = smoothstep(order,order+0.1,power*1.1);
    float intact = 1.0-smoothstep(order,order+0.1,m._Dissolve*1.1);
    float fracture = 4.0*intact*(1.0-intact);
    float body = shell*ready*intact;
    float ring = (rim+0.39*halo+orbit)*power*(1.0-m._Dissolve);
    float glint = body*(lines+flash+0.55*pulse+star+fracture*0.8);
    vec3 tint = mix(vec3(0.37,0.14,0.95),vec3(0.02,0.91,1.0),clamp(0.53+0.46*p.y+0.23*facet,0.0,1.0));
    vec3 rgb = mix(tint,vec3(0.89,1.0,1.0),clamp(glint*0.85+rim*0.77+orbit,0.0,1.0));
    rgb = mix(rgb,vec3(1.0,0.79,0.98),fracture*body*0.8);
    float alpha = clamp((body*glass+glint+ring)*m._Intensity,0.0,1.0);
    outColor = vec4(rgb,alpha)*m._Color;
}
