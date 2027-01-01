#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace QING_Traits;

internal sealed partial class AbilityFxGeometry
{
    internal static bool ValidLayer(QingCastCue q) => q != null && q.at >= 0 && q.until <= 100 &&
        q.at < q.until && q.radius is > 0 and <= 32 && q.width is > 0 and <= 4 &&
        q.count is >= 1 and <= 64 && q.speed is >= 0 and <= 16 && q.fadeIn >= 0 && q.fadeOut >= 0 &&
        float.IsFinite(q.angle) && float.IsFinite(q.spin) && float.IsFinite(q.arc) &&
        ((q.fleck != null && q.scale is > 0 and <= 32 && q.visual == QingFxVisual.None) ||
         q.visual is QingFxVisual.Ring or QingFxVisual.Arc or QingFxVisual.Beam or QingFxVisual.Ticks ||
         q.visual is >= QingFxVisual.Flash and <= QingFxVisual.Rupture);

    internal void DeathLayers(List<QingCastCue> layers, Vector2 c, int age, int duration)
    {
        if (age < 0 || age >= duration) return;
        float percent = age * 100f / duration;
        foreach (var q in layers)
        {
            if (!ValidLayer(q) || q.visual == QingFxVisual.None || percent < q.at || percent >= q.until) continue;
            float seconds = (age - duration*q.at*.01f)/60f;
            float p = AbilityFxTimeline.Evaluate(q.curve, (percent-q.at)/(q.until-q.at));
            float alpha = AbilityFxTimeline.Envelope(q, percent, duration);
            if (q.visual < QingFxVisual.Flash)
            {
                Append(q, c, q.visual == QingFxVisual.Beam ? c+Ray(q.angle,q.radius) : c, p, alpha, seconds);
                continue;
            }
            DrawLayer(q, c, p, alpha, seconds, true);
        }
    }

    // 复用死亡图层的无状态算法。可选技能图层在基础提示提交后绘制，按整层预留最大四边形数。
    private void AppendTemplate(QingCastCue q, Vector2 c, float progress, float alpha, float seconds)
    {
        if (!Quality.Advanced || !ValidLayer(q) || !float.IsFinite(seconds) ||
            !float.IsFinite(progress) || !float.IsFinite(alpha) || alpha <= 0f) return;
        int remaining = Quality.TemplateBudget - templateQuads;
        int n = Quality.Particles(q.count, false);
        int maximum = q.visual switch
        {
            QingFxVisual.Flash or QingFxVisual.Shockwave => 52,
            QingFxVisual.Shatter => n * 2,
            QingFxVisual.Cloud => n * 10,
            QingFxVisual.ParticleBurst or QingFxVisual.ParticleInward or QingFxVisual.Spiral => n,
            QingFxVisual.Rune => q.count * 4,
            QingFxVisual.Wing => q.count * 2,
            QingFxVisual.Wriggle => q.count * 15,
            QingFxVisual.SoulRise => 48 + q.count,
            QingFxVisual.Rupture => 52 + q.count,
            _ => q.count
        };
        if (maximum > remaining) { Rejected++; return; }
        if (!Fits(maximum)) return;
        int before = Count;
        DrawLayer(q, c, Math.Clamp(progress, 0f, 1f), Math.Clamp(alpha, 0f, 1f), seconds, false);
        templateQuads += (Count - before) / 4;
    }

    private void DrawLayer(QingCastCue q, Vector2 c, float p, float alpha, float seconds, bool legacy)
    {
        var ink = Fade(Color.Lerp(q.tint, q.endTint ?? q.tint, p), alpha);
        float r = q.radius, w = q.width, a = q.angle + seconds*q.spin;
        // 只稀疏装饰粒子，符文、翅膀等由数量决定轮廓的图层维持原样。
        int n = q.count;
        if (q.visual is QingFxVisual.ParticleBurst or QingFxVisual.ParticleInward or QingFxVisual.Shatter
            or QingFxVisual.Cloud or QingFxVisual.Spiral)
        {
            n = Quality.Particles(n, legacy);
            if (n == 0) return;
            n = Detail(n, (n * 3 + 3) / 4, (n + 1) / 2, (n + 3) / 4);
        }
        if (q.visual == QingFxVisual.Shockwave || q.visual == QingFxVisual.Flash)
        {
            if (!Fits(Segments(52, 360))) return;
            bool flash = q.visual == QingFxVisual.Flash;
            float size = r*(flash ? 1-p : p);
            if (size > .001f) Band(c,size,0,360,flash ? size : Math.Min(size,w),ink,52);
            return;
        }
        switch (q.visual)
        {
            case QingFxVisual.Wriggle: Wriggle(c, p, r, w, a, n, ink); return;
            case QingFxVisual.SoulRise: SoulRise(c, p, r, w, n, ink); return;
            case QingFxVisual.Rupture: Rupture(c, p, r, w, a, n, ink); return;
        }
        int cost = q.visual switch { QingFxVisual.Cloud => 10, QingFxVisual.Rune => 4,
            QingFxVisual.Wing => 2, QingFxVisual.Shatter => 2, _ => 1 };
        if (!Fits(n*cost)) return;
        // 粒子序号决定速度和角度，不消耗游戏随机数。每帧从绝对时间还原位置。
        for (int i=0; i<n; i++)
        {
            float k = (i*37%67)/67f;
            float travel = Math.Min(1,p*q.speed);
            float angle = a + i*137.508f;
            float dist = r*(.38f+.62f*k);
            var pos = c + Ray(angle,dist*travel);
            switch (q.visual)
            {
                case QingFxVisual.Shatter:
                    pos += new Vector2(0,r*.19f*p*(1-2*p));
                    var axis = Ray(angle+410*p*(k-.5f), w*(.7f+k));
                    var cross = new Vector2(-axis.y,axis.x)*.41f;
                    Quad(pos-axis,pos+cross,pos+axis,pos+axis,ink,Fade(ink,.45f));
                    Stroke(pos-axis,pos+axis,w*.12f,ink);
                    break;
                case QingFxVisual.Cloud:
                    float size = w*(.45f+k)*(.2f+travel);
                    Band(pos,size,angle,360,size,Fade(ink,1-p),10);
                    break;
                case QingFxVisual.Rays:
                    var dir = Ray(a+i*360f/n,dist);
                    Stroke(c+dir*p,c+dir,w*(1-p),ink);
                    break;
                case QingFxVisual.Rune:
                    float b = a+i*360f/n;
                    var pivot = c+Ray(b,r);
                    for (int j=0;j<4;j++)
                        Stroke(pivot+Ray(b+90*j,w),pivot+Ray(b+90*j+90,w),w*.16f,ink);
                    break;
                case QingFxVisual.Wing:
                    for (int side=-1; side<=1; side+=2)
                    {
                        var tip = c+new Vector2(side*r*(1-.46f*i/n),r*(.87f-1.2f*i/n))*p;
                        var root = c+new Vector2(side*r*.35f,r*.41f)*p;
                        Quad(c,root,tip,tip,Fade(ink,.3f),ink);
                    }
                    break;
                case QingFxVisual.ParticleInward:
                    pos = c+Ray(angle,dist*(1-travel));
                    Stroke(pos,pos+Ray(angle,w*3),w,ink);
                    break;
                case QingFxVisual.Spiral:
                    var origin = c+Ray(angle+travel*360,r*travel);
                    Stroke(origin,origin+Ray(angle+travel*360+90,w*3),w,ink);
                    break;
                default:
                    Stroke(pos,c+Ray(angle,Math.Max(0,dist*travel-w*(2+4*k))),w,ink);
                    break;
            }
        }
    }

    // 每条虫沿独立曲线爬行，身体各节跟随头部经过的位置。
    private void Wriggle(Vector2 c, float p, float radius, float width, float angle, int count, Color ink)
    {
        for (int i = 0; i < count && Fits(15); i++)
        {
            float phase = i * 2.37f;
            float u = Math.Clamp((p - (i % 3) * .075f) * 1.16f, 0, 1);
            float reach = radius * (.68f + .31f * MathF.Abs(MathF.Cos(phase)));
            var dir = Ray(angle + i * 137.5f, 1);
            var side = new Vector2(-dir.y, dir.x);
            float head = .12f + u * reach + .045f * MathF.Sin(23*u + phase);
            var prev = c;
            for (int j = 0; j <= 15; j++)
            {
                float f = j / 15f;
                float x = MathF.Max(0, head - (1-f)*(.65f+.08f*MathF.Cos(24*u)));
                float bend = .19f*MathF.Sin(3*x+phase) + .067f*MathF.Sin(12*x+phase+6*u);
                var point = c + dir*x + side*(bend*MathF.Min(1, x*3));
                if (j > 0)
                    Stroke(prev, point, width*(.25f+.75f*f), Fade(ink, j%3 == 0 ? .68f : 1));
                prev = point;
            }
        }
    }

    // 以逐行轮廓绘出头、颈肩和收窄的衣摆，从下向上消散。
    private void SoulRise(Vector2 c, float p, float height, float width, int count, Color ink)
    {
        if (!Fits(48+count)) return;
        var root = c + new Vector2(.12f*MathF.Sin(5*p), height*p);
        for (int i=0; i<48; i++)
        {
            float h = i / 48f;
            float opacity = Math.Clamp(1+(h-.05f)*4-8*MathF.Max(0,p-.46f),0,1);
            if (opacity <= 0) continue;
            float dx = width * (h switch
            {
                > .65f => .82f*MathF.Sqrt(MathF.Max(0,1-MathF.Pow((h-.82f)/.18f,2))),
                > .59f => .36f,
                > .47f => 1-.55f*(h-.47f)/.12f,
                _ => .15f+.85f*h/.47f
            });
            var pos = root + new Vector2(.1f*(1-h)*MathF.Sin(9*h+8*p), h*1.34f-.55f);
            var edge = new Vector2(dx,0);
            Stroke(pos-edge,pos+edge,.03f,Fade(ink,opacity*(.29f+.55f*h)));
        }
        for (int i=0; i<count; i++)
        {
            float u = Math.Clamp((p-.35f-i*.24f/count)*2.5f,0,1);
            if (u <= 0 || u >= 1) continue;
            var point = root + new Vector2(MathF.Sin(i*5.7f+u)*(.14f+.37f*u),i%5*.14f-.36f+.88f*u);
            Stroke(point,point+new Vector2(.008f,.062f),.033f,Fade(ink,MathF.Sin(u*MathF.PI)));
        }
    }

    // 先震颤，再沿一条斜缝向两侧撕开。只移动裂纹，不改尸体和鼠群的位置。
    private void Rupture(Vector2 c, float p, float radius, float width, float angle, int count, Color ink)
    {
        if (!Fits(52+count)) return;
        var axis = Ray(angle,1);
        var normal = new Vector2(-axis.y,axis.x);
        float u = Math.Clamp((p-.18f)*2.3f,0,1);
        var origin = c + normal*(.072f*MathF.Sin(p*51)*(1-u));
        for (int side=-1; side<=1; side+=2)
        {
            var last = origin-axis*radius;
            for (int j=1; j<=10; j++)
            {
                float f = j*.1f;
                float gap = MathF.Sin(f*MathF.PI)*(.04f+u*.33f);
                var point = origin+axis*((2*f-1)*radius)+normal*(side*gap+.095f*MathF.Sin(j*4));
                var seam = origin + axis*((2*f-1)*radius);
                Quad(last,point,seam,seam-axis*(radius*.2f),Fade(ink,.44f),Fade(ink,.14f));
                Stroke(last,point,width*(.94f-.6f*u),ink);
                if (j%2==0 && j<10)
                    Stroke(point,point+normal*(side*gap*.76f)-axis*.13f,width*.47f,ink);
                last = point;
            }
        }
        for (int i=0; i<count; i++)
        {
            float t = Math.Clamp((p-.21f-i%3*.06f)*1.8f,0,1);
            var pos = origin+axis*(radius*MathF.Sin(i*7.3f))+
                normal*((i%2==0 ? 1 : -1)*t*(.48f+i%5*.15f)-.36f*t*t);
            Stroke(pos,pos+normal*(.19f*t),width*.88f,Fade(ink,1-t*.6f));
        }
    }
}
