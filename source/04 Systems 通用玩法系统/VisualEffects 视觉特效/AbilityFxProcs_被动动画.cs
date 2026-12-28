#nullable enable
using System;
using UnityEngine;

namespace QING_Traits;

internal enum PassiveVisual { None, Hunter, Kin, Ancestor, Shell, Molt, Rune }

internal sealed partial class AbilityFxGeometry
{
    internal static int Lifetime(PassiveVisual kind) => kind switch
    {
        PassiveVisual.Hunter => 21,
        PassiveVisual.Kin => 30,
        PassiveVisual.Ancestor => 42,
        _ => 32
    };

    internal void Passive(PassiveVisual kind, Vector2 center, Vector2 origin, int age, int remaining, int total)
    {
        float t = (float)age / Lifetime(kind);
        if (t < 0 || t >= 1 || !Fits(160)) return;
        if (kind is PassiveVisual.Hunter or PassiveVisual.Kin or PassiveVisual.Ancestor)
            Drain(kind, center, origin, t);
        else Carapace(kind, center, origin, t, remaining, total);
    }

    private void Drain(PassiveVisual kind, Vector2 c, Vector2 s, float t)
    {
        int count = kind == PassiveVisual.Hunter ? 1 : kind == PassiveVisual.Kin ? 2 : 3;
        float flare = MathF.Sin(MathF.PI * t);
        Color red = new(1f, .035f, .135f, .82f), rose = new(1f, .42f, .46f, .95f);
        var v = c - s;
        var normal = new Vector2(-v.y, v.x) * (1f / MathF.Max(.1f, v.magnitude));
        for (int k = 0; k < count; k++)
        {
            Vector2 prev = s;
            for (int j = 0; j <= 14; j++)
            {
                float u = Math.Clamp(t * 1.65f - (14 - j) * .036f - k * .055f, 0, 1);
                float bend = count == 1 ? .38f : .59f * MathF.Cos(5 * u + 6.283f * k / count);
                var point = s + v * u + normal * (MathF.Sin(MathF.PI * u) * bend);
                if (j > 0)
                {
                    float f = j / 14f;
                    Stroke(prev, point, .018f + .066f * f, Fade(red, f));
                    if (j > 10) Stroke(prev, point, .034f, rose);
                }
                prev = point;
            }
        }
        float glow = Math.Clamp((t - .28f) * 4, 0, 1) * flare;
        for (int j = 0; j < count * 3; j++)
        {
            float a = j * 120f / count + t * 135;
            Stroke(c + Ray(a, 1.1f - .65f*t), c + Ray(a+5, .96f - .65f*t), .048f, Fade(rose, glow));
        }
        if (count == 2)
            for (int j = 0; j < 2; j++)
                Band(c, .84f - t*.25f, t*240+j*180, 128, .045f, Fade(red, glow), 14);
        if (count != 3) return;
        // 血翼从肩部张开，羽尖逐层内收。
        for (int side = -1; side <= 1; side += 2)
        {
            var root = c + new Vector2(side*.25f, .06f);
            var elbow = c + new Vector2(side*1.03f*flare, .85f*flare);
            Stroke(root, elbow, .073f, Fade(rose, glow));
            for (int i = 0; i < 6; i++)
            {
                var tip = c + new Vector2(side*(1.78f-.144f*i), 1.18f-.31f*i) * flare;
                var basePoint = root + (elbow-root) * (1-i*.14f);
                Quad(basePoint, basePoint + new Vector2(0,-.25f), tip, tip, Fade(red, glow*.83f), Fade(red, glow*.4f));
                Stroke(basePoint, tip, .036f, Fade(rose, glow));
            }
        }
    }

    private void Carapace(PassiveVisual kind, Vector2 c, Vector2 s, float t, int left, int total)
    {
        bool rune = kind == PassiveVisual.Rune, molt = kind == PassiveVisual.Molt;
        Color tint = rune ? new(.24f,.75f,1f) : molt ? new(.42f,1f,.63f) : new(1f,.54f,.09f);
        float alpha = Math.Clamp((1-t)*2,0,1);
        Color edge = Fade(tint, alpha);
        var v = s-c;
        float angle = MathF.Atan2(v.y,v.x)/Rad;
        if (!rune && left == 0)
        {
            BreakCarapace(c, angle, molt, t, tint);
            return;
        }
        float split = MathF.Max(0,t-.24f);
        float radius = .83f + .11f*MathF.Sin(t*6);
        Band(c,radius+.13f,angle-44,88,.085f,Fade(edge,1-2*t),12);
        if (rune)
        {
            Band(c,radius,0,360,.026f,edge,36);
            int slots = Math.Clamp(total,1,12);
            for (int i=0; i<slots; i++)
            {
                float a = 90 + i*360f/slots;
                float energy = i<left ? 1 : i==left ? MathF.Max(.12f,1-3*t) : .12f;
                var p = c+Ray(a,radius+.15f);
                var u = Ray(a,.16f);
                var w = Ray(a+90,.098f);
                var ink = Fade(edge,energy);
                Stroke(p-u,p+w,.044f,ink);
                Stroke(p+w,p+u,.044f,ink);
                Stroke(p+u,p-w,.044f,ink);
                Stroke(p-w,p-u,.044f,ink);
                Stroke(p-u,p+u,.028f,ink);
            }
        }
        else if (molt)
        {
            // 仍有充能时仅轻微张开。
            float open = split * .72f;
            for (int side = -1; side <= 1; side += 2)
            {
                var hinge = c + new Vector2(side*(.04f+open*.53f), -open*open*.29f);
                for (int j=0; j<12; j++)
                {
                    float a = 90-side*(j*15+open*26);
                    var u = hinge + Ray(a,radius);
                    var w = hinge + Ray(a-side*15,radius);
                    Quad(hinge,u,w,hinge,Fade(edge,.17f),Fade(edge,.26f));
                    Stroke(u,w,.048f,edge);
                    if (j%3==0) Stroke(hinge,u,.022f,Fade(edge,.8f));
                }
                Stroke(hinge+Ray(90-side*open*26,radius),hinge+Ray(-90-side*open*26,radius),.033f,edge);
            }
        }
        else
        {
            for (int i=0; i<8; i++)
            {
                float a = angle+i*45;
                float drift = split*split*.09f;
                var p = c + Ray(a,drift*(1+i%3*.22f));
                var tip = p + Ray(a,radius+.055f);
                var l = p+Ray(a-20,radius-.04f);
                var r = p+Ray(a+20,radius-.04f);
                var inner = p+Ray(a,radius-.31f);
                var ink = Fade(edge,i is 0 or 1 or 7 ? 1 : .22f);
                Quad(l,tip,r,inner,Fade(ink,.32f),Fade(ink,.1f));
                Stroke(l,tip,.044f,ink);
                Stroke(tip,r,.044f,ink);
                Stroke(r,inner,.024f,ink);
                Stroke(inner,l,.024f,ink);
            }
        }
        for (int i=0;i<12;i++)
        {
            float a = angle+(left==0 ? i*137 : i*13-72);
            var p = c+Ray(a,.89f+t*(.69f+i%4*.33f));
            Stroke(p,p+Ray(a+14,.16f*(1-t)),.044f,edge);
        }
    }

    // 最后一层耗尽。甲壳沿受力方向开裂，虫蜕从头到尾依次松脱。
    private void BreakCarapace(Vector2 c, float angle, bool molt, float t, Color tint)
    {
        float fade = Math.Clamp((1-t)*3, 0, 1);
        var rim = Fade(tint, fade);
        var hot = Fade(molt ? new Color(.81f,1f,.87f) : new Color(1f,.88f,.54f), fade);
        var hit = c + Ray(angle,.76f);
        float flash = MathF.Max(0,1-t*3);
        Band(c,.79f+t*.48f,angle-68,136,.07f*flash,Fade(hot,flash),16);
        for (int i=0; i<9; i++)
        {
            float a = angle+i*40;
            Stroke(hit,hit+Ray(a,(.17f+i%3*.12f)*flash),.036f,Fade(hot,flash));
        }

        if (molt)
        {
            // 成对的弧形甲节向两侧翻起，再下坠。中间留出角色轮廓。
            for (int side=-1; side<=1; side+=2)
            for (int i=0; i<5; i++)
            {
                float u = MathF.Max(0,t-.12f-i*.059f);
                float lift = MathF.Sin(u*3.7f);
                float a = 90-side*(18+36*i+u*(55+i*11));
                var pivot = c+new Vector2(side*(.08f+u*(1.2f+i*.14f)), .42f*lift-1.3f*u*u);
                var tip = pivot+Ray(a+side*19,.84f);
                var mid = pivot+Ray(a,.92f);
                var tail = pivot+Ray(a-side*17,.8f);
                var root = pivot+Ray(a-side*7,.54f);
                Quad(tip,mid,tail,root,Fade(rim,.24f),Fade(rim,.08f));
                Stroke(tip,mid,.036f,rim);
                Stroke(mid,tail,.036f,rim);
                Stroke(tail,root,.019f,rim);
                Stroke(root,tip,.021f,hot);
                Stroke(root,mid,.014f,rim);
            }
        }
        else
        {
            // 不等宽的三角裂片共用锯齿状断面。越靠近击中点，越早弹出。
            for (int i=0; i<20; i++)
            {
                float a = angle+18*i;
                float force = .5f+.5f*MathF.Cos(i*18*Rad);
                float u = MathF.Max(0,t-.31f+.18f*force);
                float speed = .7f+force*.94f+i*7%5*.18f;
                var offset = Ray(a+i%3*13-13, speed*u) + new Vector2(0,.4f*u-1.13f*u*u);
                float turn = (i%2==0 ? 1 : -1)*u*(80+i%7*26);
                var pivot = c+Ray(a,.77f)+offset;
                var x = Ray(a+turn,.17f);
                var y = Ray(a+turn+90,.121f);
                var l = pivot+x-y;
                var r = pivot+x+y;
                var point = pivot-x*(.55f+i%4*.21f)+y*(i%2==0 ? .62f : -.62f);
                Quad(l,r,point,point,Fade(rim,.43f),Fade(rim,.14f));
                Stroke(l,r,.029f,hot);
                Stroke(r,point,.019f,rim);
                Stroke(point,l,.013f,rim);
            }
        }
        for (int i=0; i<20; i++)
        {
            float a = angle+i*137.5f;
            float u = MathF.Max(0,t-.12f-i%5*.035f);
            var p = c+Ray(a,.72f+u*(1+i%6*.25f))+new Vector2(0,(molt ? .84f : -.83f)*u*u);
            Stroke(p,p+Ray(a,.025f+.093f*(1-t)),i%2==0 ? .025f : .043f,hot);
        }
    }
}
