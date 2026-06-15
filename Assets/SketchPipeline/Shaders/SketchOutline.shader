Shader "SketchPipeline/Outline"
{
    // ═══════════════════════════════════════════════════════════════
    // SOBEL EDGE DETECTION POST-PROCESS SHADER
    // Detects silhouette and internal edges from depth + normal buffers.
    // Supports both screen-space (fixed pixel) and world-space outlines.
    // Built-in anti-aliased thresholding via smoothstep.
    //
    // Designed for Intel UHD 630:
    // - Default mode uses optimized 4-tap cross pattern (not full 3x3)
    // - Ultra quality enables full 8-tap Sobel for better edge detection
    // ═══════════════════════════════════════════════════════════════
    
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        
        Pass
        {
            Name "SketchOutline"
            Tags { "LightMode" = "SketchOutline" }
            
            Cull Off
            ZWrite Off
            ZTest Always
            
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            
            // Quality variant
            #pragma multi_compile _ _OUTLINE_FULL_SOBEL
            
            #include "Assets/SketchPipeline/Shaders/Include/SketchCommon.hlsl"
            
            // ── Input textures from previous passes ──
            TEXTURE2D(_ColorTex);
            SAMPLER(sampler_ColorTex);
            float4 _ColorTex_TexelSize; // (1/w, 1/h, w, h)
            
            TEXTURE2D(_DepthTex);
            SAMPLER(sampler_DepthTex);
            float4 _DepthTex_TexelSize;
            
            TEXTURE2D(_NormalsTex);
            SAMPLER(sampler_NormalsTex);
            
            // ── Vertex shader (fullscreen triangle) ──
            FullscreenVaryings vert(FullscreenAttributes input)
            {
                return FullscreenVertex(input);
            }
            
            // ── Depth sampling helper ──
            float SampleDepth(float2 uv)
            {
                float rawDepth = SAMPLE_TEXTURE2D(_DepthTex, sampler_DepthTex, uv).r;
                return LinearEyeDepthCustom(rawDepth);
            }
            
            // ── Normal sampling helper ──
            float3 SampleNormal(float2 uv)
            {
                float3 encoded = SAMPLE_TEXTURE2D(_NormalsTex, sampler_NormalsTex, uv).rgb;
                return encoded * 2.0 - 1.0; // Decode [0,1] → [-1,1]
            }
            
            // ═══════════════════════════════════════════
            // EDGE DETECTION — 4-TAP CROSS PATTERN
            // (Default / Low-Medium quality)
            // ═══════════════════════════════════════════
            
            float ComputeDepthEdge4Tap(float2 uv, float2 texelSize)
            {
                float d_center = SampleDepth(uv);
                float d_right  = SampleDepth(uv + float2( texelSize.x, 0));
                float d_left   = SampleDepth(uv + float2(-texelSize.x, 0));
                float d_up     = SampleDepth(uv + float2(0,  texelSize.y));
                float d_down   = SampleDepth(uv + float2(0, -texelSize.y));
                
                float edge = abs(d_right - d_left) + abs(d_up - d_down);
                
                // Optionally scale threshold by depth (prevents edge loss at distance)
                float threshold = _DepthThreshold * (1.0 + d_center * _DepthDistanceScale * 0.1);
                
                return smoothstep(threshold * 0.5, threshold, edge);
            }
            
            float ComputeNormalEdge4Tap(float2 uv, float2 texelSize)
            {
                float3 n_center = SampleNormal(uv);
                float3 n_right  = SampleNormal(uv + float2( texelSize.x, 0));
                float3 n_left   = SampleNormal(uv + float2(-texelSize.x, 0));
                float3 n_up     = SampleNormal(uv + float2(0,  texelSize.y));
                float3 n_down   = SampleNormal(uv + float2(0, -texelSize.y));
                
                // Compute angular difference via dot product
                float edge_h = 1.0 - dot(n_left, n_right);
                float edge_v = 1.0 - dot(n_up, n_down);
                float edge = edge_h + edge_v;
                
                return smoothstep(_NormalThreshold * 0.5, _NormalThreshold, edge);
            }
            
            // ═══════════════════════════════════════════
            // EDGE DETECTION — FULL 3×3 SOBEL
            // (High / Ultra quality only)
            // ═══════════════════════════════════════════
            
            #ifdef _OUTLINE_FULL_SOBEL
            float ComputeDepthEdgeSobel(float2 uv, float2 texelSize)
            {
                // 3x3 neighborhood sampling
                float d_tl = SampleDepth(uv + float2(-texelSize.x,  texelSize.y));
                float d_t  = SampleDepth(uv + float2(0,             texelSize.y));
                float d_tr = SampleDepth(uv + float2( texelSize.x,  texelSize.y));
                float d_l  = SampleDepth(uv + float2(-texelSize.x,  0));
                float d_r  = SampleDepth(uv + float2( texelSize.x,  0));
                float d_bl = SampleDepth(uv + float2(-texelSize.x, -texelSize.y));
                float d_b  = SampleDepth(uv + float2(0,            -texelSize.y));
                float d_br = SampleDepth(uv + float2( texelSize.x, -texelSize.y));
                
                // Sobel horizontal kernel: [-1 0 1; -2 0 2; -1 0 1]
                float gx = -d_tl - 2.0 * d_l - d_bl + d_tr + 2.0 * d_r + d_br;
                
                // Sobel vertical kernel: [1 2 1; 0 0 0; -1 -2 -1]
                float gy = d_tl + 2.0 * d_t + d_tr - d_bl - 2.0 * d_b - d_br;
                
                float edge = sqrt(gx * gx + gy * gy);
                
                float d_center = SampleDepth(uv);
                float threshold = _DepthThreshold * (1.0 + d_center * _DepthDistanceScale * 0.1);
                
                return smoothstep(threshold * 0.5, threshold, edge);
            }
            
            float ComputeNormalEdgeSobel(float2 uv, float2 texelSize)
            {
                float3 n_tl = SampleNormal(uv + float2(-texelSize.x,  texelSize.y));
                float3 n_t  = SampleNormal(uv + float2(0,             texelSize.y));
                float3 n_tr = SampleNormal(uv + float2( texelSize.x,  texelSize.y));
                float3 n_l  = SampleNormal(uv + float2(-texelSize.x,  0));
                float3 n_r  = SampleNormal(uv + float2( texelSize.x,  0));
                float3 n_bl = SampleNormal(uv + float2(-texelSize.x, -texelSize.y));
                float3 n_b  = SampleNormal(uv + float2(0,            -texelSize.y));
                float3 n_br = SampleNormal(uv + float2( texelSize.x, -texelSize.y));
                
                // Sobel on each normal component
                float3 gx = -n_tl - 2.0 * n_l - n_bl + n_tr + 2.0 * n_r + n_br;
                float3 gy = n_tl + 2.0 * n_t + n_tr - n_bl - 2.0 * n_b - n_br;
                
                float edge = length(gx) + length(gy);
                
                return smoothstep(_NormalThreshold * 0.5, _NormalThreshold, edge);
            }
            #endif
            
            // ═══════════════════════════════════════════
            // FRAGMENT SHADER — Composite
            // ═══════════════════════════════════════════
            
            float4 frag(FullscreenVaryings input) : SV_Target
            {
                float2 uv = input.uv;
                
                // ── Skip Outline for Skybox/Background ──
                float centerDepth = SampleDepth(uv);
                if (centerDepth >= _ProjectionParams.z - 2.0)
                {
                    return SAMPLE_TEXTURE2D(_ColorTex, sampler_ColorTex, uv);
                }
                
                // ── Compute outline thickness ──
                float2 texelSize = _DepthTex_TexelSize.xy;
                
                // Screen-space mode: fixed pixel width
                float2 outlineTexel = texelSize * _OutlineThickness;
                
                // World-space mode: scale thickness by depth
                // Closer objects get thicker outlines, farther get thinner
                float worldScaleFactor = 1.0 / max(centerDepth * 0.1, 0.01);
                float2 worldTexel = texelSize * _OutlineThickness * worldScaleFactor * 10.0;
                
                // Select mode (branchless)
                float2 finalTexel = lerp(outlineTexel, worldTexel, _OutlineMode);
                
                // ── Edge detection ──
                float depthEdge;
                float normalEdge;
                
                #ifdef _OUTLINE_FULL_SOBEL
                    depthEdge = ComputeDepthEdgeSobel(uv, finalTexel);
                    normalEdge = ComputeNormalEdgeSobel(uv, finalTexel);
                #else
                    depthEdge = ComputeDepthEdge4Tap(uv, finalTexel);
                    normalEdge = ComputeNormalEdge4Tap(uv, finalTexel);
                #endif
                
                // ── Combine edges ──
                float edgeStrength = saturate(depthEdge + normalEdge);
                
                // ── Sample the hatched color ──
                float4 sceneColor = SAMPLE_TEXTURE2D(_ColorTex, sampler_ColorTex, uv);
                
                // ── Composite: blend edge color over scene ──
                float3 finalColor = lerp(sceneColor.rgb, _OutlineColor.rgb, edgeStrength);
                
                return float4(finalColor, 1.0);
            }
            
            ENDHLSL
        }
    }
    
    FallBack Off
}
