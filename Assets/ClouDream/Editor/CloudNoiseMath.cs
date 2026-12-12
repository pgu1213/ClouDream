using UnityEngine;

namespace ClouDream.Editor
{
    /// <summary>
    /// Deterministic, tileable 3D and 2D procedural noise and painterly pattern generators
    /// used by ClouDreamTextureBaker.
    /// </summary>
    public static class CloudNoiseMath
    {
        public static int Mod(int a, int m)
        {
            int r = a % m;
            return r < 0 ? r + m : r;
        }

        public static uint Hash3(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)seed * 374761393u;
                h ^= (uint)x * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= (uint)y * 2246822519u;
                h = (h ^ (h >> 15)) * 3266489917u;
                h ^= (uint)z * 668265263u;
                h ^= h >> 16;
                return h;
            }
        }

        public static Vector3 Hash3ToVec01(int x, int y, int z, int seed)
        {
            uint h = Hash3(x, y, z, seed);
            float rx = (h & 0x3FFu) / 1023f;
            float ry = ((h >> 10) & 0x3FFu) / 1023f;
            float rz = ((h >> 20) & 0x3FFu) / 1023f;
            return new Vector3(rx, ry, rz);
        }

        public static float Hash3ToSigned(int x, int y, int z, int seed)
        {
            uint h = Hash3(x, y, z, seed);
            return ((h & 0xFFFFu) / 32767.5f) - 1f;
        }

        private static float Smooth5(float t)
        {
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        /// <summary>
        /// Tileable 3D value-gradient noise in [-1, 1] with exact period wrapping.
        /// </summary>
        public static float TileableValueNoise3D(float u, float v, float w, int period, int seed)
        {
            float px = u * period;
            float py = v * period;
            float pz = w * period;

            int ix = Mathf.FloorToInt(px);
            int iy = Mathf.FloorToInt(py);
            int iz = Mathf.FloorToInt(pz);

            float fx = px - ix;
            float fy = py - iy;
            float fz = pz - iz;

            float sx = Smooth5(fx);
            float sy = Smooth5(fy);
            float sz = Smooth5(fz);

            int x0 = Mod(ix, period);
            int y0 = Mod(iy, period);
            int z0 = Mod(iz, period);
            int x1 = Mod(ix + 1, period);
            int y1 = Mod(iy + 1, period);
            int z1 = Mod(iz + 1, period);

            float c000 = Hash3ToSigned(x0, y0, z0, seed);
            float c100 = Hash3ToSigned(x1, y0, z0, seed);
            float c010 = Hash3ToSigned(x0, y1, z0, seed);
            float c110 = Hash3ToSigned(x1, y1, z0, seed);
            float c001 = Hash3ToSigned(x0, y0, z1, seed);
            float c101 = Hash3ToSigned(x1, y0, z1, seed);
            float c011 = Hash3ToSigned(x0, y1, z1, seed);
            float c111 = Hash3ToSigned(x1, y1, z1, seed);

            float x00 = Mathf.Lerp(c000, c100, sx);
            float x10 = Mathf.Lerp(c010, c110, sx);
            float x01 = Mathf.Lerp(c001, c101, sx);
            float x11 = Mathf.Lerp(c011, c111, sx);

            float y0v = Mathf.Lerp(x00, x10, sy);
            float y1v = Mathf.Lerp(x01, x11, sy);

            return Mathf.Lerp(y0v, y1v, sz);
        }

        /// <summary>
        /// Tileable 3D inverted Worley cellular distance (1 - F1), ideal for cauliflower lobe bumps.
        /// Returns value in [0, 1] where 1 is the bulbous center of a lobe and 0 is the crevice.
        /// </summary>
        public static float TileableWorley3D(float u, float v, float w, int cells, int seed)
        {
            float px = u * cells;
            float py = v * cells;
            float pz = w * cells;

            int ix = Mathf.FloorToInt(px);
            int iy = Mathf.FloorToInt(py);
            int iz = Mathf.FloorToInt(pz);

            float minDistSq = 4f;

            for (int dz = -1; dz <= 1; dz++)
            {
                int nz = iz + dz;
                int wz = Mod(nz, cells);
                for (int dy = -1; dy <= 1; dy++)
                {
                    int ny = iy + dy;
                    int wy = Mod(ny, cells);
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = ix + dx;
                        int wx = Mod(nx, cells);

                        Vector3 jitter = Hash3ToVec01(wx, wy, wz, seed);
                        float cx = nx + 0.12f + 0.76f * jitter.x;
                        float cy = ny + 0.12f + 0.76f * jitter.y;
                        float cz = nz + 0.12f + 0.76f * jitter.z;

                        float ddx = cx - px;
                        float ddy = cy - py;
                        float ddz = cz - pz;
                        float dSq = ddx * ddx + ddy * ddy + ddz * ddz;
                        if (dSq < minDistSq)
                        {
                            minDistSq = dSq;
                        }
                    }
                }
            }

            // Hemispherical cauliflower dome profile: broad convex puff apex, crisp pinched crease valley
            return Mathf.Clamp01(Mathf.Sqrt(Mathf.Max(0f, 1f - minDistSq * 0.94f)));
        }

        /// <summary>
        /// Multi-octave tileable cauliflower Worley-FBM in [0, 1].
        /// </summary>
        public static float TileableWorleyFbm3D(float u, float v, float w, int baseCells, int octaves, int seed)
        {
            float sum = 0f;
            float amp = 0.56f;
            float norm = 0f;
            int cells = baseCells;

            for (int o = 0; o < octaves; o++)
            {
                float worley = TileableWorley3D(u, v, w, cells, seed + o * 7919);
                // Slightly round the lobe crests for plump cumulus domes
                float plump = Mathf.Sqrt(Mathf.Clamp01(worley));
                sum += plump * amp;
                norm += amp;
                amp *= 0.48f;
                cells *= 2;
            }

            return norm > 0f ? Mathf.Clamp01(sum / norm) : 0f;
        }

        /// <summary>
        /// Tileable 3D billow FBM in [0, 1] for soft density modulation.
        /// </summary>
        public static float TileableBillowFbm3D(float u, float v, float w, int basePeriod, int octaves, int seed)
        {
            float sum = 0f;
            float amp = 0.55f;
            float norm = 0f;
            int period = basePeriod;

            for (int o = 0; o < octaves; o++)
            {
                float n = TileableValueNoise3D(u, v, w, period, seed + o * 3571);
                float billow = 1f - Mathf.Abs(n);
                sum += billow * amp;
                norm += amp;
                amp *= 0.5f;
                period *= 2;
            }

            return norm > 0f ? Mathf.Clamp01(sum / norm) : 0f;
        }

        /// <summary>
        /// Divergence-free 3D curl noise vector normalized roughly to [-1, 1] per component.
        /// </summary>
        public static Vector3 TileableCurl3D(float u, float v, float w, int period, int seed)
        {
            const float eps = 1f / 128f;

            float n1_dy = (TileableValueNoise3D(u, v + eps, w, period, seed + 101) - TileableValueNoise3D(u, v - eps, w, period, seed + 101)) / (2f * eps);
            float n1_dz = (TileableValueNoise3D(u, v, w + eps, period, seed + 101) - TileableValueNoise3D(u, v, w - eps, period, seed + 101)) / (2f * eps);

            float n2_dx = (TileableValueNoise3D(u + eps, v, w, period, seed + 202) - TileableValueNoise3D(u - eps, v, w, period, seed + 202)) / (2f * eps);
            float n2_dz = (TileableValueNoise3D(u, v, w + eps, period, seed + 202) - TileableValueNoise3D(u, v, w - eps, period, seed + 202)) / (2f * eps);

            float n3_dx = (TileableValueNoise3D(u + eps, v, w, period, seed + 303) - TileableValueNoise3D(u - eps, v, w, period, seed + 303)) / (2f * eps);
            float n3_dy = (TileableValueNoise3D(u, v + eps, w, period, seed + 303) - TileableValueNoise3D(u, v - eps, w, period, seed + 303)) / (2f * eps);

            // curl(P1, P2, P3)
            Vector3 curl = new Vector3(
                n3_dy - n2_dz,
                n1_dz - n3_dx,
                n2_dx - n1_dy
            );

            // Scale down so typical magnitude stays comfortably within [-1, 1]
            float scale = 1f / Mathf.Max(2f, period * 1.4f);
            return new Vector3(
                Mathf.Clamp(curl.x * scale, -1f, 1f),
                Mathf.Clamp(curl.y * scale, -1f, 1f),
                Mathf.Clamp(curl.z * scale, -1f, 1f)
            );
        }

        /// <summary>
        /// True 2D tileable smooth value noise in [0, 1] with exact integer period wrapping (zero Z-slice averaging).
        /// </summary>
        public static float TileableValueNoise2D(float u, float v, int period, int seed)
        {
            float px = u * period;
            float py = v * period;

            int ix = Mathf.FloorToInt(px);
            int iy = Mathf.FloorToInt(py);

            float fx = px - ix;
            float fy = py - iy;

            float sx = Smooth5(fx);
            float sy = Smooth5(fy);

            int x0 = Mod(ix, period);
            int y0 = Mod(iy, period);
            int x1 = Mod(ix + 1, period);
            int y1 = Mod(iy + 1, period);

            float c00 = Hash3ToSigned(x0, y0, 0, seed) * 0.5f + 0.5f;
            float c10 = Hash3ToSigned(x1, y0, 0, seed) * 0.5f + 0.5f;
            float c01 = Hash3ToSigned(x0, y1, 0, seed) * 0.5f + 0.5f;
            float c11 = Hash3ToSigned(x1, y1, 0, seed) * 0.5f + 0.5f;

            float x0v = Mathf.Lerp(c00, c10, sx);
            float x1v = Mathf.Lerp(c01, c11, sx);
            return Mathf.Lerp(x0v, x1v, sy);
        }

        /// <summary>
        /// True 2D tileable inverted Worley dome [0, 1] for crisp cauliflower island shelves.
        /// </summary>
        public static float TileableWorley2D(float u, float v, int cells, int seed)
        {
            float px = u * cells;
            float py = v * cells;

            int ix = Mathf.FloorToInt(px);
            int iy = Mathf.FloorToInt(py);

            float minDistSq = 4f;
            for (int dy = -1; dy <= 1; dy++)
            {
                int ny = iy + dy;
                int wy = Mod(ny, cells);
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = ix + dx;
                    int wx = Mod(nx, cells);

                    Vector3 jitter = Hash3ToVec01(wx, wy, 0, seed);
                    float cx = nx + 0.14f + 0.72f * jitter.x;
                    float cy = ny + 0.14f + 0.72f * jitter.y;

                    float ddx = cx - px;
                    float ddy = cy - py;
                    float dSq = ddx * ddx + ddy * ddy;
                    if (dSq < minDistSq)
                    {
                        minDistSq = dSq;
                    }
                }
            }

            return Mathf.Clamp01(Mathf.Sqrt(Mathf.Max(0f, 1f - minDistSq * 1.15f)));
        }

        public static float TileableFbm2D(float u, float v, int basePeriod, int octaves, int seed)
        {
            float sum = 0f;
            float amp = 0.55f;
            float norm = 0f;
            int p = basePeriod;
            for (int o = 0; o < octaves; o++)
            {
                float n = TileableValueNoise2D(u, v, p, seed + o * 1993);
                sum += n * amp;
                norm += amp;
                amp *= 0.5f;
                p *= 2;
            }
            return norm > 0f ? Mathf.Clamp01(sum / norm) : 0.5f;
        }

        /// <summary>
        /// Anisotropic painterly gouache brush-stroke mask [0..1] for crisp silhouette erosion.
        /// </summary>
        public static float SamplePainterlyBrush2D(float u, float v, int seed)
        {
            float warpU = TileableFbm2D(u, v, 4, 3, seed + 17) - 0.5f;
            float warpV = TileableFbm2D(u, v, 4, 3, seed + 53) - 0.5f;

            float su = u + warpU * 0.09f;
            float sv = v + warpV * 0.05f;

            float streak = TileableValueNoise2D(su, sv * 2f, 10, seed + 111);
            float fineDab = TileableWorley2D(su, sv, 14, seed + 223);
            float microBristle = TileableValueNoise2D(su, sv * 4f, 24, seed + 337);

            float combined = streak * 0.44f + fineDab * 0.40f + microBristle * 0.16f;
            return Mathf.SmoothStep(0.24f, 0.76f, combined);
        }

        /// <summary>
        /// Raw sweeping lower cloud-floor field (before empirical [0..1] stretch in Baker).
        /// Uses integer-aligned diagonal shear so all 4 tile edges wrap seamlessly.
        /// </summary>
        public static void SampleLowerDeckRaw2D(float u, float v, int seed, out float ribbonShape, out float worleyBillow)
        {
            float diagU = u + v;
            float diagV = v - u;

            float warpX = (TileableFbm2D(diagU, diagV, 2, 3, seed + 41) - 0.5f) * 0.28f;
            float warpY = (TileableFbm2D(diagU, diagV, 2, 3, seed + 79) - 0.5f) * 0.20f;

            float macroField = TileableFbm2D(diagU + warpX, diagV * 2f + warpY, 2, 4, seed + 13);
            float w0 = TileableWorley2D(diagU + warpX * 0.5f, diagV + warpY * 0.5f, 4, seed + 97);
            float w1 = TileableWorley2D(diagU + warpX * 0.5f, diagV + warpY * 0.5f, 8, seed + 197);
            worleyBillow = w0 * 0.65f + w1 * 0.35f;
            ribbonShape = macroField * 0.66f + worleyBillow * 0.34f;
        }

        /// <summary>
        /// Raw broad graphic cirrus ribbon field (before empirical [0..1] stretch in Baker).
        /// Integer-periodic so all 4 edges tile seamlessly.
        /// </summary>
        public static void SampleUpperCirrusRaw2D(float u, float v, int seed, out float broadRibbon, out float fineStreak)
        {
            float diagU = u + v;
            float diagV = v;

            float flowWarp = (TileableFbm2D(diagU, diagV, 2, 3, seed + 501) - 0.5f) * 0.25f;
            float macro = TileableFbm2D(diagU + flowWarp, diagV * 2f, 2, 4, seed + 613);
            fineStreak = TileableFbm2D(diagU + flowWarp, diagV * 3f, 4, 3, seed + 727);
            broadRibbon = macro * 0.64f + fineStreak * 0.36f;
        }
    }
}
