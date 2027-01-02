using RimWorld;

namespace Mechanoid_Sentience
{
    [DefOf]
    public static class MS_MemeDefOf
    {
        [MayRequireIdeology]
        public static MemeDef Transhumanist;

        static MS_MemeDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(MS_MemeDefOf));
        }
    }
}
