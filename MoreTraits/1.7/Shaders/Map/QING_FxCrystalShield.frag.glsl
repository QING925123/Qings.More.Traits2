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
    vec4 _State; // @default = vec4(0.0, 0.0, 0.0, 0.0)
    float _Energy; // @default = 0.0
    float _Batched; // @default = 0.0
    float _Tick; // @default = 0.0
    float _HitStrength; // @default = 0.0
    float _Dissolve; // @default = 0.0
    float _Detail; // @default = 1.0
    float _Seconds; // @default = 0.0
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
    vec2 p = 2.0*vUv-1.0;
    float r = length(p);
    float aa = max(fwidth(r),0.001);
    // 合批与单盾共用一份程序。数据为命中坐标、命中刻和能量。
    vec4 state = m._Batched > 0.5 ? vColor : m._State;
    if(r>0.995 || state.w<=0.0) discard;
    float elapsed = mod(m._Tick-state.z+65536.0,65536.0);
    float age = state.z<0.0 ? 1.0 : clamp(elapsed/60.0,0.0,1.0);
    float strength = (1.0-age)*(1.0-age);
    float t = m._Seconds;
    float power = clamp(state.w,0.0,1.0);
    float d = length(p-state.xy);
    // 远景只画轮廓，中景加入扫光，保留命中方向。
    if(m._Detail<1.5)
    {
        float w=max(0.025,aa);
        float rim=1.0-smoothstep(0.0,w*1.65,abs(r-0.84));
        float flash=strength*(1.0-smoothstep(0.0,0.46,d));
        float glow=0.0;
        if(m._Detail>0.5)
        {
            glow=(0.15+0.12*cos(4.0*p.y-t*3.0))*(1.0-smoothstep(0.0,0.26,abs(r-0.76)));
            flash+=strength*(1.0-smoothstep(0.0,w*2.0,abs(d-age*1.75)));
        }
        vec3 tint=mix(vec3(0.35,0.35,1.0),vec3(0.15,1.0,1.0),0.5+0.5*p.y);
        float alpha=min(1.0,rim+glow+flash)*(1.0-smoothstep(0.94,1.0,r));
        outColor=vec4(mix(tint,vec3(1.0),min(1.0,flash+rim*0.45)),alpha*(0.55+0.45*power));
        return;
    }
    float phase = t*1.65;
    float z = sqrt(max(0.0,1.0-dot(p,p)/0.81));
    vec2 grid = p*(5.8-1.9*z);
    vec2 q = crystalCell(grid);
    vec2 id = grid-q;
    float seed = fract(52.982*fract(dot(id,vec2(0.06711,0.00584))));
    vec2 a = abs(q);
    float edge = 0.5-max(a.x,dot(a,vec2(0.5,0.8660254)));
    float seam = 1.0-smoothstep(0.0,0.021+aa*3.0,edge);
    float facet = dot(q,vec2(0.55,0.83)) + 0.5;
    float wave = shine(dot(p,vec2(0.42,0.91))-1.35*sin(phase*0.58),0.13);
    // 受击坐标相对盾心，正 Y 朝上。波前向背面扩散并随时间衰减。
    vec2 h = p-state.xy;

    float pulse = strength*shine(d-1.75*age,0.048+aa);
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
    // 残能较低时仍须看得见护盾。破盾动画沿用原有表现。
    float order = seed*0.63+0.34*r;
    float body = shell*(0.24+0.76*smoothstep(order,order+0.1,power*1.1));
    float ring = (rim+0.39*halo+orbit)*(0.55+0.45*power);
    float glint = body*lines+shell*(flash+0.55*pulse+star);
    vec3 tint = mix(vec3(0.37,0.14,0.95),vec3(0.02,0.91,1.0),clamp(0.53+0.46*p.y+0.23*facet,0.0,1.0));
    vec3 rgb = mix(tint,vec3(0.89,1.0,1.0),clamp(glint*0.85+rim*0.77+orbit,0.0,1.0));
    outColor = vec4(rgb,clamp(body*glass+glint+ring,0.0,1.0));
}
