using RimWorld;
using Verse;

namespace QING_Traits.Storytellers
{
    /// <summary>
    /// 青茗叙事者底部标签页的Worker类
    /// 负责处理标签页的显示/隐藏和点击事件
    /// </summary>
    public class QING_MainButtonWorker_QingMing : MainButtonWorker
    {
        /// <summary>
        /// 控制标签页是否禁用（根据Mod设置和叙事者类型显示/隐藏）
        /// </summary>
        public override bool Disabled
        {
            get
            {
                // 检查是否使用青茗叙事者
                bool isQingMingStoryteller = Current.Game?.storyteller?.def?.defName == "QING_Storyteller_QingMing";
                
                // 只有在使用青茗叙事者时才根据Mod设置控制标签页是否可见
                this.def.buttonVisible = isQingMingStoryteller && Qing_Mod.Settings.ShowQingMingBottomTab;
                
                // 原版的禁用逻辑（没有地图时禁用，除非是世界地图）
                return (Find.CurrentMap == null && (!this.def.validWithoutMap || this.def == MainButtonDefOf.World)) 
                    || (Find.WorldRoutePlanner.Active && Find.WorldRoutePlanner.FormingCaravan && (!this.def.validWithoutMap || this.def == MainButtonDefOf.World));
            }
        }

        /// <summary>
        /// 点击标签页时触发
        /// </summary>
        public override void Activate()
        {
            // 如果窗口已经打开，则关闭它
            var window = Find.WindowStack.WindowOfType<SufferingWindow>();
            if (window != null)
            {
                window.Close();
                return;
            }
            
            // 打开窗口
            Find.WindowStack.Add(new SufferingWindow());
        }
    }
}
