using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>重型军事要塞。东西两翼独立供电，固定防御随蓝图放置。</summary>
    public class QING_GenStep_PrisonFortress_SSR : QING_GenStep_PrisonFortress
    {
        public override int SeedPart => 183502744;
        protected override int PrisonSize => 13;

        // 外伸炮位位于围墙外，人员只在双层外墙以内集结。
        protected override CellRect GuardArea(CellRect fort) =>
            new CellRect(fort.minX + 6, fort.minZ + 8, 43, 39);

        protected override IEnumerable<CellRect> Roofs(CellRect fort)
        {
            int x = fort.minX, z = fort.minZ;
            // 北侧两座电站和军械库。
            yield return new CellRect(x + 8, z + 39, 9, 7);
            yield return new CellRect(x + 38, z + 39, 9, 7);
            yield return new CellRect(x + 22, z + 40, 11, 6);
            // 两翼兵营、南侧指挥室与补给库。
            yield return new CellRect(x + 7, z + 21, 7, 13);
            yield return new CellRect(x + 41, z + 21, 7, 13);
            yield return new CellRect(x + 8, z + 10, 9, 6);
            yield return new CellRect(x + 38, z + 10, 9, 6);
        }
    }
}
