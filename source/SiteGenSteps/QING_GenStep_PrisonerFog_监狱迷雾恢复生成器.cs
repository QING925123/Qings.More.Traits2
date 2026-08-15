using RimWorld;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 监狱迷雾恢复生成器
    /// 在所有建筑、守卫、炮塔生成完毕之后（order 1500）执行，
    /// 重新为监狱区域（RectOfInterest）上迷雾，避免后续生成步骤解雾
    /// </summary>
    public class QING_GenStep_PrisonerFog : GenStep
    {
        public override int SeedPart => 135792468;

        public override void Generate(Map map, GenStepParams parms)
        {
            if (MapGenerator.TryGetVar<CellRect>("RectOfInterest", out CellRect prisonRect))
            {
                map.fogGrid.Refog(prisonRect.ContractedBy(1));
            }
        }
    }
}
