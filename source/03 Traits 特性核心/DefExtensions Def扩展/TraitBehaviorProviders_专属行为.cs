#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RimWorld;
using Verse;
using QING_Traits.MentalStates;

namespace QING_Traits;

internal sealed partial class TraitBehaviorResolver
{
    // 专属适配器只消费明确对应这一条行为的原文。未知特性及混合规则保留作者说明。
    private void Providers(TraitDef def,ref string? intro,ref string? body)
    {
        switch (def.defName)
        {
            case "QING_DQP":
                Add(B("Theft"),B("Steal",
                    Percent(TraitWorker_DQP.TheftChancePerDay),Percent(TraitWorker_DQP.TheftPercentage)));
                intro = null;
                break;
            case "QING_WXZ":
                Add(B("Cycle",Time(TraitWorker_WuXinZhe.CHECK_INTERVAL)),B("Majority"));
                intro = null;
                break;
            case "QING_JJSX":
                Add(B("Cycle",Time(TraitWorker_JiJinSiXiang.CHECK_INTERVAL)),B("Ideo"));
                intro = null;
                break;
            case "QING_JC":
                Add(B("Grudge"), Lines(
                    B("SocialScale",Num(EnmityUtility.PositiveMemoryFactor),Num(EnmityUtility.NegativeMemoryFactor)),
                    B("GrudgeEffect",Num(EnmityUtility.HostileThreshold),Percent(EnmityUtility.EnemyDamageFactor),
                        Percent(EnmityUtility.EnemyTendQualityFactor))));
                break;
            case "QING_QXFZ":
                var stages = DefDatabase<ThoughtDef>.GetNamedSilentFail("QING_QXFZEffect")?.stages;
                if (stages is { Count: 5 } && stages.All(x => x != null))
                {
                    string MoodAt(int i) => stages[i].baseMoodEffect.ToString("+0.##;-0.##;0",CultureInfo.InvariantCulture);
                    Add(B("Radiate"),Lines(B("RadiateScope"),
                        B("RadiateStages",Percent(GameComponent_QXFZManager.WarmThreshold),
                          Percent(GameComponent_QXFZManager.HappyThreshold),Percent(GameComponent_QXFZManager.LowThreshold),
                          MoodAt(0),MoodAt(1),MoodAt(2),MoodAt(3),MoodAt(4))));
                }
                break;
            case "QING_LEMJ":
                if (DefDatabase<ThoughtDef>.GetNamedSilentFail("QING_LEMJ_Chitchat") is { } chat)
                    Add(B("AgeTalk"),B("LifeGap",Num(TraitWorker_QING_LEMJ.ChatPeak),Time((int)(chat.durationDays*60000))));
                break;
            case "QING_CSYJ":
                Add(B("Combat"),B("CombatCheck",
                    Num(Components.GameComponent_CSYJManager.PanelRadius),Percent(Components.GameComponent_CSYJManager.PanicChance),
                    Num(Components.GameComponent_CSYJManager.CheckTicks),Time(Components.GameComponent_CSYJManager.CheckTicks)));
                intro = null;
                break;
            case "QING_WEZY":
            case "QING_AJ":
                var pair = intro?.Split('\n',2);
                if (pair is {Length:2})
                {
                    bool pet = def.defName == "QING_WEZY";
                    Add(pet ? B("Pet") : B("Favorite"),pair[0]);
                    Add(pet ? B("Loss") : B("Care"),pair[1]);
                    intro = null;
                    supplement = true;
                    if (pet)
                    {
                        Add(B("Leisure"),Lines(
                            B("LeisureLimit"),
                            B("Talk",
                                Percent(JobGiver_BestFriend.LowMood),Percent(JobGiver_BestFriend.LowMoodTalk),Percent(JobGiver_BestFriend.NormalTalk)),
                            B("Groom",
                                Percent(JobGiver_BestFriend.GroomJoy),Percent(JobGiver_BestFriend.GroomChance))));
                    }
                    else Add(B("Visit"),
                        B("VisitRule",
                            Percent(JobGiver_Tsundere.ConcernMood),Percent(JobGiver_Tsundere.HungryLevel)));
                }
                break;
            case "QING_ZHS":
            case "QING_BJ":
                Add(def.defName == "QING_ZHS" ? B("Equipment") :
                    B("Obsession"),body);
                body = null;
                break;
            case "QING_XY":
                Add(B("Romance"),Lines(
                    B("RomanceOdds",
                        Num(Trait_SexAddict.RomanceWeightMultiplier),Num(Trait_SexAddict.BreakupWeightMultiplier),Num(Trait_SexAddict.LovinCooldownDivisor)),
                    intro?.Split('\n',2).ElementAtOrDefault(1) ?? intro));
                intro = null;
                break;
            case "QING_ZDZ":
                Add(B("Landing"),B("Quake",
                    Num(Patches.ZhenDiZheUtility.QuakeRadius),Num(100f * Patches.ZhenDiZheUtility.DamageFraction),Time(Patches.ZhenDiZheUtility.StunTicks)));
                intro = null;
                break;
            case "QING_RXC":
                Add(B("Conversation"),B("Deep",Num(Trait_ReXinChang.FriendOpinionThreshold)));
                intro = null;
                break;
            case "QING_DS":
                Add(B("Taunt"),Lines(intro,B("TauntWeight",
                    Num(InteractionWorker_DS.OpinionBoundary),Num(InteractionWorker_DS.LowWeight),Num(InteractionWorker_DS.HighWeight))));
                intro = null;
                break;
            case "QING_RL": case "QING_XLD": case "QING_BTQL": case "QING_RP":
                Add(def.defName switch
                {
                    "QING_RP" => B("Birth"),
                    "QING_XLD" => B("Romance"),
                    _ => B("Social")
                },intro);
                intro = null;
                break;
        }
    }
}
