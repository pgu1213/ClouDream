Shader "Hidden/ProbeCloudField"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 5.0
            // z-up world. Hero SDF baked in hero-local space (units ~ 12 wide).
            Texture3D<float> _SDF; Texture3D<float> _SDFLo; SamplerState s_linear_clamp_sampler;
            float4 _BMin, _BMax, _CamPos, _CamF, _CamR, _CamU, _SunL, _SunC, _AmbUp, _AmbDn, _SkyHor, _SkyZen, _SkySun, _ExtRGB;
            float4 _P0, _P1, _P2, _P3, _PPos;
            float _TanHalf, _Aspect, _Sigma, _Soft, _MaxSteps, _MinStep, _AmbK, _Exposure, _FlipY, _G;
            float _SeaMode, _SeaCell, _SeaStretch, _SeaSquash, _BelowK, _PuffSize, _PuffSize2, _SMin, _SMax, _SeaScale, _SeaCov, _Cell, _Occupancy, _SeaZ, _SeaAmp, _SeaPuff, _UseSea, _UseTowers, _LodDist, _Mode, _Debug, _FarT, _Seed, _SunTaps, _Floor, _FloorZ, _Ramp6;
            float4 _P4, _P5, _PPos2;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(float4 v : POSITION, float2 uv : TEXCOORD0) { v2f o; o.uv = uv; o.pos = float4(uv * 2 - 1, 0.5, 1); o.pos.y *= _FlipY; return o; }

            float2 h22(float2 p) { float3 q = frac(float3(p.xyx) * float3(.1031, .1030, .0973) + _Seed); q += dot(q, q.yzx + 33.33); return frac((q.xx + q.yz) * q.zy); }
            float h21(float2 p) { float3 q = frac(float3(p.xyx) * .1031 + _Seed * 0.37); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
            float vnoise(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(h21(i), h21(i + float2(1, 0)), f.x), lerp(h21(i + float2(0, 1)), h21(i + 1), f.x), f.y); }
            float h31(float3 p) { p = frac(p * .1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }
            float vnoise3(float3 p) { float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(lerp(h31(i), h31(i + float3(1,0,0)), f.x), lerp(h31(i + float3(0,1,0)), h31(i + float3(1,1,0)), f.x), f.y),
                            lerp(lerp(h31(i + float3(0,0,1)), h31(i + float3(1,0,1)), f.x), lerp(h31(i + float3(0,1,1)), h31(i + 1), f.x), f.y), f.z); }

            static float3 gRd; static float gStep; static float gSea; static float gInst;
            float HeroSDF(float3 q, float t)
            {
                float3 uvw = (q - _BMin.xyz) / (_BMax.xyz - _BMin.xyz);
                float d = (t > _LodDist) ? _SDFLo.SampleLevel(s_linear_clamp_sampler, uvw, 0) : _SDF.SampleLevel(s_linear_clamp_sampler, uvw, 0);
                float3 o = max(max(_BMin.xyz - q, q - _BMax.xyz), 0);
                return d + length(o);
            }
            // jittered-cell instancing: each cell holds <=1 hero, fully inside the cell (margin) -> own-cell lookup is conservative
            // generic jittered-cell instancing of the baked hero: one instance per cell, fully inside the cell
            float Inst(float3 p, float t, float cell, float occ, float sMin, float sMax, float zBase, float3 aniso, float seed, float covGate)
            {
                float2 c = floor(p.xy / cell); float2 r = h22(c + seed);
                float2 lp = p.xy - (c + 0.5) * cell;
                float2 edge = 0.5 * cell - abs(lp);
                float bound = max(min(edge.x, edge.y), 0) + 0.3;
                float2 ex = (sign(gRd.xy) * 0.5 * cell - lp) / (abs(gRd.xy) > 1e-5 ? gRd.xy : 1e-5);
                float exitD = max(min(abs(ex.x), abs(ex.y)), 0) + 0.02;
                float gate = 1;
                if (covGate > 0) { float2 w = ((c + 0.5) * cell) * float2(1.0, 2.0); gate = vnoise(w / _SeaScale) * 0.6 + vnoise(w / (_SeaScale * 0.43) + 7.1) * 0.4; }
                gInst = 1e5;
                if (r.x > occ || gate < covGate) { gStep = min(gStep, exitD); return bound; }
                float s = lerp(sMin, sMax, frac(r.y * 7.13));
                float3 an = aniso * float3(1.0, lerp(0.85, 1.2, frac(r.y * 3.1)), lerp(0.8, 1.2, frac(r.x * 2.7)));
                float ext = 6.1 * s * max(an.x, an.y);
                float2 off = (float2(frac(r.y * 13.7), frac(r.x * 5.3)) - 0.5) * 2.0 * max(0.5 * cell - ext - 0.3, 0);
                float3 q = float3(lp - off, p.z - (zBase + 4.75 * s * an.z));
                uint k = (uint)(frac(r.x * 91.7) * 4.0);
                q.xy = (k & 1) ? q.yx : q.xy; q.x = (k & 2) ? -q.x : q.x;
                q /= s * an;
                float d = HeroSDF(q, t) * s * min(an.x, min(an.y, an.z));
                gStep = min(gStep, min(d, exitD)); gInst = d;
                return min(d, bound);
            }
            float Towers(float3 p, float t) { return Inst(p, t, _Cell, _Occupancy, _SMin, _SMax, _SeaZ - 1.0 * _SMin, float3(1, 1, 1), 0.0, 0.0); }
            float3 h33(float3 p) { p = frac(p * float3(.1031, .1030, .0973)); p += dot(p, p.yxz + 33.33); return frac((p.xxy + p.yxx) * p.zyx); }
            float smin(float a, float b, float k) { float h = saturate(0.5 + 0.5 * (b - a) / k); return lerp(b, a, h) - k * h * (1 - h); }
            float Top(float2 xy, out float c)
            {
                float2 w = xy * float2(1.0, 2.0);
                c = vnoise(w / _SeaScale) * 0.55 + vnoise(w / (_SeaScale * 0.43) + 7.1) * 0.3 + vnoise(w / (_SeaScale * 0.17) + 3.7) * 0.15;
                return max(c - _SeaCov, 0) * _SeaAmp;
            }
            float Sea(float3 p, float t)
            {   // stratocumulus deck: coverage plates + one octave of surface spheres (puffs) + rounded Worley bumps
                float c; float th = Top(p.xy, c);
                float d = max(p.z - (_SeaZ + th), (_SeaZ - th * 0.5) - p.z) * 0.5;
                if (th <= 0) d = max(d, (_SeaCov - c) * _SeaScale * 0.25);
                if (d < 6.0 && t < _FarT * 0.6)
                {
                    float P = _PuffSize; float2 g = floor(p.xy / P); float ds = 1e5;
                    [unroll] for (int j = -1; j <= 1; j++) [unroll] for (int i = -1; i <= 1; i++)
                    {
                        float2 cc = g + float2(i, j); float3 rr = h33(float3(cc, 17.0));
                        float2 cxy = (cc + 0.2 + 0.6 * rr.xy) * P; float r = P * lerp(0.45, 0.85, rr.z);
                        float cz = _SeaZ + th - r * 0.55;
                        float k = (th > 0.3) ? 1.0 : 0.0;
                        ds = min(ds, lerp(1e5, length(float3(p.xy - cxy, (p.z - cz) * 1.25)) - r, k));
                    }
                    d = smin(d, ds * 0.8, P * 0.2);
                    if (d < 1.5 && t < _FarT * 0.3)
                    {   // small rounded bumps: inverted Worley F1 (convex cells, not ridged value noise)
                        float3 q = p / _PuffSize2; float3 gq = floor(q); float f1 = 9;
                        [unroll] for (int z = 0; z <= 1; z++) [unroll] for (int y = 0; y <= 1; y++) [unroll] for (int x = 0; x <= 1; x++)
                        {
                            float3 cc = gq + float3(x, y, z) - (frac(q) < 0.5 ? 1 : 0) * 0; float3 o = cc + h33(cc);
                            f1 = min(f1, length(q - o));
                        }
                        d -= (0.55 - f1) * _PuffSize2 * _SeaPuff;
                    }
                }
                return d;
            }
            float SDF(float3 p, float t)
            {
                float d = 1e5;
                if (_UseTowers > 0.5) d = Towers(p, t);
                gSea = 1e5;
                if (_UseSea > 0.5)
                {
                    if (_SeaMode < 0.5) { gSea = Sea(p, t); d = min(d, gSea); }
                    else
                    {   // two stacked fields of flattened hierarchical clouds (upper: coverage-gated, lower: dense filler)
                        float gs = gStep; gStep = 1e5;
                        float d1 = Inst(p, t, _SeaCell, 0.97, 0.8, 1.35, _SeaZ - 1.5, float3(_SeaStretch, 1.0, _SeaSquash), 11.0, _SeaCov);
                        float d2 = Inst(p, t, _SeaCell * 1.37, 0.97, 1.0, 1.5, _SeaZ - 6.5, float3(_SeaStretch, 1.0, _SeaSquash * 0.8), 23.0, 0.0);
                        gSea = gStep; gStep = gs; d = min(d, min(d1, d2));
                    }
                }
                return d;
            }
            float SoftAt(float t) { return _Soft * min(1.0 + t / 60.0, 2.5); }
            float Dens(float d, float t) { return saturate(0.5 - d / SoftAt(t)); }
            float HG(float c, float g) { float g2 = g * g; return (1 - g2) / (12.566 * pow(max(1e-4, 1 + g2 - 2 * g * c), 1.5)); }
            float3 Sky(float3 rd)
            {
                float up = saturate(rd.z * 2.2 + 0.08);
                float3 c = lerp(_SkyHor.rgb, _SkyZen.rgb, sqrt(up));
                if (rd.z < 0) c = lerp(_SkyHor.rgb, _AmbUp.rgb * _BelowK, saturate(-rd.z * 6.0));
                float cs = saturate(dot(rd, _SunL.xyz));
                c += _SkySun.rgb * (pow(cs, 24.0) * 0.35 + pow(cs, 3000.0) * 20.0);
                return c;
            }
            float3 ACES(float3 x) { return saturate((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14)); }
            float3 Ramp(float x)
            {
                float3 c = lerp(_P0.rgb, _P1.rgb, smoothstep(_PPos.x, _PPos.y, x));
                c = lerp(c, _P2.rgb, smoothstep(_PPos.y, _PPos.z, x));
                if (_Ramp6 < 0.5) return lerp(c, _P3.rgb, smoothstep(_PPos.z, _PPos.w, x));
                c = lerp(c, _P3.rgb, smoothstep(_PPos.z, _PPos.w, x));
                c = lerp(c, _P4.rgb, smoothstep(_PPos.w, _PPos2.x, x));
                return lerp(c, _P5.rgb, smoothstep(_PPos2.x, _PPos2.y, x));
            }
            float4 frag(v2f i) : SV_Target
            {
                float2 ndc = i.uv * 2 - 1;
                float3 rd = normalize(_CamF.xyz + ndc.x * _TanHalf * _CamR.xyz + ndc.y * _TanHalf / _Aspect * _CamU.xyz);
                float3 ro = _CamPos.xyz;
                float3 bg = Sky(rd);
                // slab of the cloud layer
                float zlo = _SeaZ - 0.5 * _SeaAmp - 8.0, zhi = _SeaZ + 10.25 * _SMax + 2.0;
                float ta = (zlo - ro.z) / rd.z, tb = (zhi - ro.z) / rd.z;
                float tn = max(0, min(ta, tb)), tf = min(max(ta, tb), _FarT);
                if (abs(rd.z) < 1e-5) { tn = 0; tf = (ro.z > zlo && ro.z < zhi) ? _FarT : -1; }
                float3 L = 0; float T = 1; float steps = 0; float keySum = 0, ambSum = 0, wSum = 0; float tHit = _FarT;
                float cosT = dot(rd, _SunL.xyz);
                if (tf > tn)
                {
                    float t = tn; gRd = rd;
                    [loop] for (int s = 0; s < (int)_MaxSteps && t < tf; s++)
                    {
                        steps += 1;
                        float3 p = ro + rd * t; gStep = 1e5; float d = SDF(p, t); float sd = (_UseTowers > 0.5) ? min(gStep, gSea) : d;
                        float sw = SoftAt(t); float ms = _MinStep * (1.0 + t / 40.0);
                        if (d > sw) { t += max(max(d, sd) - 0.5 * sw, ms); continue; }
                        float rho = Dens(d, t) * _Sigma;
                        if (rho > 1e-3)
                        {
                            tHit = min(tHit, t);
                            float tau = 0, lt = 0.04, ls = 0.08;
                            [loop] for (int k = 0; k < (int)_SunTaps; k++) { tau += Dens(SDF(p + _SunL.xyz * lt, t), t) * _Sigma * ls; lt += ls; ls *= 2.0; }
                            float3 tauRGB = tau * _ExtRGB.rgb;
                            float3 sunS = 0; float a = 1, b = 1, c = 1;
                            [unroll] for (int o = 0; o < 4; o++) { float ph = lerp(HG(cosT, _G * c), HG(cosT, -0.25 * c), 0.35); sunS += a * ph * exp(-tauRGB * b); a *= 0.78; b *= 0.2; c *= 0.5; }
                            float occl = exp(-max(0, -d) * _AmbK);
                            float upk = saturate((p.z - (_SeaZ - 0.5 * _SeaAmp)) / (10.0 * _SMax));
                            float3 amb = lerp(_AmbDn.rgb, _AmbUp.rgb, upk) * occl;
                            float3 S = rho * (_SunC.rgb * sunS + amb);
                            float Tr = exp(-rho * ms);
                            float wgt = T * (1 - Tr);
                            L += T * (S - S * Tr) / rho;
                            keySum += wgt * dot(sunS, float3(0.3, 0.5, 0.2)) * 12.566; ambSum += wgt * occl * upk; wSum += wgt;
                            T *= Tr;
                            if (T < 0.02) break;
                        }
                        t += ms;
                    }
                }
                float fog = 1 - exp(-tHit / (_FarT * 0.55));          // aerial perspective toward horizon colour
                float A = 1 - T;
                float3 cloud;
                if (_Mode < 0.5)
                {   // physical-ish: unpremultiplied radiance -> ACES (display-linear)
                    float3 rad = A > 1e-4 ? L / A : 0;
                    cloud = pow(ACES(rad * exp2(_Exposure)), 1.0 / 2.2); cloud = pow(cloud, 2.2);
                }
                else
                {   // art-directed: physical light key -> measured palette ramp (gradient map)
                    float key = wSum > 1e-4 ? keySum / wSum : 0; float ak = wSum > 1e-4 ? ambSum / wSum : 0;
                    float x = saturate(1 - exp(-key * exp2(_Exposure)) + 0.08 * ak);
                    cloud = Ramp(x);
                    if (_Debug > 1.5) return float4(x, A, 0, 1);
                }
                float3 sky = bg;                                       // concept sky colours, display-linear
                if (_Floor > 0.5 && rd.z < 0)
                {   // Lost Skies style CloudFloor: opaque art-directed deck below the cumulus layer, mottled, fogged to horizon
                    float tF = (_FloorZ - ro.z) / rd.z; float2 fp = (ro + rd * tF).xy;
                    float m = vnoise(fp * 0.035) * 0.6 + vnoise(fp * 0.11) * 0.4;
                    float3 fc = Ramp(lerp(_PPos.x, _PPos.z, saturate(m * 1.2 - 0.1)));
                    sky = lerp(fc, _SkyHor.rgb, saturate(1 - exp(-tF / (_FarT * 0.35))));
                }
                float3 col = lerp(sky, cloud, A);
                col = lerp(col, _SkyHor.rgb, fog * A * 0.8);
                col = pow(saturate(col), 1.0 / 2.2);
                if (_Debug > 0.5 && _Debug < 1.5) return float4(steps / _MaxSteps, 1 - T, 0, 1);
                return float4(col, A);
            }
            ENDHLSL
        }
    }
}
