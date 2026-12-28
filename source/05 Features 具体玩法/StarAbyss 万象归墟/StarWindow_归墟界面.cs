using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace QING_Traits;

internal sealed class StarWindow : Window
{
    private readonly StarArchive record;
    private readonly Pawn caster;
    private static string TextFor(string key) => ("QING_Star_" + key).Translate().ToString();

    internal static IEnumerable<Gizmo> Commands(Pawn pawn)
    {
        var record = StarArchives.CurrentArchive.Open(pawn);
        if (record == null) yield break;
        var consume = new Command_Action
        {
            defaultLabel = TextFor("Consume"), defaultDesc = TextFor("ConsumeTip"),
            icon = ContentFinder<Texture2D>.Get("UI/Abilities/StarDevour"),
            action = () => Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetCorpses = true, onlyTargetCorpses = true,
                validator = target => JobDriver_StarDevour.InRange(pawn, target.Thing)
            }, target =>
            {
                if (!JobDriver_StarDevour.InRange(pawn, target.Thing)) return;
                var corpse = (Corpse)target.Thing;
                var best = StarArchive.Best(corpse.InnerPawn);
                var gain = best == null || record.Original.skills.GetSkill(best.def).TotallyDisabled
                    ? "—" : best.def.LabelCap.ToString() + " +" + StarArchive.Experience(best).ToString("0.#");
                string prompt = "QING_Star_Confirm".Translate(corpse.InnerPawn.LabelShortCap, gain).ToString();
                if (record.Expiring is Pawn oldest)
                    prompt += "\n\n" + "QING_Star_Expire".Translate(oldest.LabelShortCap).ToString();
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(prompt, () =>
                    {
                        if (record.Active == pawn && JobDriver_StarDevour.InRange(pawn, corpse))
                            pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(StarDefs.QING_StarDevour, corpse));
                    }));
            })
        };
        if (record.Transformed) consume.Disable(TextFor("BodyOnly"));
        else if (record.NextMeal > StarArchive.Now) consume.Disable((record.NextMeal - StarArchive.Now).ToStringTicksToPeriod());
        yield return consume;
        yield return new Command_Action
        {
            defaultLabel = TextFor("Archive"), defaultDesc = TextFor("ArchiveTip"),
            icon = ContentFinder<Texture2D>.Get("UI/Abilities/StarArchive"),
            action = () =>
            {
                StarEffects.Open(pawn);
                Find.WindowStack.Add(new StarWindow(record));
            }
        };
        var change = new Command_Action
        {
            defaultLabel = TextFor(record.Transformed ? "Return" : "Switch"),
            defaultDesc = TextFor("SwitchTip"),
            icon = ContentFinder<Texture2D>.Get("UI/Abilities/StarAvatar"),
            action = record.Switch
        };
        if (!record.CanSwitch)
            change.Disable(record.WakeAt > StarArchive.Now ? (record.WakeAt - StarArchive.Now).ToStringTicksToPeriod() : TextFor("Unavailable"));
        yield return change;
    }

    private StarWindow(StarArchive state)
    {
        record = state;
        caster = state.Active;
        forcePause = true;
        doCloseX = true;
        absorbInputAroundWindow = true;
    }

    private static readonly Color Panel = new(0.095f, 0.067f, 0.17f, 0.93f);
    private static readonly Color Edge = new(0.38f, 0.29f, 0.53f);
    private static readonly Color Lilac = new(0.81f, 0.70f, 1f);
    private static readonly Color Gold = new(1f, 0.82f, 0.5f);
    private static readonly Color[] Tints =
    {
        new(1f, 0.47f, 0.58f), new(0.45f, 0.79f, 1f), Gold
    };
    private Vector2 scroll;
    public override Vector2 InitialSize => new(988, 700);

    private static void Label(Rect area, string text, Color color)
    {
        var old = GUI.color;
        GUI.color = color;
        Widgets.Label(area, text.Truncate(area.width));
        GUI.color = old;
        if (Text.CalcSize(text).x > area.width) TooltipHandler.TipRegion(area, text);
    }

    private static bool Button(Rect area, string text, bool enabled = true)
    {
        Widgets.DrawBoxSolidWithOutline(area, enabled ? new Color(0.27f, 0.16f, 0.44f) : Panel, Edge);
        if (enabled) Widgets.DrawHighlightIfMouseover(area);
        var anchor = Text.Anchor;
        Text.Anchor = TextAnchor.MiddleCenter;
        Label(area, text, enabled ? Color.white : Edge);
        Text.Anchor = anchor;
        return enabled && Widgets.ButtonInvisible(area);
    }

    private static void Bar(Rect area, float fraction, Color color)
    {
        Widgets.DrawBoxSolid(area, Edge);
        area.width *= System.Math.Clamp(fraction, 0f, 1f);
        Widgets.DrawBoxSolid(area, color);
    }

    public override void DoWindowContents(Rect rect)
    {
        if (record.Active != caster || caster.Dead)
        {
            Close();
            return;
        }
        Rect canvas = new(0, 0, 930, 636);
        Widgets.BeginScrollView(rect, ref scroll, canvas);
        GUI.DrawTexture(canvas, ContentFinder<Texture2D>.Get("QingEffects/StarAbyss/Sky"));
        Text.Font = GameFont.Medium;
        Label(new Rect(20, 12, 285, 39), TextFor("Archive"), Lilac);
        Text.Font = GameFont.Small;
        Label(new Rect(320, 18, 405, 29), "QING_Star_Count".Translate(record.Consumed, record.Total).ToString(), Gold);
        string state = TextFor(record.Transformed ? "InAvatar" : "InBody");
        if (record.WakeAt > StarArchive.Now)
        {
            state = "◇  " + TextFor("Sleep") + "  " + (record.WakeAt - StarArchive.Now).ToStringTicksToPeriod();
            Bar(new Rect(20, 79, 270, 4), 1f - (record.WakeAt - StarArchive.Now) / (10f * GenDate.TicksPerDay), Lilac);
        }
        Label(new Rect(20, 55, 290, 29), state, Color.white);
        Label(new Rect(320, 54, 138, 28), record.Total == 15 ? TextFor("Mastery") : TextFor("Meter"),
            record.Total == 15 ? Gold : Lilac);
        for (int i = 0; i < 15; i++)
            Label(new Rect(462 + i * 18, 54, 18, 26), i < record.Total ? "◆" : "◇", i < record.Total ? Lilac : Edge);
        DrawPoints();
        if (record.Total == 15)
            TooltipHandler.TipRegion(new Rect(460, 46, 270, 32), TextFor("Complete"));
        DrawCurrent();
        for (int i = 0; i < 3; i++) DrawBranch(i);
        DrawSlot(0, record.Saved);
        for (int i = 0; i < 3; i++)
            DrawSlot(i + 1, i < record.Temporary.Count ? record.Temporary[i] : null);
        Widgets.EndScrollView();
    }

    private void DrawPoints()
    {
        const int cost = StarArchive.UpgradeCost;
        string amount = record.Points < cost ? $"{record.Points} / {cost}" : record.Points.ToString();
        Label(new Rect(741, 17, 173, 28), TextFor("Points") + "  " + amount, Gold);
        Bar(new Rect(742, 56, 166, 10), record.Points / (float)cost, Gold);
        string tip = "QING_Star_PointsTip".Translate(record.Points, cost, record.PointsNeeded,
            record.AvailableUpgrades).ToString();
        if (record.Total == 15) tip += "\n" + TextFor("Complete");
        else if (record.Avatar == null) tip += "\n" + TextFor("SelectAvatar");
        TooltipHandler.TipRegion(new Rect(736, 12, 180, 67), tip);
    }

    private void DeleteButton(Rect area, StarSlot slot, bool enabled = true)
    {
        if (!Button(area, TextFor("Delete"), enabled)) return;
        Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
            "QING_Star_Forget".Translate(slot.Body.LabelShortCap, slot.Total), () => record.Forget(slot), true));
    }

    private void DrawCurrent()
    {
        Widgets.DrawBoxSolidWithOutline(new Rect(14, 92, 322, 285), Panel, Edge);
        Label(new Rect(28, 104, 287, 26), TextFor("Current"), Lilac);
        Pawn avatar = record.Avatar;
        if (avatar != null)
        {
            Portrait(avatar, new Rect(22, 136, 98, 108));
            Label(new Rect(126, 136, 198, 26), avatar.LabelShortCap.ToString(), Color.white);
            Label(new Rect(126, 161, 198, 26), Identity(avatar), Lilac);
            DrawSkills(avatar, 126, 187, 190);
            Label(new Rect(28, 245, 292, 25), Traits(avatar), Gold);
        }
        else Label(new Rect(30, 165, 280, 35), TextFor("Empty"), Edge);
        Health(record.Original, 28, "True");
        Health(avatar, 180, "Avatar");
        if (avatar != null)
        {
            var keep = new Rect(148, 328, 102, 36);
            TooltipHandler.TipRegion(new Rect(148, 328, 174, 36),
                TextFor(record.Transformed ? "ReturnFirst" : "SaveCurrentTip"));
            DeleteButton(new Rect(256, 328, 66, 36), record.CurrentSlot, !record.Transformed);
            if (Button(keep, TextFor("SaveCurrent"), !record.Transformed))
                record.Preserve(record.CurrentSlot);
        }
        if (Button(new Rect(28, 328, 114, 36), TextFor(record.Transformed ? "Return" : "Switch"), record.CanSwitch))
        {
            Close();
            record.Switch();
        }
    }

    private static void Health(Pawn pawn, float x, string key)
    {
        float health = pawn?.health.summaryHealth.SummaryHealthPercent ?? 0f;
        string value = pawn == null || pawn.Dead ? "—" : health.ToStringPercent();
        Label(new Rect(x, 273, 139, 26), TextFor(key) + "  " + value, Color.white);
        Bar(new Rect(x, 303, 136, 5), pawn?.Dead == false ? health : 0f, Lilac);
    }

    private void DrawBranch(int index)
    {
        float y = 92 + index * 98;
        int level = record.Level(index);
        string key = StarArchive.Branches[index];
        Widgets.DrawBoxSolidWithOutline(new Rect(346, y, 570, 89), Panel, Edge);
        Label(new Rect(360, y + 7, 190, 26), TextFor(key), Tints[index]);
        for (int rank = 0; rank < 5; rank++)
            Bar(new Rect(554 + rank * 33, y + 16, 29, 7), rank < level ? 1 : 0, Tints[index]);
        string preview = TextFor(key + (level == 5 ? "Max" : (level + 1).ToString()));
        Rect detail = new(360, y + 35, 395, 50);
        Widgets.Label(detail, preview);
        string learned = string.Join("\n", Enumerable.Range(1, level).Select(i => TextFor(key + i)));
        string tip = level > 0 ? TextFor("Effects") + "\n" + learned + "\n" : "";
        if (level < 5) tip += TextFor("Next") + "\n" + preview;
        TooltipHandler.TipRegion(new Rect(348, y + 30, 410, 58), tip);
        TooltipHandler.TipRegion(new Rect(550, y + 4, 168, 25), tip);
        if (Button(new Rect(765, y + 26, 140, 36), level == 5 ? "5 / 5" : TextFor("Upgrade"),
            level < 5 && record.AvailableUpgrades > 0))
            record.Upgrade(index);
    }

    private void DrawSlot(int index, StarSlot slot)
    {
        float x = 14 + index * 228;
        Widgets.DrawBoxSolidWithOutline(new Rect(x, 390, 218, 232), Panel, index == 0 ? Gold : Edge);
        Label(new Rect(x + 10, 400, 135, 25), index == 0 ? TextFor("Saved") : TextFor("Recent") + " " + index,
            index == 0 ? Gold : Lilac);
        if (slot?.Body is not Pawn pawn)
        {
            Label(new Rect(x + 12, 465, 190, 30), TextFor("Empty"), Edge);
            return;
        }
        DeleteButton(new Rect(x + 146, 397, 64, 28), slot);
        Portrait(pawn, new Rect(x + 7, 430, 65, 72));
        Label(new Rect(x + 75, 431, 135, 24), pawn.LabelShortCap.ToString(), Color.white);
        Label(new Rect(x + 75, 455, 135, 24), Identity(pawn), Lilac);
        Label(new Rect(x + 75, 478, 135, 24), TextFor("Meter") + " " + slot.Total + "/15", Gold);
        DrawSkills(pawn, x + 10, 502, 200);
        Label(new Rect(x + 10, 548, 198, 25), Traits(pawn), Lilac);
        var promote = new Rect(x + 9, 580, index == 0 ? 200 : 96, 32);
        TooltipHandler.TipRegion(promote, TextFor("PromoteTip"));
        if (Button(promote, TextFor("Promote"), !record.Transformed))
            record.Promote(slot);
        if (index == 0) return;
        var keep = new Rect(x + 112, 580, 97, 32);
        TooltipHandler.TipRegion(keep, TextFor("KeepTip"));
        if (Button(keep, TextFor("Keep"))) record.Preserve(slot);
    }

    private static string Identity(Pawn pawn) =>
        $"{pawn.ageTracker.AgeBiologicalYears} · {pawn.genes?.XenotypeLabel ?? pawn.def.label}";

    private static string Traits(Pawn pawn) =>
        string.Join(" · ", pawn.story.traits.allTraits.Select(t => t.LabelCap.ToString()));

    private static void DrawSkills(Pawn pawn, float x, float y, float width)
    {
        int line = 0;
        foreach (var skill in pawn.skills.skills.Where(s => !s.TotallyDisabled).OrderByDescending(StarArchive.Experience).Take(2))
        {
            string interest = skill.passion == Passion.Major ? "★★" : skill.passion == Passion.Minor ? "★" : "";
            Label(new Rect(x, y + line++ * 22, width, 23), $"{skill.def.LabelCap}  {skill.Level}  {interest}", Color.white);
        }
    }

    private static void Portrait(Pawn pawn, Rect area)
    {
        GUI.DrawTexture(area, PortraitsCache.Get(pawn, new Vector2(108, 115), Rot4.South));
        if (Widgets.ButtonInvisible(area)) Find.WindowStack.Add(new StarCharacterCard(pawn));
        TooltipHandler.TipRegion(area, TextFor("Inspect"));
    }

    private sealed class StarCharacterCard : Window
    {
        private readonly Pawn subject;

        internal StarCharacterCard(Pawn subject)
        {
            this.subject = subject;
            forcePause = true;
            doCloseX = true;
            closeOnClickedOutside = true;
        }

        public override Vector2 InitialSize => CharacterCardUtility.PawnCardSize(subject) + new Vector2(48, 54);
        public override void DoWindowContents(Rect rect) => CharacterCardUtility.DrawCharacterCard(rect, subject);
    }
}
