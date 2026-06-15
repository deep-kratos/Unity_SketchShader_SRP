Shader "SketchPipeline/Normals"
{
    // ═══════════════════════════════════════════════════════════
    // WORLD-SPACE NORMALS OUTPUT SHADER
    // Captures surface orientation for the Sobel edge detection pass.
    // Outputs world-space normals encoded to [0,1] RGB.
    // ═══════════════════════════════════════════════════════════
    
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        
        Pass
        {
            Name "SketchNormals"
            Tags { "LightMode" = "SketchNormals" }
            
            Cull Back
            ZWrite Off
            ZTest LEqual
            
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            
            #include "Assets/SketchPipeline/Shaders/Include/SketchCommon.hlsl"
            
            SketchVaryings vert(SketchAttributes input)
            {
                return SketchVertex(input);
            }
            
            float4 frag(SketchVaryings input) : SV_Target
            {
                float3 normalWS = normalize(input.normalWS);
                // Encode [-1,1] to [0,1] for storage in R16G16B16A16_SFloat
                return float4(normalWS * 0.5 + 0.5, 1.0);
            }
            
            ENDHLSL
        }
    }
    
    FallBack Off
}
