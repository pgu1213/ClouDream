Shader "Hidden/ClouDream/Column"
{
    HLSLINCLUDE
    #pragma target 5.0
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/RenderPass/CustomPass/CustomPassCommon.hlsl"

    Texture3D<float> _NearField, _FarField;
    Texture3D<float4> _Brush;
    SamplerState sampler_Brush, sampler_LinearClamp;
    Texture2D<float4> _ColumnTrace, _RampA, _RampB;
    float4 _ColumnEye, _ColumnWind, _OutputSize, _ViewForward, _BoundsKm;
    float4 _SkyTop, _SkyMid, _SkyHorizon, _SkySun, _SunDirCloud;
    float _ThemeBlend, _Dusk;
    float4 _MarchSize, _GridKm, _TraceTexel, _LatticeShift;
    float4 _Clearings[8];
    int _Technique, _ClearingCount;
    Texture3D<float2> _Geography;
    Texture3D<float> _UltraField;
    float4 _GeoBoxMin, _GeoBoxInv, _GeoShift;
    float _FarReach, _FarCeiling;

    float3 Ray(float2 pixel)
    {
        PositionInputs p = GetPositionInput(pixel, _OutputSize.zw, .5, UNITY_MATRIX_I_VP, UNITY_MATRIX_V);
        return -GetWorldSpaceNormalizeViewDir(p.positionWS);
    }

    float SceneRange(float2 pixel, float3 ray)
    {
        float raw = LoadCameraDepth((uint2)pixel);
        return raw == UNITY_RAW_FAR_CLIP_VALUE ? 64 :
            min(63, .001 * LinearEyeDepth(raw, _ZBufferParams) / max(.001, dot(ray, _ViewForward.xyz)));
    }

    float4 Brush(float3 p)
    {
        return _Brush.SampleLevel(sampler_Brush, p, 0) - .5;
    }

    #ifdef CLOUD_GEOGRAPHY
    // Fixed geography in world km. The weather may not enter the clearance, whose
    // border is warped and rounded in the bake. Authored banks join smoothly and
    // keep the same sculpting.
    float Geography(float3 p, float d)
    {
        float3 g = (p + _GeoShift.xyz - _GeoBoxMin.xyz) * _GeoBoxInv.xyz;
        [branch] if (all(g == saturate(g)))
        {
            float2 v = _Geography.SampleLevel(sampler_LinearClamp, g, 0);
            d = max(d, v.y);
            float h = saturate(.5 + .5 * (v.x - d) / .3);
            d = lerp(v.x, d, h) - .3 * h * (1 - h);
        }
        return d;
    }

    // 1 while the far tier owns everything past 31 km, 0 once its reach has
    // shrunk to 31.5 km near the district edge. Ramps both tiers together, so
    // neither the reach gate nor the variant switch outside the box can pop.
    float FarBlend()
    {
        return saturate((_FarReach - 31.5) * .25);
    }

    // Per-sample fade of the detailed tier over 21-31 km. The far tier supplies
    // exactly the visible opacity this gives up.
    float NearFade(float t)
    {
        return 1 - FarBlend() * smoothstep(21, 31, t);
    }
    #endif

    float Macro(float3 p, float t)
    {
        float a = smoothstep(3.2, 5.65, t);
        float d = 0;
        [branch] if (a < 1) d = _NearField.SampleLevel(sampler_Brush, p / _GridKm.x, 0);
        [branch] if (a > 0) d = lerp(d, _FarField.SampleLevel(sampler_Brush, p / _GridKm.y, 0), a);
        #ifdef CLOUD_GEOGRAPHY
        d = Geography(p, d);
        #endif
        return d;
    }

    // The 0.83 km puffs and 0.31 km shoulders shared by every tier, including
    // the light gradients. Unchanged within 10 km. Farther out the shoulders
    // only render as grain and pitted erosion, so they taper and the lit lobes
    // stay connected. Symmetric, so mean edges, windows and rims stay put.
    float Erosion(float billow, float shoulder, float t)
    {
        return .70 * billow + .31 * (1 - .4 * smoothstep(10, 31, t)) * shoulder;
    }

    float Sculpt(float3 p, float t, float d)
    {
        float4 billow = Brush(p * .15);
        float3 q = p + billow.yzw * .21;
        float4 w = Brush(q.zxy * .398);
        d += _BoundsKm.w * Erosion(billow.x, w.x, t);
        float3 r = q + w.yzw * .05;
        float b = Brush(r.yzx * 1.05).x;
        // Retire each small octave smoothly before it breaks up during flight.
        // The 18 m billows disappear sooner than the 46 m shoulders. The 120 m
        // relief halves by 31 km, where the far tier has none.
        float relief = (.112 - .043 * smoothstep(3,18,t)) * (1 - .5 * smoothstep(10,31,t)) * b;
        [branch] if (t < 14)
            relief += .042 * Brush(r * 2.73).x * (1 - smoothstep(3,14,t));
        [branch] if (t < 6)
            relief += .015 * Brush(r.zxy * 7.12).x * (1 - smoothstep(1.6,6,t));
        return d + _BoundsKm.w * relief;
    }

    float Distance(float3 p)
    {
        float t = length(p - _ColumnEye.xyz);
        return Sculpt(p, t, Macro(p, t));
    }

    float LowFrequency(float3 p, bool full)
    {
        if (full) return Distance(p);
        float t = length(p - _ColumnEye.xyz);
        float4 billow = Brush(p * .15);
        float3 q = p + billow.yzw * .21;
        return Macro(p,t) + _BoundsKm.w * Erosion(billow.x, Brush(q.zxy * .398).x, t);
    }

    float3 Gradient(float3 p, float w, bool full)
    {
        float2 k = float2(1,-1);
        float3 g = k.xyy * LowFrequency(p + k.xyy*w,full) + k.yyx * LowFrequency(p + k.yyx*w,full)
                 + k.yxy * LowFrequency(p + k.yxy*w,full) + k.xxx * LowFrequency(p + k.xxx*w,full);
        return g * rsqrt(max(1e-9, dot(g,g)));
    }

    // Spans of drier air bend through the core. Everything lives in weather
    // space, including the small scallops on the edge of the thicker folds.
    float CoreGap(float3 p)
    {
        float4 flow = Brush(p.zxy * .104);
        float3 q = p + .34 * flow.yzw;
        q.y += .21 * flow.x;
        float4 bank = Brush(q * float3(.155,.30,.178));
        float4 wisp = Brush(q.yzx * .62 + .13 * bank.yzw);
        float4 curl = Brush(q.zxy * 1.37 + .18*wisp.yzw);
        return .105*curl.x + .60 * bank.x + .34 * wisp.x + .19 * flow.z + .24 * bank.w + .10 * wisp.z;
    }

    float InteriorLight(float3 p, float3 ray, float3 sun, float spread)
    {
        float gap = CoreGap(p);
        float nearSun = CoreGap(p + sun*.087);
        float farSun = CoreGap(p + sun*.28);
        float sky = CoreGap(p + float3(0,.18,0));
        float open = smoothstep(-.18,.14, sky);
        float rim = smoothstep(-.036,.104, nearSun-gap + .26*farSun);
        rim = lerp(rim, smoothstep(-.115,.21,nearSun-gap + .26*farSun), spread);
        float access = smoothstep(-.17,.18, .65*nearSun + .35*farSun);
        float back = pow(saturate(dot(ray,sun)), 4);
        float shade = .026 + .114*open + .08*ray.y;
        return shade + .15*access + .51*rim*(.31+.69*access)
            + (.065+.19*access)*back + .085*Brush(p*1.05).z;
    }

    // The cloud shell receives a strong graphic terminator. Inside it, the
    // sun is attenuated along the cone, instead of lighting a solid normal.
    float ShellLight(float3 p, float3 ray, float t, float d, float mist, bool full, out float4 transport)
    {
        float3 sun = _SunDirCloud.xyz;
        // The shell already traverses the sunlight cone. Also accumulate
        // optical thickness and keep directional data for the vapour pass.
        transport = 0;
        float shadow = 0;
        float stepKm = .045;
        [unroll] for (int i = 0; i < 8; i++)
        {
            float3 tap = p + stepKm * sun;
            float height = !full && i >= 5 ? Macro(tap,length(tap - _ColumnEye.xyz)) :
                LowFrequency(tap,full || i < 2);
            if (!full && i < 7)
            {
                float width = .072 + .29 * stepKm;
                transport.x += (1 - smoothstep(-width,width,height)) * (i < 3 ? .34 : .17);
            }
            shadow += saturate(.46 - (height - max(0,d)) / (stepKm * .79 + .03)) * (i < 4 ? .21 : .14);
            stepKm *= 1.86;
        }
        float back = pow(saturate(dot(ray, sun)), 5);
        // A diffuse halo, patches of cooler vapour and a warm forward glow.
        // All variation is advected with the weather, even in a whiteout.
        float4 vapour = Brush(p * 1.3);
        float light = exp2(-2.9 * shadow);
        float veil = .349 + .083*ray.y + .098*vapour.y - .10*vapour.x
                   + (.57 + .38*back) * light + .12*back;
        // The shell normal has no contribution deep inside a cloud.
        float key = veil;
        [branch] if (d > -.13)
        {
            float3 coarse = Gradient(p, .188 + .006*t, false);
            float3 fine = Gradient(p, .015 + .00165 * t, true);
            // Suppress a flipped micro-normal before it can turn one pixel
            // from a sunlit plane into a dark pit on the next frame.
            float variance = saturate(.5 - .5*dot(fine,coarse));
            float weight = (.46 - .18*smoothstep(2,18,t)) * (1 - .62*variance*variance);
            float3 n = normalize(lerp(coarse, fine, weight) + .0001);
            float facing = dot(n, sun);
            float direct = facing * .54 + .28 - shadow * .91;
            // The projected footprint includes more small folds at a distance.
            float footprint = smoothstep(.8,9,t);
            float penumbra = (.046 + .105*variance) * (.44 + footprint);
            float day = smoothstep(.10-penumbra,.27+penumbra,direct);
            float above = LowFrequency(p + float3(0,.36,0),full);
            float skyLight = saturate(.48 + above * 1.22);
            // These normals retire at 130 m inside the shell. Fade the
            // borrowed probes before they are no longer calculated.
            transport.yzw = float3(above, dot(coarse,sun), saturate(-dot(n,ray))) *
                (1 - smoothstep(.065,.13,-d));
            float open = saturate(.31 + .34 * n.y - shadow * .21 + .34 * skyLight);
            float silver = back * (1 - abs(dot(ray,n)));
            key = lerp(.052 + .39 * open, .525 + .43 * saturate(direct) + .085 * open, day);
            key += .22 * silver + .065 * (1 - footprint) * Brush(p.yzx * 3.7).y;
            key += .094 * (skyLight - .68) + .072 * (1 - abs(dot(n,ray))) * saturate(facing + .36);
        }
        return lerp(key, veil, max(mist*.68, smoothstep(0,.13,-d)));
    }

    float _VapourAmount, _AirCount;
    float4 _VapourDrift, _VapourDirection;
    float4 _AirKeys[16]; // altitude, edge width, scattering, wisp contrast

    float3 AirAt(float y)
    {
        if (_AirCount < 1) return 1;
        float4 a = _AirKeys[0];
        [loop] for (int i = 1; i < (int)_AirCount; i++)
        {
            float4 b = _AirKeys[i];
            if (y < b.x) return lerp(a.yzw, b.yzw, smoothstep(a.x, max(a.x + .001, b.x), y));
            a = b;
        }
        return a.yzw;
    }

    // Light through the first folds of vapour, in the same scalar space as the palette.
    //  - Keeps part of the shell's lit caps, upper range only, so small sunlit
    //    puffs read against the lavender shade without the clay terminator.
    //  - Moves the forward/silver warmth from the whole body onto thin rims.
    //  - Adds a broad two-scale density lean along the sun for soft, deep form.
    // Exactly `shell` from t = 3 km and .27 km inside. No time or speed terms.
    float MistLight(float3 p, float3 ray, float t, float d, float mist, float shell, float3 air, float4 transport, bool full)
    {
        float3 sun = _SunDirCloud.xyz;
        float fade = (1-smoothstep(.52,3,t)) * (1-smoothstep(.09,.27,-d));
        float amount = saturate(.81*air.y) * fade * (1-.4*mist);
        float result = shell;
        [branch] if (amount > 0)
        {
           // Fold a little directional sky light through the fringe. Do not
            // light the noise sheets individually: that introduces bright stripes.
            float4 flow = Brush(p.zxy * .27);
            float4 fold = Brush((p + flow.yzw * .09) * float3(.99,1.32,1.06));
            float chord = transport.x;
            float sky = smoothstep(-.38,.36,transport.y);
            if (full)
            {
                chord = 0;
                float stepKm = .039;
                [unroll] for (int i=0; i<7; ++i)
                {
                    float3 samplePos = p + sun * stepKm;
                    float h = LowFrequency(samplePos,i<2);
                    float width = .072 + .29 * stepKm;
                    chord += (1 - smoothstep(-width,width,h)) * (i<3 ? .34 : .17);
                    stepKm *= 1.91;
                }
                sky = smoothstep(-.38,.36,LowFrequency(p + float3(0,.29,0),false));
            }
            float direct = exp2(-3.7 * chord);
            float bounce = rcp(1 + 2.1 * chord);
            float3 anti = normalize(float3(-sun.x, .45, -sun.z));
            float side = smoothstep(-.19,.21,LowFrequency(p + anti*.12,false));
            float cosSun = dot(ray,sun);
            float forward = pow(saturate(.16 / (1.36 - 1.2*cosSun)), 1.5);
            float silver = pow(saturate(cosSun),5);
            float thin = smoothstep(-.12,.11,d);

            float form = transport.z * rsqrt(.35 + transport.z*transport.z);
            float faceOn = transport.w;
            if (full)
            {
                // Density difference along the sun at 160 m and 440 m baselines. The
                // low-frequency field holds only the large puffs, so this shades their
                // far sides gently and deeply instead of faceting the small relief.
                float leanA = LowFrequency(p + sun*.08,false) - LowFrequency(p - sun*.08,false);
                float leanB = LowFrequency(p + sun*.22,false) - LowFrequency(p - sun*.22,false);
                float lean = .5 * (leanA / .16 + leanB / .44);
                form = lean * rsqrt(.35 + lean*lean);

                // Broad emergence cosine from the full sculpt: 1 face-on, 0 on a
                // silhouette. A 100 m+ baseline averages out the 18 m billows.
                float hv = .05 + .01*t;
                faceOn = saturate((LowFrequency(p - ray*hv,true) - LowFrequency(p + ray*hv,true)) / (2*hv));
            }
            float rim = (1 - faceOn) * (1 - faceOn);
            float edge = smoothstep(-.05,.12,d) * (.25 + .75*rim);

            float key = .025 + .109*sky + .042*side + .178*bounce + .414*direct
                + .09*form*(.6 + .4*direct)
                + .055*fold.y + .03*flow.x + .045*ray.y
                + .06*forward*edge + (.02 + .16*edge + .06*direct)*silver
                + .09*rim*direct*(.4 + .6*thin);
            // Keep the original warm fog close to the eye.
            float mixed = lerp(shell,key,amount);
            // Return part of the shell's lit caps where they are brighter. Only its
            // upper range (the terminator sits below ~.65), and only where this
            // transport agrees the cap is sunlit. Zero wherever mixed == shell.
            float cap = smoothstep(.62,1.08,shell) * smoothstep(.1,.6,direct);
            result = mixed + .6 * cap * max(0, shell - mixed);
        }
        return result;
    }

    float3 MistDensity_Domain(float3 q, float horizontalKm, float verticalKm, float3 seed)
    {
        float h = .125 / horizontalKm;
        return float3(q.x * h, q.y * (.125 / verticalKm), q.z * h) + seed;
    }

    float MistDensity_Profile(float s)
    {
        return smoothstep(0, 1, .5 - .5 * s);
    }

    float MistDensity_Screen(float a, float b)
    {
        return 1 - (1 - a) * (1 - b);
    }

    float MistDensity_Layer(float4 coarse, float4 detail, float detailOn, float sheetWidth,
        float fold, float erode)
    {
        float carrier  = coarse.x + .45 * detail.x * detailOn;
        float fragment = coarse.y + .55 * detail.y * detailOn + .10 * fold;
        float tear     = smoothstep(-.14, .16, coarse.z + .5 * detail.z * detailOn);
        float sheet    = 1 - smoothstep(0, sheetWidth, abs(carrier) + .5 * erode);
        float body     = smoothstep(.02 + erode, .30 + erode, fragment);
        return MistDensity_Screen(.75 * sheet, body) * tear;
    }

    // Only optical depth reaches the integrator. Keep the product intact
    // rather than splitting it into a clamped density and reciprocal scale.
    float MistDensity(float3 p, float t, float d, float soft, float mist, float3 air, float3 drift,
        float density, float extinction)
    {
        float sf     = max(soft, 1e-4);
        float floorD = -min(.125, 1.6 * sf + .025);
        float effect = (1 - smoothstep(1.15, 3, t)) * smoothstep(floorD, .4 * floorD, d);
        float amount = clamp(air.z, 0, 3);
        float result = density * extinction;
        [branch] if (effect > 0 && amount > 0)
        {
            float s     = clamp(d / sf, -4, 1);       // shell coordinate, 1 at march entry
            float lean  = clamp(d, -.5 * sf, sf);     // km. Bounded, used for the wind-drag lean
            float outer = saturate(s);
            float erode = outer * (.06 + .20 * outer);

            float  run  = length(drift.xz);
            float3 wind = _VapourDirection.xyz;
            const float3 up = float3(0, 1, 0);

            float foot      = (.004 + .00092 * t + .008 * mist) * 1.18;
            float detailOn  = smoothstep(1.8, 3.2, .050 / foot);
            float bristleOn = smoothstep(1.8, 3.2, .042 / foot);

            float4 region = Brush(MistDensity_Domain(p, .80, .55, float3(.17, .61, .29)));
            float shed    = lerp(.35, 1, smoothstep(-.22, .18, region.z)); // how torn this bank is
            float folding = lerp(.45, 1, smoothstep(-.20, .20, region.w)); // how deeply it folds

            float3 qF   = p - drift * .035 - wind * (.35 * lean);
            float4 fold = Brush(MistDensity_Domain(qF, .16, .09, float3(.43, .07, .81)));
            float  g    = 2 * smoothstep(-.3, .3, fold.x + .35 * fold.y) - 1; // +1 ridge, -1 gap

            float rising = smoothstep(-.13, .13, region.x + .25 * fold.z);

            // Lateral sheets and upright plumes live in the moving weather field.
            float3 qL = p - drift * .14
                      - wind * (.62 * lean + .30 * region.y)
                      - up * (.012 * run + .12 * lean);
            float4 L1 = Brush(MistDensity_Domain(qL, .20, .085, float3(.71, .23, .05)));
            float4 L2 = Brush(MistDensity_Domain(qL, .09, .050, float3(.11, .89, .47)));
            float4 BL = Brush(MistDensity_Domain(qL, .24, .042, float3(.83, .51, .19)));
            float lateral = MistDensity_Layer(L1, L2, detailOn, max(.12, 1.65 * foot / .085), g, erode);

            float3 qR = p - drift * .05
                      - wind * (.18 * lean)
                      - up * (.10 * run + .55 * lean);
            float4 R1 = Brush(MistDensity_Domain(qR, .14, .34, float3(.53, .37, .91)));
            qR += float3(R1.w, .35 * R1.z, -R1.y) * .055; // the coarse plume bends its tendrils
            float4 R2 = Brush(MistDensity_Domain(qR, .050, .12, float3(.29, .13, .67)));
            float4 BR = Brush(MistDensity_Domain(qR, .042, .24, float3(.07, .79, .35)));
            float plume = MistDensity_Layer(R1, R2, detailOn, max(.12, 1.65 * foot / .14), g, erode);

            float bristle = lerp(BL.x, BR.x, rising) * bristleOn;
            float wisp = MistDensity_Screen(lateral * (1 - rising), plume * rising)
                       * max(0, 1 + 1.2 * bristle);

            float shape = amount * 1.5 / (.5 + amount); // 1 at strength 1, saturating
            float fk    = min(shape, 1.25) * folding;

            float taper = 1 - smoothstep(0, 1, s);
            float shift = .45 * shape * folding * g * taper;
            float shell = MistDensity_Profile(s - shift);

            float band  = smoothstep(-1.8, -.6, s) * (1 - smoothstep(.2, 1, s));
            float gap   = smoothstep(.1, .75, -g) * band;
            float ridge = smoothstep(.1, .75,  g) * band;
            shell *= (1 - .6 * fk * gap) * (1 + .35 * fk * ridge);

            float halo = .5 * min(shape, 1.25) * smoothstep(-.45, .35, s);
            shell *= (1 - halo) + halo * 1.7 * wisp;

            float vapour = .55 * amount * shed * wisp
                         * smoothstep(-1.1, -.15, s) * (1 - smoothstep(.05, 1, s))
                         * (1 - .5 * fk * gap);

            // Preserve the channels between billows. A thin fold transmits
            // more than the dense shell even when both occupy the same distance.
            extinction *= lerp(1, .56 + .21*mist, effect);
            // Keep the front translucent; let only broken wisps project beyond
            // the dense part. This prevents filling every gap with uniform haze.
            shell *= 1 - .72 * smoothstep(.04,.65,s);
            vapour *= .72;
            result = extinction * lerp(density, shell + air.y * vapour, effect);
        }
        return result;
    }

    float LightKey(float3 p, float3 ray, float t, float d, float mist, bool full)
    {
        // The same transition controls lighting and extinction. Deep in a
        // bank, skip the exterior shadow cone and the two normal estimates.
        float inside = smoothstep(.125, .31, -d);
        float key = 0;
        [branch] if (inside < 1)
        {
            float4 transport;
            key = ShellLight(p,ray,t,d,mist,full,transport);
            [branch] if (t < 3 && _Technique == 2 && _VapourAmount > 0)
                key = lerp(key, MistLight(p,ray,t,d,mist,key,AirAt(p.y),transport,full), _VapourAmount);
        }
        [branch] if (inside > 0)
        {
            float spread = _Technique == 2 ? _VapourAmount * (1 - smoothstep(.12,.54,t)) : 0;
            key = lerp(key,InteriorLight(p,ray,_SunDirCloud.xyz,spread),inside);
        }
        return key;
    }

    // Separate weighted samples keep thin vapour in front of a distant
    // wall without shading hundreds of nearly identical density samples.
    float LayerLight(float3 layer, float3 eye, float3 ray)
    {
        float key = 0;
        [branch] if (layer.z > .003)
        {
            float2 td = layer.xy / max(.0001,layer.z);
            float mist = _Technique == 1 ? 1 : 1 - smoothstep(.12, .96, td.x);
            key = LightKey(eye + ray*td.x,ray,td.x,td.y,mist,false)*layer.z;
            #ifdef CLOUD_GEOGRAPHY
            key *= NearFade(td.x);
            #endif
        }
        return key;
    }

    #ifdef CLOUD_GEOGRAPHY
    // Far tier inside the authored district. Coarse weather (0.95 km) and the fixed
    // geography continue the trace from 21 km to _FarReach. It crossfades with the
    // detailed march over 21-31 km and fades before its own end.
    float FarShape(float3 p)
    {
        float4 billow = Brush(p * .15);
        float3 q = p + billow.yzw * .21;
        float d = Geography(p, _UltraField.SampleLevel(sampler_Brush, p / _GridKm.z, 0));
        float t = length(p - _ColumnEye.xyz);
        return d + _BoundsKm.w * Erosion(billow.x, Brush(q.zxy * .398).x, t);
    }

    // The shell lighting of the near tier with fewer, wider taps.
    float FarKey(float3 p, float3 ray, float d)
    {
        float3 sun = _SunDirCloud.xyz;
        float shadow = 0, stepKm = .35;
        [unroll] for (int i = 0; i < 3; i++)
        {
            float h = FarShape(p + sun * stepKm);
            shadow += saturate(.46 - (h - max(0, d)) / (stepKm * .79 + .03)) * .4;
            stepKm *= 2.6;
        }
        float2 k = float2(1, -1);
        float w = .5;
        float3 g = k.xyy * FarShape(p + k.xyy * w) + k.yyx * FarShape(p + k.yyx * w)
                 + k.yxy * FarShape(p + k.yxy * w) + k.xxx * FarShape(p + k.xxx * w);
        float3 n = g * rsqrt(max(1e-9, dot(g, g)));
        float facing = dot(n, sun);
        float direct = facing * .54 + .28 - shadow * .91;
        float day = smoothstep(-.05, .42, direct);
        float skyLight = saturate(.48 + FarShape(p + float3(0, .6, 0)) * 1.22);
        float open = saturate(.31 + .34 * n.y - shadow * .21 + .34 * skyLight);
        float back = pow(saturate(dot(ray, sun)), 5);
        float key = lerp(.052 + .39 * open, .525 + .43 * saturate(direct) + .085 * open, day);
        return key + .22 * back * (1 - abs(dot(ray, n))) + .094 * (skyLight - .68)
            + .072 * (1 - abs(dot(n, ray))) * saturate(facing + .36);
    }

    // Running sums of the far ray. group: (t, d, 1) * visible weight of the
    // segments since the last lighting evaluation.
    struct FarSum
    {
        float tau, alpha, moment, keySum, keyW;
        float3 group;
    };

    void FarLight(inout FarSum s, float3 eye, float3 ray, float3 g, float miss)
    {
        // Skipped lighting is renormalised, not counted as black.
        [branch] if (g.z * miss > .001)
        {
            s.keySum += g.z * FarKey(eye + ray * (g.x / g.z), ray, g.y / g.z);
            s.keyW += g.z;
        }
    }

    // Extinction (per km) varies linearly over [from, to], so opacity and depth
    // stay continuous whatever the phase of the samples.
    void FarSegment(inout FarSum s, float from, float to, float s0, float s1, float d, float blend)
    {
        float weight = s.tau * (1 - exp2(-.5 * (s0 + s1) * max(0, to - from)));
        float tm = .5 * (from + to);
        float vis = weight * blend * (1 - smoothstep(_FarReach - 12, _FarReach, tm));
        s.group += float3(tm, d, 1) * vis;
        s.alpha += vis;
        s.moment += vis * tm;
        s.tau -= weight;
    }

    // near: the detailed march, already faded per sample. Its remaining
    // visibility (1 - near.y) includes the foreground and is all this tier may
    // fill, so a volume both tiers see is counted once. The crossfade and the
    // ceiling thin the extinction, so a faded sample hides nothing behind it and
    // a coarse coastline nearer or farther than the detailed one still fills.
    // The reach fade stays a surface fade, so the far end cannot form a rim.
    float4 AddFar(float4 near, float3 eye, float3 ray, float2 layer, float cutoff)
    {
        float t = max(21, max(0, min(layer.x, layer.y)));
        float end = min(min(_FarReach, near.w), max(layer.x, layer.y));
        // An upward ray leaves this tier's medium at the ceiling.
        if (ray.y > 0) end = min(end, (_FarCeiling - eye.y) / ray.y);
        float miss = 1 - near.y, stop = cutoff / miss, blend = FarBlend();
        FarSum s = (FarSum)0;
        s.tau = 1;
        const float soft = .25;
        // Segments since the entry of the current shell.
        int seg = 0;
        // clear*: last sample in open air. last*: last sample inside the shell,
        // with its extinction; lastT < 0 while the ray is in open air. Inside
        // the shell the final sample lands exactly on the scene, layer exit,
        // ceiling or reach.
        float clearT = t, clearD = soft, hitT = end;
        float lastT = -1, lastD = 0, lastS = 0;
        [loop] for (int i = 0; i < 160 && s.tau > stop && (t < end || (lastT >= 0 && lastT < end)); i++)
        {
            float3 p = eye + t * ray;
            // The tier covers the district's cloud layer up to a world altitude.
            if (p.y > _FarCeiling && ray.y >= 0) break;
            float d = max(FarShape(p), p.y - _FarCeiling);
            bool open = d > soft;
            // Fast in open air, a fraction of a 0.31 km cell near a surface.
            float skip = clamp((d - soft) * .5, .06 + .003 * t, 4);
            if (lastT < 0)
            {
                if (open)
                {
                    clearT = t;
                    clearD = d;
                    t = min(hitT, t + skip);
                    continue;
                }
                if (t - clearT > .04 + .002 * t)
                {
                    // Bracket the entry more closely than the finest step.
                    hitT = t;
                    t = .5 * (clearT + t);
                    continue;
                }
            }
            float sigma = open ? 0 : 6.2 * smoothstep(0, 1, .5 - d * .5 / soft) * smoothstep(21, 31, t)
                * (1 - smoothstep(_FarCeiling - 3, _FarCeiling, p.y));
            float from = lastT, to = t, s0 = lastS, dm = .5 * (lastD + d), base = t;
            if (lastT < 0)
            {
                // Anchor the entry where the field crosses the shell and step from
                // there, so samples keep their phase on the surface during flight.
                from = lerp(clearT, t, saturate((clearD - soft) / max(1e-4, clearD - d)));
                s0 = 0;
                dm = d;
                base = from;
            }
            else if (open)
            {
                // Leaving the shell: end the segment where the field crosses it.
                to = lerp(lastT, t, saturate((soft - lastD) / max(1e-4, d - lastD)));
                dm = lastD;
            }
            FarSegment(s, from, to, s0, sigma, dm, blend);
            // Light each shell in groups counted from its entry, whose steps keep
            // their phase on the surface: the short entry segment with the next
            // three (one stride from the entry plus two), then every three
            // (~0.45 km at 35 km). Never across open air: flush at the exit.
            seg = lastT < 0 ? 0 : seg + 1;
            [branch] if (open || seg == 3)
            {
                FarLight(s, eye, ray, s.group, miss);
                s.group = 0;
                seg = 0;
            }
            if (open)
            {
                lastT = -1;
                clearT = t;
                clearD = d;
                t = min(hitT, t + skip);
                continue;
            }
            hitT = end;
            lastT = t;
            lastD = d;
            lastS = sigma;
            // Fine through the shell, coarser where the bank is uniformly dense.
            float fine = .085 + .002 * t;
            t = min(end, base + clamp(fine + .5 * (-d - soft), fine, .25 + .01 * t));
        }
        // The group left at the cutoff, scene, layer exit, ceiling or reach.
        FarLight(s, eye, ray, s.group, miss);
        float add = miss * s.alpha;
        if (add < .0005 || s.keyW <= 0) return near;
        float total = near.y + add;
        return float4((near.x * near.y + s.keySum / s.keyW * add) / total, total,
            (near.z * near.y + s.moment / s.alpha * add) / total, near.w);
    }

    // near: (key, visible alpha, range, scene) of the detailed tier, faded per
    // sample. Applies the mean-range fade that remains while the far tier ramps
    // out, then lets the far tier fill the visibility left over.
    float4 WithFar(float4 near, float3 eye, float3 ray, float2 layer, bool reference)
    {
        near.y *= 1 - (1 - FarBlend()) * smoothstep(21, 31, near.z);
        float cutoff = reference ? .007 : .018;
        // Gate on the visibility left over, not on the unfaded transmittance:
        // a dense hit at 21-31 km leaves its faded share for the far tier.
        [branch] if (_FarReach > 31.5 && min(near.w, max(layer.x, layer.y)) > 21 && near.y < 1 - cutoff)
            near = AddFar(near, eye, ray, layer, cutoff);
        return near;
    }
    #endif

    float TraceScene(float2 pixel, float3 ray, bool reference)
    {
        float scene = SceneRange(pixel,ray);
        #ifdef CLOUD_CLEARINGS
        // At an island a tiny hole in a canopy can miss *every* reduced
        // depth sample. Trace through a mixed texel if the entire foreground
        // segment is in clear air. The full resolution pass still rejects
        // sky samples on geometry, including alpha-tested leaves.
        [branch] if (!reference && scene + length(_Clearings[0].xyz) < _Clearings[0].w)
        {
            // The depth pyramid can be larger than the active viewport.
            uint w, h;
            #if defined(USE_TEXTURE2D_X_AS_ARRAY)
                uint layers;
                _CameraDepthTexture.GetDimensions(w, h, layers);
            #else
                _CameraDepthTexture.GetDimensions(w, h);
            #endif
            float2 inv = rcp(float2(w,h));
            float2 extent = min(2, .5*_OutputSize.xy*_MarchSize.zw);
            float2 lo = max(1,round(pixel-extent));
            float2 hi = min(_OutputSize.xy-1,round(pixel+extent));
            float4 a = GATHER_TEXTURE2D_X(_CameraDepthTexture, sampler_LinearClamp, lo*inv);
            float4 b = GATHER_TEXTURE2D_X(_CameraDepthTexture, sampler_LinearClamp, hi*inv);
            float4 c = GATHER_TEXTURE2D_X(_CameraDepthTexture, sampler_LinearClamp, float2(lo.x,hi.y)*inv);
            float4 d = GATHER_TEXTURE2D_X(_CameraDepthTexture, sampler_LinearClamp, float2(hi.x,lo.y)*inv);
            if (any(a==UNITY_RAW_FAR_CLIP_VALUE) || any(b==UNITY_RAW_FAR_CLIP_VALUE) ||
                any(c==UNITY_RAW_FAR_CLIP_VALUE) || any(d==UNITY_RAW_FAR_CLIP_VALUE)) scene = 64;
        }
        #endif
        return scene;
    }

    // Retain the three strongest groups in depth order. Fold overflow weight
    // onto the nearest survivor without shifting it into a gap between banks.
    struct LightQueue { float3 a, b, c; };

    float Centre(float3 m) { return m.x / max(m.z,1e-7); }

    // adapt: rapid 5-row Fast intervals, whose broad near slots need a wider merge.
    void Push(inout LightQueue q, float3 m, bool adapt)
    {
        if (m.z > .003)
        {
            float3 a = q.a, b = q.b, c = q.c;
            float wm = min(min(a.z,b.z), min(c.z,m.z));
            int k = a.z == wm ? 0 : b.z == wm ? 1 : c.z == wm ? 2 : 3;
            float3 e = k == 0 ? a : k == 1 ? b : k == 2 ? c : m;
            if (k == 0) a = b;
            if (k <= 1) b = c;
            if (k <= 2) c = m;

            float te = Centre(e);
            float da = abs(Centre(a) - te), db = abs(Centre(b) - te), dc = abs(Centre(c) - te);
            float fa = (da <= db && da <= dc) ? 1 : 0;
            float fb = (fa == 0 && db <= dc) ? 1 : 0;
            // Blend adjacent folds of the same cloud. Across a gap keep the
            // centroid on the survivor and transfer only the missing weight.
            float3 absorb = adapt ? 1 - smoothstep(.13, .32, float3(da,db,dc)) :
                1 - smoothstep(.068, .14, float3(da,db,dc));
            q.a = a + fa * lerp(a * (e.z / max(a.z,1e-7)), e, absorb.x);
            q.b = b + fb * lerp(b * (e.z / max(b.z,1e-7)), e, absorb.y);
            q.c = c + (1-fa-fb) * lerp(c * (e.z / max(c.z,1e-7)), e, absorb.z);
        }
    }

    float Finish(LightQueue q, float3 eye, float3 ray, float boundary, out float frontLight)
    {
        float result = 0;
        frontLight = 0;
        [loop] for (int i = 0; i < 3; ++i)
        {
            float3 m = i == 0 ? q.a : i == 1 ? q.b : q.c;
            float light = LayerLight(m,eye,ray);
            result += light;
            if (m.x < boundary * m.z) frontLight += light;
        }
        return result;
    }

    // adapt: rapid 5-row Fast interval trace only (TraceIntervals). False everywhere else.
    float4 MarchColumn(float2 pixel, bool reference, bool compact, bool classic, bool adapt, out float3 front)
    {
        front = 0;
        float boundary = 32, lastHit = -1;
        float3 ray = Ray(pixel + _LatticeShift.xy);
        float3 eye = _ColumnEye.xyz;
        float scene = TraceScene(clamp(pixel + _LatticeShift.xy, .5, _OutputSize.xy - .5),ray,reference);
        float end = min(31,scene);
        float dy = abs(ray.y) > 1e-6 ? ray.y : 1e-6;
        float2 layer = (_BoundsKm.xy - eye.y) / dy;
        float t = max(0, min(layer.x,layer.y));
        end = min(end, max(layer.x,layer.y));
        float tau = 1, moment = 0, keySum = 0;
        float3 group = 0, pending = 0;
        LightQueue lights = (LightQueue)0;
        float slice = -1;
        float anchor = -1, last = -1;
        // The weather field is a guide, not an exact signed distance.
        // Bracket the first dense sample after each stretch of clear air.
        float clearT = t, hitT = end;
        #ifdef CLOUD_GEOGRAPHY
        float visSum = 0;
        #endif
        [loop] for (int i = 0; i < 320 && t < end && tau > (reference ? .007 : .018); i++)
        {
            float3 p = eye + t * ray;
            float d = Macro(p,t);
            float mist = _Technique == 1 ? 1 : 1 - smoothstep(.12, .96, t);
            float width = .008 + .00083 * t;
            float soft = width + .095 * mist;
            float baseSoft = soft;
            float bound = (reference ? .49 : .38) * _BoundsKm.w + baseSoft;
            if (d > bound + .1)
            {
                clearT = t;
                float skip = min(1.20, (d - bound) * (reference ? .32 : .46));
                if (compact) skip = min(1.85, .7 * (d - bound));
                t = min(hitT, t + skip);
                continue;
            }
            d = Sculpt(p,t,d);
            // Width is bounded by .042 * 1.45. Empty air needs no altitude lookup.
            bool vapourBand = _Technique == 2 && _VapourAmount > 0 && t < 3 &&
                d < baseSoft + .061;
            float3 air = 1;
            [branch] if (vapourBand)
            {
                air = AirAt(p.y);
                soft += .042 * air.x * _VapourAmount * (1 - smoothstep(.22,3,t));
            }
            #ifdef CLOUD_CLEARINGS
            // Erode the last few metres into a fixed clearance. Keep small
            // wisps on the outside, and never expose an opaque cut surface.
            [loop] for (int j = 0; j < _ClearingCount; j++)
            {
                float4 area = _Clearings[j];
                float gap = area.w - length(ray * t - area.xyz);
                float feather = clamp(area.w * .47, .08, .4);
                d = lerp(d, max(d, gap + soft), smoothstep(-feather, 0, gap));
            }
            #endif
            float stepKm = .004 + .00092*t + mist*.008;
            bool entered = _Technique == 0 ? d <= 0 : d < soft;
            if (!entered)
            {
                clearT = t;
                float skip = max(stepKm, (d - baseSoft) * (compact ? .5 : (reference ? .26 : .35)));
                t = min(hitT, t + skip);
                continue;
            }
            if (t - clearT > stepKm * (compact ? 1.1 : 1))
            {
                // Refine before accumulating opacity or illumination. Keep
                // the known hit as the upper bound if the midpoint is clear.
                hitT = t;
                t = .5 * (clearT + t);
                continue;
            }
            if (_Technique == 0)
            {
                #ifdef CLOUD_GEOGRAPHY
                return WithFar(float4(LightKey(p,ray,t,d,0,reference), NearFade(t), t, scene),
                    eye, ray, layer, reference);
                #else
                return float4(LightKey(p,ray,t,d,0,reference), 1-smoothstep(21,31,t), t, scene);
                #endif
            }
            // Accumulate only from the resolved front, then start a fresh interval.
            {
                hitT = end;
                float density = smoothstep(0,1,.5 - d*.5/soft);
                // adapt only: finer through a thin shell the eye still sees, paid
                // for in a uniform core or once the ray is mostly attenuated. The
                // entry bracket and per-step Beer-Lambert opacity are unchanged.
                // Only the near light slots below widen. No extra texture reads.
                float fine = 0, coarse = 0;
                if (adapt)
                {
                    fine = smoothstep(.5,.9,tau) * (1 - smoothstep(.8,1,density));
                    coarse = max(smoothstep(.97,1,density) * smoothstep(1.5,4,-d/soft),
                        1 - smoothstep(.1,.35,tau)) * (1 - fine);
                }
                float stride = stepKm * (compact ? 1.18 + .4 * smoothstep(.6,3,t) * (1 - .42*fine) : (reference ? 1 : 1.18));
                float4 vapour = Brush(p.zxy * 1.73);
                float extinction = lerp(68, 6.2, mist) * (1 + .76*vapour.z*mist);
                // Keep the outer silhouette intact. Let the eye see across a
                // dry pocket to the next bank, even deep inside a large front.
                [branch] if (d < -.125)
                {
                    float gap = CoreGap(p);
                    float bank = 1 - smoothstep(-.11,-.03,gap);
                    // Soften the extinction jump where the eye first meets a
                    // pocket. Keep the far bank and open channels distinct.
                    float spread = _Technique == 2 ? _VapourAmount * (1 - smoothstep(.12,.54,t)) : 0;
                    bank = lerp(bank, 1 - smoothstep(-.167,.042,gap), spread);
                    float core = .23 + 12.4 * bank * (1 + .50*vapour.z);
                    extinction = lerp(extinction,core,smoothstep(.125,.31,-d));
                }
                // The smooth interior has no hard edge. Keep the original spacing
                // at the shell, then gradually increase it inside dense banks.
                stride += min(.027,max(0,-d)*.17);
                if (compact || classic) stride *= 1 + (classic ? .20 : .9) * smoothstep(.10,.36,-d);
                stride *= 1 + .21 * coarse;
                stride = min(end - t, stride);
                float sigma = extinction * density;
                [branch] if (vapourBand && d > -.125)
                {
                    float optical = MistDensity(p,t,d,soft,mist,air,_VapourDrift.xyz,density,extinction);
                    sigma = lerp(sigma,optical,_VapourAmount);
                }
                // Lengthen only the attenuated interior. The density envelope
                // caps the step and the visible opacity budget further limits it.
                if (compact && _OutputSize.y * _MarchSize.w >= 2.5)
                {
                    float inside = smoothstep(.07,.29,-d) * smoothstep(.04,.24,t)
                                 * smoothstep(2.5,3,_OutputSize.y * _MarchSize.w);
                    float budget = .14 / max(.14,tau);
                    float hVis = -log2(max(.001,1-budget)) / max(.001,sigma);
                    float allowance = max(0,min(min(end-t,.108),hVis) - stride);
                    stride += inside * min(.7*stride,allowance);
                }
                float opacity = 1 - exp2(-sigma * stride);
                float weight = tau * opacity;
                // What this sample shows. Termination still follows the full
                // weight, so the march costs the same as before.
                float vis = weight;
                #ifdef CLOUD_GEOGRAPHY
                vis *= NearFade(t);
                visSum += vis;
                #endif
                if (reference)
                {
                    if (weight > .0001) keySum += vis * LightKey(p,ray,t,d,mist,true);
                }
                else
                {
                    // Crossfade adjacent light samples in the vapour. Moving the
                    // boundary of a hard group causes visible contour steps inside.
                    float3 sampleMoment = float3(t,d,1)*weight;
                    if (t < 1.1)
                    {
                        // adapt: half as many slots over the first 3/7 km, where a
                        // near veil would take all three queue entries and evict the
                        // rear. From there the original spacing and phase, 3 indices on.
                        float slot = adapt ? 14*t - min(3,7*t) : 14*t;
                        float current = floor(slot);
                        if (current != slice)
                        {
                            if (compact) Push(lights,group,adapt);
                            else keySum += LayerLight(group,eye,ray);
                            group = pending;
                            if (current > slice+1)
                            {
                                if (compact) Push(lights,pending,adapt);
                                else keySum += LayerLight(pending,eye,ray);
                                group = 0;
                            }
                            pending = 0;
                            slice = current;
                        }
                        group += sampleMoment * (1-frac(slot));
                        pending += sampleMoment * frac(slot);
                    }
                    else
                    {
                        // Keep isolated ridges apart. The last near sample is
                        // resolved separately when a ray crosses into the far field.
                        if (t - last > .045 || t - anchor > .051 + .023 * (1-tau))
                        {
                            if (compact) Push(lights,group,adapt);
                            else keySum += LayerLight(group,eye,ray);
                            group = 0;
                            anchor = t;
                        }
                        last = t;
                        group += sampleMoment;
                    }
                }
                // Capture the prefix before the first visible air gap. Keep
                // optical extinction and termination shared between intervals.
                if (compact && vis > .0001)
                {
                    if (boundary > 31 && tau < .99 && lastHit >= 0 &&
                        t - lastHit > .10 + .035 * lastHit)
                        boundary = .5 * (t + lastHit);
                    lastHit = t + stride;
                    if (t < boundary) front.yz += vis * float2(1, t + stride*.5);
                }
                moment += vis * (t + stride*.5);
                tau -= weight;
                t += stride;
                clearT = t;
            }
        }
        if (compact)
        {
            Push(lights,group,adapt);
            Push(lights,pending,adapt);
            keySum = Finish(lights,eye,ray,boundary,front.x);
        }
        float alpha = 1-tau;
        #ifdef CLOUD_GEOGRAPHY
        float4 result = float4(0,0,31,scene);
        if (visSum >= .0005)
        {
            float range = moment / visSum;
            if (!compact && !reference)
                keySum += LayerLight(group,eye,ray) + LayerLight(pending,eye,ray);
            result = float4(keySum / visSum, visSum, range, scene);
        }
        return WithFar(result, eye, ray, layer, reference);
        #else
        if (alpha < .0005) return float4(0,0,31,scene);
        float range = moment / alpha;
        if (!compact && !reference)
            keySum += LayerLight(group,eye,ray) + LayerLight(pending,eye,ray);
        return float4(keySum / alpha, alpha * (1-smoothstep(21,31,range)), range, scene);
        #endif
    }

    float4 Integrate(float2 pixel, bool reference, bool compact, bool classic = false)
    {
        float3 unused;
        return MarchColumn(pixel, reference, compact, classic, false, unused);
    }

    float4 Trace(Varyings input) : SV_Target
    {
        float2 pixel = input.positionCS.xy * _MarchSize.zw * _OutputSize.xy;
        float4 v = Integrate(pixel,false,false);
        v.xz *= v.y;
        return v;
    }

    float4 Reference(Varyings input) : SV_Target
    {
        float4 v = Integrate(input.positionCS.xy,true,false);
        v.xz *= v.y;
        return v;
    }

    // Interleaved reconstruction (Game quality under HDRP TAA). Each frame traces
    // one phase of the lattice into a compact target. ResolveTrace then
    // rebuilds the whole lattice from those samples and the previous lattice.
    Texture2D<float4> _Compact, _History;
    // _Interleave: phase offset on the lattice, camera travel since the last
    // frame (km), and spacing. Projection and wind-relative eye match history.
    float4 _Interleave, _CloudDelta;
    float4x4 _PreviousCloudProjection;

    Texture2D<float4> _FrontCompact, _FrontHistory;
    float _FrontValid;

    struct IntervalPair
    {
        float4 combined : SV_Target0;
        float4 front : SV_Target1;
    };

    IntervalPair TraceIntervals(Varyings input)
    {
        IntervalPair pair = (IntervalPair)0;
        // _CloudDelta.w: rows of the active lattice (6, or 5 in rapid Fast flight).
        float2 stepSize = float2(_Interleave.w,_CloudDelta.w);
        float2 site = stepSize * floor(input.positionCS.xy) + _Interleave.xy;
        if (all(site < _MarchSize.xy))
        {
            float2 pixel = (site + .5) * _MarchSize.zw * _OutputSize.xy;
            float3 first;
            // Adaptive density along the ray, on the 5-row rapid lattice only.
            bool adapt = _CloudDelta.w < 5.5;
            float4 v = MarchColumn(pixel,false,true,false,adapt,first);
            v.xz *= v.y;
            pair.combined = v;
            // The far tier is always behind the detailed interval. Account
            // for visibility fade before subtracting its foreground.
            first *= saturate(v.y / max(first.y,1e-6));
            first = min(v.xyz,first);
            if (v.y - first.y < .003) first = v.xyz;
            pair.front = float4(first,v.w);
        }
        return pair;
    }

    float4 InterleavedTrace(Varyings input) : SV_Target
    {
        float2 stepSize = float2(_Interleave.w,_CloudDelta.w);
        float2 site = stepSize * floor(input.positionCS.xy) + _Interleave.xy;
        // The last compact row or column may lack a site for this phase.
        [branch] if (any(site >= _MarchSize.xy)) return 0;
        float2 pixel = (site + .5) * _MarchSize.zw * _OutputSize.xy;
        float4 v = Integrate(pixel,false,true);
        v.xz *= v.y;
        return v;
    }

    // Clip position to the pixel convention of Ray: uv * _OutputSize is a pixel.
    float2 TraceUV(float4 clip)
    {
        float2 ndc = clip.xy / clip.w;
        #if UNITY_UV_STARTS_AT_TOP
        ndc.y = -ndc.y;
        #endif
        return .5 + .5 * ndc;
    }

    // Catmull-Rom weights of the taps at -1, 0, 1 and 2 around a fraction.
    float4 HistoryWeights(float t)
    {
        return float4(t * (-.5 + t * (1 - .5 * t)), 1 + t * t * (-2.5 + 1.5 * t),
                      t * (.5 + t * (2 - 1.5 * t)), t * t * (-.5 + .5 * t));
    }

    float4 ClassicTrace(Varyings input) : SV_Target
    {
        float2 site = 2 * floor(input.positionCS.xy) + _Interleave.xy;
        [branch] if (any(site >= _MarchSize.xy)) return 0;
        float2 pixel = (site + .5) * _MarchSize.zw * _OutputSize.xy;
        float4 v = Integrate(pixel,false,false,true);
        v.xz *= v.y;
        return v;
    }

    // rapid: 5-row Fast intervals. siteNear: 1 at this phase's sites, 0 mid-cell.
    float4 Reproject(Varyings input, bool classic, bool fresh, float3 ray, float scene,
        float tolerance, int2 size, float4 spatial, bool seen, float3 lo, float3 hi, float rmin, float rmax,
        bool rapid, float siteNear)
    {
        float range = spatial.y > .002 ? spatial.z / spatial.y : 31;
        // Rapid flight over sky. Opaque geometry keeps the shipped path.
        bool steady = rapid && scene > 63.99;

        // At rest a thin wisp may be missing from the current phase. In
        // flight release that history when the entire footprint is empty.
        float translation = _Interleave.z / max(.1, range);
        bool useHistory = !seen || ((hi.y > 0 || _Interleave.z < .003) &&
            translation < (classic ? .019 : .036));

        // Apply the unjittered projection of the stored cloud frame, even
        // when the camera is rendered more than once during a game update.
        float3 prevPoint = ray * range + _CloudDelta.xyz;
        float4 before = mul(_PreviousCloudProjection, float4(prevPoint,1));
        float2 coord = before.w > .00001 ? TraceUV(before) * _MarchSize.xy : 0;

        // History on the same surface: Catmull-Rom where all sixteen taps agree,
        // limited to the inner four against ringing, else depth-aware bilinear.
        float4 past = 0;
        float cover = 0;
        [branch] if (useHistory && all(coord > 0) && all(coord < _MarchSize.xy))
        {
            float2 q = coord - .5;
            float2 cell = floor(q);
            float2 t = q - cell;
            int2 corner = int2(cell) - 1;
            float4 wx = HistoryWeights(t.x), wy = HistoryWeights(t.y);
            float4 cubic = 0, bilinear = 0;
            float3 innerLo = 1e5, innerHi = -1e5;
            float matched = 0;
            float slack = tolerance + _Interleave.z;
            [unroll] for (int n = 0; n < 16; n++)
            {
                int2 tap = int2(n & 3, n >> 2);
                float4 h = _History.Load(int3(clamp(corner + tap, 0, size - 1), 0));
                bool same = abs(h.w - scene) < slack;
                cubic += wx[tap.x] * wy[tap.y] * h;
                matched += same ? 1 : 0;
                if (tap.x >= 1 && tap.x <= 2 && tap.y >= 1 && tap.y <= 2)
                {
                    float2 lw = lerp(1 - t, t, float2(tap - 1));
                    float weight = same ? lw.x * lw.y : 0;
                    bilinear += weight * h;
                    cover += weight;
                    innerLo = min(innerLo, h.xyz);
                    innerHi = max(innerHi, h.xyz);
                }
            }
            [branch] if (cover > 0)
            {
                past = bilinear / cover;
                if (matched > 15.5) past.xyz = clamp(cubic.xyz, innerLo, innerHi);
            }
        }
        // Only fresh samples see this surface: a disocclusion, or the sky behind
        // a moving edge. Neither does: no cloud, as in the composite. Only history
        // does: a sliver no fresh sample hits, refreshed on its next phase.
        float4 result = float4(spatial.xyz,scene);
        [branch] if (cover >= .001 && !seen)
            result = float4(max(0,past.x), saturate(past.y), max(0,past.z), scene);
        [branch] if (cover >= .001 && seen)
        {
            // Premultiplied clamp to the fresh neighbourhood. While the content is
            // nearly still reprojection is exact, so the box opens and detail finer
            // than one phase survives. Motion tightens it.
            // A volume has no single surface. Reduce reliance on a stale mean depth
            // when the eye moves a significant fraction of the visible range.
            past.z = max(0, past.z + past.y * (range - length(prevPoint)));
            float speed = length(coord - input.positionCS.xy);
            float still = 1 - smoothstep(.5, 3, speed);
            float3 margin = (hi - lo) * lerp(.25, .75, still) + float3(.012, .012, .012 * range);
            float3 held = clamp(past.xyz, lo - margin, hi + margin);
            // Confidence drops with partial surface cover, with opacity the clamp had
            // to remove, with a cloud range outside the fresh interval and with speed.
            float confidence = saturate(2 * cover) * (1 - smoothstep(.04, .25, abs(past.y - held.y)));
            [branch] if (past.y > .05 && rmin <= rmax)
            {
                float r = past.z / past.y;
                confidence *= 1 - smoothstep(.15, .5, max(rmin - r, r - rmax) / max(.1, r));
            }
            if (classic)
            {
                confidence *= 1 - .35 * smoothstep(6, 24, speed);
                confidence *= 1 - smoothstep(.001, .019, translation);
            }
            else
            {
                // Retain subpixel contrast longer when neighbouring depths agree.
                float span = max(0, rmax - rmin) / max(range, .1);
                float depthHold = 1 - smoothstep(.002, lerp(.036,.012,saturate(4*span)), translation);
                // Rapid sky: where the translation and span gates below still trust
                // the depth, screen speed alone says little about this history.
                // Speed is a length, so no screen axis is preferred.
                float penalty = .17;
                if (steady)
                    penalty = lerp(.17,.015,depthHold * (1 - smoothstep(.015,.08,_Interleave.z) *
                        smoothstep(.12,.7,span) * (1-smoothstep(1,8,range))));
                confidence *= 1 - penalty * smoothstep(6, 24, speed);
                confidence *= depthHold;
                confidence *= 1 - .85 * smoothstep(.015,.08,_Interleave.z) *
                    smoothstep(.12,.7,span) * (1-smoothstep(1,8,range));
            }
            // In a settled view, sparse neighbours do not disprove the
            // smaller features between them. Prefer true rays to interpolation
            // at this site. Gradually release the lock on motion.
            float motion = max(smoothstep(.05, 1.25, speed),smoothstep(.00025,.004,translation));
            // Rapid sky: no binary site switch, which prints the lattice. Renew
            // continuously toward each fresh site, nearly fully on the ray, keeping
            // history in proportion to its own confidence.
            float3 live = steady ? lerp(spatial.xyz,held,confidence * (1 - .96*siteNear)) :
                fresh ? spatial.xyz : lerp(spatial.xyz,held,confidence);
            float3 scale = float3(1,1,max(.1,range));
            float3 difference = spatial.xyz - past.xyz;
            float3 magnitude = max(abs(spatial.xyz),abs(past.xyz)) + .05 * scale;
            float3 discrepancy = abs(difference) / magnitude;
            float change = smoothstep(.3,.8,max(discrepancy.x,max(discrepancy.y,discrepancy.z)));
            float gain = steady ? lerp(.0003,lerp(.32,.72,change),siteNear) :
                fresh ? lerp(.32,.72,change) : .0003;
            float3 limit = magnitude * (steady ? lerp(.01,.22,siteNear) : fresh ? .22 : .01);
            float3 calm = past.xyz + clamp(gain*difference, -limit,limit);
            float3 v = lerp(calm,live,motion);
            v.z = min(v.z, max(0,v.y) * max(64,_FarReach));
            result = float4(max(0,v.x), saturate(v.y), max(0,v.z), scene);
        }
        return result;
    }

    // Each sample is a premultiplied range moment, not a surface. Partition
    // the footprint by range, then reproject the two populations separately.
    // Empty sky contributes to coverage, not to either distance estimate.
    float3 TrackBank(float4 bank, float2 squares, float3 ray, float4 direction,
                     float4 origin, float rangeMean)
    {
        float3 tracked = bank.xyz;
        float3 mean = bank.xyz / max(bank.w, 1e-5);
        float r = (bank.z + .0002 * rangeMean) / (bank.y + .0002);
        float4 clip = direction * r + origin;
        float2 coord = TraceUV(float4(clip.xyz, max(1e-5,clip.w))) * _MarchSize.xy;
        float2 edge = saturate(min(coord, _MarchSize.xy-coord));
        float support = edge.x * edge.y * saturate(bank.y * 80);
        float translation = _Interleave.z / max(.1,r);
        support *= 1 - smoothstep(.004,.041,translation);
        [branch] if (support > 0 && clip.w > 0)
        {
            float4 past = _History.SampleLevel(sampler_LinearClamp,
                clamp(coord,.5,_MarchSize.xy-.5) * _TraceTexel.xy, 0);
            float previousRange = length(ray * r + _CloudDelta.xyz);
            float gap = abs(past.z - previousRange*past.y) / max(.001,previousRange*past.y);
            float trust = support * (1-smoothstep(.10,.42,gap)) * saturate(100*(past.w-63.99));
            float2 variance = max(0, squares / max(bank.w,1e-5) - mean.xy * mean.xy);
            float2 radius = 1.55 * sqrt(variance) + .075 + .065 * mean.xy;
            float2 diff = past.xy - mean.xy;
            float2 error = abs(diff) / radius;
            trust *= 1 - smoothstep(1,3,max(error.x,error.y));
            // Retain sub-cell lighting that resolves at a consistent distance.
            // Renew it continuously towards the directly traced lattice sites.
            float delta = max(abs(diff.x),abs(diff.y));
            float feedback = lerp(.86,.68,smoothstep(.05,.28,delta));
            float2 value = mean.xy + feedback * trust * clamp(diff,-radius,radius);
            float distance = max(.001, past.z / max(.002,past.y) + r - previousRange);
            tracked = float3(value, value.y * lerp(r,distance,.75*trust)) * bank.w;
        }
        return tracked;
    }

    float3 TrackBanks(float4 nearBank, float2 nearSquares, float2 allSquares,
                      float3 current, float3 ray)
    {
        float4 farBank = max(0,float4(current,1) - nearBank);
        float4 direction = mul(_PreviousCloudProjection, float4(ray,0));
        float4 origin = mul(_PreviousCloudProjection, float4(_CloudDelta.xyz,1));
        float rangeMean = current.y > .002 ? current.z / current.y : 31;
        return TrackBank(nearBank, nearSquares, ray, direction, origin, rangeMean)
             + TrackBank(farBank, allSquares-nearSquares, ray, direction, origin, rangeMean);
    }

    // Project at each interval's own distance. For the rear interval the
    // previous prefix must be removed at the REAR coordinate, before dividing
    // by the light that got through the old foreground.
    float3 IntervalHistory(float3 value, float3 ray, float4 axis, float4 origin,
                           float2 variance, bool rear, float trust, bool rapid)
    {
        float range = value.z / max(value.y,1e-5);
        float4 clip = axis * range + origin;
        float2 coord = TraceUV(float4(clip.xyz,max(1e-5,clip.w))) * _MarchSize.xy;
        float2 edge = saturate(min(coord,_MarchSize.xy-coord));
        float confidence = edge.x * edge.y * saturate(value.y*50) * trust;
        float shift = _Interleave.z / max(.1,range);
        confidence *= 1 - smoothstep(.005,.055,shift);
        float3 updated = value;
        [branch] if (clip.w > 0 && confidence > 0)
        {
            float2 uv = clamp(coord,.5,_MarchSize.xy-.5) * _TraceTexel.xy;
            float4 a = _FrontHistory.SampleLevel(sampler_LinearClamp,uv,0);
            float3 old = a.xyz;
            confidence *= saturate((a.w - 63.99)*100);
            float prevRange = length(ray * range + _CloudDelta.xyz);
            if (rear)
            {
                float4 full = _History.SampleLevel(sampler_LinearClamp,uv,0);
                old = max(0,full.xyz-a.xyz) / max(.025,1-a.y);
                // Rapid: behind a dense old veil this old rear is amplified up to
                // 1/(1-a.y), or is the veil's residue. Lean on it only where a
                // fair share got through. Where the bank was itself the old front,
                // pick below restores full trust.
                float through = rapid ? smoothstep(.12,.4,1-a.y) : smoothstep(.02,.18,1-a.y);
                // There the bank may have been the first interval, alone or in
                // front of a farther one. Take that prefix where its depth agrees
                // and the subtraction does not. Premultiplied, nothing in front.
                float alone = saturate(50*a.y) * (1 - smoothstep(.1,.35,
                    abs(a.z - prevRange*a.y) / max(.001,prevRange*a.y)));
                float apart = through * (1 - smoothstep(.1,.35,
                    abs(old.z - prevRange*old.y) / max(.001,prevRange*old.y)));
                float pick = alone * (1 - apart);
                old = lerp(old,a.xyz,pick);
                through = lerp(through,1,pick);
                confidence *= through;
            }
            float gap = abs(old.z - prevRange * old.y) / max(.001,prevRange*old.y);
            // Separate angular motion from distance uncertainty. The
            // derivative of projection with respect to log(range) follows
            // directly from P(r) = (r*axis + origin). No extra projections.
            float2 angular = TraceUV(float4(axis.xyz,max(1e-5,axis.w))) * _MarchSize.xy;
            float sensitivity = length(coord-angular) * abs(range*axis.w / clip.w);
            float previous = old.z / max(.001,old.y);
            float px = sensitivity * abs(log(max(.001,previous)/max(.001,prevRange)));
            float valid = 1 - smoothstep(.8,2.5,px);
            confidence *= valid * (1 - smoothstep(.2,.8,gap));
            float uncertainty = saturate(.125*sensitivity + 1-valid);
            float2 radius = .09 + .07*value.xy + 1.7*sqrt(variance);
            float2 delta = old.xy - value.xy;
            float2 error = abs(delta) / radius;
            // Clip along a single segment in premultiplied light and opacity,
            // so the result lies between the two observations in both.
            float excess = max(error.x,error.y);
            float clipT = rcp(max(1,excess));
            confidence *= lerp(1,clipT,uncertainty) * (1-smoothstep(1.15,3,excess));
            float distance = max(0,old.z/max(.002,old.y) + range-prevRange);
            updated.xy += (.945 - .28*uncertainty)*confidence*delta;
            updated.z = updated.y * lerp(range,distance,.72*confidence);
        }
        return updated;
    }

    // first splits the current column. base is the front value to track, and
    // trust how far that front may lean on its own history.
    float3 TrackIntervals(float3 first, float3 base, float3 combined, float3 ray, float2 squares,
                          float trust, out float3 prefix, bool rapid)
    {
        float4 axis = mul(_PreviousCloudProjection,float4(ray,0));
        float4 origin = mul(_PreviousCloudProjection,float4(_CloudDelta.xyz,1));
        float2 variance = max(0,squares-combined.xy*combined.xy);
        prefix = IntervalHistory(base,ray,axis,origin,variance,false,trust,rapid);
        float3 rear = max(0,combined-first);
        [branch] if (rear.y > .002)
        {
            rear /= max(.001,1-first.y);
            rear = IntervalHistory(rear,ray,axis,origin,variance,true,1,rapid) * saturate(1-prefix.y);
        }
        return prefix + rear;
    }

    float4 Reconstruct(Varyings input, bool classic, bool intervals, out float4 nextFront)
    {
        nextFront = 0;
        int2 site = int2(input.positionCS.xy);
        int2 phase = int2(_Interleave.xy);
        // Half-cell bias keeps floor exact at integer multiples, including
        // a negative coordinate along the first row or column.
        float2 stepSize = classic ? float2(2,2) : float2(_Interleave.w,_CloudDelta.w);
        float2 inv = rcp(stepSize);
        float2 delta = site - phase;
        float2 k0 = floor((delta + .5) * inv);
        float2 f = (delta - k0 * stepSize) * inv;
        bool fresh = all(f == 0);
        float4 result = 0;
        [branch] if (fresh && classic && _Interleave.z > .008)
        {
            result = _Compact.Load(int3(k0,0));
        }
        else
        {
            float2 pixel = input.positionCS.xy * _MarchSize.zw * _OutputSize.xy;
            float3 ray = Ray(pixel + _LatticeShift.xy);
            float scene = TraceScene(clamp(pixel + _LatticeShift.xy, .5, _OutputSize.xy - .5),ray,false);
            float tolerance = max(.003,.04*scene);
            int2 size = int2(_MarchSize.xy);
            float rmin = 1e5, rmax = -1e5;
            float3 lo = 1e5, hi = -1e5;
            bool seen = false;
            float4 spatial = 0;
            float3 banks = 0;
            float3 first = 0, trackedFirst = 0, frontBase = 0;
            float mixed = 0, split = 0;
            float layered = 0;
            // Rapid 5-row Fast intervals only. siteNear: 1 on this phase's rays,
            // 0 mid-cell, for Reproject.
            bool rapid = intervals && _CloudDelta.w < 5.5;
            float siteNear = rapid ? pow(saturate(abs(1-2*f.x) * abs(1-2*f.y)), 3) : 0;
            if (classic)
            {
                int2 odd = (site - phase) & 1;

                // Fresh samples nearby: the two across an odd axis, three along an even
                // one. Only those that see the same surface take part.
                int2 base = (site - phase - odd) >> 1;
                float4 tent = 0, wide = 0;
                float tentW = 0, wideW = 0;
                [unroll] for (int j = 0; j < 9; j++)
                {
                    int2 i = int2(j % 3, j / 3);
                    if ((i.x == 2 && odd.x == 1) || (i.y == 2 && odd.y == 1)) continue;
                    int2 k = base + i - 1 + odd;
                    int2 at = 2 * k + phase;
                    if (any(at < 0) || any(at >= size)) continue;
                    int2 off = abs(at - site);
                    float4 s = _Compact.Load(int3(k,0));
                    if (abs(s.w - scene) >= tolerance * (.5 + .5 * max(off.x, off.y))) continue;
                    // Bilinear on the compact grid, and a wider fallback.
                    float a = (2 - off.x) * (2 - off.y);
                    float b = (3 - off.x) * (3 - off.y);
                    tent += a * s;
                    tentW += a;
                    wide += b * s;
                    wideW += b;
                    lo = min(lo, s.xyz);
                    hi = max(hi, s.xyz);
                    if (s.y > .02)
                    {
                        rmin = min(rmin, s.z / s.y);
                        rmax = max(rmax, s.z / s.y);
                    }
                }
                seen = wideW > 0;
                spatial = tentW > 0 ? tent / tentW : (seen ? wide / wideW : (float4)0);
            }
            else
            {
                float2 kMax = floor((_MarchSize.xy - .5 - phase) * inv);
                float4 acc = 0;
                float wSum = 0;
                float2 tight = 0;
                float4 front = 0;
                float2 frontSq = 0, totalSq = 0;
                float invRangeMass = 0;
                // Tighten the tent gently to avoid excessive contrast loss in flight.
                // Not on the rapid 5-row Fast lattice: its denser rows already keep
                // the contrast, and a positive smoothstep share flattens each cell's
                // middle between rays into a measured horizontal grid. There a
                // negative share instead: weight slope 1.145 at each ray and .93
                // mid-cell, so a lone site's spike falls off sooner. Still monotonic,
                // continuous and exact at both rays. Uniform per frame, so it is
                // chosen once outside the loop.
                float tighten = rapid ? -.145 : .28;
                float2 weightCoord = lerp(f, smoothstep(0,1,f), tighten);
                [unroll] for (int i = 0; i < 4; ++i)
                {
                    float2 e = float2(i & 1, i >> 1);
                    float2 k = k0 + e;
                    bool valid = all(min(k, kMax - k) >= 0);
                    float4 sampleValue = _Compact.Load(int3(clamp(k, 0, max(kMax,0)), 0));
                    float2 b = abs(1 - e - weightCoord);
                    // Never substitute an island for missing sky or vice versa.
                    bool ok = valid && abs(sampleValue.w - scene) < tolerance;
                    float w = ok ? b.x * b.y + 1e-4 : 0;
                    acc += sampleValue * w;
                    if (intervals)
                    {
                        float3 lead = _FrontCompact.Load(int3(clamp(k, 0, max(kMax,0)), 0)).xyz;
                        first += lead * w;
                        float2 amounts = float2(lead.y,sampleValue.y-lead.y);
                        float2 depths = float2(lead.z,sampleValue.z-lead.z) / max(.001,amounts);
                        mixed += w * smoothstep(.01,.12,min(amounts.x,amounts.y)) *
                            smoothstep(.06,.45, depths.y-depths.x);
                    }
                    // A steeper tent that still meets the next cell at its end
                    // point. Never shift a whole cell by its min/max midpoint.
                    float2 curve = abs(1 - e - smoothstep(0,1,f));
                    tight += float2(sampleValue.x,1) * (ok ? curve.x * curve.y : 0);
                    wSum += w;
                    lo = ok ? min(lo, sampleValue.xyz) : lo;
                    hi = ok ? max(hi, sampleValue.xyz) : hi;
                    float r = sampleValue.z / max(sampleValue.y, 1e-5);
                    // Continuous membership also as the fourth tap leaves the footprint.
                    float close = (1-smoothstep(1.2,5.0,r)) * saturate(50*sampleValue.y);
                    front += float4(sampleValue.xyz,1) * (w*close);
                    float2 square = sampleValue.xy * sampleValue.xy * w;
                    totalSq += square;
                    invRangeMass += w * sampleValue.y / max(.05,r);
                    frontSq += close * square;
                    bool rr = ok && sampleValue.y > .02;
                    rmin = rr ? min(rmin, r) : rmin;
                    rmax = rr ? max(rmax, r) : rmax;
                }
                seen = wSum > 0;
                spatial = acc / max(1e-5,wSum);
                // Keep the broad footprint when a close layer crosses a distant
                // one. Use the same taps for a tighter light edge in clear air.
                float travel = _Interleave.z;
                first /= max(1e-5,wSum);
                // The front value to keep. first itself stays the split of this
                // column, so smoothing the front never leaks into the rear.
                frontBase = first;
                float3 softFront = first, blur = 0;
                float3 center = spatial.xyz;
                float meanRange = spatial.z / max(.002,spatial.y);
                float4 prevDirection = mul(_PreviousCloudProjection,float4(ray,0));
                float angle = length(TraceUV(float4(prevDirection.xyz,max(.001,prevDirection.w))) * _MarchSize.xy - input.positionCS.xy);
                float rotation = smoothstep(.8,5,angle);
                float movement = max(smoothstep(.006,.025,travel),rotation);
                // E[r] E[1/r] - 1 is zero for one depth, rises when
                // near and far banks overlap and gives zero-weight taps no vote.
                float spread = meanRange * invRangeMass / max(.002,acc.y) - 1;
                float cloudy = smoothstep(.001,.09,front.w/max(wSum,1e-5));
                float mixDepth = smoothstep(.002,.08,spread);
                // A translation along the ray creates no parallax. In a banked
                // turn keep the two paths alive across short gaps in the veil.
                float lateral = length(cross(ray,_CloudDelta.xyz));
                // Rotation alone gives all depths the same screen motion.
                // Compare the transverse shift across a thin foreground bank
                // to the angular displacement, in trace pixels on each axis.
                float rotationUV = angle * _MarchSize.w;
                float relative = lateral / max(.001,rotationUV);
                float parallax = smoothstep(.003,.023,lateral) * mixDepth;
                float turn = rotation * max(cloudy,1-smoothstep(7,22,meanRange));
                float share = smoothstep(.20,1.35,relative);
                movement *= max(parallax,turn) * share;
                float nearWeight = 1 - smoothstep(1.0,4.0,meanRange);
                float separation = saturate((rmax - rmin) / max(.1,rmin));
                float fast = smoothstep(.008,.05,travel);
                // Keep the support of the foreground filter independent of
                // whether this phase also happened to hit a distant cloud.
                float softCover = intervals ? _FrontValid * smoothstep(.05,.7,mixed) *
                    (1-smoothstep(.35,1.05,first.z / max(.002,first.y))) : 0;
                float filter = fast * max(nearWeight,.28*softCover*smoothstep(2.5,3,_OutputSize.y*_MarchSize.w)) * lerp(lerp(.55,1,separation), .74, movement);
                // Rapid only: the C2 cubic over the actual current sites wherever
                // flight moves near cloud, also where filter is zero. There it leaves
                // spatial and the column untouched and only supplies the crease-free
                // softFront and the footprint's mixed support for the split. A spread
                // gate would drop it at a lone site, where the tent spread is zero.
                // Over four empty taps it stays at filter, as in C.
                float cubic = rapid ? max(filter, max(smoothstep(.004,.022,travel), rotation) *
                    smoothstep(.0005,.01,hi.y)) : 0;
                float cubicW = 0, cubicMixed = 0;
                float localVar = max(0,totalSq.x/max(wSum,1e-5) - center.x*center.x);
                float edge = lerp(smoothstep(.04,.24,hi.x-lo.x) * smoothstep(.15,.75,lo.y),
                    smoothstep(.0001,.006,localVar) * smoothstep(.25,.8,center.y),movement);
                float light = tight.x / max(.001,tight.y);
                spatial.x = lerp(spatial.x, light, edge * (1-nearWeight) * saturate(tight.y) * (1-movement));
                [branch] if (seen && scene > 63.5 && (filter > 0 || cubic > 0))
                {
                    uint cw, ch;
                    _Compact.GetDimensions(cw,ch);
                    float2 texel = rcp(float2(cw,ch));
                    float4 smoothValue = 0;
                    float3 softPrefix = 0;
                    [branch] if (rapid)
                    {
                        // The cubic B-spline over the 4x4 current sites around this
                        // pixel, exact from the same four bilinear taps. C2: no crease
                        // at a site or cell border, and narrower than the box below.
                        float2 w1 = (4 - 6*f*f + 3*f*f*f) / 6, w3 = f*f*f / 6;
                        float2 g0 = (1-f)*(1-f)*(1-f) / 6 + w1, g1 = 1 - g0;
                        float2 o0 = w1 / g0 - 1, o1 = w3 / max(1e-5,g1) + 1;
                        [unroll] for (int n = 0; n < 4; n++)
                        {
                            float2 bit = float2(n & 1, n >> 1);
                            float2 g = lerp(g0, g1, bit);
                            float2 uv = (clamp(k0 + lerp(o0, o1, bit), 0, max(kMax,0)) + .5) * texel;
                            smoothValue += g.x * g.y * _Compact.SampleLevel(sampler_LinearClamp,uv,0);
                            softPrefix += g.x * g.y * _FrontCompact.SampleLevel(sampler_LinearClamp,uv,0).xyz;
                        }
                    }
                    else
                    {
                        [unroll] for (int n = 0; n < 4; n++)
                        {
                            float2 axis = float2(n & 1, n >> 1) - .5;
                            float2 pos = clamp(k0 + f + axis * 1.25, 0, max(kMax,0));
                            smoothValue += _Compact.SampleLevel(sampler_LinearClamp,(pos + .5)*texel,0);
                            if (intervals)
                                softPrefix += _FrontCompact.SampleLevel(sampler_LinearClamp,(pos + .5)*texel,0).xyz;
                        }
                        smoothValue *= .25;
                    }
                    if (smoothValue.w > 63.99)
                    {
                        if (rapid)
                        {
                            // Front/rear mixed support of the footprint, the same
                            // measure as each tap's. Its weight fades with the gate.
                            float3 lead = min(softPrefix,smoothValue.xyz);
                            float2 amounts = float2(lead.y,smoothValue.y-lead.y);
                            float2 depths = float2(lead.z,smoothValue.z-lead.z) / max(.001,amounts);
                            cubicMixed = smoothstep(.01,.12,min(amounts.x,amounts.y)) *
                                smoothstep(.06,.45,depths.y-depths.x);
                            cubicW = saturate(4*cubic);
                        }
                        float3 unfiltered = spatial.xyz;
                        spatial.xyz = lerp(spatial.xyz,smoothValue.xyz,filter);
                        // The whole-column part, kept off the tracked intervals.
                        blur = spatial.xyz - unfiltered;
                        if (intervals)
                        {
                            float k = _FrontValid * filter * smoothstep(.05,.68,mixed) * .56;
                            // Smooth only the front. The rear keeps its own detail.
                            // Rapid: a crease-free B-spline front, already normalised.
                            // With filter zero k is zero, and it only feeds the
                            // untrackable veil rebuilt below.
                            softFront = rapid ? softPrefix : .25*softPrefix;
                            frontBase = lerp(first,softFront,k);
                        }
                    }
                }
                // Restore the broad light curvature from a bilinear cross without
                // moving alpha or the depth estimate through a foreground edge.
                [branch] if (movement > 0 && scene > 63.99 && nearWeight < 1 && edge > 0)
                {
                    uint cw, ch;
                    _Compact.GetDimensions(cw,ch);
                    float2 texel = rcp(float2(cw,ch));
                    float correction = 0;
                    [unroll] for (int n = 0; n < 4; n++)
                    {
                        float2 axis = n < 2 ? float2(1,0) : float2(0,1);
                        float2 uv = clamp(k0+f+axis*((n&1) ? -1 : 1),0,max(kMax,0));
                        float4 tap = _Compact.SampleLevel(sampler_LinearClamp,(uv+.5)*texel,0);
                        if (tap.w > 63.99) correction += (center.x-tap.x) * saturate(1-3*abs(tap.y-center.y));
                    }
                    spatial.x += .067 * movement * edge * (1-nearWeight) * clamp(correction,-.55,.55);
                }
                // The single-range path remains exact at rest and on opaque
                // silhouettes. Never borrow cloud history across the island.
                // Rapid: move about half way to the footprint's mixed support, both
                // ways. The split stays up across a crossing the sparse tent misses
                // between sites, and drops at a lone mixed site the footprint does
                // not confirm. Zero weight, and unused, everywhere else.
                float mixedSupport = mixed + .52*cubicW*(cubicMixed - mixed);
                split = intervals ? _FrontValid * (rapid ? smoothstep(.05,.76,mixedSupport) :
                    smoothstep(.05,.86,mixed)) * smoothstep(.004,.022,travel) : 0;
                float under = 1 - smoothstep(.4,1.3,first.z / max(.002,first.y));
                // A nearby veil may move further than its own width between
                // frames. Release the interval filter before it can drag a trail.
                float relativeStep = travel * first.y / max(.001,first.z);
                float frontTrack = 1 - smoothstep(.061,.141,relativeStep);
                // Such a front cannot use its own history. Where both intervals are
                // well supported, still rescue part of the rear on its own history.
                // Rapid: the crease-free B-spline softFront rebuilds such a front
                // well enough to split it from lower support, which keeps the rear
                // on its own history instead of a stale combined one.
                split *= lerp(.025,1,under) * lerp(rapid ? .607*smoothstep(.30,.88,mixedSupport) :
                    .35*smoothstep(.35,.95,mixed),1,frontTrack);
                layered = max(movement,split);
                [branch] if (layered > 0 && scene > 63.99 && wSum > .999)
                {
                    [branch] if (split < 1)
                        banks = TrackBanks(front/wSum, frontSq/wSum, totalSq/wSum, center, ray);
                    [branch] if (split > 0)
                    {
                        // Rebuild an untrackable front from this phase's broad prefix,
                        // only where that prefix lies at the same depth: never borrow
                        // an unrelated veil beside it.
                        float firstRange = first.z / max(.002,first.y);
                        float softRange = softFront.z / max(.002,softFront.y);
                        float same = 1 - smoothstep(.15,.5,abs(softRange-firstRange) / max(.05,firstRange));
                        frontBase = lerp(frontBase,softFront,(1-frontTrack)*same);
                        float3 pair = TrackIntervals(first,frontBase,center,ray,totalSq/wSum,
                            frontTrack,trackedFirst,rapid);
                        banks = lerp(banks,pair,split);
                    }
                    float2 direct = abs(1-2*f);
                    // Rapid: renew harder and over a wider area around each traced
                    // site, so a stale mixed bank cannot outlive the next ray there.
                    float renew = rapid ? lerp(.97,.86,split) * pow(direct.x*direct.y,3) :
                        lerp(.65,.31,split) * pow(direct.x*direct.y,4);
                    // Lighting corrections apply to every path. The whole-column
                    // near filter stays off the tracked intervals.
                    banks = lerp(banks,center,renew) + (spatial.xyz-center) - split*blur;
                    trackedFirst = lerp(trackedFirst,frontBase,renew);
                }
                else
                {
                    layered = 0;
                }
            }
            result = 0;
            [branch] if (layered < 1)
                result = Reproject(input,classic,fresh,ray,scene,tolerance,size,spatial,seen,lo,hi,rmin,rmax,
                    rapid,siteNear);
            [branch] if (layered > 0)
            {
                banks.y = saturate(banks.y);
                banks.z = clamp(banks.z,0,banks.y * max(64,_FarReach));
                result = lerp(result,float4(max(0,banks.x),banks.yz,scene),layered);
            }
            if (intervals)
            {
                float3 prefix = lerp(frontBase,trackedFirst,layered*split);
                // Keep the auxiliary value an actual prefix after any common
                // lighting correction or transition to the stationary filter.
                float3 limit = max(0,result.xyz);
                prefix = clamp(prefix,0,limit);
                // Temporal and spatial weights can disagree at silhouettes.
                // Collapse crossed depths or tiny residuals into one interval,
                // rather than subtracting an impossible back layer in fp16.
                if (limit.y - prefix.y < .004 || prefix.y < .001 ||
                    prefix.z * limit.y >= .997 * limit.z * prefix.y)
                    prefix = limit;
                nextFront = float4(prefix,scene);
            }
        }
        return result;
    }

    float4 ResolveTrace(Varyings input) : SV_Target
    {
        float4 unused;
        return Reconstruct(input,false,false,unused);
    }

    float4 ClassicResolve(Varyings input) : SV_Target
    {
        float4 unused;
        return Reconstruct(input,true,false,unused);
    }

    IntervalPair ResolveIntervals(Varyings input)
    {
        IntervalPair pair;
        pair.combined = Reconstruct(input,false,true,pair.front);
        return pair;
    }

    // Frame displacement of the unjittered cloud point. Both the AA footprint
    // and the motion pass must follow the wind, including an origin rebase.
    float2 CloudVelocity(float range, float3 ray)
    {
        float3 hit = GetCurrentViewPosition() + ray * (1000 * range);
        float4 a = mul(UNITY_MATRIX_UNJITTERED_VP, float4(hit,1));
        float4 b = mul(UNITY_MATRIX_PREV_VP, float4(hit - _ColumnWind.xyz,1));
        float2 velocity = a.xy / max(.001,a.w) - b.xy / max(.001,b.w);
        #if UNITY_UV_STARTS_AT_TOP
        velocity.y *= -1;
        #endif
        return clamp(velocity,-.999,.999)*.5;
    }

    // Fast only: this frame's resolved front prefix on the same lattice as
    // _ColumnTrace (premultiplied light, opacity, range). One tap per cloudy
    // sky pixel in flight chooses the range the footprint and TAA follow.
    Texture2D<float4> _ColumnFront;
    float _FrontLayer;

    float4 ReadCloud(float2 pixel, float3 ray, out float2 velocity)
    {
        float2 uv = (pixel - _LatticeShift.xy) * _OutputSize.zw;
        float2 coord = clamp(uv * _MarchSize.xy, .5, _MarchSize.xy - .5);
        float4 v = _ColumnTrace.SampleLevel(sampler_LinearClamp,coord * _TraceTexel.xy,0);
        float scene = SceneRange(pixel,ray);
        // Range whose motion the footprint and TAA follow. Negative: the mean.
        float motion = -1;
        // Restrict reconstruction to the same opaque surface. Silhouettes
        // of foliage and small islands stay at the camera's native resolution.
        [branch] if (abs(v.w - scene) > max(.002,.02*scene))
        {
            float2 p = uv * _MarchSize.xy - .5;
            int2 base = int2(floor(p));
            float2 f = frac(p);
            float4 sum = 0;
            float total = 0;
            [unroll] for (int j = 0; j < 4; j++)
            {
                int2 off = int2(j&1,j>>1);
                int2 at = clamp(base + off,0,int2(_MarchSize.xy)-1);
                float4 s = _ColumnTrace.Load(int3(at,0));
                float2 w = lerp(1-f,f,off);
                float weight = abs(s.w - scene) < max(.003,.04*scene) ? w.x*w.y : 0;
                sum += s*weight;
                total += weight;
            }
            // Thin slivers of sky may have no matching reduced sample. Search
            // one extra ring only there, rather than leaking the foreground.
            [branch] if (total < .001 && scene > 63.5)
            {
                [unroll] for (int k = 0; k < 4; ++k)
                {
                    int2 at = base + int2(k&1,k>>1)*3 - 1;
                    float4 s = _ColumnTrace.Load(int3(clamp(at,0,int2(_MarchSize.xy)-1),0));
                    if (s.w > 63.5) { sum += s; total += 1; }
                }
            }
            v = total > .001 ? sum/max(.001,total) : 0;
        }
        else
        {
            // Fast in flight, with the resolve's gate. Follow the parallax of the
            // intervals the resolve still tracks: a close front it can no longer
            // track was rebuilt smoothly without history, so the rear decides.
            float split = _FrontLayer * smoothstep(.004,.022,_Interleave.z);
            [branch] if (split > 0 && scene > 63.5 && v.y > .01)
            {
                float3 front = _ColumnFront.SampleLevel(sampler_LinearClamp,coord * _TraceTexel.xy,0).xyz;
                float3 rear = max(0,v.xyz - front);
                float rangeF = front.z / max(1e-4,front.y);
                float rangeR = max(rangeF, rear.z / max(1e-4,rear.y));
                float weightF = front.y * (1 - smoothstep(.061,.141,_Interleave.z / max(.001,rangeF)));
                float parallax = (weightF / max(.001,rangeF) + rear.y / max(.001,rangeR)) /
                    max(1e-4,weightF + rear.y);
                motion = lerp(v.z / v.y, rcp(max(1./64,parallax)),
                    split * smoothstep(.004,.03,min(front.y,rear.y)));
            }
        }
        // The footprint below changes only v.x, so one velocity serves it and
        // the output. Same range as v.z after the final division.
        velocity = CloudVelocity(motion < 0 ? v.z / max(.0001,v.y) : motion,ray);
        // Integrate a short footprint along the projected flight direction.
        // Only use rays with a clear background, never cross opaque geometry.
        // Keep depth and coverage intact so the silhouette does not trail.
        [branch] if (scene > 63.5 && v.y > .01 && _MarchSize.x < _OutputSize.x)
        {
            float2 stepPx = velocity * _MarchSize.xy;
            float speed = length(stepPx);
            float amount = smoothstep(1.25,5,speed);
            [branch] if (amount > 0)
            {
                float2 axis = stepPx / max(speed,.001);
                float2 offset = axis * (.54 + .44*amount);
                float4 a = _ColumnTrace.SampleLevel(sampler_LinearClamp,
                    clamp(coord-offset,.5,_MarchSize.xy-.5)*_TraceTexel.xy,0);
                float4 b = _ColumnTrace.SampleLevel(sampler_LinearClamp,
                    clamp(coord+offset,.5,_MarchSize.xy-.5)*_TraceTexel.xy,0);
                if (min(a.w,b.w) > 63.5)
                {
                    float mean = (a.x+b.x) / max(.001,a.y+b.y);
                    // Reprojected rear intervals already include a linear footprint.
                    // Limit the second blur to keep fine lit ridges distinct.
                    float integration = _FrontValid > 0 ? .32 : .49;
                    v.x = lerp(v.x,mean*v.y,integration*amount*saturate(a.y+b.y));
                }
            }
        }
        v.xz /= max(.0001,v.y);
        v.w = scene;
        return v;
    }

    float3 Sky(float3 ray)
    {
        float sun = saturate(dot(ray, _SunDirCloud.xyz));
        float3 sky = lerp(_SkyHorizon.rgb, _SkyMid.rgb, smoothstep(-.03,.19,ray.y));
        sky = lerp(sky, _SkyTop.rgb, smoothstep(.12,.59,ray.y));
        float3 dusk = lerp(float3(.95,.46,.17),float3(.15,.155,.25),smoothstep(-.025,.155,ray.y));
        dusk = lerp(dusk, float3(.073,.044,.092), smoothstep(.0,.39,-ray.y));
        dusk = lerp(dusk, float3(.009,.015,.047), smoothstep(.07,.39,ray.y));
        sky = lerp(sky,dusk,_Dusk * .97);
        float disk = smoothstep(.99982, .99989, sun);
        return sky + _SkySun.rgb * (.54 * pow(sun,12) + 1.65 * pow(sun,1200) + 3 * disk);
    }

    float4 Shade(float4 v, float3 ray)
    {
        float2 uv = float2(saturate(v.x),.5);
        float3 color = lerp(_RampA.SampleLevel(sampler_LinearClamp,uv,0).rgb,
                           _RampB.SampleLevel(sampler_LinearClamp,uv,0).rgb, _ThemeBlend);
        float3 sky = Sky(ray);
        // An amber scatter lobe lifts sunlit vapour where it crosses the
        // camera. Leave the saturated lavender core in the shade farther out.
        float light = smoothstep(.06,.75,v.x);
        float3 dusk = color * lerp(float3(.65,.45,.46),float3(1.31,.88,.89),light);
        float front = pow(saturate(dot(ray,_SunDirCloud.xyz)),4);
        float mist = 1 - smoothstep(.13,1.48,v.z);
        float3 glow = lerp(float3(.141,.079,.168),float3(1.45,.65,.42),saturate(1.16*v.x));
        dusk = lerp(dusk,glow,mist*.68);
        dusk += float3(.123,.028,.01) * (mist + .8*front) * saturate(v.x * 1.6);
        color = lerp(color,dusk,_Dusk);
        // Distant vapour scatters light through a wider angle than the clear
        // sky. This keeps the horizon from drawing a stripe across the banks.
        float3 haze = lerp(float3(.232,.126,.198), float3(.74,.34,.233),
            1 - smoothstep(-.025,.52,abs(ray.y+.028)));
        haze = lerp(haze,float3(.062,.055,.137),smoothstep(.04,.53,ray.y));
        haze += float3(.079,.054,.038) * front;
        float3 air = lerp(sky,haze,_Dusk * .76);
        // Beyond the detailed march (far tier only) the air thickens more slowly,
        // so distant masses keep a faint silhouette instead of a hard end.
        color = lerp(color,air,1 - exp2(-.061 * min(v.z,31) - .032 * max(0,v.z - 31)));
        if (v.w > 63.5) return float4(lerp(sky,color,v.y),1);
        return float4(color * v.y, v.y);
    }

    // Blended over the scene motion by cloud opacity (pass state).
    float4 Velocity(float4 v, float2 velocity)
    {
        if (v.y < .015) return 0;
        return float4(velocity,0,v.y);
    }

    float4 Composite(Varyings input) : SV_Target
    {
        float3 ray = Ray(input.positionCS.xy);
        float2 velocity;
        return Shade(ReadCloud(input.positionCS.xy,ray,velocity),ray);
    }

    // Separate-pass fallback: the same reconstruction, so both routes agree.
    float4 Motion(Varyings input) : SV_Target
    {
        float3 ray = Ray(input.positionCS.xy);
        float2 velocity;
        float4 v = ReadCloud(input.positionCS.xy,ray,velocity);
        return Velocity(v,velocity);
    }

    void CompositeMotion(Varyings input, out float4 color : SV_Target0, out float4 motion : SV_Target1)
    {
        float3 ray = Ray(input.positionCS.xy);
        float2 velocity;
        float4 v = ReadCloud(input.positionCS.xy,ray,velocity);
        color = Shade(v,ray);
        motion = Velocity(v,velocity);
    }
    ENDHLSL
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            Name "Cloud column"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Trace
            #pragma multi_compile_local_fragment _ CLOUD_CLEARINGS
            #pragma multi_compile_local_fragment _ CLOUD_GEOGRAPHY
            ENDHLSL
        }
        Pass
        {
            Name "Paint clouds"
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Composite
            ENDHLSL
        }
        Pass
        {
            Name "Cloud motion"
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RG
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Motion
            ENDHLSL
        }
        Pass
        {
            Name "Full resolution reference"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Reference
            #pragma multi_compile_local_fragment _ CLOUD_CLEARINGS
            #pragma multi_compile_local_fragment _ CLOUD_GEOGRAPHY
            ENDHLSL
        }
        Pass
        {
            Name "Cloud color and motion"
            Blend 0 One OneMinusSrcAlpha
            Blend 1 SrcAlpha OneMinusSrcAlpha
            ColorMask RG 1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment CompositeMotion
            ENDHLSL
        }
        Pass
        {
            Name "Interleaved cloud column"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment InterleavedTrace
            #pragma multi_compile_local_fragment _ CLOUD_CLEARINGS
            #pragma multi_compile_local_fragment _ CLOUD_GEOGRAPHY
            ENDHLSL
        }
        Pass
        {
            Name "Temporal cloud resolve"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ResolveTrace
            #pragma multi_compile_local_fragment _ CLOUD_CLEARINGS
            ENDHLSL
        }
        Pass
        {
            Name "Classic interleaved cloud column"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ClassicTrace
            #pragma multi_compile_local_fragment _ CLOUD_CLEARINGS
            #pragma multi_compile_local_fragment _ CLOUD_GEOGRAPHY
            ENDHLSL
        }
        Pass
        {
            Name "Classic temporal cloud resolve"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ClassicResolve
            #pragma multi_compile_local_fragment _ CLOUD_CLEARINGS
            ENDHLSL
        }
        Pass
        {
            Name "Cloud interval trace"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment TraceIntervals
            #pragma multi_compile_local_fragment _ CLOUD_CLEARINGS
            #pragma multi_compile_local_fragment _ CLOUD_GEOGRAPHY
            ENDHLSL
        }
        Pass
        {
            Name "Cloud interval resolve"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ResolveIntervals
            #pragma multi_compile_local_fragment _ CLOUD_CLEARINGS
            ENDHLSL
        }
    }
}
