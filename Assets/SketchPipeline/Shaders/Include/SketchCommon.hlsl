#ifndef SKETCH_COMMON_INCLUDED
#define SKETCH_COMMON_INCLUDED

// ═══════════════════════════════════════════════════════════════
// SKETCH COMMON — Shared structs, globals, and vertex transforms
// Used by all Sketch SRP shaders.
//
// NOTE: We include ONLY the minimal SRP Core headers we need.
// We do NOT include UnityInstancing.hlsl to avoid redefinition
// conflicts with unity_ObjectToWorld. Our custom SRP manages
// its own CBUFFER layout.
// ═══════════════════════════════════════════════════════════════

// ── Platform-agnostic texture macros ──
// These match what Unity/SRP Core defines, but without pulling in
// any headers that redeclare unity_ObjectToWorld.
#ifndef TEXTURE2D_DEF
#define TEXTURE2D_DEF
#define TEXTURE2D(textureName) Texture2D textureName
#define SAMPLER(samplerName)   SamplerState samplerName
#define SAMPLE_TEXTURE2D(textureName, samplerName, coord) textureName.Sample(samplerName, coord)
#endif

// ── CBUFFER macros ──
#ifndef CBUFFER_START
    #define CBUFFER_START(name) cbuffer name {
    #define CBUFFER_END };
#endif

// ── Unity built-in per-draw data ──
// SRP Batcher requires these in a CBUFFER named "UnityPerDraw"
CBUFFER_START(UnityPerDraw)
    float4x4 unity_ObjectToWorld;
    float4x4 unity_WorldToObject;
    float4   unity_LODFade;
    float4   unity_WorldTransformParams;
    float4   unity_RenderingLayer;
CBUFFER_END

// ── Unity built-in per-camera/per-frame data ──
// Set by context.SetupCameraProperties(camera)
float4x4 unity_MatrixVP;
float4x4 unity_MatrixV;
float4x4 unity_MatrixInvV;
float4x4 unity_MatrixInvP;
float4   _WorldSpaceCameraPos;
float4   _ScreenParams;       // x=width, y=height, z=1+1/w, w=1+1/h
float4   _ZBufferParams;      // depth linearization params
float4   _ProjectionParams;   // x=1(-1 flipped), y=near, z=far, w=1/far

// ── Global uniforms (set from C# SketchPipelineInstance) ──
float4 _PaperColor;
float4 _InkColor;
float4 _MainLightDir;

float _StrokeFrequency;
float _StrokeThickness;
float _NoiseStrength;
float _NoiseScale;
float _CrossHatchAngle;
int   _MaxHatchLayers;

float _EnableDistanceLOD;
float _LODNearDist;
float _LODFarDist;
float _LODFarDetail;

float _EnableLineAA;
float _AASmoothWidth;

float4 _OutlineColor;
float _OutlineThickness;
float _DepthThreshold;
float _NormalThreshold;
float _DepthDistanceScale;
float _OutlineMode;

// ── Vertex structures ──
struct SketchAttributes
{
    float3 positionOS : POSITION;
    float3 normalOS   : NORMAL;
};

struct SketchVaryings
{
    float4 positionCS : SV_POSITION;
    float3 normalWS   : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    float4 screenPos   : TEXCOORD2;
};

// ── Fullscreen triangle vertex structures ──
struct FullscreenAttributes
{
    uint vertexID : SV_VertexID;
};

struct FullscreenVaryings
{
    float4 positionCS : SV_POSITION;
    float2 uv         : TEXCOORD0;
};

// ═══════════════════════════════════════════════════════════════
// TRANSFORMS
// ═══════════════════════════════════════════════════════════════

float3 TransformObjectToWorld(float3 posOS)
{
    return mul(unity_ObjectToWorld, float4(posOS, 1.0)).xyz;
}

float4 TransformWorldToHClip(float3 posWS)
{
    return mul(unity_MatrixVP, float4(posWS, 1.0));
}

float3 TransformObjectToWorldNormal(float3 normalOS)
{
    return normalize(mul((float3x3)unity_ObjectToWorld, normalOS));
}

float4 ComputeScreenPos(float4 posCS)
{
    float4 o = posCS * 0.5;
    o.xy = float2(o.x, o.y * _ProjectionParams.x) + o.w;
    o.zw = posCS.zw;
    return o;
}

// ── Standard vertex transform for geometry shaders ──
SketchVaryings SketchVertex(SketchAttributes input)
{
    SketchVaryings output;
    output.positionWS = TransformObjectToWorld(input.positionOS);
    output.positionCS = TransformWorldToHClip(output.positionWS);
    output.normalWS = TransformObjectToWorldNormal(input.normalOS);
    output.screenPos = ComputeScreenPos(output.positionCS);
    return output;
}

// ── Fullscreen triangle vertex (procedural, no VBO needed) ──
FullscreenVaryings FullscreenVertex(FullscreenAttributes input)
{
    FullscreenVaryings output;
    
    float2 uv = float2((input.vertexID << 1) & 2, input.vertexID & 2);
    output.positionCS = float4(uv * 2.0 - 1.0, 0.0, 1.0);
    
    #if UNITY_UV_STARTS_AT_TOP
    output.uv = float2(uv.x, 1.0 - uv.y);
    #else
    output.uv = uv;
    #endif
    
    return output;
}

// ── Depth utilities ──
float LinearEyeDepthCustom(float depth)
{
    return 1.0 / (_ZBufferParams.z * depth + _ZBufferParams.w);
}

// ── Distance LOD factor ──
float ComputeDistanceLOD(float3 positionWS)
{
    float dist = distance(positionWS, _WorldSpaceCameraPos.xyz);
    float t = saturate((dist - _LODNearDist) / max(_LODFarDist - _LODNearDist, 0.001));
    return lerp(1.0, _LODFarDetail, t * _EnableDistanceLOD);
}

#endif // SKETCH_COMMON_INCLUDED
