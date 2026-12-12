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
    int _Technique;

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

    float Macro(float3 p, float t)
    {
        float a = smoothstep(3.2, 5.65, t);
        float d = 0;
        [branch] if (a < 1) d = _NearField.SampleLevel(sampler_Brush, p / 12, 0);
        [branch] if (a > 0) d = lerp(d, _FarField.SampleLevel(sampler_Brush, p / 72, 0), a);
        return d;
    }

    float Sculpt(float3 p, float t, float d)
    {
        float4 billow = Brush(p * .15);
        float3 q = p + billow.yzw * .21;
        float4 w = Brush(q.zxy * .398);
        d += _BoundsKm.w * (.70 * billow.x + .31 * w.x);
        float3 r = q + w.yzw * .05;
        float b = Brush(r.yzx * 1.05).x;
        float c = Brush(r * 2.73).x;
        float e = Brush(r.zxy * 7.12).x;
        return d + _BoundsKm.w * (.112 * b + .042 * c + .015 * e);
    }

    float Distance(float3 p)
    {
        float t = length(p - _ColumnEye.xyz);
        return Sculpt(p, t, Macro(p, t));
    }

    float3 Gradient(float3 p, float w)
    {
        float2 k = float2(1,-1);
        float3 g = k.xyy * Distance(p + k.xyy*w) + k.yyx * Distance(p + k.yyx*w)
                 + k.yxy * Distance(p + k.yxy*w) + k.xxx * Distance(p + k.xxx*w);
        return g * rsqrt(max(1e-9, dot(g,g)));
    }

    // The cloud shell receives a strong graphic terminator. Inside it, the
    // sun is attenuated along the cone, instead of lighting a solid normal.
    float LightKey(float3 p, float3 ray, float t, float d, float mist)
    {
        float3 sun = _SunDirCloud.xyz;
        float3 coarse = Gradient(p, .12);
        float3 fine = Gradient(p, .015 + .0012 * t);
        float3 n = normalize(lerp(coarse, fine, .62) + .0001);
        float facing = dot(n, sun);
        float shadow = 0;
        float stepKm = .045;
        [unroll] for (int i = 0; i < 8; i++)
        {
            float height = Distance(p + stepKm * sun);
            shadow += saturate(.46 - (height - max(0,d)) / (stepKm * .79 + .03)) * (i < 4 ? .21 : .14);
            stepKm *= 1.86;
        }
        float direct = facing * .54 + .26 - shadow * .98;
        float day = smoothstep(.10,.27,direct);
        float skyLight = saturate(.48 + Distance(p + float3(0,.36,0)) * 1.22);
        float open = saturate(.31 + .34 * n.y - shadow * .21 + .34 * skyLight);
        float back = pow(saturate(dot(ray, sun)), 5);
        float silver = back * (1 - abs(dot(ray,n)));
        float key = lerp(.052 + .39 * open, .525 + .43 * saturate(direct) + .085 * open, day);
        key += .22 * silver + .065 * Brush(p.yzx * 3.7).y;
        key += .094 * (skyLight - .68) + .072 * (1 - abs(dot(n,ray))) * saturate(facing + .36);

        // A diffuse halo, patches of cooler vapour and a warm forward glow.
        // All variation is advected with the weather, even in a whiteout.
        float4 vapour = Brush(p * 1.3);
        float light = exp2(-2.9 * shadow);
        float veil = .355 + .09*ray.y + .072*vapour.y - .116*vapour.x
                   + (.57 + .38*back) * light + .12*back;
        return lerp(key, veil, max(mist*.49, smoothstep(0,.13,-d)));
    }

    float4 Trace(Varyings input) : SV_Target
    {
        float2 pixel = input.positionCS.xy;
        float3 ray = Ray(pixel);
        float3 eye = _ColumnEye.xyz;
        float scene = SceneRange(pixel,ray);
        float end = min(31,scene);
        float dy = abs(ray.y) > 1e-6 ? ray.y : 1e-6;
        float2 layer = (_BoundsKm.xy - eye.y) / dy;
        float t = max(0, min(layer.x,layer.y));
        end = min(end, max(layer.x,layer.y));
        float tau = 1, moment = 0, keySum = 0;
        [loop] for (int i = 0; i < 320 && t < end && tau > .007; i++)
        {
            float3 p = eye + t * ray;
            float d = Macro(p,t);
            float mist = _Technique == 1 ? 1 : 1 - smoothstep(.12, .96, t);
            float width = .008 + .00083 * t;
            float soft = width + .084 * mist;
            float bound = .49 * _BoundsKm.w + soft;
            if (d > bound + .1)
            {
                t += (d - bound) * .43;
                continue;
            }
            d = Sculpt(p,t,d);
            if (_Technique == 0 && d <= 0)
                return float4(LightKey(p,ray,t,d,0), 1-smoothstep(21,31,t), t, scene);
            float stride = max(.004 + .00092*t + mist*.008, (d - soft)*.315);
            if (d < soft && _Technique != 0)
            {
                float4 vapour = Brush(p.zxy * 1.73);
                float density = smoothstep(0,1,.5 - d*.5/soft);
                float extinction = lerp(68, 6.2, mist) * (1 + .76*vapour.z*mist);
                stride = min(end - t, stride + min(.027,max(0,-d)*.17));
                float opacity = 1 - exp2(-extinction * density * stride);
                float weight = tau * opacity;
                if (weight > .0001)
                    keySum += weight * LightKey(p,ray,t,d,mist);
                moment += weight * (t + stride*.5);
                tau -= weight;
            }
            t += stride;
        }
        float alpha = 1-tau;
        if (alpha < .0005) return float4(0,0,31,scene);
        float range = moment / alpha;
        return float4(keySum / alpha, alpha * (1-smoothstep(21,31,range)), range, scene);
    }

    float3 Sky(float3 ray)
    {
        float sun = saturate(dot(ray, _SunDirCloud.xyz));
        float3 sky = lerp(_SkyHorizon.rgb, _SkyMid.rgb, smoothstep(-.03,.19,ray.y));
        sky = lerp(sky, _SkyTop.rgb, smoothstep(.12,.59,ray.y));
        float3 dusk = lerp(float3(.95,.46,.17),float3(.15,.155,.25),smoothstep(-.025,.155,ray.y));
        dusk = lerp(dusk, float3(.21,.105,.18), smoothstep(.0,.31,-ray.y));
        dusk = lerp(dusk, float3(.028,.032,.092), smoothstep(.07,.37,ray.y));
        sky = lerp(sky,dusk,_Dusk * .97);
        float disk = smoothstep(.99982, .99989, sun);
        return sky + _SkySun.rgb * (.54 * pow(sun,12) + 1.65 * pow(sun,1200) + 3 * disk);
    }

    float4 Composite(Varyings input) : SV_Target
    {
        float2 pixel = input.positionCS.xy;
        float3 ray = Ray(pixel);
        float4 v = _ColumnTrace.Load(int3(pixel,0));
        float2 uv = float2(saturate(v.x),.5);
        float3 color = lerp(_RampA.SampleLevel(sampler_LinearClamp,uv,0).rgb,
                           _RampB.SampleLevel(sampler_LinearClamp,uv,0).rgb, _ThemeBlend);
        float3 sky = Sky(ray);
        color *= lerp(float3(1,1,1),lerp(float3(.64,.48,.55),float3(1.20,.87,.80), smoothstep(.06,.75,v.x)),_Dusk);
        color = lerp(color,sky,1 - exp2(-.045 * v.z));
        if (v.w > 63.5) return float4(lerp(sky,color,v.y),1);
        return float4(color * v.y, v.y);
    }

    float4 Motion(Varyings input) : SV_Target
    {
        float2 pixel = input.positionCS.xy;
        float4 v = _ColumnTrace.Load(int3(pixel,0));
        if (v.y < .015) discard;
        float3 hit = GetCurrentViewPosition() + Ray(pixel) * (1000 * v.z);
        float4 a = mul(UNITY_MATRIX_UNJITTERED_VP, float4(hit,1));
        float4 b = mul(UNITY_MATRIX_PREV_VP, float4(hit - _ColumnWind.xyz,1));
        float2 velocity = a.xy / max(.001,a.w) - b.xy / max(.001,b.w);
        #if UNITY_UV_STARTS_AT_TOP
            velocity.y *= -1;
        #endif
        return float4(clamp(velocity,-.999,.999)*.5,0,v.y);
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
    }
}
