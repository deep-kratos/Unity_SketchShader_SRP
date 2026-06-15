#ifndef PROCEDURAL_NOISE_INCLUDED
#define PROCEDURAL_NOISE_INCLUDED

// ═══════════════════════════════════════════════════════════════
// PROCEDURAL NOISE — Pure-math noise for organic line distortion
// No textures. Designed for Intel UHD 630 — minimal ALU cost.
// ═══════════════════════════════════════════════════════════════

// ── Hash functions (1 ALU cycle each on most GPUs) ──

// 2D → 1D hash — fast pseudo-random
float hash21(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

// 2D → 2D hash — for vector displacement fields
float2 hash22(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.xx + p3.yz) * p3.zy);
}

// 1D → 1D hash
float hash11(float p)
{
    p = frac(p * 0.1031);
    p *= p + 33.33;
    p *= p + p;
    return frac(p);
}

// ── Value noise (smooth, cheap, GPU-friendly) ──
// Uses bilinear interpolation of hashed grid corners.
// Total cost: 4 hash lookups + 2 lerps = ~8 ALU ops.

float valueNoise(float2 uv)
{
    float2 i = floor(uv);
    float2 f = frac(uv);
    
    // Hermite smoothing (cubic interpolation — removes grid artifacts)
    f = f * f * (3.0 - 2.0 * f);
    
    // Sample 4 corners of the grid cell
    float a = hash21(i);
    float b = hash21(i + float2(1.0, 0.0));
    float c = hash21(i + float2(0.0, 1.0));
    float d = hash21(i + float2(1.0, 1.0));
    
    // Bilinear interpolation
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// ── Fractal Brownian Motion (multi-octave noise) ──
// For richer organic distortion at close range.
// maxOctaves should be controlled by quality preset (2 for Low, 3 for High).

float fbm(float2 uv, int octaves)
{
    float value = 0.0;
    float amplitude = 0.5;
    float frequency = 1.0;
    
    for (int i = 0; i < octaves; i++)
    {
        value += amplitude * valueNoise(uv * frequency);
        frequency *= 2.0;
        amplitude *= 0.5;
    }
    
    return value;
}

// ── Distortion field — generates a 2D displacement vector ──
// Used to warp the hatching line coordinates for hand-drawn effect.
// Returns a float2 offset to add to UVs.

float2 distortionField(float2 uv, float scale, float strength)
{
    float nx = valueNoise(uv * scale) * 2.0 - 1.0;
    float ny = valueNoise(uv * scale + 100.0) * 2.0 - 1.0;
    return float2(nx, ny) * strength;
}

// ── High-quality distortion with FBM (for close-up detail) ──
float2 distortionFieldHQ(float2 uv, float scale, float strength, int octaves)
{
    float nx = fbm(uv * scale, octaves) * 2.0 - 1.0;
    float ny = fbm(uv * scale + 100.0, octaves) * 2.0 - 1.0;
    return float2(nx, ny) * strength;
}

#endif // PROCEDURAL_NOISE_INCLUDED
