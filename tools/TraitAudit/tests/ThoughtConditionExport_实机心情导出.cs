using System;
using System.Linq;
using System.Reflection;
using System.IO;
using RimWorld;
using Verse;
using UnityEngine;
using HarmonyLib;
using QING_Traits;

/// <summary>
/// 仅供隔离游戏探针在 Def 完成加载后调用一次。与探针同编译，禁止装入正式模组。
/// 指定独立输出目录，生成 Check-ThoughtConditions.py 所需的三份原始数据。
/// </summary>
internal static class ThoughtConditionExport
{
    internal static void Run(string folder)
    {
        Directory.CreateDirectory(folder);
        var preview=AccessTools.Method(typeof(TraitMechanismExtension),"Preview");
        var get=AccessTools.Method(typeof(TraitMechanismExtension),"For");
        var ix=typeof(TraitMechanismExtension).Assembly.GetType("QING_Traits.TraitThoughtIndex");
        var rr=new System.Collections.Generic.List<string>();
        foreach(var tr in DefDatabase<TraitDef>.AllDefs)
        foreach(var rule in (System.Collections.IEnumerable)AccessTools.Method(ix,"For").Invoke(null,new object[]{tr})){
          var role=AccessTools.Property(rule.GetType(),"Role").GetValue(rule).ToString();
          if(role!="Related" && role!="Reaction") continue;
          var t=(ThoughtDef)AccessTools.Property(rule.GetType(),"Thought").GetValue(rule);
          rr.Add(string.Join("\t",tr.defName,t.defName,t.workerClass?.FullName,t.thoughtClass?.Name,t.durationDays,t.stackLimit,string.Join(",",t.stages.Select(x=>x==null?"_":x.baseMoodEffect+"/"+x.baseOpinionOffset)),t.hediff?.label,t.mentalState?.label,t.producesMemoryThought?.defName));
        }
        File.WriteAllLines(Path.Combine(folder,"raw.tsv"),rr);
        var audit=new System.Collections.Generic.List<string>();
        var report=new System.Collections.Generic.List<string>();
        foreach(var def in DefDatabase<TraitDef>.AllDefs)
        foreach(var data in def.degreeDatas){
          var sheet=get.Invoke(null,new object[]{def,data}) ?? throw new Exception("Missing sheet "+def);
          var text=(string)AccessTools.Property(sheet.GetType(),"Search").GetValue(sheet);
          object Prop(object o,string n)=>AccessTools.Property(o.GetType(),n).GetValue(o);
          foreach(var group in (System.Collections.IEnumerable)Prop(Prop(sheet,"Thoughts"),"Groups")){
           if(Prop(group,"Cards") is not System.Collections.IEnumerable cards)continue;
           foreach(var card in cards)
            audit.Add(string.Join("\t",def.defName,data.degree,Prop(group,"Key"),Prop(card,"Origin"),Prop(card,"Effects"),Prop(card,"Heading"),Prop(card,"Hint"),Prop(card,"Detail")).Replace("\n"," / "));
          }
          var empty=(bool)AccessTools.Property(sheet.GetType(),"IsEmpty").GetValue(sheet);
          if(empty && (text.Length!=0 || ((string)preview.Invoke(null,new object[]{def,data})).Length!=0))throw new Exception("fallback leaked");
          var behaviors=(System.Collections.IList)AccessTools.Property(sheet.GetType(),"Behaviors").GetValue(sheet);
          report.Add(string.Join("\t",def.modContentPack?.PackageIdPlayerFacing,def.defName,data.degree,data.label,empty,behaviors.Count,text.Replace("\n"," / ").Replace("\r","")));
        }
        File.WriteAllLines(Path.Combine(folder,"conditions.tsv"),audit);
        File.WriteAllLines(Path.Combine(folder,"global.tsv"),report);
    }
}
