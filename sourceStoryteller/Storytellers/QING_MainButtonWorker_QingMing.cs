using RimWorld;
using Verse;
using QING_Traits;

namespace QING_Storytellers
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
                try
                {
                    // 检查是否使用青茗叙事者
                    bool isQingMingStoryteller = Current.Game?.storyteller?.def?.defName == "QING_Storyteller_QingMing";
                    
                    // 只有在使用青茗叙事者时才根据Mod设置控制标签页是否可见
                    // 添加空值检查，防止Mod未初始化时崩溃
                    bool showTab = true;
                    if (Qing_Mod.Settings != null)
                    {
                        showTab = Qing_Mod.Settings.ShowQingMingBottomTab;
                    }
                    
                    this.def.buttonVisible = isQingMingStoryteller && showTab;
                    
                    // 原版的禁用逻辑（没有地图时禁用，除非是世界地图）
                    return (Find.CurrentMap == null && (!this.def.validWithoutMap || this.def == MainButtonDefOf.World)) 
                        || (Find.WorldRoutePlanner.Active && Find.WorldRoutePlanner.FormingCaravan && (!this.def.validWithoutMap || this.def == MainButtonDefOf.World));
                }
                catch (System.Exception ex)
                {
                    Log.Error($"[青茗] MainButtonWorker Disabled属性访问失败: {ex.Message}");
                    // 发生异常时默认隐藏标签页，但不影响游戏运行
                    this.def.buttonVisible = false;
                    return false;
                }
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
