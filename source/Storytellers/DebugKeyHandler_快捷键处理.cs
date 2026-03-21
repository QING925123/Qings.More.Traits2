using RimWorld;
using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 青茗调试工具快捷键处理
    /// </summary>
    public class DebugKeyHandler : GameComponent
    {
        public DebugKeyHandler(Game game)
        {
        }

        public DebugKeyHandler()
        {
        }

        public override void GameComponentUpdate()
        {
            base.GameComponentUpdate();

            // 检查是否按下了调试窗口快捷键
            KeyBindingDef keyBinding = DefDatabase<KeyBindingDef>.GetNamedSilentFail("QING_OpenDebugWindow");
            if (keyBinding != null && keyBinding.JustPressed)
            {
                DebugTools_QingMing.OpenDebugWindow();
            }
        }
    }
}