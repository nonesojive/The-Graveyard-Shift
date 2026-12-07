using GraveyardShift.Data;
using NUnit.Framework;

namespace GraveyardShift.Tests
{
    /// <summary>
    /// The yard digs the StartYard district's base grave (Shallow) since the map piece retired GraveTier. A test that wants
    /// stone headstones in the yard swaps that grave for the Plain one and puts it back with <see cref="Restore"/>.
    /// </summary>
    public static class StoneYard
    {
        static DistrictDef s_yard;
        static GraveTypeDef s_was;

        public static void Set(GameConfig config)
        {
            Restore();
            foreach (var d in config.districts)
                if (d != null && d.kind == DistrictKind.Start) s_yard = d;
            Assert.IsNotNull(s_yard, "the config has a StartYard district");
            GraveTypeDef plain = null;
            foreach (var t in config.graveTypes) if (t != null && t.name == "Grave_Plain") plain = t;
            Assert.IsNotNull(plain, "Grave_Plain");
            s_was = s_yard.baseGrave;
            s_yard.baseGrave = plain;
        }

        public static void Restore()
        {
            if (s_yard != null) s_yard.baseGrave = s_was;
            s_yard = null;
            s_was = null;
        }
    }
}
