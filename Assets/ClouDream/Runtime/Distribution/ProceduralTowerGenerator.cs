using System;
using System.Collections.Generic;
using ClouDream.Core;
using UnityEngine;

namespace ClouDream.Runtime.Distribution
{
    /// <summary>
    /// Procedural cumulus tower & hierarchical multi-lobe generator.
    /// Produces organic, non-repetitive towering spires, billowing islands, wide lower banks,
    /// and companion satellite puffs aligned with prevailing sky wind shear.
    /// </summary>
    public static class ProceduralTowerGenerator
    {
        public static CloudTowerDescriptor CreateTower(
            int towerId,
            Vector2 xzPosition,
            CloudTowerArchetypeId archetype,
            float uniformScaleMultiplier,
            FlightCorridorField.Sample corridorSample,
            CloudSystemConfig config,
            uint deterministicHash,
            List<CloudLobeDescriptor> customLobeSink,
            bool generateCustomLobes)
        {
            CloudArchetypeDefinition def = CloudArchetypeLibrary.GetArchetype(archetype);

            float r0 = HashToFloat01(deterministicHash ^ 0x9E3779B9u);
            float r1 = HashToFloat01(deterministicHash ^ 0x85EBCA6Bu);
            float r2 = HashToFloat01(deterministicHash ^ 0xC2B2AE35u);
            float r3 = HashToFloat01(deterministicHash ^ 0x27D4EB2Fu);
            float r4 = HashToFloat01(deterministicHash ^ 0x165667B1u);

            // Balanced organic variation around already-broadened CloudArchetypeLibrary proportions
            float widthJitter = Mathf.Lerp(0.84f, 1.12f, r0);
            float heightJitter = Mathf.Lerp(0.86f, 1.16f, r1);
            float depthJitter = Mathf.Lerp(0.84f, 1.10f, r2);

            Vector3 scale = new Vector3(
                def.defaultScale.x * uniformScaleMultiplier * widthJitter,
                def.defaultScale.y * uniformScaleMultiplier * heightJitter,
                def.defaultScale.z * uniformScaleMultiplier * depthJitter);

            // Compute altitude relative to multi-strata bounds
            float lowerDeckY = config != null ? config.lowerDeckAltitude : -150f;
            float baseMinY = config != null ? config.cumulusBaseAltitude : -10f;
            float maxAltY = config != null ? config.cumulusMaxAltitude : 460f;

            float centerY = ComputeStrataAltitude(archetype, scale.y, lowerDeckY, baseMinY, maxAltY, r3, corridorSample.rimWallBoost);

            // Align wind shear gently along global wind direction with organic scatter
            Vector3 windDir3 = config != null ? config.GetNormalizedWindDirection() : new Vector3(0.84f, 0f, 0.54f);
            Vector2 wind2D = new Vector2(windDir3.x, windDir3.z).normalized;
            float yawRad = r4 * Mathf.PI * 2f;

            // Convert world wind shear into tower-local rotated XZ space so towers lean coherently downwind
            float shearMag = archetype == CloudTowerArchetypeId.LeaningColumn
                ? Mathf.Lerp(0.11f, 0.18f, r1)
                : Mathf.Lerp(0.03f, 0.10f, r1);

            float cosY = Mathf.Cos(-yawRad);
            float sinY = Mathf.Sin(-yawRad);
            Vector2 localWindShear = new Vector2(
                wind2D.x * cosY + wind2D.y * sinY,
                -wind2D.x * sinY + wind2D.y * cosY) * shearMag;

            float baseFlatness = GetArchetypeBaseFlatness(archetype, r2);
            float detailAmp = Mathf.Lerp(0.92f, 1.14f, r0);
            float warmthVar = Mathf.Lerp(-0.75f, 0.75f, r3);

            int customStart = -1;
            int customCount = 0;

            if (generateCustomLobes && customLobeSink != null && def.lobes != null && def.lobes.Length > 0)
            {
                customStart = customLobeSink.Count;
                AppendPerturbedLobes(def.lobes, deterministicHash, customLobeSink);
                customCount = customLobeSink.Count - customStart;
            }

            return new CloudTowerDescriptor
            {
                id = towerId,
                worldPosition = new Vector3(xzPosition.x, centerY, xzPosition.y),
                scale = scale,
                yawRadians = yawRad,
                windShear = localWindShear,
                archetype = archetype,
                seed = HashToFloat01(deterministicHash ^ 0x517CC1B7u),
                baseFlatness = baseFlatness,
                detailAmplitude = detailAmp,
                densityScale = 1.0f,
                warmthVariation = warmthVar,
                customLobeStart = customStart,
                customLobeCount = customCount
            };
        }

        public static CloudTowerArchetypeId ChooseArchetype(FlightCorridorField.Sample sample, uint hash)
        {
            float r = HashToFloat01(hash ^ 0x7F4A7C15u);

            // Corridor rim walls favor dramatic vertical cathedral spires & grand pillars
            if (sample.rimWallBoost > 0.42f)
            {
                if (r < 0.28f) return CloudTowerArchetypeId.CathedralSpire;
                if (r < 0.52f) return CloudTowerArchetypeId.GrandPillar;
                if (r < 0.68f) return CloudTowerArchetypeId.TwinCrown;
                if (r < 0.82f) return CloudTowerArchetypeId.LeaningColumn;
                if (r < 0.92f) return CloudTowerArchetypeId.BillowingIsland;
                return CloudTowerArchetypeId.WideBank;
            }

            // Dense deep cloud regions favor broad banks, anvil landmarks, and towering pillars
            if (sample.macroDensity > 0.58f)
            {
                if (r < 0.22f) return CloudTowerArchetypeId.AnvilTower;
                if (r < 0.44f) return CloudTowerArchetypeId.GrandPillar;
                if (r < 0.62f) return CloudTowerArchetypeId.CathedralSpire;
                if (r < 0.78f) return CloudTowerArchetypeId.WideBank;
                if (r < 0.90f) return CloudTowerArchetypeId.TwinCrown;
                return CloudTowerArchetypeId.LeaningColumn;
            }

            // Open basin edges favor sculpted floating islands & wide banks
            if (r < 0.34f) return CloudTowerArchetypeId.BillowingIsland;
            if (r < 0.58f) return CloudTowerArchetypeId.WideBank;
            if (r < 0.78f) return CloudTowerArchetypeId.CathedralSpire;
            if (r < 0.90f) return CloudTowerArchetypeId.CompanionPuff;
            return CloudTowerArchetypeId.TwinCrown;
        }

        private static float ComputeStrataAltitude(
            CloudTowerArchetypeId archetype,
            float halfHeight,
            float lowerDeckY,
            float baseMinY,
            float maxAltY,
            float rand01,
            float rimBoost)
        {
            // Keep crowns safely below maxAltY and bases anchored near or cleanly above lowerDeckY
            float minCenterForDeck = lowerDeckY + halfHeight * 0.64f;
            float maxCenterForCeiling = Mathf.Max(minCenterForDeck + 20f, maxAltY - halfHeight * 0.85f);

            switch (archetype)
            {
                case CloudTowerArchetypeId.WideBank:
                    // Hugs and emerges smoothly from the lower sweeping cloud-floor deck
                    return Mathf.Lerp(lowerDeckY + halfHeight * 0.45f, baseMinY + halfHeight * 0.40f, rand01);

                case CloudTowerArchetypeId.BillowingIsland:
                    // Floats mid-air cleanly above the deck like Image 2's islands
                    return Mathf.Lerp(Mathf.Max(baseMinY + 55f, minCenterForDeck + 35f), maxCenterForCeiling * 0.78f, rand01);

                case CloudTowerArchetypeId.CompanionPuff:
                    // Floats mid-canopy beside larger towers
                    return Mathf.Lerp(baseMinY + 75f, maxCenterForCeiling * 0.82f, rand01);

                case CloudTowerArchetypeId.AnvilTower:
                    return Mathf.Lerp(minCenterForDeck + 10f, maxCenterForCeiling, 0.35f + 0.55f * rand01);

                default:
                    // CathedralSpire, GrandPillar, TwinCrown, LeaningColumn
                    float rimLift = rimBoost * 28f;
                    return Mathf.Clamp(
                        Mathf.Lerp(minCenterForDeck, minCenterForDeck + 105f, rand01) + rimLift,
                        minCenterForDeck - 10f,
                        maxCenterForCeiling);
            }
        }

        private static float GetArchetypeBaseFlatness(CloudTowerArchetypeId archetype, float rand01)
        {
            switch (archetype)
            {
                case CloudTowerArchetypeId.WideBank:
                    return Mathf.Lerp(0.45f, 0.68f, rand01);
                case CloudTowerArchetypeId.BillowingIsland:
                    return Mathf.Lerp(0.18f, 0.36f, rand01);
                case CloudTowerArchetypeId.CompanionPuff:
                    return Mathf.Lerp(0.05f, 0.18f, rand01);
                default:
                    return Mathf.Lerp(0.28f, 0.50f, rand01);
            }
        }

        private static void AppendPerturbedLobes(
            CloudLobeDescriptor[] sourceLobes,
            uint seedHash,
            List<CloudLobeDescriptor> sink)
        {
            for (int i = 0; i < sourceLobes.Length; i++)
            {
                CloudLobeDescriptor lobe = sourceLobes[i];
                uint h = MixHash(seedHash, (uint)(i * 73 + 19));

                float jx = (HashToFloat01(h ^ 0x1111u) - 0.5f) * 0.11f;
                float jy = (HashToFloat01(h ^ 0x2222u) - 0.5f) * 0.08f;
                float jz = (HashToFloat01(h ^ 0x3333u) - 0.5f) * 0.11f;
                float jr = Mathf.Lerp(0.90f, 1.12f, HashToFloat01(h ^ 0x4444u));

                lobe.localPosition += new Vector3(jx, jy, jz);
                lobe.radius *= jr;
                sink.Add(lobe);
            }
        }

        public static uint MixHash(uint a, uint b)
        {
            uint x = a ^ (b + 0x9E3779B9u + (a << 6) + (a >> 2));
            x ^= x >> 16;
            x *= 0x85EBCA6Bu;
            x ^= x >> 13;
            x *= 0xC2B2AE35u;
            x ^= x >> 16;
            return x;
        }

        public static float HashToFloat01(uint h)
        {
            return (h & 0x00FFFFFFu) / 16777215f;
        }
    }
}
