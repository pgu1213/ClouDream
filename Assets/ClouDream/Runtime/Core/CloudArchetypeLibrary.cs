using System.Collections.Generic;
using UnityEngine;

namespace ClouDream.Core
{
    /// <summary>
    /// Art-directed library of 8 richly sculpted hierarchical cumulus massif archetypes.
    /// Every archetype packs 24-30 asymmetrical cascading lobes (wide billowing base cluster,
    /// dramatic cantilevered side shoulders, multi-tiered jagged crowns, and crisp nested
    /// cauliflower satellite knobs) to eliminate smooth egg/pear silhouettes completely.
    /// </summary>
    public static class CloudArchetypeLibrary
    {
        private static CloudArchetypeDefinition[] s_Archetypes;

        public static int ArchetypeCount => (int)CloudTowerArchetypeId.Count;

        public static CloudArchetypeDefinition[] GetAllArchetypes()
        {
            if (s_Archetypes == null)
            {
                s_Archetypes = BuildArchetypes();
            }
            return s_Archetypes;
        }

        public static CloudArchetypeDefinition GetArchetype(CloudTowerArchetypeId id)
        {
            var all = GetAllArchetypes();
            int idx = Mathf.Clamp((int)id, 0, all.Length - 1);
            return all[idx];
        }

        public static void BuildFlatLobeTable(List<CloudLobeGPU> outLobes, out Vector2Int[] archetypeRanges)
        {
            var all = GetAllArchetypes();
            archetypeRanges = new Vector2Int[all.Length];
            outLobes.Clear();

            for (int i = 0; i < all.Length; i++)
            {
                int start = outLobes.Count;
                var lobes = all[i].lobes;
                for (int j = 0; j < lobes.Length; j++)
                {
                    outLobes.Add(lobes[j].ToGPU());
                }
                archetypeRanges[i] = new Vector2Int(start, lobes.Length);
            }
        }

        private static CloudArchetypeDefinition[] BuildArchetypes()
        {
            return new CloudArchetypeDefinition[]
            {
                // 0: CathedralSpire (28 lobes) — Iconic asymmetric tiered cumulus cathedral with bold protruding shoulders & jagged cauliflower crown
                new CloudArchetypeDefinition
                {
                    archetypeId = CloudTowerArchetypeId.CathedralSpire,
                    name = "Cathedral Spire",
                    defaultScale = new Vector3(260f, 285f, 240f),
                    normalizedBoundsExtent = Vector3.one,
                    lobes = new[]
                    {
                        // Sprawling asymmetrical foundation pillows
                        new CloudLobeDescriptor(new Vector3( 0.00f, -0.48f,  0.00f), 0.39f, new Vector3(1.25f, 0.74f, 1.18f), 0.11f),
                        new CloudLobeDescriptor(new Vector3(-0.62f, -0.44f,  0.22f), 0.34f, new Vector3(1.12f, 0.80f, 1.06f), 0.10f),
                        new CloudLobeDescriptor(new Vector3( 0.58f, -0.46f, -0.16f), 0.33f, new Vector3(1.10f, 0.78f, 1.04f), 0.10f),
                        new CloudLobeDescriptor(new Vector3( 0.16f, -0.46f,  0.56f), 0.31f, new Vector3(1.06f, 0.78f, 1.02f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.24f, -0.44f, -0.52f), 0.32f, new Vector3(1.08f, 0.80f, 1.04f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.56f, -0.32f,  0.38f), 0.26f, new Vector3(1.02f, 0.88f, 1.00f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.56f, -0.30f, -0.34f), 0.25f, new Vector3(1.00f, 0.88f, 1.00f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.78f, -0.36f, -0.02f), 0.22f, new Vector3(1.00f, 0.86f, 0.96f), 0.07f),
                        // Dramatic cantilevered mid-tier shoulders (breaks up egg silhouette!)
                        new CloudLobeDescriptor(new Vector3(-0.52f, -0.06f,  0.30f), 0.31f, new Vector3(1.04f, 0.94f, 1.02f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.48f, -0.02f,  0.18f), 0.30f, new Vector3(1.02f, 0.96f, 1.00f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.02f, -0.08f, -0.38f), 0.32f, new Vector3(1.06f, 0.94f, 1.02f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.34f,  0.04f, -0.34f), 0.26f, new Vector3(0.98f, 0.96f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.14f,  0.00f,  0.42f), 0.27f, new Vector3(1.00f, 0.94f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.68f, -0.08f, -0.08f), 0.21f, new Vector3(0.98f, 0.92f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.66f,  0.02f,  0.04f), 0.21f, new Vector3(0.96f, 0.94f, 0.96f), 0.07f),
                        // Stepped asymmetrical mid-upper torso + protruding face florets
                        new CloudLobeDescriptor(new Vector3(-0.04f,  0.22f,  0.00f), 0.31f, new Vector3(1.00f, 1.02f, 1.00f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.38f,  0.26f,  0.22f), 0.25f, new Vector3(0.98f, 0.98f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.36f,  0.28f, -0.16f), 0.25f, new Vector3(0.98f, 0.98f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.14f,  0.34f, -0.30f), 0.23f, new Vector3(0.96f, 0.98f, 0.96f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.22f,  0.30f,  0.28f), 0.22f, new Vector3(0.96f, 0.96f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.22f,  0.14f,  0.44f), 0.19f, new Vector3(0.95f, 0.95f, 0.95f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.44f,  0.16f,  0.26f), 0.18f, new Vector3(0.95f, 0.95f, 0.95f), 0.07f),
                        // Jagged multi-crown sunlit cauliflower turret
                        new CloudLobeDescriptor(new Vector3( 0.08f,  0.50f,  0.04f), 0.25f, new Vector3(0.98f, 1.00f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.26f,  0.54f, -0.06f), 0.21f, new Vector3(0.96f, 0.98f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.28f,  0.56f,  0.14f), 0.19f, new Vector3(0.96f, 0.98f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.08f,  0.66f,  0.16f), 0.17f, new Vector3(0.95f, 0.98f, 0.95f), 0.06f),
                        new CloudLobeDescriptor(new Vector3( 0.16f,  0.70f, -0.06f), 0.18f, new Vector3(0.96f, 1.00f, 0.96f), 0.06f),
                        new CloudLobeDescriptor(new Vector3( 0.04f,  0.82f,  0.02f), 0.15f, new Vector3(0.96f, 1.00f, 0.96f), 0.06f),
                    }
                },

                // 1: GrandPillar (29 lobes) — Massive heroic Ghibli cumulus fortress with deep overhanging knuckles & cascading cauliflower tiers
                new CloudArchetypeDefinition
                {
                    archetypeId = CloudTowerArchetypeId.GrandPillar,
                    name = "Grand Pillar",
                    defaultScale = new Vector3(295f, 305f, 275f),
                    normalizedBoundsExtent = Vector3.one,
                    lobes = new[]
                    {
                        // Sculpted wide overhanging foundation
                        new CloudLobeDescriptor(new Vector3( 0.00f, -0.48f,  0.00f), 0.40f, new Vector3(1.22f, 0.74f, 1.18f), 0.11f),
                        new CloudLobeDescriptor(new Vector3(-0.62f, -0.40f,  0.18f), 0.34f, new Vector3(1.08f, 0.86f, 1.04f), 0.10f),
                        new CloudLobeDescriptor(new Vector3( 0.58f, -0.44f, -0.20f), 0.35f, new Vector3(1.10f, 0.82f, 1.06f), 0.10f),
                        new CloudLobeDescriptor(new Vector3( 0.20f, -0.46f,  0.54f), 0.31f, new Vector3(1.04f, 0.80f, 1.02f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.22f, -0.42f, -0.52f), 0.32f, new Vector3(1.06f, 0.82f, 1.04f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.48f, -0.32f,  0.48f), 0.26f, new Vector3(1.00f, 0.86f, 1.00f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.50f, -0.26f,  0.38f), 0.27f, new Vector3(1.00f, 0.88f, 1.00f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.74f, -0.34f, -0.04f), 0.22f, new Vector3(0.98f, 0.84f, 0.96f), 0.07f),
                        // Bold protruding mid-wall cauliflower knuckles (cast dramatic directional shadows!)
                        new CloudLobeDescriptor(new Vector3(-0.54f, -0.02f,  0.30f), 0.32f, new Vector3(1.02f, 0.94f, 1.02f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.50f,  0.02f,  0.26f), 0.30f, new Vector3(1.00f, 0.94f, 1.00f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.00f, -0.02f, -0.10f), 0.35f, new Vector3(1.08f, 1.00f, 1.08f), 0.10f),
                        new CloudLobeDescriptor(new Vector3(-0.38f,  0.08f, -0.44f), 0.28f, new Vector3(0.98f, 0.94f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.48f,  0.16f, -0.26f), 0.28f, new Vector3(0.98f, 0.96f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.10f,  0.06f,  0.50f), 0.26f, new Vector3(0.98f, 0.92f, 0.96f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.70f,  0.04f, -0.06f), 0.22f, new Vector3(0.96f, 0.92f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.66f,  0.08f,  0.06f), 0.21f, new Vector3(0.96f, 0.92f, 0.96f), 0.07f),
                        // Upper billowing citadel + nested face florets
                        new CloudLobeDescriptor(new Vector3(-0.26f,  0.32f,  0.22f), 0.29f, new Vector3(1.00f, 0.98f, 0.98f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.28f,  0.34f,  0.10f), 0.28f, new Vector3(0.98f, 1.00f, 0.98f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.04f,  0.38f, -0.30f), 0.26f, new Vector3(0.96f, 0.98f, 0.96f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.50f,  0.28f, -0.08f), 0.23f, new Vector3(0.96f, 0.94f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.48f,  0.30f,  0.22f), 0.20f, new Vector3(0.95f, 0.94f, 0.95f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.06f,  0.26f,  0.42f), 0.19f, new Vector3(0.95f, 0.94f, 0.95f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.34f,  0.16f,  0.42f), 0.18f, new Vector3(0.95f, 0.94f, 0.95f), 0.06f),
                        // Asymmetric multi-summit backlit golden-rim crown
                        new CloudLobeDescriptor(new Vector3(-0.26f,  0.58f,  0.06f), 0.24f, new Vector3(0.96f, 1.00f, 0.96f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.22f,  0.62f, -0.06f), 0.23f, new Vector3(0.96f, 1.02f, 0.96f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.02f,  0.54f,  0.26f), 0.19f, new Vector3(0.95f, 0.96f, 0.95f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.08f,  0.72f, -0.14f), 0.18f, new Vector3(0.95f, 0.98f, 0.95f), 0.06f),
                        new CloudLobeDescriptor(new Vector3( 0.14f,  0.76f,  0.10f), 0.18f, new Vector3(0.95f, 1.00f, 0.95f), 0.06f),
                        new CloudLobeDescriptor(new Vector3(-0.24f,  0.74f,  0.04f), 0.15f, new Vector3(0.95f, 0.98f, 0.95f), 0.06f),
                    }
                },

                // 2: BillowingIsland (26 lobes) — Sprawling floating cumulus archipelago with scalloped flanking puffs
                new CloudArchetypeDefinition
                {
                    archetypeId = CloudTowerArchetypeId.BillowingIsland,
                    name = "Billowing Island",
                    defaultScale = new Vector3(280f, 200f, 250f),
                    normalizedBoundsExtent = Vector3.one,
                    lobes = new[]
                    {
                        new CloudLobeDescriptor(new Vector3( 0.00f, -0.32f,  0.00f), 0.42f, new Vector3(1.30f, 0.70f, 1.22f), 0.11f),
                        new CloudLobeDescriptor(new Vector3(-0.62f, -0.28f,  0.16f), 0.34f, new Vector3(1.14f, 0.76f, 1.08f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.60f, -0.26f, -0.14f), 0.35f, new Vector3(1.16f, 0.76f, 1.10f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.14f, -0.30f,  0.54f), 0.31f, new Vector3(1.08f, 0.74f, 1.04f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.22f, -0.30f, -0.50f), 0.30f, new Vector3(1.08f, 0.74f, 1.04f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.48f, -0.20f,  0.42f), 0.25f, new Vector3(1.02f, 0.82f, 1.00f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.48f, -0.22f, -0.38f), 0.25f, new Vector3(1.02f, 0.82f, 1.00f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.80f, -0.18f, -0.02f), 0.21f, new Vector3(1.00f, 0.82f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.78f, -0.16f,  0.10f), 0.21f, new Vector3(1.00f, 0.82f, 0.96f), 0.07f),
                        // Mid billowing cauliflower dome cluster
                        new CloudLobeDescriptor(new Vector3(-0.38f,  0.06f,  0.24f), 0.33f, new Vector3(1.04f, 0.92f, 1.02f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.38f,  0.10f,  0.18f), 0.32f, new Vector3(1.04f, 0.94f, 1.00f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.00f,  0.14f, -0.24f), 0.34f, new Vector3(1.08f, 0.96f, 1.04f), 0.10f),
                        new CloudLobeDescriptor(new Vector3(-0.60f,  0.08f, -0.22f), 0.26f, new Vector3(0.98f, 0.88f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.58f,  0.12f, -0.26f), 0.25f, new Vector3(0.98f, 0.90f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.06f,  0.08f,  0.46f), 0.24f, new Vector3(0.98f, 0.90f, 0.96f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.28f,  0.02f, -0.44f), 0.22f, new Vector3(0.96f, 0.88f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.52f,  0.06f,  0.34f), 0.20f, new Vector3(0.96f, 0.88f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.56f,  0.04f,  0.30f), 0.20f, new Vector3(0.96f, 0.88f, 0.96f), 0.07f),
                        // Upper sculpted crowns & floret peaks
                        new CloudLobeDescriptor(new Vector3(-0.20f,  0.40f,  0.14f), 0.28f, new Vector3(1.02f, 0.96f, 1.00f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.26f,  0.42f, -0.08f), 0.27f, new Vector3(1.00f, 0.94f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.42f,  0.34f, -0.14f), 0.22f, new Vector3(0.96f, 0.92f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.44f,  0.32f,  0.12f), 0.20f, new Vector3(0.96f, 0.92f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.02f,  0.36f,  0.30f), 0.20f, new Vector3(0.96f, 0.92f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.08f,  0.58f, -0.04f), 0.22f, new Vector3(0.98f, 0.94f, 0.98f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.18f,  0.60f,  0.08f), 0.19f, new Vector3(0.96f, 0.94f, 0.96f), 0.06f),
                        new CloudLobeDescriptor(new Vector3( 0.02f,  0.72f,  0.02f), 0.15f, new Vector3(0.96f, 0.96f, 0.96f), 0.06f),
                    }
                },

                // 3: TwinCrown (26 lobes) — Dramatic asymmetrical twin-peak cumulus massif framing flight corridors
                new CloudArchetypeDefinition
                {
                    archetypeId = CloudTowerArchetypeId.TwinCrown,
                    name = "Twin Crown",
                    defaultScale = new Vector3(325f, 265f, 240f),
                    normalizedBoundsExtent = Vector3.one,
                    lobes = new[]
                    {
                        new CloudLobeDescriptor(new Vector3( 0.00f, -0.44f,  0.00f), 0.42f, new Vector3(1.42f, 0.68f, 1.18f), 0.11f),
                        new CloudLobeDescriptor(new Vector3(-0.62f, -0.40f,  0.14f), 0.34f, new Vector3(1.12f, 0.76f, 1.06f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.62f, -0.40f, -0.12f), 0.34f, new Vector3(1.12f, 0.76f, 1.06f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.00f, -0.38f,  0.46f), 0.31f, new Vector3(1.18f, 0.72f, 1.00f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.00f, -0.38f, -0.44f), 0.31f, new Vector3(1.18f, 0.72f, 1.00f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.82f, -0.28f, -0.06f), 0.22f, new Vector3(1.00f, 0.82f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.80f, -0.26f,  0.12f), 0.22f, new Vector3(1.00f, 0.82f, 0.96f), 0.07f),
                        // Left taller cauliflower peak + flanking florets
                        new CloudLobeDescriptor(new Vector3(-0.42f, -0.06f,  0.18f), 0.32f, new Vector3(1.02f, 0.96f, 1.00f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.58f,  0.08f, -0.18f), 0.27f, new Vector3(0.98f, 0.96f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.32f,  0.28f,  0.06f), 0.29f, new Vector3(0.98f, 1.00f, 0.98f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.56f,  0.26f,  0.20f), 0.21f, new Vector3(0.96f, 0.94f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.22f,  0.16f,  0.38f), 0.20f, new Vector3(0.96f, 0.94f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.46f,  0.50f,  0.10f), 0.23f, new Vector3(0.96f, 1.00f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.22f,  0.54f, -0.14f), 0.20f, new Vector3(0.96f, 0.98f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.30f,  0.70f,  0.02f), 0.18f, new Vector3(0.96f, 1.00f, 0.96f), 0.06f),
                        new CloudLobeDescriptor(new Vector3(-0.18f,  0.80f,  0.08f), 0.14f, new Vector3(0.95f, 0.98f, 0.95f), 0.06f),
                        // Right secondary cauliflower peak + flanking florets
                        new CloudLobeDescriptor(new Vector3( 0.44f, -0.04f, -0.12f), 0.31f, new Vector3(1.02f, 0.94f, 1.00f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.56f,  0.16f,  0.20f), 0.26f, new Vector3(0.98f, 0.94f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.34f,  0.32f, -0.06f), 0.26f, new Vector3(0.98f, 0.98f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.62f,  0.26f, -0.14f), 0.20f, new Vector3(0.95f, 0.94f, 0.95f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.26f,  0.18f,  0.34f), 0.20f, new Vector3(0.95f, 0.94f, 0.95f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.44f,  0.52f,  0.06f), 0.20f, new Vector3(0.96f, 0.98f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.28f,  0.64f, -0.04f), 0.16f, new Vector3(0.95f, 0.98f, 0.95f), 0.06f),
                        // Central sculpted saddle puff cluster
                        new CloudLobeDescriptor(new Vector3( 0.02f,  0.06f,  0.12f), 0.28f, new Vector3(1.06f, 0.88f, 1.02f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.04f,  0.22f, -0.18f), 0.23f, new Vector3(0.98f, 0.92f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.08f,  0.34f,  0.14f), 0.18f, new Vector3(0.96f, 0.92f, 0.96f), 0.07f),
                    }
                },

                // 4: WideBank (24 lobes) — Sweeping foreground/flank billowing cumulus bank (like Ref Image 1 lower-left!)
                new CloudArchetypeDefinition
                {
                    archetypeId = CloudTowerArchetypeId.WideBank,
                    name = "Wide Bank",
                    defaultScale = new Vector3(365f, 175f, 235f),
                    normalizedBoundsExtent = Vector3.one,
                    lobes = new[]
                    {
                        new CloudLobeDescriptor(new Vector3(-0.68f, -0.24f,  0.08f), 0.34f, new Vector3(1.18f, 0.76f, 1.08f), 0.10f),
                        new CloudLobeDescriptor(new Vector3(-0.22f, -0.26f, -0.10f), 0.37f, new Vector3(1.22f, 0.74f, 1.14f), 0.10f),
                        new CloudLobeDescriptor(new Vector3( 0.24f, -0.26f,  0.12f), 0.37f, new Vector3(1.22f, 0.74f, 1.14f), 0.10f),
                        new CloudLobeDescriptor(new Vector3( 0.68f, -0.22f, -0.08f), 0.32f, new Vector3(1.16f, 0.76f, 1.06f), 0.10f),
                        new CloudLobeDescriptor(new Vector3(-0.02f, -0.20f,  0.48f), 0.29f, new Vector3(1.14f, 0.76f, 0.98f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.08f, -0.18f, -0.46f), 0.28f, new Vector3(1.12f, 0.76f, 0.98f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.46f, -0.14f,  0.42f), 0.24f, new Vector3(1.02f, 0.82f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.48f, -0.14f, -0.40f), 0.24f, new Vector3(1.02f, 0.82f, 0.98f), 0.08f),
                        // Mid billowing cauliflower ridge
                        new CloudLobeDescriptor(new Vector3(-0.54f,  0.12f,  0.22f), 0.30f, new Vector3(1.04f, 0.92f, 1.00f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.18f,  0.24f,  0.14f), 0.33f, new Vector3(1.06f, 0.94f, 1.02f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.22f,  0.20f, -0.16f), 0.32f, new Vector3(1.06f, 0.92f, 1.00f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.56f,  0.10f,  0.16f), 0.28f, new Vector3(1.02f, 0.90f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.78f,  0.04f, -0.06f), 0.22f, new Vector3(0.98f, 0.88f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.78f,  0.04f,  0.02f), 0.21f, new Vector3(0.98f, 0.88f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.36f,  0.08f, -0.32f), 0.24f, new Vector3(0.98f, 0.90f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.34f,  0.08f,  0.34f), 0.24f, new Vector3(0.98f, 0.90f, 0.98f), 0.08f),
                        // Sculpted upper cauliflower puffs across the ridge
                        new CloudLobeDescriptor(new Vector3(-0.36f,  0.42f, -0.10f), 0.25f, new Vector3(1.00f, 0.94f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.04f,  0.50f,  0.04f), 0.26f, new Vector3(1.02f, 0.96f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.42f,  0.38f,  0.08f), 0.23f, new Vector3(0.98f, 0.92f, 0.98f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.56f,  0.32f,  0.06f), 0.19f, new Vector3(0.96f, 0.92f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.24f,  0.44f, -0.18f), 0.19f, new Vector3(0.96f, 0.92f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.14f,  0.46f,  0.24f), 0.18f, new Vector3(0.96f, 0.92f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.04f,  0.66f, -0.02f), 0.17f, new Vector3(0.96f, 0.94f, 0.96f), 0.06f),
                        new CloudLobeDescriptor(new Vector3( 0.22f,  0.60f,  0.10f), 0.15f, new Vector3(0.95f, 0.94f, 0.95f), 0.06f),
                    }
                },

                // 5: CompanionPuff (18 lobes) — Crisp multi-floret cauliflower satellite puff
                new CloudArchetypeDefinition
                {
                    archetypeId = CloudTowerArchetypeId.CompanionPuff,
                    name = "Companion Puff",
                    defaultScale = new Vector3(138f, 114f, 130f),
                    normalizedBoundsExtent = Vector3.one,
                    lobes = new[]
                    {
                        new CloudLobeDescriptor(new Vector3( 0.00f, -0.20f,  0.00f), 0.40f, new Vector3(1.18f, 0.80f, 1.14f), 0.10f),
                        new CloudLobeDescriptor(new Vector3(-0.46f, -0.16f,  0.16f), 0.31f, new Vector3(1.04f, 0.86f, 1.00f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.46f, -0.14f, -0.14f), 0.32f, new Vector3(1.06f, 0.88f, 1.00f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.10f, -0.16f,  0.44f), 0.28f, new Vector3(1.00f, 0.84f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.18f, -0.14f, -0.42f), 0.28f, new Vector3(1.00f, 0.86f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.40f, -0.12f,  0.34f), 0.22f, new Vector3(0.98f, 0.86f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.42f, -0.12f, -0.32f), 0.22f, new Vector3(0.98f, 0.86f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.22f,  0.22f,  0.16f), 0.30f, new Vector3(0.98f, 0.96f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.26f,  0.24f, -0.08f), 0.28f, new Vector3(0.98f, 0.94f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.04f,  0.24f, -0.28f), 0.24f, new Vector3(0.96f, 0.92f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.08f,  0.18f,  0.34f), 0.22f, new Vector3(0.96f, 0.92f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.48f,  0.12f, -0.04f), 0.21f, new Vector3(0.95f, 0.92f, 0.95f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.48f,  0.14f,  0.10f), 0.20f, new Vector3(0.95f, 0.92f, 0.95f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.04f,  0.46f,  0.02f), 0.24f, new Vector3(0.98f, 0.94f, 0.98f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.22f,  0.46f, -0.08f), 0.19f, new Vector3(0.95f, 0.94f, 0.95f), 0.06f),
                        new CloudLobeDescriptor(new Vector3( 0.24f,  0.44f,  0.12f), 0.18f, new Vector3(0.95f, 0.94f, 0.95f), 0.06f),
                        new CloudLobeDescriptor(new Vector3(-0.06f,  0.62f,  0.06f), 0.16f, new Vector3(0.95f, 0.96f, 0.95f), 0.06f),
                        new CloudLobeDescriptor(new Vector3( 0.14f,  0.60f, -0.06f), 0.15f, new Vector3(0.95f, 0.96f, 0.95f), 0.06f),
                    }
                },

                // 6: LeaningColumn (25 lobes) — Wind-swept asymmetrical soaring spire with trailing stepped puffs
                new CloudArchetypeDefinition
                {
                    archetypeId = CloudTowerArchetypeId.LeaningColumn,
                    name = "Leaning Column",
                    defaultScale = new Vector3(250f, 295f, 225f),
                    normalizedBoundsExtent = Vector3.one,
                    lobes = new[]
                    {
                        new CloudLobeDescriptor(new Vector3(-0.26f, -0.48f,  0.00f), 0.40f, new Vector3(1.22f, 0.74f, 1.14f), 0.10f),
                        new CloudLobeDescriptor(new Vector3(-0.62f, -0.42f,  0.18f), 0.32f, new Vector3(1.08f, 0.80f, 1.04f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.26f, -0.46f, -0.18f), 0.34f, new Vector3(1.10f, 0.78f, 1.04f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.18f, -0.42f,  0.46f), 0.29f, new Vector3(1.04f, 0.78f, 1.00f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.34f, -0.40f, -0.42f), 0.28f, new Vector3(1.04f, 0.78f, 1.00f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.56f, -0.36f,  0.12f), 0.24f, new Vector3(1.00f, 0.82f, 0.98f), 0.08f),
                        // Sweeping mid-updraft column
                        new CloudLobeDescriptor(new Vector3(-0.24f, -0.14f, -0.14f), 0.34f, new Vector3(1.04f, 0.94f, 1.02f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.52f, -0.06f,  0.24f), 0.29f, new Vector3(0.98f, 0.92f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.24f, -0.02f,  0.22f), 0.30f, new Vector3(0.98f, 0.94f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.08f, -0.06f,  0.42f), 0.24f, new Vector3(0.96f, 0.92f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.44f, -0.08f, -0.12f), 0.23f, new Vector3(0.96f, 0.92f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.66f, -0.14f, -0.08f), 0.21f, new Vector3(0.96f, 0.90f, 0.96f), 0.07f),
                        // Upper leaning shoulders & cascading cauliflower puffs
                        new CloudLobeDescriptor(new Vector3( 0.04f,  0.20f,  0.02f), 0.32f, new Vector3(1.00f, 0.98f, 0.98f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.28f,  0.26f, -0.24f), 0.25f, new Vector3(0.96f, 0.96f, 0.96f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.38f,  0.30f,  0.14f), 0.26f, new Vector3(0.96f, 0.98f, 0.96f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.26f,  0.22f,  0.28f), 0.22f, new Vector3(0.95f, 0.94f, 0.95f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.22f,  0.22f, -0.32f), 0.21f, new Vector3(0.95f, 0.94f, 0.95f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.56f,  0.22f, -0.06f), 0.19f, new Vector3(0.95f, 0.94f, 0.95f), 0.07f),
                        // Wind-sheared jagged crown
                        new CloudLobeDescriptor(new Vector3( 0.18f,  0.50f, -0.08f), 0.26f, new Vector3(0.96f, 1.00f, 0.96f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.46f,  0.54f,  0.12f), 0.21f, new Vector3(0.95f, 0.98f, 0.95f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.08f,  0.56f,  0.16f), 0.20f, new Vector3(0.95f, 0.96f, 0.95f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.28f,  0.48f,  0.28f), 0.18f, new Vector3(0.95f, 0.96f, 0.95f), 0.06f),
                        new CloudLobeDescriptor(new Vector3( 0.28f,  0.70f,  0.02f), 0.19f, new Vector3(0.95f, 0.98f, 0.95f), 0.06f),
                        new CloudLobeDescriptor(new Vector3( 0.06f,  0.72f, -0.08f), 0.16f, new Vector3(0.95f, 0.98f, 0.95f), 0.06f),
                        new CloudLobeDescriptor(new Vector3( 0.36f,  0.82f,  0.04f), 0.14f, new Vector3(0.95f, 0.98f, 0.95f), 0.06f),
                    }
                },

                // 7: AnvilTower (28 lobes) — Grand cumulonimbus cathedral with flared canopy shelves & deep undercut shadows
                new CloudArchetypeDefinition
                {
                    archetypeId = CloudTowerArchetypeId.AnvilTower,
                    name = "Anvil Tower",
                    defaultScale = new Vector3(350f, 345f, 300f),
                    normalizedBoundsExtent = Vector3.one,
                    lobes = new[]
                    {
                        new CloudLobeDescriptor(new Vector3( 0.00f, -0.50f,  0.00f), 0.42f, new Vector3(1.26f, 0.72f, 1.20f), 0.11f),
                        new CloudLobeDescriptor(new Vector3(-0.58f, -0.46f,  0.18f), 0.34f, new Vector3(1.12f, 0.78f, 1.08f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.58f, -0.46f, -0.18f), 0.35f, new Vector3(1.14f, 0.78f, 1.08f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.12f, -0.44f,  0.50f), 0.30f, new Vector3(1.06f, 0.76f, 1.04f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.18f, -0.44f, -0.48f), 0.30f, new Vector3(1.06f, 0.76f, 1.04f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.76f, -0.36f, -0.10f), 0.22f, new Vector3(1.00f, 0.80f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.76f, -0.36f,  0.12f), 0.22f, new Vector3(1.00f, 0.80f, 0.96f), 0.07f),
                        // Sculpted updraft neck with dramatic shadowed undercuts
                        new CloudLobeDescriptor(new Vector3(-0.26f, -0.10f,  0.18f), 0.31f, new Vector3(1.00f, 0.98f, 1.00f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.30f, -0.06f, -0.14f), 0.31f, new Vector3(1.00f, 0.98f, 1.00f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.00f,  0.20f,  0.04f), 0.33f, new Vector3(1.04f, 1.02f, 1.04f), 0.09f),
                        new CloudLobeDescriptor(new Vector3(-0.38f,  0.24f, -0.20f), 0.27f, new Vector3(0.98f, 0.96f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.40f,  0.26f,  0.20f), 0.27f, new Vector3(0.98f, 0.96f, 0.98f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.08f, -0.06f, -0.38f), 0.25f, new Vector3(0.98f, 0.94f, 0.96f), 0.08f),
                        new CloudLobeDescriptor(new Vector3( 0.14f,  0.02f,  0.40f), 0.24f, new Vector3(0.98f, 0.94f, 0.96f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.54f,  0.06f,  0.12f), 0.22f, new Vector3(0.96f, 0.92f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.52f,  0.08f, -0.08f), 0.22f, new Vector3(0.96f, 0.92f, 0.96f), 0.07f),
                        // Dramatic flared anvil cauliflower canopy
                        new CloudLobeDescriptor(new Vector3(-0.52f,  0.50f,  0.10f), 0.28f, new Vector3(1.16f, 0.84f, 1.06f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.00f,  0.54f,  0.00f), 0.31f, new Vector3(1.20f, 0.88f, 1.12f), 0.10f),
                        new CloudLobeDescriptor(new Vector3( 0.54f,  0.52f, -0.08f), 0.29f, new Vector3(1.18f, 0.84f, 1.06f), 0.09f),
                        new CloudLobeDescriptor(new Vector3( 0.06f,  0.52f,  0.42f), 0.25f, new Vector3(1.08f, 0.82f, 1.02f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.08f,  0.50f, -0.40f), 0.25f, new Vector3(1.08f, 0.82f, 1.02f), 0.08f),
                        new CloudLobeDescriptor(new Vector3(-0.74f,  0.46f, -0.10f), 0.21f, new Vector3(1.02f, 0.82f, 0.98f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.74f,  0.48f,  0.14f), 0.21f, new Vector3(1.02f, 0.82f, 0.98f), 0.07f),
                        new CloudLobeDescriptor(new Vector3(-0.34f,  0.58f,  0.30f), 0.20f, new Vector3(0.98f, 0.88f, 0.96f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.34f,  0.58f, -0.28f), 0.20f, new Vector3(0.98f, 0.88f, 0.96f), 0.07f),
                        // Overshooting sunlit cauliflower dome peaks
                        new CloudLobeDescriptor(new Vector3(-0.14f,  0.72f,  0.06f), 0.22f, new Vector3(1.04f, 0.94f, 1.02f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.22f,  0.70f, -0.08f), 0.20f, new Vector3(1.02f, 0.92f, 1.00f), 0.07f),
                        new CloudLobeDescriptor(new Vector3( 0.04f,  0.84f,  0.00f), 0.16f, new Vector3(0.98f, 0.96f, 0.98f), 0.06f),
                    }
                }
            };
        }
    }
}
