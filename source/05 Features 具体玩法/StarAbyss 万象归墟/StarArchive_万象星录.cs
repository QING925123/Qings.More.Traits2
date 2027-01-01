using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace QING_Traits;

[DefOf]
public static class StarDefs
{
    public static TraitDef QING_WXGX;
    public static JobDef QING_StarDevour;
    public static HediffDef QING_StarAvatar, QING_StarWar, QING_StarLife, QING_StarCraft, QING_StarFury;
    public static FleckDef QING_StarHorizon, QING_Fleck_PortalRing, QING_Fleck_StarDust, QING_Fleck_QuakeDistortion;
    public static FleckDef QING_StarDisk, QING_StarGlyph, QING_StarShard, QING_StarCore;
    public static ThoughtDef QING_StarFall, QING_StarAwake;

    static StarDefs() => DefOfHelper.EnsureInitializedInCtor(typeof(StarDefs));
}

internal sealed class StarArchives : GameComponent
{
    private List<StarArchive> records = new();
    public StarArchives(Game game) { }
    internal static StarArchives CurrentArchive => Current.Game?.GetComponent<StarArchives>();

    public override void ExposeData()
    {
        Scribe_Collections.Look(ref records, "qingStarArchives", LookMode.Deep);
        records ??= new();
        if (Scribe.mode == LoadSaveMode.PostLoadInit)
            records.RemoveAll(record => record == null || (!record.Transformed && record.Active == null));
    }

    internal StarArchive FindRecord(Pawn pawn) => pawn == null ? null : records.Find(record => record.Active == pawn);

    internal StarArchive Open(Pawn pawn)
    {
        var record = FindRecord(pawn);
        if (record != null) return record;
        // 真身生成过程中可能同步查询指令，不能为同一个人另开星录。
        if (pawn?.story?.traits?.HasTrait(StarDefs.QING_WXGX) != true ||
            records.Exists(r => r.Transformed && r.Original == pawn)) return null;
        record = new StarArchive { Active = pawn };
        records.Add(record);
        return record;
    }

    public override void GameComponentTick()
    {
        if (Find.TickManager.TicksGame % 60 != 0) return;
        foreach (var record in records)
            record.CheckRecovery();
    }
}

// The vault owns the physical bodies. Slots only reference them, so moving a
// trained avatar never copies its pawn, gear or health state.
internal sealed class StarSlot : IExposable
{
    internal Thing Item;
    internal Pawn Body => Item is Corpse corpse ? corpse.InnerPawn : Item as Pawn;
    internal int War, Life, Craft;
    internal int Total => War + Life + Craft;
    private bool reconstructed;

    public void ExposeData()
    {
        Scribe_References.Look(ref Item, "body");
        Scribe_Values.Look(ref War, "war");
        Scribe_Values.Look(ref Life, "life");
        Scribe_Values.Look(ref Craft, "craft");
        Scribe_Values.Look(ref reconstructed, "reconstructed");
    }

    // Older archives lack this flag. Repair each avatar once, including one
    // already worn at load time. Its slot holds the true body while worn.
    internal void ReconstructOnce(Pawn avatar)
    {
        if (reconstructed || avatar == null || avatar.Dead) return;
        var health = avatar.health;
        var set = health.hediffSet;
        foreach (var missing in set.GetMissingPartsCommonAncestors().ToList())
        {
            if (!set.PartOrAnyAncestorHasDirectlyAddedParts(missing.Part))
                health.RestorePart(missing.Part, checkStateChange: false);
        }
        foreach (var wound in set.hediffs.Where(IsTrauma).ToList())
        {
            if (set.hediffs.Contains(wound)) health.RemoveHediff(wound);
        }
        health.Notify_HediffChanged(null);
        reconstructed = true;
    }

    private static bool IsTrauma(Hediff h) => h is Hediff_Injury ||
        h.def == HediffDefOf.BloodLoss || h.def == HediffDefOf.WoundInfection;
}

internal sealed class StarArchive : IExposable, IThingHolder
{
    internal Pawn Active;
    private int activeId = -1;
    private bool identityConflict;
    private bool recoveryReported;
    private int nextRecoveryAttempt;
    internal bool Transformed;
    internal int Points, NextMeal, WakeAt;
    private ThingOwner<Thing> vault;
    private int meals;
    private StarSlot current = new();
    private StarSlot saved = new();
    private List<StarSlot> temporary = new();
    private const int Capacity = 3;
    internal const int UpgradeCost = 10;
    internal int PointsNeeded => System.Math.Max(0, UpgradeCost - Points);
    internal int AvailableUpgrades => Avatar == null ? 0 : System.Math.Min(15 - Total, Points / UpgradeCost);
    internal StarSlot CurrentSlot => current;
    internal StarSlot Saved => saved;
    internal IReadOnlyList<StarSlot> Temporary => temporary;
    internal Pawn Expiring => Avatar != null && temporary.Count == Capacity ? temporary[^1].Body : null;
    // While transformed the original occupies the current body's place in the vault.
    internal Pawn Original => Transformed ? current.Body : Active;
    internal Pawn Avatar => Transformed ? Active : current.Body;
    internal bool CanDevour(Pawn pawn) => pawn == Active && !Transformed && Now >= NextMeal &&
        pawn.Spawned && !pawn.Dead && pawn.story?.traits?.HasTrait(StarDefs.QING_WXGX) == true;

    // Only used when loading the original one-slot format.
    private Thing legacyRecent;
    private int format;
    internal int Consumed => meals;
    internal static int Now => Find.TickManager.TicksGame;
    internal static readonly string[] Branches = { "War", "Life", "Craft" };
    internal static HediffDef Branch(int index) => index switch
    {
        0 => StarDefs.QING_StarWar,
        1 => StarDefs.QING_StarLife,
        _ => StarDefs.QING_StarCraft
    };

    public StarArchive() => vault = new ThingOwner<Thing>(this);
    public IThingHolder ParentHolder => null;
    public ThingOwner GetDirectlyHeldThings() => vault;
    public void GetChildHolders(List<IThingHolder> children) =>
        ThingOwnerUtility.AppendThingHoldersFromThings(children, vault);

    public void ExposeData()
    {
        Scribe_References.Look(ref Active, "active");
        if (Scribe.mode == LoadSaveMode.Saving)
            activeId = Transformed ? Active?.thingIDNumber ?? activeId : -1;
        Scribe_Values.Look(ref activeId, "activeId", -1);
        Scribe_Deep.Look(ref vault, "vault", this);
        Scribe_Values.Look(ref Transformed, "transformed");
        Scribe_Values.Look(ref Points, "points");
        Scribe_Values.Look(ref meals, "meals");
        Scribe_Values.Look(ref NextMeal, "nextMeal");
        Scribe_Values.Look(ref WakeAt, "wakeAt");
        if (Scribe.mode == LoadSaveMode.Saving) format = 1;
        Scribe_Values.Look(ref format, "slotFormat");
        if (Scribe.mode == LoadSaveMode.ResolvingCrossRefs && Transformed && Active == null)
            ResolveMissingAvatar();
        if (format == 0)
        {
            Scribe_References.Look(ref legacyRecent, "recent");
            Scribe_Values.Look(ref current.War, "war");
            Scribe_Values.Look(ref current.Life, "life");
            Scribe_Values.Look(ref current.Craft, "craft");
            if (Scribe.mode == LoadSaveMode.PostLoadInit) MigrateLegacySlots(vault);
            return;
        }
        Scribe_Deep.Look(ref current, "current");
        Scribe_Deep.Look(ref saved, "saved");
        Scribe_Collections.Look(ref temporary, "temporary", LookMode.Deep);
    }

    private void MigrateLegacySlots(IEnumerable<Thing> bodies)
    {
        current.Item = bodies.FirstOrDefault(item => item != legacyRecent);
        if (legacyRecent != null) temporary.Add(new StarSlot { Item = legacyRecent });
        legacyRecent = null;
        format = 1;
    }

    internal int Level(int index) => index switch { 0 => current.War, 1 => current.Life, _ => current.Craft };
    internal int Total => current.Total;

    internal void Upgrade(int index)
    {
        if (AvailableUpgrades == 0 || Level(index) >= 5) return;
        switch (index)
        {
            case 0: current.War++; break;
            case 1: current.Life++; break;
            case 2: current.Craft++; break;
            default: return;
        }
        Points -= UpgradeCost;
        if (!Avatar.Dead) ApplyRanks(Avatar);
        StarEffects.Upgrade(Active, index);
    }

    private void ApplyRanks(Pawn avatar)
    {
        for (int i = 0; i < Branches.Length; i++)
        {
            if (Level(i) == 0) continue;
            var effect = avatar.health.GetOrAddHediff(Branch(i));
            effect.Severity = Level(i);
        }
        Patches.BodyPartHealthFactorCache.Invalidate(avatar);
    }

    internal static bool Eligible(Thing thing) =>
        thing is Corpse corpse && corpse.Spawned && corpse is not UnnaturalCorpse &&
        corpse.InnerPawn is { Dead: true, Discarded: false, skills: not null } pawn &&
        pawn.RaceProps.Humanlike && pawn.story?.traits?.HasTrait(StarDefs.QING_WXGX) == false &&
        !pawn.health.hediffSet.HasHediff(StarDefs.QING_StarAvatar);

    [System.ThreadStatic] internal static SkillRecord Injecting;
    internal static float Experience(SkillRecord skill) => (skill.XpTotalEarned + skill.xpSinceLastLevel) * 0.05f;
    internal static SkillRecord Best(Pawn pawn) =>
        pawn.skills.skills.Where(skill => !skill.TotallyDisabled).MaxBy(Experience);

    internal void Consume(Pawn caster, Corpse corpse)
    {
        if (!CanDevour(caster) || !JobDriver_StarDevour.InRange(caster, corpse)) return;
        var victim = corpse.InnerPawn;
        var best = Best(victim);
        var target = best == null ? null : Original.skills.GetSkill(best.def);
        var location = corpse.Position;
        var map = corpse.Map;
        victim.apparel?.DropAll(location);
        victim.inventory?.DropAllNearPawn(location);
        victim.equipment?.DropAllEquipment(location);
        corpse.DeSpawn();
        if (!vault.TryAdd(corpse))
        {
            GenSpawn.Spawn(corpse, location, map);
            return;
        }
        NextMeal = Now + GenDate.TicksPerDay;
        meals++;
        if (Total < 15) Points++;
        RecordMeal(new StarSlot { Item = corpse })?.Destroy();
        if (target != null && !target.TotallyDisabled)
        {
            float before = target.XpTotalEarned + target.xpSinceLastLevel;
            Injecting = target;
            try
            {
                target.Learn(Experience(best), direct: true, ignoreLearnRate: true);
            }
            finally
            {
                Injecting = null;
            }
            float gained = target.XpTotalEarned + target.xpSinceLastLevel - before;
            Messages.Message("QING_Star_Gained".Translate(best.def.LabelCap, gained.ToString("0.#")), Active, MessageTypeDefOf.PositiveEvent);
        }
        StarEffects.Absorb(Active, location);
    }

    // Newest first. Return the evicted body only after its slot is detached.
    private Thing RecordMeal(StarSlot incoming)
    {
        if (current.Item == null)
        {
            current = incoming;
            return null;
        }
        temporary.Insert(0, incoming);
        if (temporary.Count <= Capacity) return null;
        var oldest = temporary[^1];
        temporary.RemoveAt(Capacity);
        return oldest.Item;
    }

    internal void Promote(StarSlot slot)
    {
        if (Transformed || Active.Dead || slot?.Body == null) return;
        if (slot == saved) (current, saved) = (saved, current);
        else if (Exchange(slot, current)) current = slot;
    }

    internal void Preserve(StarSlot slot)
    {
        if (slot?.Body == null || Active.Dead) return;
        if (slot == current)
        {
            if (!Transformed) (current, saved) = (saved, current);
        }
        else if (Exchange(slot, saved)) saved = slot;
    }

    private bool Exchange(StarSlot slot, StarSlot replacement)
    {
        int index = temporary.IndexOf(slot);
        if (index < 0) return false;
        if (replacement.Item == null) temporary.RemoveAt(index);
        else temporary[index] = replacement;
        return true;
    }

    internal void Forget(StarSlot slot)
    {
        if (slot?.Item == null) return;
        if (slot == current)
        {
            if (Transformed) return;
            current = new StarSlot();
        }
        else if (slot == saved) saved = new StarSlot();
        else if (!temporary.Remove(slot)) return;
        slot.Item.Destroy();
    }

    internal bool CanSwitch => Active.Spawned && !Active.Dead && !Active.Downed &&
        !Active.InMentalState && Avatar != null && (Transformed || Now >= WakeAt);

    internal void Switch()
    {
        if (!CanSwitch) return;
        var next = current.Body;
        var outgoing = Active;
        var map = outgoing.Map;
        var cell = outgoing.Position;
        bool drafted = outgoing.Drafted;
        if (next.Dead)
        {
            if (!ResurrectionUtility.TryResurrect(next, new ResurrectionParams
                { dontSpawn = true, restoreMissingParts = true, removeDiedThoughts = false })) return;
            // An unspawned corpse leaves its resurrected pawn in WorldPawns.
            if (Find.WorldPawns.Contains(next)) Find.WorldPawns.RemovePawn(next);
            vault.TryAdd(next);
            current.Item = next;
            if (next.HostFaction != null) next.guest?.SetGuestStatus(null);
            if (next.Faction != Faction.OfPlayer) next.SetFaction(Faction.OfPlayer);
        }
        if (!Transformed)
        {
            current.ReconstructOnce(next);
            next.health.GetOrAddHediff(StarDefs.QING_StarAvatar);
            ApplyRanks(next);
        }

        outgoing.jobs.StopAll();
        if (outgoing.carryTracker.CarriedThing != null)
            outgoing.carryTracker.TryDropCarriedThing(cell, ThingPlaceMode.Near, out _);
        vault.Remove(next);
        try
        {
            GenSpawn.Spawn(next, cell, map);
        }
        finally
        {
            if (!next.Spawned && next.holdingOwner == null) vault.TryAdd(next);
        }
        if (!next.Spawned) return;
        Active = next;
        Transformed = !Transformed;
        try
        {
            Transfer(outgoing, next);
        }
        finally
        {
            outgoing.DeSpawn();
            vault.TryAdd(outgoing);
            current.Item = outgoing;
        }
        if (next.drafter != null && !next.Downed && next.IsColonistPlayerControlled) next.drafter.Drafted = drafted;
        Find.Selector.Select(next, false, false);
        StarEffects.Transform(next, Transformed);
    }

    private static void Transfer(Pawn from, Pawn to)
    {
        var cell = from.PositionHeld;
        if (from.equipment?.Primary is ThingWithComps weapon &&
            from.equipment.TryDropEquipment(weapon, out var dropped, cell) &&
            to.equipment != null && to.equipment.Primary == null && EquipmentUtility.CanEquip(dropped, to))
        {
            dropped.DeSpawn();
            to.equipment.AddEquipment(dropped);
        }
        foreach (var piece in from.apparel.WornApparel.ToList())
        {
            if (from.apparel.TryDrop(piece, out var apparel, cell) &&
                ApparelUtility.HasPartsToWear(to, apparel.def) && EquipmentUtility.CanEquip(apparel, to))
                to.apparel.Wear(apparel);
        }
        from.inventory.innerContainer.TryTransferAllToContainer(to.inventory.innerContainer);
    }

    internal void Shatter(Map map, IntVec3 cell, Caravan caravan)
    {
        if (!Transformed || !Active.Dead) return;
        var original = Original;
        var corpse = Active.Corpse;
        // Transport pods and enclosed containers may only expose a parent holder.
        var container = corpse?.holdingOwner;
        if (map == null && caravan == null && container == null) return;
        vault.Remove(original);
        var fallen = Active;
        if (map != null)
        {
            GenSpawn.Spawn(original, cell, map);
        }
        else if (caravan != null && !caravan.Destroyed)
        {
            caravan.AddPawn(original, true);
            if (!Find.WorldPawns.Contains(original)) Find.WorldPawns.PassToWorld(original);
        }
        else
        {
            container?.Remove(corpse);
            if (container == null || !container.TryAdd(original))
            {
                container?.TryAdd(corpse);
                vault.TryAdd(original);
                return;
            }
        }
        Active = original;
        Transformed = false;
        current = new StarSlot();
        WakeAt = Now + 10 * GenDate.TicksPerDay;
        if (corpse?.Spawned == true) Transfer(fallen, original);
        else if (corpse != null)
        {
            foreach (var piece in fallen.apparel.WornApparel.ToList())
                fallen.apparel.TryMoveToInventory(piece);
            fallen.inventory.innerContainer.TryTransferAllToContainer(original.inventory.innerContainer);
        }
        corpse?.Destroy();
        original.needs?.mood?.thoughts.memories.TryGainMemory(StarDefs.QING_StarFall);
        StarEffects.Shatter(original);
    }

    // 只在缺引用时检查本次读档的全部实体，包括远行队及嵌套容器中的角色。
    // 身体的独占容器已经读入，此时槽位引用本身可能还没解析，不能依赖 current.Body。
    private void ResolveMissingAvatar()
    {
        Pawn match = null;
        var stored = new Dictionary<int, Pawn>();
        if (vault != null)
            foreach (var item in vault)
                if (item is Pawn body && !stored.TryAdd(body.thingIDNumber, body))
                    identityConflict = true;
        foreach (var entry in Scribe.loader.crossRefs.crossReferencingExposables)
        {
            if (entry is not Pawn pawn) continue;
            if (stored.TryGetValue(pawn.thingIDNumber, out var body) && body != pawn)
                identityConflict = true;
            if (activeId < 0 || pawn.thingIDNumber != activeId) continue;
            if ((match != null && match != pawn) || vault?.Contains(pawn) == true)
                identityConflict = true;
            match = pawn;
        }
        if (!identityConflict) Active = match;
    }

    private void RecoverMissingAvatar(int now)
    {
        if (now < nextRecoveryAttempt) return;
        nextRecoveryAttempt = now + 600;
        if (!recoveryReported)
        {
            recoveryReported = true;
            Log.Warning($"[QING] 星录化身缺失 (id={activeId})，保留仓库，仅在真身归属明确且家园可用时回归。");
        }
        if (identityConflict || current?.Item is not Pawn original) return;
        var map = Find.AnyPlayerHomeMap;
        if (map == null || Find.WorldPawns.Contains(original)) return;
        foreach (var pawn in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead)
            if (pawn.thingIDNumber == original.thingIDNumber) return;
        var root = DropCellFinder.TradeDropSpot(map);
        if (!root.InBounds(map) || !CellFinder.TryFindRandomSpawnCellForPawnNear(root, map, out var cell) ||
            !cell.Standable(map) || cell.Fogged(map) || cell.GetFirstPawn(map) != null) return;
        ReturnFromMissingAvatar(pawn => GenSpawn.Spawn(pawn, cell, map), now);
    }

    // 只转交仓库中已有的真身。即使生成回调抛错，也按实际归属提交或放回，绝不重建角色。
    private void ReturnFromMissingAvatar(System.Action<Pawn> place, int now)
    {
        if (!Transformed || Active != null || identityConflict || current?.Item is not Pawn original ||
            original.Dead || original.Destroyed || original.Spawned || vault == null ||
            original.holdingOwner != vault || saved?.Item == original ||
            temporary?.Exists(slot => slot?.Item == original) == true || !vault.Remove(original)) return;
        try
        {
            place(original);
        }
        finally
        {
            if (original.Spawned || (original.holdingOwner != null && original.holdingOwner != vault))
            {
                Active = original;
                activeId = -1;
                Transformed = false;
                current = new StarSlot();
                WakeAt = now + 10 * GenDate.TicksPerDay;
            }
            else if (original.holdingOwner == null && !vault.TryAdd(original, false))
                Log.Error("[QING] 真身回归失败，无法放回星录仓库。");
        }
    }

    internal void CheckRecovery()
    {
        if (Transformed && (Active == null || ((Active.Destroyed || Active.Dead) && Active.Corpse == null)))
        {
            Active = null;
            RecoverMissingAvatar(Now);
            return;
        }
        if (Transformed && Active.Dead)
        {
            var body = Active.Corpse;
            if (body != null) Shatter(body.MapHeld, body.PositionHeld, null);
            return;
        }
        if (Transformed) current.ReconstructOnce(Active);
        if (Transformed && Active.Spawned && !Active.health.hediffSet.HasHediff(StarDefs.QING_StarAvatar))
        {
            Active.health.AddHediff(StarDefs.QING_StarAvatar);
            ApplyRanks(Active);
        }
        if (WakeAt == 0 || Now < WakeAt || Active.Dead) return;
        WakeAt = 0;
        Active.needs?.mood?.thoughts.memories.TryGainMemory(StarDefs.QING_StarAwake);
    }
}
