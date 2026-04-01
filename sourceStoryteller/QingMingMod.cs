using RimWorld;
using Verse;

namespace QING_Storytellers
{
    [StaticConstructorOnStartup]
    public static class QingMingMod
    {
        static QingMingMod()
        {
            // 注册存档迁移处理器
            Scribe.scribeLoader.crossRefLoader.RegisterTypeMigrationHook(typeof(QING_Traits.Storytellers.GameComponent_QingMing), typeof(GameComponent_QingMing));
            Scribe.scribeLoader.crossRefLoader.RegisterTypeMigrationHook(typeof(QING_Traits.Storytellers.DebugKeyHandler), typeof(DebugKeyHandler));
        }
    }
}
