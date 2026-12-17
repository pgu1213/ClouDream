// Stylised island surfaces lit like the clouds: lit face, open shade, hollow,
// coloured by the active cloud palette and faded with the same air.
Shader "Hidden/ClouDream/Voyage Island"
{
    Properties
    {
        _HazePerKm ("Haze per km", Range(0, .2)) = .045
        _TornMetres ("Torn light border cell (m)", Float) = 7
    }
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

    Texture2D<float4> _VoyageRampA, _VoyageRampB;
    SamplerState sampler_LinearClamp;
    float4 _VoyageSun, _VoyageSkyTop, _VoyageSkyMid, _VoyageSkyHorizon, _VoyageParams;
    CBUFFER_START(UnityPerMaterial)
    float _HazePerKm, _TornMetres;
    CBUFFER_END

    struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; };
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float3 normalWS : TEXCOORD1;
        float4 color : TEXCOORD2;
        float3 positionOS : TEXCOORD3;
    };

    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.positionWS = TransformObjectToWorld(v.positionOS);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.color = v.color;
        o.positionOS = v.positionOS;
        return o;
    }

    void Depth(Varyings i) {}

    float3 Ramp(float key)
    {
        float2 uv = float2(saturate(key), .5);
        return lerp(_VoyageRampA.SampleLevel(sampler_LinearClamp, uv, 0).rgb,
                    _VoyageRampB.SampleLevel(sampler_LinearClamp, uv, 0).rgb, _VoyageParams.x);
    }

    // Same sky and dusk air as the cloud composite, without the sun disc.
    float3 Air(float3 ray, float3 sun, float dusk)
    {
        float3 sky = lerp(_VoyageSkyHorizon.rgb, _VoyageSkyMid.rgb, smoothstep(-.03, .19, ray.y));
        sky = lerp(sky, _VoyageSkyTop.rgb, smoothstep(.12, .59, ray.y));
        float3 d = lerp(float3(.95,.46,.17), float3(.15,.155,.25), smoothstep(-.025, .155, ray.y));
        d = lerp(d, float3(.073,.044,.092), smoothstep(0, .39, -ray.y));
        d = lerp(d, float3(.009,.015,.047), smoothstep(.07, .39, ray.y));
        sky = lerp(sky, d, dusk * .97);
        float front = pow(saturate(dot(ray, sun)), 4);
        float3 haze = lerp(float3(.232,.126,.198), float3(.74,.34,.233), 1 - smoothstep(-.025, .52, abs(ray.y + .028)));
        haze = lerp(haze, float3(.062,.055,.137), smoothstep(.04, .53, ray.y)) + float3(.079,.054,.038) * front;
        return lerp(sky, haze, dusk * .76);
    }

    float Hash(float3 c) { return frac(sin(dot(c, float3(12.9898, 78.233, 37.719))) * 43758.5453); }

    // Smooth value noise: the torn border must not show cell squares up close.
    float Tear(float3 p)
    {
        float3 i = floor(p), f = smoothstep(0, 1, frac(p));
        float a = lerp(Hash(i), Hash(i + float3(1,0,0)), f.x), b = lerp(Hash(i + float3(0,1,0)), Hash(i + float3(1,1,0)), f.x);
        float c = lerp(Hash(i + float3(0,0,1)), Hash(i + float3(1,0,1)), f.x), d = lerp(Hash(i + float3(0,1,1)), Hash(i + 1), f.x);
        return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z) - .5;
    }

    float4 Forward(Varyings i, bool front : SV_IsFrontFace) : SV_Target
    {
        float3 n = normalize(i.normalWS) * (front ? 1 : -1);
        float3 rel = i.positionWS;
        #if SHADEROPTIONS_CAMERA_RELATIVE_RENDERING == 0
        rel -= _WorldSpaceCameraPos;
        #endif
        float range = length(rel);
        float3 ray = rel / max(range, 1e-3);
        float3 sun = normalize(_VoyageSun.xyz);
        float dusk = _VoyageParams.y;
        // Tear the light border by clump, as the trees do.
        float torn = Tear(i.positionOS / _TornMetres);
        float lit = smoothstep(0, .08, dot(n, sun) + .16 * torn);
        float ao = i.color.a;
        float open = saturate(.55 + .45 * n.y) * ao;
        float key = lerp(lerp(.07, .31, open), lerp(.6, .93, ao), lit);
        float3 light = Ramp(key);
        light = lerp(light, light * lerp(float3(.65,.45,.46), float3(1.31,.88,.89), lit), dusk);
        float3 albedo = pow(abs(i.color.rgb), 2.2);
        float3 color = albedo * light;
        // Warm ivory rim on the sunward silhouette.
        float rim = pow(1 - saturate(dot(n, -ray)), 4) * lit;
        color += rim * .3 * albedo * Ramp(.975);
        color = lerp(color, Air(ray, sun, dusk), 1 - exp2(-_HazePerKm * .001 * range));
        return float4(color, 1);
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
            #pragma vertex Vert
            #pragma fragment Forward
            ENDHLSL
        }
    }
}
