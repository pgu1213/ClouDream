// O4 trees on the voyage islands, painted from the asset's neutral channels (11_asset README):
// leaf and ivy cards are alpha-clipped from T_Leaf_OakLobed, lit by the baked crown visibility
// (UV6, UV7), sky openness and crown depth, then coloured by the active cloud palette.
// _Synthetic = 1 marks cluster cards built in the engine for far groves and shrubs: their crown
// height comes from UV5.x instead of the tree's own height.
Shader "Hidden/ClouDream/Voyage Tree"
{
    Properties
    {
        _HazePerKm ("Haze per km", Range(0, .2)) = .045
        [NoScaleOffset] _Leaf ("O4 leaf picture (M)", 2D) = "white" {}
        [NoScaleOffset] _LeafDetail ("O4 leaf detail (D)", 2D) = "gray" {}
        _Part ("Part: 0 leaf, 1 ivy", Float) = 0
        _Synthetic ("Engine-built cards", Float) = 0
        _Cull ("Cull", Float) = 0
        _Gold ("Golden groves", Range(0, 1)) = 0
    }
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal
    #include "CloudVoyageCommon.hlsl"

    Texture2D<float4> _Leaf, _LeafDetail;
    SamplerState sampler_Leaf;
    CBUFFER_START(UnityPerMaterial)
    float _HazePerKm, _Part, _Synthetic, _Cull, _Gold;
    CBUFFER_END

    struct Attributes
    {
        float3 positionOS : POSITION;
        float3 normalOS : NORMAL;
        float4 color : COLOR;
        float2 uv0 : TEXCOORD0;
        float2 uv1 : TEXCOORD1;
        float2 uv2 : TEXCOORD2;
        float2 uv5 : TEXCOORD5;
        float2 uv6 : TEXCOORD6;
        float2 uv7 : TEXCOORD7;
    };

    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float3 normalWS : TEXCOORD1;
        float4 uv : TEXCOORD2;      // picture, tuft random, mask C
        float4 vcol : TEXCOORD3;    // card random, sky, tuft height, depth (wood: twig, AO, groove, depth)
        float4 mask : TEXCOORD4;    // masks A B, height in crown, LOD
        float4 vis : TEXCOORD5;     // baked sun visibility a0, a (Blender axes)
        float4 inst : TEXCOORD6;    // tree random, height over tree height
        float3 positionOS : TEXCOORD7;
    };

    float Rng(float v, float a, float b) { return saturate((v - a) / (b - a)); }
    float Smo(float v, float a, float b) { float t = saturate((v - a) / (b - a)); return t * t * (3 - 2 * t); }
    float3 Ramp5(float3 a, float3 b, float3 c, float3 d, float3 e, float x)
    {
        float3 q = lerp(a, b, Rng(x, .035, .27));
        q = lerp(q, c, Rng(x, .27, .46));
        q = lerp(q, d, Rng(x, .46, .79));
        return lerp(q, e, Rng(x, .79, .975));
    }

    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.positionWS = TransformObjectToWorld(v.positionOS);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.positionOS = v.positionOS;
        float4x4 m = GetObjectToWorldMatrix();
        float s = length(m._m00_m10_m20), yaw = atan2(m._m20, m._m00);
        float3 inst = frac(sin((s * 91.7 + yaw * 13.1) * float3(12.9898, 78.233, 37.719)) * 43758.5453);
        float h = _Synthetic > .5 ? v.uv5.x : Rng(v.positionOS.y, 2.98, 12.34);
        float q = v.uv5.y * 4, lod = floor(q);
        o.uv = float4(v.uv0, v.uv1.y, saturate((q - lod - .01) / .98));
        o.vcol = v.color;
        o.mask = float4(v.uv2, h, lod);
        o.vis = float4(v.uv6, v.uv7);
        o.inst = float4(inst, _Synthetic > .5 ? v.uv5.x : saturate(v.positionOS.y / 12.34));
        return o;
    }

    float4 Cut(Varyings i)
    {
        VoyageDither(i.positionCS);
    #ifdef _WOOD
        return 1;
    #else
        float4 tex = _Leaf.Sample(sampler_Leaf, i.uv.xy);
        // Cards seen edge-on thin out instead of showing streaks.
        float3 face = normalize(cross(ddx(i.positionWS), ddy(i.positionWS)));
        float f = abs(dot(face, normalize(VoyageCameraRelative(i.positionWS))));
        clip(tex.a - .5 - Rng(f, .26, .143) * .42);
        return tex;
    #endif
    }

    void Depth(Varyings i) { Cut(i); }

    // Light the crown already knows: visibility toward the sun baked per card.
    float Vis(float4 vis, float3 Lb, float soft, float ivy)
    {
        float lo = lerp(.5 - .4 * soft, -.3, ivy), hi = lerp(1.2 + .4 * soft, .2, ivy);
        return Smo(vis.x + dot(vis.yzw, Lb), lo, hi);
    }

    float Paint(float3 c, float4 det)
    {
        float br = lerp(c.r, .5 + .34 * (det.x - .5) + .2 * (det.y - .5) + .3 * det.z - .22 * det.w, .45);
        return 1 + (c.g - .5) * .14 + (br - .5) * .12 + (pow(max(c.b, 0), 1.6) - .42) * .46;
    }

    // Darker, open, dappled crowns: few lit leaves, lit where they face the sun and see the sky.
    float LeafTone(float3 N, float3 V, float3 L, float leaf, float lr, float rnd, float sky, float tuft, float deep, float h, float sh, float soft, float cluster)
    {
        float l = Rng(dot(N, L), -.7, 1);
        float open = Smo(sky, .08, .62);
        // Whole tufts switch together, so the lit side breaks into clusters instead of a lit shell.
        float jl = (lr - .5) * .4, j = jl + (rnd - .5) * .1 + (cluster - .5) * .5;
        float gap = Smo(tuft + j, .05, .55);
        float e = l * lerp(1, open, .65) * lerp(1, gap, .2) + j;
        float es = .03 + .25 * soft, ss = .07 + .6 * soft;
        float face = Smo(e, .7 - es, .7 + es);
        float lit = face * Smo(sh + j * .8, .58 - ss, .58 + ss);
        // Only leaves square to the sun reach full gold; the rest of the lit side stays a warm olive.
        float TL = lerp(.52, .95, Smo(l, .62, 1)) + Smo(h, .55, 1) * l * .06;
        float amb = saturate(Smo(N.y, -.8, .9) * lerp(.6, 1, open) + jl * .5);
        amb = lerp(amb, Smo(amb, .34, .56), .5);
        float toward = max(dot(-V, L), 0);
        float TS = lerp(.03, .22, amb) + amb * toward * .16;
        float glow = toward * toward * toward * Smo(sky, .25, .75) * saturate(sh + .25) * .2;
        // Sunlit crown edges catch a brighter rim.
        float edge = pow(1 - saturate(abs(dot(N, V))), 3) * Smo(l, .35, 1) * open * .18;
        float x = saturate((lerp(TS, TL, lit) + glow + edge) * lerp(1, leaf, .6));
        return lerp(x, .04, deep * .62 * (1 - lit * .65));
    }

    float3 LeafColour(float T, float lr, float h, float3 patch, float tuftRnd, float3 inst)
    {
        float3 a = Ramp5(float3(.034, .074, .07), float3(.058, .15, .1), float3(.15, .29, .09), float3(.42, .5, .1), float3(.74, .62, .12), T);
        float3 b = Ramp5(float3(.042, .08, .066), float3(.08, .16, .08), float3(.22, .31, .07), float3(.54, .5, .08), float3(.84, .62, .1), T);
        float3 c = Ramp5(float3(.03, .074, .08), float3(.045, .135, .112), float3(.11, .27, .12), float3(.32, .47, .14), float3(.62, .62, .2), T);
        float mb = step(.7001, patch.x), mc = step(1 - .22 / .7 + .0001, patch.y);
        float3 col = mb > .5 ? b : (mc > .5 ? c : a);
        col = lerp(col, c, step(frac(lr * 7.31 + tuftRnd * 3.77) + .0001, .12));
        // Golden groves: most trees turn amber-olive, with a few green ones left among them.
        float3 g = Ramp5(float3(.045, .06, .03), float3(.11, .13, .04), float3(.3, .27, .05), float3(.64, .46, .07), float3(.94, .66, .1), T);
        col = lerp(col, g, _Gold * step(inst.z, .8) * lerp(.6, .9, inst.y));
        float jit = (patch.z - .5) * .45 + (tuftRnd - .5) * .3 + (lr - .5) * .3 + (h - .5) * .3 + (inst.x - .5) * .35;
        float lum = (1 + (frac(tuftRnd * 3.71 + patch.z) - .5) * .066) * (1 + (inst.y - .5) * .22);
        return col * max(1 + float3(.22, .035, -.26) * jit, .2) * lum;
    }

    float4 Forward(Varyings i, bool front : SV_IsFrontFace) : SV_Target
    {
        float4 tex = Cut(i);
        float3 rel = VoyageCameraRelative(i.positionWS);
        float range = length(rel);
        float3 ray = rel / max(range, 1e-3);
        float3 V = -ray, L = VoyageSunDir(), N = normalize(i.normalWS);
        float3 Lo = TransformWorldToObjectDir(L);
        float3 Lb = float3(-Lo.x, -Lo.z, Lo.y);
        float soft = i.mask.w > 1.5 ? .75 : 0;
        float T;
        float3 albedo;
    #ifdef _WOOD
        N *= front ? 1 : -1;
        float sh = Vis(i.vis, Lb, 0, 0);
        float grain = VoyageNoise(float3(i.uv.x * 7, i.uv.y * 1.6, i.inst.x * 9));
        float tone = (grain - .5) * .44 - i.vcol.b * .16;
        float ndl = dot(N, L), ao = lerp(1, i.vcol.g, .55);
        float x = Rng(ndl, -.3, 1) * ao * lerp(1, sh, .8);
        x = max(x, Smo(N.y, -.45, 1) * .2 * ao);
        T = lerp(x, .05, i.vcol.a * .8);
        float a = Smo(T + tone, .14, .34), b = Smo(T + tone, .46, .66);
        albedo = lerp(lerp(float3(.05, .045, .042), float3(.16, .11, .065), a), float3(.42, .29, .16), b);
        albedo = lerp(albedo, lerp(float3(.05, .05, .045), float3(.16, .13, .085), (a + b) * .5), i.vcol.r * .85);
        // Moss low on the trunk, on the side that sees the sky.
        float moss = Smo(N.y * .45 + (1 - Smo(i.inst.w, 0, .75)) * .75 - tone * .9, .95, 1.1);
        albedo = lerp(albedo, lerp(float3(.03, .06, .02), float3(.14, .2, .05), Smo(T, .15, .65)), moss * .7);
    #else
        float4 det = _LeafDetail.Sample(sampler_Leaf, i.uv.xy);
        float leaf = Paint(tex.rgb, det);
        float sh = Vis(i.vis, Lb, soft, _Part);
        if (_Part > .5)
        {
            // Ivy hugging the trunk.
            float ndl = dot(N, L), ao = lerp(1, i.vcol.g, .55);
            float x = pow(max(Rng(ndl, -.5, 1) * ao, 0), 1.6) + Smo(i.inst.w, .55, 1) * .3 * Rng(ndl, -.5, 1);
            x *= lerp(1, sh, .45);
            x = max(x, Smo(N.y, -.45, 1) * .5 * ao);
            x = saturate((x + (i.vcol.r - .5) * .12) * leaf);
            T = lerp(x, .05, i.vcol.a * .8);
            albedo = Ramp5(float3(.03, .065, .05), float3(.045, .1, .065), float3(.07, .17, .075), float3(.24, .43, .1), float3(.56, .7, .17), T)
                     * (1 + (i.inst.y - .5) * .2);
        }
        else
        {
            // Roundness (GT look): the card normals lean on the crown sphere so the sun side reads as one mass.
            if (_Synthetic < .5)
                N = normalize(lerp(N, TransformObjectToWorldDir(normalize(i.positionOS - float3(-.51484, 8.06, .08739))), .55));
            T = LeafTone(N, V, L, leaf, tex.g, i.vcol.r, i.vcol.g, i.vcol.b, i.vcol.a, i.mask.z, sh, soft, i.uv.z);
            albedo = LeafColour(T, tex.g, i.mask.z, float3(i.mask.xy, i.uv.w), i.uv.z, i.inst.xyz);
        }
    #endif
        float3 light = VoyageRamp(lerp(.18, .94, T));
        // Shade stays olive rather than going navy: the sky fill is partly neutral inside the crown.
        float grey = dot(light, float3(.3, .5, .2));
        light = lerp(grey * float3(1.02, .98, .86), light, lerp(.5, 1, Smo(T, .25, .75)));
        float dusk = _VoyageParams.y;
        light = lerp(light, light * lerp(float3(.8, .66, .6), float3(1.22, .92, .84), Smo(T, .3, .8)), dusk);
        float3 color = albedo * light * 1.08;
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
            Cull [_Cull] ZWrite On
            HLSLPROGRAM
            #pragma multi_compile_local _ _WOOD
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma vertex Vert
            #pragma fragment Depth
            ENDHLSL
        }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Cull [_Cull] ZWrite Off ZTest LEqual
            HLSLPROGRAM
            #pragma multi_compile_local _ _WOOD
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma vertex Vert
            #pragma fragment Forward
            ENDHLSL
        }
    }
}
