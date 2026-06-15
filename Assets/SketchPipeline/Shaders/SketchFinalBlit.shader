Shader "SketchPipeline/FinalBlit"
{
    // ═══════════════════════════════════════════════════════════
    // FINAL BLIT — Simple fullscreen copy to backbuffer
    // Copies the composited result to the camera target.
    // Zero overhead — just a texture sample.
    // ═══════════════════════════════════════════════════════════
    
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        
        Pass
        {
            Name "SketchFinalBlit"
            
            Cull Off
            ZWrite Off
            ZTest Always
            
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            
            #include "Assets/SketchPipeline/Shaders/Include/SketchCommon.hlsl"
            
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            
            FullscreenVaryings vert(FullscreenAttributes input)
            {
                return FullscreenVertex(input);
            }
            
            float4 frag(FullscreenVaryings input) : SV_Target
            {
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
            }
            
            ENDHLSL
        }
    }
    
    FallBack Off
}
