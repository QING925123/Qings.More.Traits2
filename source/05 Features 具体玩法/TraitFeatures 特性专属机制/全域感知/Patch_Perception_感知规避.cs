#nullable enable
using HarmonyLib;
using QING_Traits.PatchSystem;
using RimWorld;
using Verse;

namespace QING_Traits;

[HarmonyPatch(typeof(Bullet), "Impact", new[] { typeof(Thing), typeof(bool) })]
[QingPatchOwner("Combat")]
internal static class PerceptionCombat
{
    private static bool Dodge(Thing? target, bool melee) =>
        target is Pawn { Spawned: true, Dead: false } pawn &&
        pawn.health.hediffSet.GetFirstHediffOfDef(PerceptionDefs.Base)
            ?.TryGetComp<HediffComp_Perception>()?.Dodge(melee) == true;

    // 让子弹走原版落空路径，保留销毁与落点效果，附伤不重复收费。
    [HarmonyPrefix]
    private static void Redirect(Bullet __instance, ref Thing? hitThing, bool blockedByShield)
    {
        if (blockedByShield || hitThing is not Pawn || __instance.def.projectile.explosionRadius > 0f)
            return;
        var damage = __instance.def.projectile.damageDef;
        if (damage != DamageDefOf.Flame && damage != DamageDefOf.EMP && Dodge(hitThing, false))
            hitThing = null;
    }

    // 由 Combat 模块在已有近战 Postfix 的同一次注册中装配。
    internal static bool BeforeMelee(LocalTargetInfo target, ref DamageWorker.DamageResult __result)
    {
        if (!Dodge(target.Thing, true)) return true;
        __result = new DamageWorker.DamageResult { deflected = true };
        return false;
    }
}
