using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Mechanoid_Sentience
{
    [HarmonyPatch(typeof(MechClusterUtility), nameof(MechClusterUtility.SpawnCluster),
        typeof(IntVec3), typeof(Map), typeof(MechClusterSketch), typeof(bool), typeof(bool), typeof(string))]
    public static class MechClusterUtility_SpawnCluster
    {
        public static void Prefix(ref MechClusterSketch sketch)
        {
            List<MechClusterSketch.Mech> pawns = sketch?.pawns;
            if (ModSettings.AllowSentientMechsInClusters || pawns == null
                || !pawns.Exists(entry => SentientMechRegistry.IsSentientKind(entry.kindDef)))
            {
                return;
            }

            var spawnPawns = new List<MechClusterSketch.Mech>(pawns.Count);
            foreach (MechClusterSketch.Mech entry in pawns)
            {
                if (!SentientMechRegistry.IsSentientKind(entry.kindDef))
                {
                    spawnPawns.Add(entry);
                    continue;
                }

                PawnKindDef original = SentientMechRegistry.OriginalOf(entry.kindDef);
                if (original?.race?.race?.IsMechanoid != true || SentientMechRegistry.IsSentientKind(original)
                    || SentientMechRegistry.IsSentientRace(original.race))
                {
                    string warning = $"[Mechanoid Sentience] Skipping {entry.kindDef.defName} in a mech cluster because its ordinary mech kind is unavailable.";
                    Log.WarningOnce(warning, GenText.StableStringHash(warning));
                    continue;
                }

                MechClusterSketch.Mech replacement = entry;
                replacement.kindDef = original;
                spawnPawns.Add(replacement);
            }

            sketch = new MechClusterSketch(sketch.buildingsSketch, spawnPawns, sketch.startDormant);
        }
    }
}
