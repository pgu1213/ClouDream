Shader "Hidden/ClouDream/LayeredClouds"
{
    HLSLINCLUDE
    #pragma target 5.0
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/RenderPass/CustomPass/CustomPassCommon.hlsl"
    #include "LayeredCloudField.hlsl"
    #include "LayeredCloudView.hlsl"

    Texture2D<float4> _CloudCurrent, _CloudResolved, _CloudHistory, _CloudLutA, _CloudLutB;
    Texture2D<float4> _CloudDistant, _CloudDistantCurrent, _CloudDistantHistory;
    Texture2D<float4> _CloudRefinement, _PreviousRefinement;
    float4x4 _PreviousViewProjection;
    float4 _PreviousCameraField, _LutParameters, _EdgePhase;
    float _CloudBlend, _FrameSequence, _HistoryValid, _HistoryStatic, _CaptureMode;
    int _MarchStride;
    float _CoverageSharpen, _KeySharpen;
    float2 _RefineFade;
    float _UseRefinement;

    float3 ColorLut(float key)
    {
        float ua = saturate(key) * (1 - _LutParameters.x) + .5 * _LutParameters.x;
        float3 color = _CloudLutA.SampleLevel(sampler_LinearClamp, float2(ua, .5), 0).rgb;
        [branch] if (_CloudBlend > 0)
        {
            float ub = saturate(key) * (1 - _LutParameters.y) + .5 * _LutParameters.y;
            float3 b = _CloudLutB.SampleLevel(sampler_LinearClamp, float2(ub, .5), 0).rgb;
            color = lerp(color, b, _CloudBlend);
        }
        return color;
    }

    float3 SkyGradient(float up)
    {
        float3 sky = lerp(_SkyHorizon.rgb, _SkyMid.rgb, smoothstep(-.02, .16, up));
        return lerp(sky, _SkyTop.rgb, smoothstep(.10, .50, up));
    }

    float3 HorizonSky(float3 ray)
    {
        float sun = saturate(dot(ray, _SunDirection.xyz));
        return SkyGradient(ray.y) + _SkySun.rgb * (pow(sun, 24) * .10 + pow(sun, 3000) * 2);
    }

    // Distance takes the colour of the low sky in that direction.
    float3 FogColor(float3 ray)
    {
        return SkyGradient(max(ray.y, 0) * .4);
    }

    float4 DrawSky(Varyings input) : SV_Target
    {
        if (LoadCameraDepth((uint2)input.positionCS.xy) != UNITY_RAW_FAR_CLIP_VALUE)
            discard;
        return float4(HorizonSky(CameraRay(input.positionCS.xy)), 1);
    }

    int2 MarchPhase()
    {
        uint frame = (uint)_FrameSequence;
        uint phase = frame & 3;
        int2 offset = int2((phase ^ (phase >> 1)) & 1, phase & 1);
        if (_MarchStride == 4)
        {
            phase = (frame * 5u) & 15u;
            offset = int2(phase & 3u, phase >> 2u);
        }
        return min(offset, (int2)_CloudSize.xy - 1);
    }

    float2 OutputPixel(float2 halfPixel)
    {
        return halfPixel * (_CloudOutputSize.xy * _CloudSize.zw);
    }

    // Where a world point stood on the cloud buffers in the last frame, as a
    // 0-1 uv. The matrix is the CPU projection, and HDRP's screen space is
    // y-up like it, so clip y is not flipped. A flip mirrored every history
    // about the middle row: in flight the clouds lost their history above and
    // below the horizon, and near it they took the mirrored rows' colours.
    bool PreviousScreen(float3 world, out float2 uv)
    {
        float4 previous = mul(_PreviousViewProjection, float4(world, 1));
        uv = previous.xy / max(1e-6, previous.w) * .5 + .5;
        return previous.w > 0;
    }

    float4 LoadPacked(int2 pixel, int2 phase)
    {
        uint2 lastPixel = (uint2)((int2)_CloudSize.xy - 1 - phase);
        int2 edge = _MarchStride == 4 ? lastPixel >> 2 : lastPixel >> 1;
        return _CloudCurrent.Load(int3(clamp(pixel, 0, edge), 0));
    }

    float4 MarchPixel(int2 halfPixel, out uint samples)
    {
        float2 pixel = OutputPixel(halfPixel + .5);
        float3 ray = CameraRay(pixel);
        float sceneT = OpaqueDistance(pixel, ray);
        // Interleaved gradient noise offsets the entire integration lattice.
        // A low-discrepancy sequence advances each phase independently.
        float jitter = frac(52.9829189 * frac(dot((float2)halfPixel, float2(.06711056, .00583715)))
            + floor(_FrameSequence / (_MarchStride * _MarchStride)) * .61803399);
        float spread = _HistoryValid > .5 && _HistoryStatic < .5 ? .38 : .68;
        float removed;
        return MarchCloudField(ToField(_WorldSpaceCameraPos), ray.xzy, sceneT, .5 + (jitter - .5) * spread, samples, removed);
    }

    float4 DrawMarch(Varyings input) : SV_Target
    {
        int2 halfPixel = (int2)input.positionCS.xy * _MarchStride + MarchPhase();
        if (any(halfPixel >= (int2)_CloudSize.xy)) return 0;
        uint samples;
        return MarchPixel(halfPixel, samples);
    }

    float DrawMarchSamples(Varyings input) : SV_Target
    {
        uint samples;
        MarchPixel((int2)input.positionCS.xy, samples);
        return samples;
    }

    float SceneWeight(float4 cloud, float sceneT)
    {
        // Real opaque depth limits the volume independently of the joint cloud
        // depth filter. Sky depth is represented by a common far sentinel.
        if (max(sceneT, cloud.w) >= OpenSkyEdgeDepth) return min(sceneT, cloud.w) >= OpenSkyEdgeDepth ? 1 : 0;
        if (cloud.y > .003 && cloud.z > sceneT + .03) return 0;
        return exp2(-abs(sceneT - cloud.w) / max(.18, min(sceneT, cloud.w) * .032));
    }

    float DepthWeight(float reference, float hit)
    {
        return exp2(-abs(reference - hit) / max(.30, reference * .025));
    }

    float4 RestoreCurrent(int2 pixel, int2 phase, float sceneT)
    {
        float2 p = ((float2)pixel - phase) / _MarchStride;
        int2 start = (int2)floor(p);
        float2 f = frac(p);
        float4 taps[4];
        float weights[4];
        float best = 0, reference = _FieldSettings.z;
        [unroll] for (int i = 0; i < 4; i++)
        {
            int2 offset = int2(i & 1, i >> 1);
            taps[i] = LoadPacked(start + offset, phase);
            float2 tent = 1 - abs(f - offset);
            weights[i] = tent.x * tent.y * SceneWeight(taps[i], sceneT);
            float score = weights[i] * taps[i].y;
            if (score > best) { best = score; reference = taps[i].z; }
        }

        float sum = 0, alpha = 0, cloudWeight = 0, key = 0, hit = 0;
        [unroll] for (int j = 0; j < 4; j++)
        {
            float4 cloud = taps[j];
            float weight = weights[j];
            float w = weight * cloud.y * DepthWeight(reference, cloud.z);
            sum += weight;
            alpha += cloud.y * weight;
            cloudWeight += w;
            key += cloud.x * w;
            hit += cloud.z * w;
        }
        return float4(key / max(.0001, cloudWeight), alpha / max(.0001, sum),
            cloudWeight > .0001 ? hit / cloudWeight : _FieldSettings.z, sceneT);
    }

    float2 ClipHistory(float2 history, float4 fresh, int2 packed, int2 phase)
    {
        float2 mean = fresh.xy, square = fresh.xy * fresh.xy;
        float count = 1;
        [unroll] for (int tap = 0; tap < 4; tap++)
        {
            int2 offset = tap < 2 ? int2(tap * 2 - 1, 0) : int2(0, (tap - 2) * 2 - 1);
            float4 neighbor = LoadPacked(packed + offset, phase);
            if (neighbor.y < .015 || !SameSceneDepth(neighbor.w, fresh.w)
                || DepthWeight(fresh.z, neighbor.z) < .35)
                continue;

            mean += neighbor.xy;
            square += neighbor.xy * neighbor.xy;
            count++;
        }
        mean /= count;
        float2 sigma = sqrt(max(0, square / count - mean * mean));
        float2 width = max(float2(.018, .13), sigma * 2.2);
        return clamp(history, min(fresh.xy, mean - width), max(fresh.xy, mean + width));
    }

    float4 DrawTemporal(Varyings input) : SV_Target
    {
        int2 pixel = (int2)input.positionCS.xy;
        int2 phase = MarchPhase();
        int2 offset = pixel - phase;
        uint2 nonnegative = (uint2)max(offset, 0);
        int2 packed = _MarchStride == 4 ? nonnegative >> 2 : nonnegative >> 1;
        bool sampled = all(packed * _MarchStride == offset);
        float2 screen = OutputPixel(input.positionCS.xy);
        float4 old = 0;

        if (_HistoryValid > .5 && _HistoryStatic > .5)
        {
            old = _CloudHistory.Load(int3(pixel, 0));
            if (!sampled)
            {
                float raw = LoadCameraDepth((uint2)min(screen, _CloudOutputSize.xy - 1));
                if (raw == UNITY_RAW_FAR_CLIP_VALUE && old.w >= OpenSkyDepth)
                    return old;
                float sceneT = OpaqueDistance(screen, CameraRay(screen));
                if (SameSceneDepth(old.w, sceneT) && (old.y < .003 || old.z <= sceneT + .03))
                    return old;
                return RestoreCurrent(pixel, phase, sceneT);
            }
        }

        float3 direction = 0;
        float4 fresh;
        if (sampled)
            fresh = LoadPacked(packed, phase);
        else
        {
            direction = CameraRay(screen);
            fresh = RestoreCurrent(pixel, phase, OpaqueDistance(screen, direction));
        }
        if (_HistoryValid < .5 || _FrameSequence < _MarchStride * _MarchStride) return fresh;

        if (_HistoryStatic > .5)
        {
            if (!SameSceneDepth(old.w, fresh.w) || (old.y > .003 && old.z > fresh.w + .03))
                return fresh;

            // Stationary rays do not need a stochastic first-hit comparison.
            // Near silhouettes a sample may legitimately alternate hit and miss.
            if (fresh.y < .012 && old.y > .012) fresh.xz = old.xz;
            if (fresh.y < .008 && old.y < .008) return fresh;
            if (old.y < .012) old.x = fresh.x;
            float2 history = ClipHistory(old.xy, fresh, packed, phase);
            float priorSamples = floor(_FrameSequence / (_MarchStride * _MarchStride));
            float trust = min(.92, priorSamples / (1 + priorSamples));
            fresh.xy = lerp(fresh.xy, history, trust);
            if (old.y > .05 && fresh.y > .05 && DepthWeight(fresh.z, old.z) > .3)
                fresh.z = lerp(fresh.z, old.z, .75);
            return fresh;
        }

        if (fresh.y < .025) return fresh;
        if (sampled) direction = CameraRay(screen);
        float3 hit = ToField(_WorldSpaceCameraPos) + direction.xzy * fresh.z;
        float3 world = hit.xzy / _FieldSettings.x + float3(0, _FieldSettings.y, 0);
        float2 uv;
        if (!PreviousScreen(world, uv)) return fresh;
        if (any(uv < _CloudSize.zw * .5) || any(uv > 1 - _CloudSize.zw * .5)) return fresh;

        old = _CloudHistory.Load(int3((int2)(uv * _CloudSize.xy), 0));
        float expected = length(hit - _PreviousCameraField.xyz);
        float tolerance = max(.33, expected * .028);
        if (old.y < .025 || abs(old.y - fresh.y) > (sampled ? .44 : .78) || abs(old.z - expected) > tolerance ||
            old.w < expected - .12)
            return fresh;

        float motion = length(uv - input.positionCS.xy * _CloudSize.zw);
        float2 cropped = clamp(old.xy, fresh.xy - float2(.10, .38), fresh.xy + float2(.10, .38));
        float trust = lerp(sampled ? .16 : .80, sampled ? .04 : .64, smoothstep(.005, .035, motion));
        fresh.xy = lerp(fresh.xy, cropped, trust);
        return fresh;
    }


    float4 DrawDenoise(Varyings input) : SV_Target
    {
        int2 centerPixel = (int2)input.positionCS.xy;
        float4 center = _CloudResolved.Load(int3(centerPixel, 0));
        float4 neighbors[4];
        [unroll] for (int n = 0; n < 4; n++)
        {
            int2 offset = n < 2 ? int2(2 * n - 1, 0) : int2(0, 2 * (n - 2) - 1);
            neighbors[n] = _CloudResolved.Load(int3(clamp(centerPixel + offset, 0, (int2)_CloudSize.xy - 1), 0));
        }

        // Coverage unsharp mask on the coarse grid: steeper silhouettes after
        // the interpolating upsample. Clamped to the local range, so no halo.
        float coverageSum = 0, coverageCount = 0, coverageLo = center.y, coverageHi = center.y;
        [unroll] for (int c = 0; c < 4; c++)
        {
            if (!SameSceneDepth(center.w, neighbors[c].w)) continue;
            coverageSum += neighbors[c].y;
            coverageCount++;
            coverageLo = min(coverageLo, neighbors[c].y);
            coverageHi = max(coverageHi, neighbors[c].y);
        }
        if (coverageCount > 0)
        {
            float detail = center.y - coverageSum / coverageCount;
            // Distant grazing slivers are only a coarse pixel or two tall;
            // steepening them turns their outline into 2-pixel stairs.
            float sharpen = _CoverageSharpen * (1 - smoothstep(_FieldSettings.z * .22, _FieldSettings.z * .42, center.z));
            center.y = clamp(center.y + sharpen * detail, coverageLo, coverageHi);
        }
        if (center.y < .20)
        {
            center.xz *= center.y;
            return center;
        }

        float sum = 0, weight = 0, meanSum = 0, meanCount = 0, keyLo = center.x, keyHi = center.x;
        [unroll] for (int i = 0; i < 4; i++)
        {
            float4 neighbor = neighbors[i];
            if (neighbor.y < .20 || !SameSceneDepth(center.w, neighbor.w)) continue;
            float depthBand = max(.095, center.z * .007);
            float depthMatch = 1 - smoothstep(depthBand * .24, depthBand, abs(center.z - neighbor.z));
            float w = depthMatch * (1 - smoothstep(.045, .19, abs(center.y - neighbor.y)));
            w *= 1 - smoothstep(.013, .061, abs(center.x - neighbor.x));
            weight += w;
            sum += w * neighbor.x;
            meanSum += depthMatch * neighbor.x;
            meanCount += depthMatch;
            if (depthMatch > .5) { keyLo = min(keyLo, neighbor.x); keyHi = max(keyHi, neighbor.x); }
        }
        float strength = _HistoryStatic > .5 ? .16 : .09;
        float source = center.x;
        center.x += strength * (sum - center.x * weight) / (1.05 + weight);
        // Shading detail: only structure clearly above the march noise.
        if (meanCount > .5)
        {
            float detail = source - meanSum / meanCount;
            float gate = smoothstep(.012, .045, abs(detail));
            center.x = clamp(center.x + _KeySharpen * gate * detail, keyLo, keyHi);
        }
        // The final reconstruction filters key and hit distance by coverage.
        center.xz *= center.y;
        return center;
    }

    float4 CubicWeights(float f)
    {
        float f2 = f * f, f3 = f2 * f;
        return float4((1 - f) * (1 - f) * (1 - f), 4 - 6 * f2 + 3 * f3, 1 + 3 * f + 3 * f2 - 3 * f3, f3) / 6;
    }

    float4 CatmullRomWeights(float f)
    {
        return float4(f * (-.5 + f * (1 - .5 * f)), 1 + f * f * (-2.5 + 1.5 * f),
            f * (.5 + f * (2 - 1.5 * f)), f * f * (-.5 + .5 * f));
    }

    float4 CubicCloud(float2 pixel)
    {
        // Interpolating Catmull-Rom reconstruction of the coarse buffer.
        // Clamped to the inner 2x2 range so the negative lobes cannot ring.
        int2 start = (int2)floor(pixel);
        float2 f = frac(pixel);
        float4 wx = CatmullRomWeights(f.x), wy = CatmullRomWeights(f.y);
        int2 last = (int2)_CloudSize.xy - 1;
        float4 value = 0, lo = 1e20, hi = -1e20;
        [unroll] for (int y = 0; y < 4; y++)
        [unroll] for (int x = 0; x < 4; x++)
        {
            float4 tap = _CloudResolved.Load(int3(clamp(start + int2(x - 1, y - 1), 0, last), 0));
            value += tap * (wx[x] * wy[y]);
            if (x == 1 || x == 2) if (y == 1 || y == 2) { lo = min(lo, tap); hi = max(hi, tap); }
        }
        return clamp(value, lo, hi);
    }


    float4 DrawRefinementResolve(Varyings input) : SV_Target
    {
        float2 pixel = input.positionCS.xy;
        // Carry native-pixel detail at a matching hit. Point sampling
        // avoids filtering the outline through the previous frame's edge.
        int2 tap = (int2)(pixel * (_CloudSize.xy * _CloudOutputSize.zw));
        float4 cloud = _CloudResolved.Load(int3(tap, 0));
        if (cloud.y < .045) return 0;
        float guide = cloud.z / cloud.y;
        float3 ray = CameraRay(pixel);
        float scene = OpaqueDistance(pixel, ray);
        if (guide >= scene || guide >= _FieldSettings.z || !SameSceneDepth(scene, cloud.w)) return 0;
        float3 hit = ToField(_WorldSpaceCameraPos) + ray.xzy * guide;
        float3 world = hit.xzy / _FieldSettings.x + float3(0, _FieldSettings.y, 0);
        float2 uv;
        if (!PreviousScreen(world, uv)) return 0;
        if (any(uv < 0) || any(uv >= 1)) return 0;
        float4 prior = _PreviousRefinement.Load(int3((int2)(uv * _CloudOutputSize.xy), 0));
        float delta = prior.z - length(hit - _PreviousCameraField.xyz);
        if (prior.w == 0 || !SameSceneDepth(prior.w, scene) || prior.y < .022 ||
            abs(delta) > max(.38, guide * .019) || abs(prior.x - cloud.x / cloud.y) > .20 ||
            abs(prior.y - cloud.y) > .46 || guide + delta > scene)
            return 0;
        // Point sampling scrambles a value a little on every frame it is carried.
        // Letting it fade keeps old hard light edges from turning into grain.
        return float4(lerp(prior.x, cloud.x / cloud.y, .22), prior.y, guide + delta, scene);
    }

    float4 UpsampleOccluded(float2 p, float sceneT)
    {
        int2 b = (int2)floor(p);
        float2 f = frac(p);
        float4 taps[4];
        float weights[4];
        float coverage = 0, visibility = 0, depthSum = 0;
        [unroll] for (int i = 0; i < 4; i++)
        {
            int2 offset = int2(i & 1, i >> 1);
            int2 site = clamp(b + offset, 0, (int2)_CloudSize.xy - 1);
            float4 cloud = _CloudResolved.Load(int3(site, 0));
            float depth = cloud.z / max(.00005, cloud.y);
            float2 tent = 1 - abs(f - offset);
            float weight = tent.x * tent.y * SceneWeight(float4(cloud.xy, depth, cloud.w), sceneT);
            taps[i] = cloud;
            weights[i] = weight;
            coverage += cloud.y * weight;
            visibility += weight;
            depthSum += cloud.z * weight;
        }
        // A weighted reference moves continuously across the quad. Compatible
        // neighbors retain their spatial weights even at a steep depth edge.
        float reference = depthSum / max(.00005, coverage);
        float2 surface = 0;
        float total = 0;
        [unroll] for (int j = 0; j < 4; j++)
        {
            float4 cloud = taps[j];
            float depth = cloud.z / max(.00005, cloud.y);
            float w = weights[j] * (.50 + .50 * DepthWeight(reference, depth));
            surface += cloud.xz * w;
            total += cloud.y * w;
        }
        surface /= max(.00005, total);
        return float4(surface.x, coverage / max(.00005, visibility), surface.y, 0);
    }

    float4 Upsample(float2 pixel, float sceneT)
    {
        float2 p = pixel * (_CloudSize.xy * _CloudOutputSize.zw) - .5;
        float4 spline = 0, result = 0;
        [branch] if (sceneT >= OpenSkyDepth) spline = CubicCloud(p);
        [branch] if (spline.w >= OpenSkyEdgeDepth - 16)
        {
            // Keep the full positive spline at a sky/sea boundary. The narrower
            // tent restores detail inside a depth-compatible bank.
            float4 tent = _CloudResolved.SampleLevel(sampler_LinearClamp, (p + .5) * _CloudSize.zw, 0);
            float depth = spline.z / max(.00005, spline.y);
            float tentDepth = tent.z / max(.00005, tent.y);
            float agreement = 1 - smoothstep(.35, 1.8, abs(depth - tentDepth) / max(.42, depth * .021));
            float detail = 0 * agreement * smoothstep(.06, .48, min(spline.y, tent.y));
            float2 surface = lerp(spline.xz / max(.00005, spline.y), tent.xz / max(.00005, tent.y), detail);
            result = float4(surface.x, spline.y, surface.y, 0);

            // Directional edge AA for distant grazing banks. There a sea hole
            // is only a coarse texel or two tall, so its near-horizontal outline
            // is a one-texel staircase that interpolation cannot remove.
            // Average coverage along the edge (x), never across it.
            float2 uv = (p + .5) * _CloudSize.zw;
            float4 up = _CloudResolved.SampleLevel(sampler_LinearClamp, uv + float2(0, _CloudSize.w), 0);
            float4 down = _CloudResolved.SampleLevel(sampler_LinearClamp, uv - float2(0, _CloudSize.w), 0);
            // Depth steps count too: a far, fogged bank seen past a nearer one
            // is a full-coverage edge whose staircase lives in hit depth.
            float upDepth = up.z / max(.00005, up.y), downDepth = down.z / max(.00005, down.y);
            float depthStep = min(up.y, down.y) > .3 ?
                smoothstep(.04, .16, abs(upDepth - downDepth) / max(1, max(upDepth, downDepth))) : 0;
            float gy = max(abs(up.y - down.y), depthStep);
            float edgeDepth = (up.z + down.z + spline.z) / max(.00005, up.y + down.y + spline.y);
            // Grazing view, not distance, makes the staircase: skimming just
            // above the deck, holes 50 units away are already one texel tall.
            float grazing = 1 - smoothstep(.07, .22, abs(CameraRay(pixel).y));
            float reach = max(grazing * smoothstep(12, 30, edgeDepth),
                smoothstep(_FieldSettings.z * .06, _FieldSettings.z * .16, edgeDepth));
            [branch] if (gy > .12 && reach > 0)
            {
                float4 l1 = _CloudResolved.SampleLevel(sampler_LinearClamp, uv - float2(1.5 * _CloudSize.z, 0), 0);
                float4 r1 = _CloudResolved.SampleLevel(sampler_LinearClamp, uv + float2(1.5 * _CloudSize.z, 0), 0);
                float4 l2 = _CloudResolved.SampleLevel(sampler_LinearClamp, uv - float2(3.5 * _CloudSize.z, 0), 0);
                float4 r2 = _CloudResolved.SampleLevel(sampler_LinearClamp, uv + float2(3.5 * _CloudSize.z, 0), 0);
                // Rows that cross a horizontal-ish edge get a horizontal filter.
                // Step corners have a large x gradient too; they are exactly the
                // pixels that need the ramp, so x does not gate the filter.
                float along = smoothstep(.12, .45, gy) * reach;
                float4 band = l2 + r2 + 1.5 * (l1 + r1) + 2 * spline;
                float coverage = band.y / 7;
                float2 bandSurface = band.xz / max(.00005, band.y);
                // Empty pixels take the band's surface; across a depth step the
                // key and hit depth are averaged along the edge as well.
                float surfaceBlend = max(saturate(1 - spline.y / max(.0001, coverage)), depthStep * .85);
                result.xz = lerp(result.xz, bandSurface, along * surfaceBlend);
                result.y = lerp(result.y, coverage, along * .85);
            }
        }
        else
            result = UpsampleOccluded(p, sceneT);
        return result;
    }

    float RefinementWeight(float2 pixel, float scene, float4 native)
    {
        if (native.w == 0 || !SameSceneDepth(native.w, scene) || (native.y > .003 && native.z > scene + .03))
            return 0;
        // Two opposite gathers cover six adjacent pixels plus the center
        // twice. A one-pixel island has zero weight and borders ramp inward.
        float2 inv = _CloudOutputSize.zw;
        float4 low = _CloudRefinement.GatherAlpha(sampler_LinearClamp, (pixel - .48) * inv);
        float4 high = _CloudRefinement.GatherAlpha(sampler_LinearClamp, (pixel + .48) * inv);
        float neighbors = dot(step(.0001, low) + step(.0001, high), 1) - 2;
        // Far grazing edges (holes in the distant sea) are traced only in
        // fragments; a partial mask there reads as a 2-pixel staircase.
        float reach = 1 - smoothstep(_FieldSettings.z * _RefineFade.x, _FieldSettings.z * _RefineFade.y, native.z);
        return .96 * smoothstep(0, 4.5, neighbors) * reach;
    }

    float4 DrawRefinementMask(Varyings input) : SV_Target
    {
        if (_UseRefinement < .5) return 0;
        float2 pixel = input.positionCS.xy;
        float3 ray = CameraRay(pixel);
        float scene = OpaqueDistance(pixel, ray);
        int2 site = (int2)pixel;
        float4 native = _CloudRefinement.Load(int3(site, 0));
        float weight = RefinementWeight(pixel, scene, native);
        uint stride = (uint)_EdgePhase.z;
        bool fresh = all((uint2)site % stride == (uint2)_EdgePhase.xy);
        return float4(weight, fresh && weight > 0 ? 1 : 0, native.w > 0 ? 1 : 0, 1);
    }

    float CloudFog(float distance)
    {
        return (1 - exp(-distance / _StyleDistance.z)) * _StyleDistance.w;
    }

    float DeckHeight(float2 p, float mip)
    {
        // Domes of two sizes from the relief of the far sea, about 5 and 14 units wide.
        float small = _FarSeaRelief.SampleLevel(sampler_FarSeaRelief, p * (1.0 / 330) + .13, mip + .5).x;
        float large = _FarSeaRelief.SampleLevel(sampler_FarSeaRelief, p * (1.0 / 900) + .57, max(0, mip - 1)).x;
        return small * 1.5 + large * 5.2;
    }

    float4 CloudFloor(float3 ro, float3 rd, float sceneT)
    {
        // Local section of a curved shell. The forward intersection disappears
        // into aerial perspective well before the geometric horizon.
        const float curvature = .000049;
        float a = dot(rd.xy, rd.xy) * curvature;
        float b = rd.z;
        float c = ro.z - _FieldSettings.w;
        float discriminant = b * b - 4 * a * c;
        if (discriminant <= 0) return 0;
        float root = sqrt(discriminant);
        float nearT = c / max(.000001, (-b + root) * .5);
        float farT = (-b + root) / max(.000001, 2 * a);
        if (abs(a) < 1e-7) farT = -c / (abs(b) > 1e-6 ? b : 1e-6);
        float t = c >= 0 ? nearT : farT;
        [branch] if (t <= 0 || t >= sceneT || t >= 900) return 0;
        // A lower deck of the same three faces, quiet and hazy: a gap in the
        // sea shows clouds further down and not a blue plane.
        float2 p = ro.xy + rd.xy * t;
        float mip = clamp(log2(max(1, t * _RaySpread * 1.2 / max(.06, abs(rd.z)))), 0, 6);
        float2 toSun = _SunDirection.xz / max(_SunDirection.y, .2);
        float height = DeckHeight(p, mip);
        float e = 1.1 * exp2(min(mip, 3));
        float3 normal = normalize(float3(height - DeckHeight(p + float2(e, 0), mip), height - DeckHeight(p + float2(0, e), mip), e));
        float facing = saturate((dot(normal, _SunDirection.xzy) + _StyleEdge.x) / (1 + _StyleEdge.x));
        // The sea above keeps the sun off, wide openings let it through.
        float above = _CloudSurface.SampleLevel(sampler_LinearClamp, (p + toSun * 13) / (2 * _CloudGrid.x) + .5, 0).z;
        float soft = _StyleEdge.w * 3;
        float face = smoothstep(_StyleEdge.y - soft, _StyleEdge.y + soft, facing * lerp(.7, 1, saturate(height * .25))) *
            (1 - .9 * smoothstep(.18, .52, above));
        float shade = lerp(_StyleShade.x + .04, _StyleShade.y, saturate((normal.z * .5 + .5) * lerp(.5, 1.05, saturate(height * .22))));
        float tone = lerp(shade, lerp(_StyleLit.x, _StyleLit.y - .08, smoothstep(.45, 1, facing)), face);
        // Far away the two decks close up into one pale band.
        tone = lerp(tone, _StyleLit.x + .04, .75 * smoothstep(140, 420, t));
        float3 color = lerp(ColorLut(tone), FogColor(float3(rd.x, rd.z, rd.y)), saturate(CloudFog(t) + .14));
        return float4(color, 1 - smoothstep(420, 900, t));
    }

    float2 FarBankGap(float z, float4 bank)
    {
        return float2(z - bank.x, bank.y - z);
    }

    // Intersect the rounded far banks from either side. The two boundaries
    // also catch a ray that crosses a whole bank in one coarse step.
    float3 DistantSea(float3 ro, float3 rd, float sceneT, float volumeDepth, float cloudOpacity)
    {
        float far = _FieldSettings.z;
        float fadeEnd = far * 1.48;
        float invZ = rcp(SafeDirection(rd).z);
        float2 interval = (float2(FarSeaFloor, FarSeaTop) - ro.z) * invZ;
        float start = max(far * .20, min(interval.x, interval.y));
        float end = min(min(max(interval.x, interval.y), sceneT), fadeEnd);
        // Opaque near clouds hide everything behind them.
        if (cloudOpacity > .985 && volumeDepth < start) end = start;
        if (start >= end) return float3(0, 0, fadeEnd);

        const int steps = 26;
        float ratio = exp2(log2(end / start) / steps);
        float previousT = start;
        float4 bank = FarSeaBank(ro.xy + rd.xy * start, FarSeaMip(start));
        float2 previousGap = FarBankGap(ro.z + rd.z * start, bank);
        float hitT = max(previousGap.x, previousGap.y) < 0 && bank.z > .035 ? start : -1;
        [loop] for (int i = 1; i <= steps && hitT < 0; i++)
        {
            float t = i == steps ? end : previousT * ratio;
            bank = FarSeaBank(ro.xy + rd.xy * t, FarSeaMip(t));
            float2 gap = FarBankGap(ro.z + rd.z * t, bank);
            bool fromBelow = previousGap.y > previousGap.x;
            float before = fromBelow ? previousGap.y : previousGap.x;
            float after = fromBelow ? gap.y : gap.x;
            if (bank.z > .035 && after < 0)
            {
                float a = previousT, b = t, ga = max(.001, before), gb = after;
                [unroll] for (int r = 0; r < 2; r++)
                {
                    float m = lerp(a, b, saturate(ga / max(1e-4, ga - gb)));
                    float4 mid = FarSeaBank(ro.xy + rd.xy * m, FarSeaMip(m));
                    float2 boundary = FarBankGap(ro.z + rd.z * m, mid);
                    float gm = fromBelow ? boundary.y : boundary.x;
                    if (mid.z <= .035) gm = max(.3, gm);
                    if (gm < 0) { b = m; gb = gm; }
                    else { a = m; ga = gm; }
                }
                hitT = b;
            }
            previousT = t;
            previousGap = gap;
        }

        // A grazing ray can step over a narrow root skirt. Test the skirt
        // directly in front of the tower that this pixel hit.
        [branch] if (volumeDepth > far * FarRootStart && volumeDepth < far && (hitT < 0 || hitT > volumeDepth))
        {
            float t = max(start, volumeDepth - max(3, volumeDepth * .012));
            float3 p = ro + rd * t;
            if (t < sceneT && FarRootCoverage(p.xy) > .01)
            {
                bank = FarSeaBank(p.xy, FarSeaMip(t));
                if (p.z > bank.y && p.z < bank.x) hitT = t;
            }
        }

        if (hitT < 0) return float3(0, 0, fadeEnd);
        float3 p = ro + rd * hitT;
        float mip = FarSeaMip(hitT);
        bank = FarSeaBank(p.xy, mip);
        float shade = FarSeaShade(float3(p.xy, min(p.z, bank.x)), bank.w, mip, hitT);
        float opacity = smoothstep(far * .20, far * .54, hitT) * (1 - smoothstep(far * 1.04, fadeEnd, hitT)) *
            smoothstep(.035, .42, bank.z);
        return float3(shade, opacity, hitT);
    }

    // Halton (2, 3) offsets inside a coarse pixel. The far banks are drawn
    // once per frame on the coarse grid; their history gathers these offsets
    // into one filtered pixel.
    static const float2 DistantOffsets[8] =
    {
        float2(.0, -.1667), float2(-.25, .1667), float2(.25, -.3889), float2(-.375, -.0556),
        float2(.125, .2778), float2(-.125, -.2778), float2(.375, .0556), float2(-.4375, .3889)
    };

    float4 DrawDistantSea(Varyings input) : SV_Target
    {
        float2 pixel = OutputPixel(input.positionCS.xy + DistantOffsets[(uint)_FrameSequence & 7]);
        float3 ray = CameraRay(pixel);
        float4 cloud = _CloudResolved.Load(int3((int2)input.positionCS.xy, 0));
        float volumeDepth = cloud.y > .012 ? cloud.z / cloud.y : 0;
        float3 sea = DistantSea(ToField(_WorldSpaceCameraPos), ray.xzy, OpaqueDistance(pixel, ray), volumeDepth, cloud.y);
        return float4(sea.x * sea.y, sea.y, sea.z * sea.y, 0);
    }

    // The banks seen in flight keep their history. A fixed coarse grid drew
    // the lit edges of the far banks a little differently every frame, and the
    // whole band crawled like a mirage. Each frame the banks are sampled at a
    // new offset; the history follows the banks to their place in the last
    // frame and is clamped to the fresh samples around the pixel, so a near
    // cloud passing in front leaves no trail.
    float4 DrawDistantTemporal(Varyings input) : SV_Target
    {
        int2 pixel = (int2)input.positionCS.xy;
        float4 fresh = _CloudDistantCurrent.Load(int3(pixel, 0));
        if (_HistoryValid < .5) return fresh;
        float4 lo = fresh, hi = fresh, sum = fresh;
        [unroll] for (int i = 0; i < 8; i++)
        {
            int2 offset = int2(i % 3, i / 3) - 1;
            if (i >= 4) offset = int2((i + 1) % 3, (i + 1) / 3) - 1;
            float4 neighbor = _CloudDistantCurrent.Load(int3(clamp(pixel + offset, 0, (int2)_CloudSize.xy - 1), 0));
            lo = min(lo, neighbor);
            hi = max(hi, neighbor);
            sum += neighbor;
        }
        // Depth of the banks around the pixel; open sky moves with the far plane.
        float depth = sum.y > .01 ? sum.z / sum.y : _FieldSettings.z;
        float2 screen = OutputPixel(input.positionCS.xy);
        float3 hit = ToField(_WorldSpaceCameraPos) + CameraRay(screen).xzy * depth;
        float3 world = hit.xzy / _FieldSettings.x + float3(0, _FieldSettings.y, 0);
        float2 uv;
        if (!PreviousScreen(world, uv)) return fresh;
        if (any(uv < 0) || any(uv > 1)) return fresh;
        float4 old = clamp(_CloudDistantHistory.SampleLevel(sampler_LinearClamp, uv, 0), lo, hi);
        float motion = length(uv - input.positionCS.xy * _CloudSize.zw) * _CloudSize.y;
        float trust = _HistoryStatic > .5 ? min(.94, _FrameSequence / (1 + _FrameSequence))
            : lerp(.88, .72, smoothstep(.25, 2, motion));
        return lerp(fresh, old, min(trust, _FrameSequence / (1 + _FrameSequence)));
    }

    float3 ReadDistantSea(float2 pixel)
    {
        // The projected banks use the wider tent from Round 8. Premultiplied
        // key and depth follow the coverage through gaps between far puffs.
        float2 uv = pixel * _CloudOutputSize.zw;
        float2 o = _CloudOutputSize.zw;
        float3 sea = .25 * (
            _CloudDistant.SampleLevel(sampler_LinearClamp, uv + float2(-o.x, -o.y), 0).xyz +
            _CloudDistant.SampleLevel(sampler_LinearClamp, uv + float2( o.x, -o.y), 0).xyz +
            _CloudDistant.SampleLevel(sampler_LinearClamp, uv + float2(-o.x,  o.y), 0).xyz +
            _CloudDistant.SampleLevel(sampler_LinearClamp, uv + float2( o.x,  o.y), 0).xyz);
        sea.xz /= max(.0001, sea.y);
        return sea;
    }

    float4 DrawJunctionDebug(Varyings input) : SV_Target
    {
        float2 pixel = input.positionCS.xy;
        float3 ray = CameraRay(pixel);
        float removed;
        uint samples;
        MarchCloudField(ToField(_WorldSpaceCameraPos), ray.xzy, OpaqueDistance(pixel, ray), .5, samples, removed);
        return float4(ReadDistantSea(pixel).y, saturate(removed), 0, 1);
    }

    // The clouds (key, coverage, hit distance) and the far banks (key,
    // coverage, distance) at an output pixel, as the composite draws them.
    float4 CompositeClouds(float2 pixel, float sceneT, out float opacity, out float3 distant)
    {
        float4 cloud = Upsample(pixel, sceneT);
        if (_UseRefinement > .5)
        {
            float4 native = _CloudRefinement.Load(int3((int2)pixel, 0));
            float weight = RefinementWeight(pixel, sceneT, native);
            float2 coverage = float2(cloud.y * (1 - weight), native.y * weight);
            cloud.xz = (cloud.xz * coverage.x + native.xz * coverage.y) / max(.00005, coverage.x + coverage.y);
            cloud.y = coverage.x + coverage.y;
        }
        float distanceFade = 1 - smoothstep(_FieldSettings.z * .72, _FieldSettings.z, cloud.z);
        opacity = saturate(cloud.y * distanceFade);
        distant = ReadDistantSea(pixel);
        distant.y *= smoothstep(0, 3, sceneT - distant.z);
        return cloud;
    }

    float4 DrawComposite(Varyings input) : SV_Target
    {
        float3 rd = CameraRay(input.positionCS.xy);
        float sceneT = OpaqueDistance(input.positionCS.xy, rd);
        float opacity;
        float3 distant;
        float4 cloud = CompositeClouds(input.positionCS.xy, sceneT, opacity, distant);
        if (_CaptureMode > 1.5) return float4(cloud.x, opacity, 0, 1);
        if (_CaptureMode > .5) return float4(opacity.xxx, 1);

        float3 haze = FogColor(rd);
        float3 color = lerp(ColorLut(cloud.x), haze, CloudFog(cloud.z));
        float3 ro = ToField(_WorldSpaceCameraPos);
        float4 floor = CloudFloor(ro, rd.xzy, sceneT);
        float3 result = color * opacity;
        float remaining = 1 - opacity;
        [branch] if (distant.y > .0001)
        {
            float fog = lerp(CloudFog(distant.z), .88,
                smoothstep(_FieldSettings.z * .80, _FieldSettings.z * 1.48, distant.z));
            float3 seaColor = lerp(ColorLut(distant.x), haze, fog);
            float band = max(3, distant.z * .01);
            float seaInFront = smoothstep(-band, band, cloud.z - distant.z);
            result += seaColor * (distant.y * remaining) +
                (seaColor - color) * (seaInFront * distant.y * opacity);
            remaining *= 1 - distant.y;
        }
        return float4(result + floor.rgb * (floor.a * remaining), 1 - remaining * (1 - floor.a));
    }

    // Screen motion of a camera-relative world point since the last frame, in
    // HDRP's motion vector encoding (see CameraMotionVectors.shader).
    float2 ScreenMotion(float3 positionWS)
    {
        float4 current = mul(UNITY_MATRIX_UNJITTERED_VP, float4(positionWS, 1));
        float4 previous = mul(UNITY_MATRIX_PREV_VP, float4(positionWS, 1));
        float2 motion = current.xy / current.w - previous.xy / previous.w;
    #if UNITY_UV_STARTS_AT_TOP
        motion.y = -motion.y;
    #endif
        return clamp(motion, -.999, .999) * .5;
    }

    // The clouds carry no depth, so HDRP took them for the sky: its TAA and
    // motion blur moved them like stars. Climbing or sinking, the clouds below
    // slid under a history that stood still and smeared. Here the clouds and
    // the far banks write the motion of what the pixel shows.
    float4 DrawMotion(Varyings input) : SV_Target
    {
        float2 pixel = input.positionCS.xy;
        float3 rd = CameraRay(pixel);
        float sceneT = OpaqueDistance(pixel, rd);
        float opacity;
        float3 distant;
        float4 cloud = CompositeClouds(pixel, sceneT, opacity, distant);
        float sea = distant.y * (1 - opacity);
        float alpha = opacity + sea;
        if (alpha < .02) discard;
        float3 eye = GetCurrentViewPosition();
        float meters = 1 / _FieldSettings.x;
        float2 motion = (ScreenMotion(eye + rd * (cloud.z * meters)) * opacity +
            ScreenMotion(eye + rd * (distant.z * meters)) * sea) / alpha;
        // What shows through a thin cloud: the sky or the ground behind it.
        float depth = LoadCameraDepth((uint2)min(pixel, _CloudOutputSize.xy - 1));
        PositionInputs behind = GetPositionInput(pixel, _CloudOutputSize.zw, depth, UNITY_MATRIX_I_VP, UNITY_MATRIX_V);
        return float4(lerp(ScreenMotion(behind.positionWS), motion, saturate(alpha)), 0, 0);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Name "Palette sky"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DrawSky
            ENDHLSL
        }
        Pass
        {
            Name "Cloud march"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DrawMarch
            ENDHLSL
        }
        Pass
        {
            Name "Cloud temporal"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DrawTemporal
            ENDHLSL
        }
        Pass
        {
            Name "Cloud composite"
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DrawComposite
            ENDHLSL
        }
        Pass
        {
            Name "Cloud opacity and key"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DrawComposite
            ENDHLSL
        }
        Pass
        {
            Name "Cloud key denoise"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DrawDenoise
            ENDHLSL
        }
        Pass
        {
            Name "Cloud march diagnostics"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DrawMarchSamples
            ENDHLSL
        }
        Pass
        {
            Name "Distant sea volume"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DrawDistantSea
            ENDHLSL
        }
        Pass
        {
            Name "Cloud junction diagnostics"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DrawJunctionDebug
            ENDHLSL
        }
        Pass
        {
            Name "Cloud edge motion resolve"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DrawRefinementResolve
            ENDHLSL
        }
        Pass
        {
            Name "Cloud refinement diagnostics"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DrawRefinementMask
            ENDHLSL
        }
        Pass
        {
            Name "Distant sea temporal"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DrawDistantTemporal
            ENDHLSL
        }
        Pass
        {
            Name "Cloud motion vectors"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DrawMotion
            ENDHLSL
        }
    }
}
