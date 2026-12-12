Shader "Hidden/ProbePuffMarch"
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
            Texture3D<float> _SDF; SamplerState s_linear_clamp_sampler; Texture3D<float> _Tile; SamplerState s_linear_repeat_sampler; float _TileP, _Band, _Shrink, _UseTile;
            float4 _BMin, _BMax, _CamPos, _CamF, _CamR, _CamU, _SunL, _SunC, _SkyH, _SkyZ, _AmbC;
            float _TanHalf, _Aspect, _Sigma, _Soft, _MaxSteps, _MinStep, _AmbK, _Exposure, _CamSky, _FlipY, _G;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(float4 v : POSITION, float2 uv : TEXCOORD0)
            {
                v2f o; o.uv = uv; o.pos = float4(uv * 2 - 1, 0.5, 1); o.pos.y *= _FlipY; return o;
            }
            float SDF(float3 p)
            {
                float3 uvw = (p - _BMin.xyz) / (_BMax.xyz - _BMin.xyz);
                float d = _SDF.SampleLevel(s_linear_clamp_sampler, uvw, 0);
                float3 q = max(max(_BMin.xyz - p, p - _BMax.xyz), 0);
                d += length(q);
                if (_UseTile > 0.5 && d < _Band + 0.25)
                {
                    float dt = _Tile.SampleLevel(s_linear_repeat_sampler, p / _TileP, 0);
                    d = min(d + _Shrink, max(dt, d - _Band));
                }
                return d;
            }
            float Dens(float d) { return saturate(0.5 - d / _Soft); }
            float HG(float c, float g) { float g2 = g * g; return (1 - g2) / (12.566 * pow(max(1e-4, 1 + g2 - 2 * g * c), 1.5)); }
            float3 Sky(float3 rd) { return lerp(_SkyH.rgb, _SkyZ.rgb, saturate(rd.z / 0.45)); }
            float3 ACES(float3 x) { return saturate((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14)); }
            float4 frag(v2f i) : SV_Target
            {
                float2 ndc = i.uv * 2 - 1;
                float3 rd = normalize(_CamF.xyz + ndc.x * _TanHalf * _CamR.xyz + ndc.y * _TanHalf / _Aspect * _CamU.xyz);
                float3 ro = _CamPos.xyz;
                float3 bg = Sky(rd) * _CamSky;
                float3 inv = 1.0 / rd;
                float3 t0 = (_BMin.xyz - ro) * inv, t1 = (_BMax.xyz - ro) * inv;
                float3 tmn = min(t0, t1), tmx = max(t0, t1);
                float tn = max(max(tmn.x, tmn.y), max(tmn.z, 0)); float tf = min(min(tmx.x, tmx.y), tmx.z);
                float3 L = 0; float T = 1; float steps = 0;
                if (tf > tn)
                {
                    float t = tn;
                    float cosT = dot(rd, _SunL.xyz);
                    [loop] for (int s = 0; s < (int)_MaxSteps && t < tf; s++)
                    {
                        steps += 1;
                        float3 p = ro + rd * t; float d = SDF(p);
                        if (d > _Soft) { t += max(d - 0.5 * _Soft, _MinStep); continue; }
                        float rho = Dens(d) * _Sigma;
                        if (rho > 1e-3)
                        {
                            float tau = 0, lt = 0.02, ls = 0.04;
                            [unroll] for (int k = 0; k < 8; k++) { tau += Dens(SDF(p + _SunL.xyz * lt)) * _Sigma * ls; lt += ls; ls *= 2.0; }
                            float3 sunS = 0; float a = 1, b = 1, c = 1;
                            [unroll] for (int o = 0; o < 4; o++) { float ph = lerp(HG(cosT, _G * c), HG(cosT, -0.25 * c), 0.35); sunS += a * ph * exp(-tau * b); a *= 0.78; b *= 0.2; c *= 0.5; }
                            float occl = exp(-max(0, -d) * _AmbK);
                            float3 S = rho * (_SunC.rgb * sunS + _AmbC.rgb * occl);
                            float Tr = exp(-rho * _MinStep);
                            L += T * (S - S * Tr) / rho;
                            T *= Tr;
                            if (T < 0.01) break;
                        }
                        t += _MinStep;
                    }
                }
                float3 col = (L + T * bg) * exp2(_Exposure);
                col = pow(ACES(col), 1.0 / 2.2);
                return float4(col, steps / _MaxSteps);
            }
            ENDHLSL
        }
    }
}
