// 공통 GPU 메시 표면 계약입니다. 회화풍 셰이더에서만 추가 조명을 컴파일합니다.
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/RenderPass/CustomPass/CustomPassCommon.hlsl"
            #include "CloudHybridRendering.hlsl"
            #include "CloudHybridMeshPacking.hlsl"
            #include "CloudOceanMorph.hlsl"
            #if defined(CLOUD_PAINTERLY_SURFACE)
            #include "CloudPainterlyLighting.hlsl"
            #endif

            ByteAddressBuffer _HybridTriangles;

            // GPU 생성기와 동일한 raw 정점 계약을 읽습니다. 리본도 실제 수직 도메인을 사용합니다.
            void HybridLoadVertex(uint vertex, out float3 position, out float3 normal)
            {
                uint address = HybridVertexAddress(vertex);
                if (_HybridMeshEncoding != 0)
                {
                    uint3 packed = _HybridTriangles.Load3(address);
                    HybridUnpackMeshVertex(packed, position, normal);
                    return;
                }
                position = asfloat(_HybridTriangles.Load3(address));
                normal = asfloat(_HybridTriangles.Load3(address + 12u));
            }

            struct SurfaceVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 position : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float opticalDepth : TEXCOORD2;
                float3 material : TEXCOORD3;
            };

            struct SurfaceOutput
            {
                float4 light : SV_Target0;
                float2 depth : SV_Target1;
            };

            // 간접 정점 버퍼에서 큰 형태를 읽고 동일한 노이즈 변위를 적용합니다.
            SurfaceVaryings SurfaceVertex(uint vertex : SV_VertexID)
            {
                float3 position;
                float3 normal;
                HybridLoadVertex(vertex, position, normal);
                position = HybridOceanRestoreGridPosition(position);

                float4 field = HybridReadField(position);
                if (_HybridObject.x < 0.5)
                {
                    if (position.y > _OceanBounds.x + 1)
                    {
                        float2 relative = (position.xz - _HybridGridMin.xz) / _HybridGridSize.xz;
                        float2 border = min(relative, 1 - relative);
                        if (min(border.x, border.y) < 0.00001)
                        {
                            position.y = HybridOceanEdgeHeight(position.xz);
                        }
                        else
                        {
                            position.y -= HybridDisplacement(position, field);
                        }
                        if (_HybridOceanTransition.x > 0.5)
                        {
                            float parentHeight;
                            float3 parentNormal;
                            HybridOceanParentSurface(position.xz, parentHeight, parentNormal);
                            position.y = lerp(parentHeight, position.y, _HybridOceanTransition.z);
                            normal = lerp(parentNormal, normal, _HybridOceanTransition.z);
                        }
                    }
                }
                else
                {
                    position = HybridDeformVertex(position, normal);
                }
                SurfaceVaryings output;
                float3 relativePosition = GetCameraRelativePositionWS(position - _HybridOrigin.xyz);
                output.positionCS = mul(UNITY_MATRIX_UNJITTERED_VP, float4(relativePosition, 1));
                output.position = position;
                output.normal = normal;
                output.opticalDepth = 0;
                output.material = 0;
                if (_HybridMaterialOptions.x > 0.5)
                {
                    if (_HybridMaterialReady < 0.5)
                    {
                        output.material = HybridSurfaceMaterial(position, normal);
                    }
                }
                if (_HybridSurfaceOptions.x > 0.5 || _HybridMaterialOptions.x > 0.5)
                {
                    if (_HybridMaterialOptions.x < 0.5 || _HybridMaterialReady < 0.5)
                    {
                        output.opticalDepth = HybridOpticalDepth(position);
                    }
                }
                return output;
            }

            // 같은 구름의 표면 결과만 저장합니다. 볼륨 결과와의 보간은 다음 단계에서 한 번 수행합니다.
            SurfaceOutput SurfaceFragment(SurfaceVaryings input)
            {
                float2 uv = input.positionCS.xy * _HybridOutputSize.zw;
                float3 ray = normalize(input.position - _HybridCamera.xyz);
                float distance = length(input.position - _HybridCamera.xyz);
                clip(HybridSceneDistance(uv, ray) - distance);
                float4 field = HybridReadField(input.position);
                float density = field.w * _HybridEnvironment.x;
                if (_HybridObject.x > 0.5)
                {
                    density *= _HybridEnvironment.y;
                }

                float thickness = max(120, field.y * 0.9);
                float3 material = input.material;
                float materialDepth = input.opticalDepth;
                if (_HybridMaterialOptions.x > 0.5)
                {
                    if (_HybridMaterialReady > 0.5)
                    {
                        float4 cached = HybridReadMaterial(input.position);
                        materialDepth = cached.x;
                        material = cached.yzw;
                    }
                    // 본체의 투과율과 출구 두께는 기존 값을 유지합니다. 새 두께 자료는 조명에만 사용합니다.
                }
                float transmission = exp(-max(0, density) * thickness * 0.009 * _HybridEnvironment.w);
                float opacity = 1 - transmission;
                if (_HybridMeshDisplay.x > 0.5)
                {
                    float3 color = float3(0.12, 0.4, 0.95);
                    if (_HybridObject.w >= 64)
                    {
                        color = float3(0.2, 0.9, 0.35);
                    }
                    else if (_HybridObject.w >= 32)
                    {
                        color = float3(0.95, 0.75, 0.1);
                    }
                    if (_HybridMeshDisplay.y > 0.5)
                    {
                        color = lerp(color, float3(1, 0.05, 0.1), 0.6);
                    }
                    SurfaceOutput debug;
                    debug.light = float4(color * opacity, transmission);
                    debug.depth = float2(distance, thickness);
                    return debug;
                }
                float3 macroNormal = normalize(input.normal);
                float3 normal = macroNormal;
                if (_HybridSurfaceOptions.y > 0)
                {
                    float3 detail = HybridLightingNormal(input.position, macroNormal);
                    float detailWeight = saturate(_HybridSurfaceOptions.y);
                    if (_HybridSurfaceOptions.z > 0.5)
                    {
                        // 화면 시선 대신 거시/미세 방향 불일치를 사용해 거친 고주파 명암을 억제합니다.
                        detailWeight *= smoothstep(0.3, 0.95, dot(macroNormal, detail));
                    }
                    float3 mixed = lerp(macroNormal, detail, detailWeight);
                    if (dot(mixed, mixed) > 0.000001)
                    {
                        normal = normalize(mixed);
                    }
                }
                if (_HybridObject.x < 0.5 && _HybridCamera.y < _OceanBounds.x)
                {
                    // 연속 운해 아래에서는 다른 타일의 상단 뒷면이 하부 위로 겹치지 않습니다.
                    clip(_OceanBounds.x + 1 - input.position.y);
                    normal = float3(0, -1, 0);
                }
                SurfaceOutput output;
                float3 shade;
                if (_HybridMaterialOptions.x > 0.5)
                {
                    shade = HybridMaterialShade(input.position, normal, ray, max(0, materialDepth), material);
                }
                else if (_HybridSurfaceOptions.x > 0.5)
                {
                    shade = HybridShadeWithDepth(input.position, normal, ray, 0, max(0, input.opticalDepth));
                }
                else
                {
                    shade = HybridShade(input.position, normal, ray, false);
                }
                #if defined(CLOUD_PAINTERLY_SURFACE)
                if (_PainterlySettings.x > 0)
                {
                    // 기존 정점/캐시 차폐만 재사용하며 생성·깊이·투과율은 기준 A와 동일합니다.
                    float3 painted = PainterlySurfaceLight(input.position, normal, max(0, materialDepth));
                    shade = lerp(shade, painted, saturate(_PainterlySettings.x));
                }
                #endif
                output.light = float4(shade * opacity, transmission);
                output.depth = float2(distance, thickness);
                return output;
            }
