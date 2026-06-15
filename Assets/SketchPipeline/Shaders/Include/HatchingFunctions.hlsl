#ifndef HATCHING_FUNCTIONS_INCLUDED
#define HATCHING_FUNCTIONS_INCLUDED

// ═══════════════════════════════════════════════════════════════
// HATCHING FUNCTIONS — Multi-style procedural hatching engine
// 100% branchless. Full grayscale range (pure black → pure white).
//
// FEATURES:
// - Multi-directional hatch layers (adapts to light/shadow)
// - Distance LOD (more detail close up, graceful falloff)
// - Built-in smoothstep anti-aliasing (nearly free)
// - Light-direction-aware stroke orientation
// ═══════════════════════════════════════════════════════════════

#include "Assets/SketchPipeline/Shaders/Include/ProceduralNoise.hlsl"

// ── SINGLE HATCH LINE ──
// Generates one set of parallel strokes at a given angle.
// Uses smoothstep AA when enabled — resolves aliasing on Intel UHD 630.
//
// Returns: 0.0 = paper (no ink), 1.0 = full ink

float hatchLine(float2 uv, float angle, float frequency, float thickness, float2 distortion)
{
    // Rotate UV by angle and project onto 1D axis
    float s, c;
    sincos(angle, s, c);
    float projected = dot(uv + distortion, float2(s, c));
    
    // Generate sine wave
    float wave = sin(projected * frequency * 6.28318);
    
    // Convert thickness [0,1] to a threshold in wave space
    // thickness=0 → no ink, thickness=1 → solid ink
    float threshold = 1.0 - thickness * 2.0;
    
    // ── Thresholding with toggleable AA ──
    // AA OFF: hard step() → crisp, aliased lines (fastest)
    // AA ON:  smoothstep() with fwidth-based width → smooth edges
    float hardEdge = step(threshold, wave);
    
    float pixelWidth = fwidth(projected * frequency * 6.28318) * _AASmoothWidth;
    float softEdge = smoothstep(threshold - pixelWidth, threshold + pixelWidth, wave);
    
    // Branchless toggle: lerp picks hard or soft based on _EnableLineAA (0 or 1)
    return lerp(hardEdge, softEdge, _EnableLineAA);
}

// ── HATCH LINE (THIN VARIANT) ──
// Same as above but with narrower, more precise strokes for cross-hatching

float hatchLineThin(float2 uv, float angle, float frequency, float thickness, float2 distortion)
{
    float s, c;
    sincos(angle, s, c);
    float projected = dot(uv + distortion, float2(s, c));
    
    // Use absolute sine for sharper, more defined strokes
    float wave = abs(sin(projected * frequency * 6.28318));
    
    // Toggleable AA (same pattern as hatchLine)
    float hardEdge = 1.0 - step(thickness, wave);
    
    float pixelWidth = fwidth(projected * frequency * 6.28318) * _AASmoothWidth;
    float softEdge = 1.0 - smoothstep(thickness - pixelWidth, thickness + pixelWidth, wave);
    
    return lerp(hardEdge, softEdge, _EnableLineAA);
}

// ═══════════════════════════════════════════════════════════════
// MULTI-STYLE HATCHING ENGINE
// ═══════════════════════════════════════════════════════════════
//
// The hatching style adapts based on:
// 1. NdotL (light intensity) → controls which layers are active
// 2. Light direction → primary strokes orient perpendicular to light
// 3. Distance LOD → reduces layers and frequency at distance
// 4. Shadow depth → denser hatching in deeper shadows
//
// Density zones (full grayscale, pure black to pure white):
//   [1.0 - 0.80] → Pure paper (white)
//   [0.80 - 0.55] → Light hatching: thin, sparse, single-direction
//   [0.55 - 0.35] → Medium hatching: primary + cross-hatch
//   [0.35 - 0.15] → Dense hatching: multiple angles, thicker strokes
//   [0.15 - 0.00] → Near-solid: very dense cross-hatch approaching black
// ═══════════════════════════════════════════════════════════════

float3 proceduralHatch(
    float2 screenUV,       // Screen-space UV [0,1]
    float  NdotL,          // Lambertian term [-1, 1]
    float3 lightDirTS,     // Light direction in tangent/view space (for angle adaptation)
    float  distanceLOD,    // LOD factor [lodFarDetail, 1.0] — 1.0 = close up
    float  frequency,      // Base stroke frequency
    float  thickness,      // Base stroke thickness
    float  crossAngle,     // Cross-hatch angle offset
    float2 distortion      // Noise distortion offset
)
{
    // ── Map NdotL to tonal value [0, 1] ──
    // 0 = darkest shadow, 1 = brightest highlight
    float tonal = saturate(NdotL * 0.5 + 0.5);
    
    // ── Adapt stroke direction to light ──
    // Primary strokes run perpendicular to light direction for natural look
    float lightAngle = atan2(lightDirTS.y, lightDirTS.x);
    float primaryAngle = lightAngle + 1.5708; // +90° perpendicular
    
    // ── Distance LOD: scale frequency and reduce layers ──
    float lodFreq = frequency * distanceLOD;
    float lodDistortion = distortion.x * distanceLOD; // Less noise wobble at distance
    float2 lodDistVec = distortion * distanceLOD;
    
    // ── Effective max layers based on LOD ──
    // At far distance, cap to 2 layers max
    float effectiveMaxLayers = lerp(2.0, (float)_MaxHatchLayers, distanceLOD);
    
    // ═══════════════════════════════════════════
    // LAYER 1: Light single-hatch
    // Active when tonal < 0.80
    // Thin, sparse strokes along primary direction
    // ═══════════════════════════════════════════
    float layer1Mask = 1.0 - smoothstep(0.75, 0.80, tonal);
    float layer1 = hatchLine(screenUV, primaryAngle, lodFreq, thickness * 0.35, lodDistVec);
    layer1 *= layer1Mask;
    
    // ═══════════════════════════════════════════
    // LAYER 2: Cross-hatch
    // Active when tonal < 0.55
    // Perpendicular strokes added for medium shadows
    // ═══════════════════════════════════════════
    float layer2Mask = 1.0 - smoothstep(0.50, 0.55, tonal);
    layer2Mask *= step(1.5, effectiveMaxLayers); // Only if LOD allows 2+ layers
    float layer2 = hatchLine(screenUV, primaryAngle + crossAngle, lodFreq * 0.9, thickness * 0.4, lodDistVec * 1.1);
    layer2 *= layer2Mask;
    
    // ═══════════════════════════════════════════
    // LAYER 3: Dense multi-angle hatch
    // Active when tonal < 0.35
    // Additional diagonal strokes for deep shadows
    // ═══════════════════════════════════════════
    float layer3Mask = 1.0 - smoothstep(0.30, 0.35, tonal);
    layer3Mask *= step(2.5, effectiveMaxLayers); // Only if LOD allows 3+ layers
    float layer3 = hatchLineThin(screenUV, primaryAngle + crossAngle * 0.5, lodFreq * 1.3, thickness * 0.3, lodDistVec * 0.8);
    layer3 *= layer3Mask;
    
    // ═══════════════════════════════════════════
    // LAYER 4: Ultra-dense fill
    // Active when tonal < 0.15
    // Very tight, thick strokes approaching solid black
    // ═══════════════════════════════════════════
    float layer4Mask = 1.0 - smoothstep(0.10, 0.15, tonal);
    layer4Mask *= step(3.5, effectiveMaxLayers); // Only if LOD allows 4 layers
    float layer4 = hatchLine(screenUV, primaryAngle + crossAngle * 0.25, lodFreq * 1.8, thickness * 0.55, lodDistVec * 0.6);
    layer4 *= layer4Mask;
    
    // ═══════════════════════════════════════════
    // COMPOSITE: Combine all layers
    // ═══════════════════════════════════════════
    float totalInk = saturate(layer1 + layer2 + layer3 + layer4);
    
    // ── Ambient fill for deepest shadows ──
    // Smoothly blend to solid ink in the very darkest areas
    float ambientFill = 1.0 - smoothstep(0.0, 0.10, tonal);
    totalInk = max(totalInk, ambientFill);
    
    // ── Lerp between paper and ink ──
    return lerp(_PaperColor.rgb, _InkColor.rgb, totalInk);
}

// ═══════════════════════════════════════════════════════════════
// SIMPLIFIED HATCHING (for Low quality / Intel UHD 630)
// Only 2 layers, no light-direction adaptation
// ═══════════════════════════════════════════════════════════════

float3 proceduralHatchSimple(
    float2 screenUV,
    float  NdotL,
    float  frequency,
    float  thickness,
    float  crossAngle,
    float2 distortion
)
{
    float tonal = saturate(NdotL * 0.5 + 0.5);
    
    // Fixed angle (45°) — no light adaptation
    float primaryAngle = 0.7854;
    
    // Layer 1: Single hatch
    float layer1Mask = 1.0 - smoothstep(0.65, 0.70, tonal);
    float layer1 = hatchLine(screenUV, primaryAngle, frequency, thickness * 0.4, distortion);
    layer1 *= layer1Mask;
    
    // Layer 2: Cross hatch
    float layer2Mask = 1.0 - smoothstep(0.35, 0.40, tonal);
    float layer2 = hatchLine(screenUV, primaryAngle + crossAngle, frequency * 0.85, thickness * 0.45, distortion);
    layer2 *= layer2Mask;
    
    // Ambient fill
    float ambientFill = 1.0 - smoothstep(0.0, 0.12, tonal);
    float totalInk = saturate(layer1 + layer2);
    totalInk = max(totalInk, ambientFill);
    
    return lerp(_PaperColor.rgb, _InkColor.rgb, totalInk);
}

#endif // HATCHING_FUNCTIONS_INCLUDED
