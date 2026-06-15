Shader "SketchPipeline/Hatching"
{
    // ═══════════════════════════════════════════════════════════
    // PROCEDURAL HATCHING SURFACE SHADER
    // The override material that replaces ALL authored materials.
    // Generates manga-style cross-hatching purely through math.
    // ═══════════════════════════════════════════════════════════
    
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        
        Pass
        {
            Name "SketchForward"
            Tags { "LightMode" = "SketchForward" }
            
            Cull Back
            ZWrite On
            ZTest LEqual
            
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            
            // Quality keyword for iGPU optimization
            #pragma multi_compile _ _SKETCH_QUALITY_LOW
            
            #include "Assets/SketchPipeline/Shaders/Include/SketchCommon.hlsl"
            #include "Assets/SketchPipeline/Shaders/Include/HatchingFunctions.hlsl"
            
            SketchVaryings vert(SketchAttributes input)
            {
                return SketchVertex(input);
            }
            
            float4 frag(SketchVaryings input) : SV_Target
            {
                // ── 1. Surface normal (already in world space) ──
                float3 normalWS = normalize(input.normalWS);
                
                // ── 2. Lighting calculation ──
                float3 lightDir = normalize(_MainLightDir.xyz);
                float NdotL = dot(normalWS, lightDir);
                
                // ── 3. Screen-space UV for hatching ──
                float2 screenUV = input.screenPos.xy / input.screenPos.w;
                screenUV *= _ScreenParams.xy / 100.0; // Scale to reasonable hatching density
                
                // ── 4. Distance LOD ──
                float distLOD = ComputeDistanceLOD(input.positionWS);
                
                // ── 5. Noise distortion ──
                float2 distortion = distortionField(screenUV, _NoiseScale, _NoiseStrength);
                
                // ── 6. Light direction in view space for adaptive angles ──
                float3 lightDirVS = mul((float3x3)unity_MatrixV, lightDir);
                
                // ── 7. Procedural hatching ──
                float3 hatchColor;
                
                #ifdef _SKETCH_QUALITY_LOW
                    // Simplified path for Intel UHD 630
                    hatchColor = proceduralHatchSimple(
                        screenUV, NdotL,
                        _StrokeFrequency, _StrokeThickness,
                        _CrossHatchAngle, distortion
                    );
                #else
                    // Full quality — multi-style adaptive hatching
                    hatchColor = proceduralHatch(
                        screenUV, NdotL, lightDirVS,
                        distLOD,
                        _StrokeFrequency, _StrokeThickness,
                        _CrossHatchAngle, distortion
                    );
                #endif
                
                return float4(hatchColor, 1.0);
            }
            
            ENDHLSL
        }
    }
    
    FallBack Off
}
