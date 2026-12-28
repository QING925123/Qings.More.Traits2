using System.Collections.Generic;
using Verse;

namespace QING_Traits
{
    /// <summary>四区各有独立发电室、兵营和炮台。外伸阵地与瓮城不作为初始驻防区。</summary>
    public class QING_GenStep_PrisonFortress_UR : QING_GenStep_PrisonFortress
    {
        public override int SeedPart => 183502745;
        protected override int PrisonSize => 17;
        protected override CellRect GuardArea(CellRect fort) =>
            new CellRect(fort.minX + 9, fort.minZ + 11, 57, 53);

        protected override IEnumerable<CellRect> Roofs(CellRect fort)
        {
            for (int i = 0; i < 4; i++)
            {
                bool east = (i & 1) != 0, north = (i & 2) != 0;
                int x = fort.minX, z = fort.minZ;
                yield return new CellRect(x + (east ? 57 : 10), z + (north ? 59 : 11), 8, 5);
                yield return new CellRect(x + (east ? 59 : 10), z + (north ? 42 : 22), 6, 11);
                yield return new CellRect(x + (east ? 43 : 21), z + (north ? 59 : 11), 11, 5);
            }
        }
    }
}
