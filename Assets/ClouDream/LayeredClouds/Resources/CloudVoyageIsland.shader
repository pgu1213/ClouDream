// Stylised island surfaces lit like the clouds: lit face, open shade, hollow,
// coloured by the active cloud palette and faded with the same air.
// One batched mesh per island; tag.x picks the surface, the ground map adds lanes,
// fields, contact shade and long tree and house shadows without extra geometry.
Shader "Hidden/ClouDream/Voyage Island"
{
    Properties
    {
        _HazePerKm ("Haze per km", Range(0, .2)) = .045
        _TornMetres ("Torn light border cell (m)", Float) = 7
        _Unit ("Building metre (m)", Float) = 5
        [NoScaleOffset] _MapTex ("Ground map", 2D) = "black" {}
        _Map ("Map: scale, shadow height, height scale, reach", Vector) = (0, 0, 1, 0)
        _Stripe ("Field rows: direction xz, spacing", Vector) = (1, 0, 4, 0)
    }
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal
    #include "CloudVoyageCommon.hlsl"

    Texture2D<float4> _MapTex;
    CBUFFER_START(UnityPerMaterial)
    float4 _Map, _Stripe;
    float _HazePerKm, _TornMetres, _Unit;
    CBUFFER_END

    // Surfaces (tag.x * 255).
    #define S_NATURE 0
    #define S_PLASTER 1
    #define S_ROOF 2
    #define S_GLASS 3
    #define S_WOOD 4
    #define S_STONE 5
    #define S_BLADE 6
    #define S_FLOWER 7
    #define S_CLOTH 8
    #define S_LAMP 9

    struct Attributes
    {
        float3 positionOS : POSITION;
        float3 normalOS : NORMAL;
        float4 color : COLOR;
        float4 tag : TEXCOORD0;
    #ifdef _MOTION
        float4 pivot : TEXCOORD1;
        float4 axis : TEXCOORD2;
    #endif
    };

    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float3 normalWS : TEXCOORD1;
        float4 color : TEXCOORD2;
        float4 tag : TEXCOORD3;
        float3 positionOS : TEXCOORD4;
    };

    float3 Turn(float3 v, float3 axis, float a)
    {
        float c = cos(a), s = sin(a);
        return v * c + cross(axis, v) * s + axis * dot(axis, v) * (1 - c);
    }

    Varyings Vert(Attributes v)
    {
        float3 p = v.positionOS, n = v.normalOS;
    #ifdef _MOTION
        // Sails turn, pennants swing on their line, flags wave away from the pole.
        float t = _TimeParameters.x, kind = v.pivot.w;
        if (kind > .5 && kind < 1.5)
        {
            float a = t * v.axis.w;
            p = v.pivot.xyz + Turn(p - v.pivot.xyz, v.axis.xyz, a);
            n = Turn(n, v.axis.xyz, a);
        }
        else if (kind > 1.5 && kind < 2.5)
        {
            float a = .3 * sin(t * 1.9 + v.axis.w) + .12 * sin(t * 3.7 + v.axis.w * 1.7);
            p = v.pivot.xyz + Turn(p - v.pivot.xyz, v.axis.xyz, a);
            n = Turn(n, v.axis.xyz, a);
        }
        else if (kind > 2.5)
        {
            float d = length(p - v.pivot.xyz) / max(_Unit, .05);
            p += v.axis.xyz * sin(t * 4.3 - d * 1.2 + v.axis.w) * d * .11 * max(_Unit, .05);
        }
    #endif
        Varyings o;
        o.positionWS = TransformObjectToWorld(p);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.normalWS = TransformObjectToWorldNormal(n);
        o.color = v.color;
        o.tag = v.tag;
        o.positionOS = p;
        return o;
    }

    void Depth(Varyings i) { VoyageDither(i.positionCS); }

    // Marches the ground map toward the sun: trees and houses cast long, soft shadows.
    float MapShadow(float3 p, float3 sunOS, float jitter)
    {
        float horizontal = length(sunOS.xz);
        if (_Map.x <= 0 || sunOS.y < .015 || horizontal < 1e-3) return 1;
        float tanE = sunOS.y / horizontal;
        float2 dir = sunOS.xz / horizontal;
        float reach = min(_Map.y / tanE, _Map.w), shade = 0;
        // Fixed, dense steps: a per-pixel jitter here reads as hatching in the penumbra.
        [unroll] for (int k = 0; k < 14; k++)
        {
            float d = reach * (k + .5 + (jitter - .5) * .15) / 14;
            float4 m = _MapTex.SampleLevel(sampler_LinearClamp, (p.xz + dir * d) * _Map.x + .5, 0);
            float h = d * tanE, top = m.r * _Map.z, bottom = m.g * _Map.z;
            float inside = saturate((top - h) / (.02 * _Map.z + 1)) * (bottom < .5 ? 1 : saturate((h - bottom) / (.015 * _Map.z + 1)));
            shade = max(shade, inside);
        }
        return 1 - .78 * shade;
    }

    float Joint(float2 f) { return min(min(f.x, 1 - f.x), min(f.y, 1 - f.y)); }

    float4 Forward(Varyings i, bool front : SV_IsFrontFace) : SV_Target
    {
        VoyageDither(i.positionCS);
        int cls = (int)round(i.tag.x * 255);
        float3 n = normalize(i.normalWS);
        if (cls != S_BLADE && cls != S_FLOWER) n *= front ? 1 : -1;
        float3 rel = VoyageCameraRelative(i.positionWS);
        float range = length(rel);
        float3 ray = rel / max(range, 1e-3);
        float3 sun = VoyageSunDir();
        float dusk = _VoyageParams.y;
        float lamps = smoothstep(.62, 1.45, _VoyageParams.z);
        float3 p = i.positionOS;
        float U = max(_Unit, .05);
        float px = max(length(fwidth(p)), 1e-4);
        float fMid = saturate(2 - px / (.5 * U)), fFine = saturate(2 - px / (.12 * U));
        float ao = i.color.a;
        float3 albedo = pow(abs(i.color.rgb), 2.2);
        float torn = VoyageNoise(p / _TornMetres) - .5;
        float shadow = 1, tornAmount = .14, translucent = 0;
        float2 wrap = float2(0, .09);
        float3 glow = 0;

        if (cls == S_NATURE)
        {
            float rock = i.tag.y;
            float4 m = _Map.x > 0 ? _MapTex.Sample(sampler_LinearClamp, p.xz * _Map.x + .5) : 0;
            float big = VoyageNoise(p * (1 / (7 * U)));
            float mid = VoyageNoise(p * (1 / (1.6 * U)) + 17.3);
            float blade = VoyageNoise(float3(p.x * 2.6, p.y, p.z * .9) / (.38 * U) + 3.1);
            // Clustered values, then strokes of blades near the eye.
            float3 turf = albedo * (1 + (big - .5) * .5 + (mid - .5) * .34 * fMid + (blade - .5) * .4 * fFine);
            turf = lerp(turf, turf * float3(1.2, 1.06, .7), saturate((mid - .55) * 3) * .45 * fMid);
            // Fields in rows.
            if (m.a > .02)
            {
                float rows = frac(dot(p.xz, _Stripe.xy) / max(_Stripe.z, .1));
                float ridge = smoothstep(0, .25, rows) * smoothstep(1, .75, rows);
                float3 crop = lerp(float3(.11, .19, .03), float3(.47, .31, .07), smoothstep(.86, .7, m.a));
                crop *= lerp(.5, 1.1, lerp(.6, ridge, fMid)) * (.88 + .24 * mid);
                turf = lerp(turf, crop, smoothstep(.2, .5, m.a));
            }
            // Lanes, footpaths and the plaza, with ragged verges.
            float pv = m.b + (VoyageNoise(p / (1.3 * U) + 5.7) - .5) * .32;
            float dirt = smoothstep(.2, .42, pv), pave = smoothstep(.62, .8, pv);
            float3 dirtColour = float3(.34, .24, .14) * (.78 + .44 * mid);
            float2 cobble = p.xz / (.45 * U);
            float row = floor(cobble.y);
            cobble.x += row * .5;
            float3 paving = float3(.42, .37, .31) * (.8 + .32 * VoyageHash(int3(floor(cobble), 5)))
                            * lerp(1, lerp(.6, 1, smoothstep(0, .1, Joint(frac(cobble)))), fFine);
            turf = lerp(turf, dirtColour, dirt * (1 - rock));
            turf = lerp(turf, paving, pave * (1 - rock));
            // A few wildflowers in the meadow, near the eye only.
            float2 fc = p.xz / (1.15 * U);
            int2 ci = (int2)floor(fc);
            float h1 = VoyageHash(int3(ci, 7)), h2 = VoyageHash(int3(ci, 11)), h3 = VoyageHash(int3(ci, 13));
            float petal = smoothstep(.17, .08, length(frac(fc) - (.25 + .5 * float2(h1, h2))))
                          * step(h3, .14 * (1 - saturate(m.a * 3)) * (1 - dirt) * (1 - rock)) * saturate(3 - px / (.05 * U));
            float3 bloom = h1 < .3 ? float3(.9, .88, .8) : h1 < .55 ? float3(.95, .72, .12) : h1 < .8 ? float3(.85, .35, .5) : float3(.5, .4, .9);
            turf = lerp(turf, bloom, petal);
            // Contact shade under the crowns.
            ao = min(ao, 1 - .42 * saturate(m.g * _Map.z / max(_Map.y * .08, 1)) * (1 - rock));
            // Rock: weathering streaks, grain, and vegetation on the ledges.
            float streak = VoyageNoise(p * float3(1, .12, 1) / (2.6 * U));
            float3 stone = albedo * (.78 + .38 * streak) * (.9 + .2 * fMid * mid);
            float veg = smoothstep(.5, .78, n.y + (mid - .5) * .45 + (big - .5) * .2);
            stone = lerp(stone, float3(.075, .13, .035) * (.75 + .6 * big) * (.85 + .3 * blade), veg * .9);
            albedo = lerp(turf, stone, rock);
            float3 sunOS = TransformWorldToObjectDir(sun);
            shadow = lerp(MapShadow(p, sunOS, VoyageIGN(i.positionCS.xy)), 1, rock);
            // Turf rolls softly through the terminator (no torn islands on slopes away from a low
            // sun); rock keeps a crisp, broken edge.
            tornAmount = lerp(.04, .2, rock);
            wrap = float2(lerp(-.14, 0, rock), lerp(.26, .09, rock));
        }
        else if (cls == S_PLASTER)
        {
            albedo *= .92 + .14 * VoyageNoise(p / (2.2 * U)) * fMid;
            tornAmount = .04;
        }
        else if (cls == S_ROOF)
        {
            float course = p.y / (.42 * U), c = floor(course);
            float tile = VoyageHash(int3(floor((p.x + p.z) / (.55 * U) + c * .5), c, 3));
            albedo *= lerp(1, (.84 + .3 * tile) * lerp(.7, 1, smoothstep(0, .22, frac(course))), fFine);
            albedo *= .86 + .26 * VoyageNoise(p / (3 * U));
            tornAmount = .05;
        }
        else if (cls == S_GLASS)
        {
            // Dark panes with the sky in them; lit rooms come on through dusk into night.
            float3 sky = VoyageAir(reflect(ray, n), sun, dusk);
            albedo = float3(.03, .04, .055);
            float chance = lerp(.35, .8, saturate(_VoyageParams.z - 1));
            float lit = step(i.tag.y, chance) * lamps;
            glow = sky * .2 + float3(1, .56, .22) * 2.2 * lit * (1 + min(range / 2500, 5));
            tornAmount = 0;
        }
        else if (cls == S_WOOD)
        {
            albedo *= .84 + .3 * VoyageNoise(p * float3(1, 4, 1) / (.8 * U)) * fFine;
            tornAmount = .04;
        }
        else if (cls == S_STONE)
        {
            float2 b = float2((p.x + p.z) / (1.1 * U), p.y / (.55 * U));
            b.x += floor(b.y) * .5;
            float block = (.84 + .26 * VoyageHash(int3(floor(b), 9))) * lerp(.68, 1, smoothstep(0, .08, Joint(frac(b))));
            albedo *= lerp(1, block, fFine) * (.9 + .2 * VoyageNoise(p / (2 * U)));
            tornAmount = .05;
        }
        else if (cls == S_BLADE || cls == S_FLOWER)
        {
            translucent = cls == S_BLADE ? .9 : .5;
            tornAmount = .1;
        }
        else if (cls == S_CLOTH)
        {
            translucent = .7;
            tornAmount = .02;
        }
        else if (cls == S_LAMP)
        {
            glow = float3(1, .66, .3) * 3 * lamps * (1 + min(range / 2000, 6));
            tornAmount = 0;
        }

        float ndl = dot(n, sun);
        float lit = smoothstep(wrap.x, wrap.y, ndl + tornAmount * torn) * shadow;
        float open = saturate(.55 + .45 * n.y) * ao;
        float key = lerp(lerp(.07, .31, open), lerp(.6, .93, ao), lit);
        float3 light = VoyageRamp(key);
        light = lerp(light, light * lerp(float3(.65, .45, .46), float3(1.31, .88, .89), lit), dusk);
        float3 color = albedo * light;
        // Thin blades, petals and cloth glow when the sun is behind them.
        float back = pow(saturate(dot(ray, sun)), 5) * translucent * shadow;
        color += albedo * VoyageRamp(.96) * back * .9;
        float rim = pow(1 - saturate(dot(n, -ray)), 4) * lit;
        color += rim * .25 * albedo * VoyageRamp(.975);
        color += glow;
        return float4(VoyageHaze(color, ray, range, _HazePerKm), 1);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "DepthForwardOnly"
            Tags { "LightMode" = "DepthForwardOnly" }
            Cull Off ZWrite On
            HLSLPROGRAM
            #pragma multi_compile_local _ _MOTION
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma vertex Vert
            #pragma fragment Depth
            ENDHLSL
        }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Cull Off ZWrite Off ZTest LEqual
            HLSLPROGRAM
            #pragma multi_compile_local _ _MOTION
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma vertex Vert
            #pragma fragment Forward
            ENDHLSL
        }
    }
}
