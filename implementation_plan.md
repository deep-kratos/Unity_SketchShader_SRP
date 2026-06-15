# Procedural Sketch SRP — Custom Render Pipeline for Unity 6.3

Build a fully custom Scriptable Render Pipeline that replaces Unity's URP/HDRP with a **procedural, textureless manga/sketch renderer**. All shading is generated mathematically on the GPU — no Tonal Art Map textures, no authored materials. The pipeline uses Unity 6.3's **Render Graph API** for optimized GPU resource management.

![Reference — Procedural Hatching & Manga Style](file:///C:/Users/user/.gemini/antigravity-ide/brain/738fdc72-9bff-4919-827d-16fbb1bc5a41/attached_image_0.jpg)

---

## User Review Required

> [!IMPORTANT]
> **URP Removal:** This plan replaces URP entirely with a custom SRP. The existing URP package (`com.unity.render-pipelines.universal@17.3.0`) will be **removed** from the project. All URP-specific assets in `Assets/Settings/` (renderer assets, volume profiles) will become orphaned. Any existing URP materials or Shader Graphs in the scene will stop rendering until reassigned.

> [!WARNING]
> **Scene Rebuild:** The `SampleScene.unity` currently uses URP settings. After switching to the custom SRP, all objects will need to use the new sketch material (or the override will force it anyway). Lighting will be simplified to a single directional light lookup.

> [!IMPORTANT]
> **`com.unity.render-pipelines.core` Dependency:** We keep this package — it provides the `RenderGraph`, `RTHandle`, `CoreUtils`, and HLSL shader libraries (`SpaceTransforms.hlsl`, etc.) that are the backbone of any custom SRP in Unity 6.

---

## Open Questions

> [!IMPORTANT]
> **Paper Color:** Should the "paper" (unhated highlight areas) be pure white `#FFFFFF`, or a slightly warm off-white like `#F5F0E8` to simulate aged/textured paper?

> [!IMPORTANT]
> **Ink Color:** Should strokes be pure black `#000000`, or a softer dark like `#1A1A2E` for a more natural ink look?

> [!IMPORTANT]
> **Hatching Style Preference:** Looking at your reference image, there appear to be multiple styles:
> - **Left sphere**: Very dense, organic, multi-directional hatching (stipple/scribble style)
> - **Center sphere**: Clean, single-direction parallel hatching with cross-hatching in shadows
> - **Right character**: Clean manga outlines with screentone-like dot patterns in shadows
>
> Which style should we prioritize first? I recommend starting with the **center sphere style** (clean parallel + cross-hatching) as the base, since it maps most naturally to the sine-wave procedural approach and can be extended toward the other styles via parameters.

> [!IMPORTANT]
> **Outline Thickness:** Should outlines be a fixed pixel width (screen-space), or should they scale with distance from camera (world-space)?

---

## Architecture Overview

```mermaid
graph TD
    A["SketchPipelineAsset<br/>(ScriptableObject Factory)"] -->|CreatePipeline| B["SketchPipelineInstance<br/>(RenderPipeline)"]
    B -->|Per Camera| C["Culling System<br/>(CullingResults)"]
    C --> D["RenderGraph Recording"]
    
    D --> E["Pass 1: Geometry Pass<br/>(Raster)"]
    D --> F["Pass 2: Normals Pass<br/>(Raster)"]
    D --> G["Pass 3: Outline Pass<br/>(Raster — Fullscreen)"]
    D --> H["Pass 4: Final Composite<br/>(Blit to Backbuffer)"]
    
    E -->|"Color + Depth"| G
    F -->|"Normals RT"| G
    G -->|"Composited Image"| H

    style A fill:#2d2d2d,stroke:#7c4dff,color:#fff
    style B fill:#2d2d2d,stroke:#7c4dff,color:#fff
    style C fill:#1a1a2e,stroke:#448aff,color:#fff
    style E fill:#1b5e20,stroke:#69f0ae,color:#fff
    style F fill:#1b5e20,stroke:#69f0ae,color:#fff
    style G fill:#b71c1c,stroke:#ff5252,color:#fff
    style H fill:#4a148c,stroke:#ea80fc,color:#fff
```

### Render Pass Data Flow

| Pass | Type | Input | Output | Purpose |
|------|------|-------|--------|---------|
| **Geometry** | Raster (RendererList) | CullingResults | Color RT (hatching) + Depth RT | Draw all objects with override hatching material |
| **Normals** | Raster (RendererList) | CullingResults | Normals RT (RGB = world normal) | Capture surface orientation for edge detection |
| **Outline** | Raster (Fullscreen) | Color RT, Depth RT, Normals RT | Composited RT | Sobel edge detection + ink line compositing |
| **Final** | Blit | Composited RT | Backbuffer | Copy final result to screen |

---

## Proposed Changes

### Directory Structure

```
Assets/
├── SketchPipeline/
│   ├── Runtime/
│   │   ├── SketchPipelineAsset.cs          [NEW] — Pipeline factory & global config
│   │   ├── SketchPipelineInstance.cs        [NEW] — Main render loop & RenderGraph orchestration
│   │   ├── Passes/
│   │   │   ├── GeometryPass.cs             [NEW] — Geometry drawing with material override
│   │   │   ├── NormalsPass.cs              [NEW] — World-space normals capture
│   │   │   ├── OutlinePass.cs              [NEW] — Fullscreen Sobel edge detection
│   │   │   └── FinalBlitPass.cs            [NEW] — Blit composite to backbuffer
│   │   └── SketchPipelineSettings.cs       [NEW] — Serializable settings container
│   ├── Shaders/
│   │   ├── SketchHatching.shader           [NEW] — Procedural cross-hatching surface shader
│   │   ├── SketchNormals.shader            [NEW] — World-space normals output shader
│   │   ├── SketchOutline.shader            [NEW] — Fullscreen Sobel post-process shader
│   │   ├── SketchFinalBlit.shader          [NEW] — Simple fullscreen blit shader
│   │   └── Include/
│   │       ├── SketchCommon.hlsl           [NEW] — Shared constants, vertex structs
│   │       ├── ProceduralNoise.hlsl        [NEW] — Hash/noise functions for organic distortion
│   │       └── HatchingFunctions.hlsl      [NEW] — Branchless hatching math library
│   ├── Editor/
│   │   └── SketchPipelineAssetEditor.cs    [NEW] — Custom inspector for pipeline asset
│   └── Materials/
│       ├── SketchHatching.mat              [NEW] — Default hatching material instance
│       ├── SketchNormals.mat               [NEW] — Normals capture material instance
│       ├── SketchOutline.mat               [NEW] — Outline post-process material
│       └── SketchFinalBlit.mat             [NEW] — Final blit material
```

---

### Component 1: Package Configuration

#### [MODIFY] [manifest.json](file:///d:/Deep Proj/unity/Game/Sketch/Packages/manifest.json)

- **Remove** `com.unity.render-pipelines.universal@17.3.0` — we are replacing URP entirely
- **Keep** `com.unity.render-pipelines.core` (transitive dependency from URP, but we'll add it explicitly to ensure it stays when URP is removed)
- The `core` package provides: `RenderGraph`, `RTHandle`, `CoreUtils`, `Blitter`, and all HLSL include libraries (`SpaceTransforms.hlsl`, `Common.hlsl`, `Color.hlsl`)

---

### Component 2: Pipeline Orchestration (Layer 1)

#### [NEW] [SketchPipelineSettings.cs](file:///d:/Deep Proj/unity/Game/Sketch/Assets/SketchPipeline/Runtime/SketchPipelineSettings.cs)

Serializable data class holding all tuneable parameters:

```
[Serializable]
SketchPipelineSettings
├── Hatching
│   ├── paperColor          : Color       (default: warm white)
│   ├── inkColor            : Color       (default: near-black)
│   ├── strokeFrequency     : float       (default: 80.0 — lines per screen unit)
│   ├── strokeThickness     : float [0-1] (default: 0.4 — line width ratio)
│   ├── noiseStrength       : float       (default: 0.15 — organic distortion amount)
│   ├── noiseScale          : float       (default: 25.0 — distortion frequency)
│   ├── crossHatchAngle     : float       (default: 90° — angle between hatch layers)
│   └── densityLevels       : int [1-4]   (default: 3 — highlight/mid/shadow/deep)
├── Outline
│   ├── outlineColor        : Color       (default: pure black)
│   ├── outlineThickness    : float       (default: 1.5 pixels)
│   ├── depthThreshold      : float       (default: 0.1)
│   ├── normalThreshold     : float       (default: 0.4)
│   └── depthDistanceScale  : bool        (default: true — scale threshold by depth)
└── General
    ├── backgroundColor     : Color       (default: paper color)
    └── enableOutlines      : bool        (default: true)
```

---

#### [NEW] [SketchPipelineAsset.cs](file:///d:/Deep Proj/unity/Game/Sketch/Assets/SketchPipeline/Runtime/SketchPipelineAsset.cs)

- Inherits `RenderPipelineAsset<SketchPipelineInstance>`
- Exposes `SketchPipelineSettings` in the Inspector
- Holds references to the 4 shader assets (Hatching, Normals, Outline, FinalBlit)
- `CreatePipeline()` → instantiates `SketchPipelineInstance`, passes settings + shaders
- `OnValidate()` → clamps parameter ranges, marks materials dirty

---

#### [NEW] [SketchPipelineInstance.cs](file:///d:/Deep Proj/unity/Game/Sketch/Assets/SketchPipeline/Runtime/SketchPipelineInstance.cs)

The execution brain. Core structure:

```csharp
class SketchPipelineInstance : RenderPipeline
{
    RenderGraph m_RenderGraph;
    Material    m_HatchingMat;    // Created from hatching shader
    Material    m_NormalsMat;     // Created from normals shader
    Material    m_OutlineMat;     // Created from outline shader
    Material    m_BlitMat;        // Created from blit shader
    
    // Constructor: create RenderGraph, create runtime materials
    
    override void Render(ScriptableRenderContext context, List<Camera> cameras)
    {
        foreach (camera in cameras)
        {
            // 1. Setup: BeginCameraRendering callback
            // 2. Culling: camera.TryGetCullingParameters → context.Cull
            // 3. RenderGraph recording:
            //    - Create transient TextureHandles (color, depth, normals, composite)
            //    - Record GeometryPass   → outputs color + depth
            //    - Record NormalsPass    → outputs normals RT
            //    - Record OutlinePass    → reads all 3, outputs composite
            //    - Record FinalBlitPass  → blits composite to backbuffer
            // 4. Execute graph
            // 5. Cleanup: EndCameraRendering callback
        }
    }
    
    override void Dispose(bool disposing)
    {
        // Destroy runtime materials
        // Cleanup RenderGraph
    }
}
```

**Render Target Specifications:**

| Target | Format | Size | Purpose |
|--------|--------|------|---------|
| Color RT | `R8G8B8A8_UNorm` | Camera resolution | Hatching output |
| Depth RT | `D32_SFloat` | Camera resolution | Scene depth for Sobel |
| Normals RT | `R16G16B16A16_SFloat` | Camera resolution | World normals for Sobel |
| Composite RT | `R8G8B8A8_UNorm` | Camera resolution | Final composited output |

---

### Component 3: Render Passes (Layer 1 continued)

#### [NEW] [GeometryPass.cs](file:///d:/Deep Proj/unity/Game/Sketch/Assets/SketchPipeline/Runtime/Passes/GeometryPass.cs)

Records a raster pass into the RenderGraph:

1. Creates `SortingSettings` (front-to-back for opaques)
2. Creates `DrawingSettings` with `ShaderTagId("SketchForward")`
   - Sets `overrideMaterial = m_HatchingMat` — this is **the core mechanism** that strips all authored materials
   - Sets `overrideMaterialPassIndex = 0`
3. Creates `FilteringSettings(RenderQueueRange.opaque)` for all layers
4. Builds `RendererListParams` → `renderGraph.CreateRendererList()`
5. Registers pass via `renderGraph.AddRasterRenderPass<GeometryPassData>()`
   - `builder.SetRenderAttachment(colorRT, 0)` (write color)
   - `builder.SetRenderAttachmentDepth(depthRT)` (write depth)
   - `builder.UseRendererList(rendererListHandle)`
6. Execution function: `context.cmd.ClearRenderTarget(true, true, paperColor)` → `context.cmd.DrawRendererList(handle)`

---

#### [NEW] [NormalsPass.cs](file:///d:/Deep Proj/unity/Game/Sketch/Assets/SketchPipeline/Runtime/Passes/NormalsPass.cs)

Identical structure to GeometryPass but:
- Uses `overrideMaterial = m_NormalsMat` (outputs world normals to RGB)
- Writes to Normals RT instead of Color RT
- Shares the same depth buffer (read-only depth test, no depth write)
- Uses `ShaderTagId("SketchNormals")` pass tag

---

#### [NEW] [OutlinePass.cs](file:///d:/Deep Proj/unity/Game/Sketch/Assets/SketchPipeline/Runtime/Passes/OutlinePass.cs)

Fullscreen post-processing pass:

1. Registers via `renderGraph.AddRasterRenderPass<OutlinePassData>()`
2. **Reads** Color RT, Depth RT, Normals RT as texture inputs (`builder.UseTexture()`)
3. **Writes** to Composite RT (`builder.SetRenderAttachment()`)
4. Execution: Uses `Blitter.BlitTexture(cmd, ...)` or manual fullscreen triangle draw with the outline material
5. Uploads Sobel parameters to material via `cmd.SetGlobalTexture` / `material.SetFloat`

---

#### [NEW] [FinalBlitPass.cs](file:///d:/Deep Proj/unity/Game/Sketch/Assets/SketchPipeline/Runtime/Passes/FinalBlitPass.cs)

Simple blit from Composite RT → Camera Backbuffer:
- `renderGraph.AddRasterRenderPass<FinalBlitPassData>()`
- Uses `Blitter.BlitCameraTexture()` or equivalent from SRP Core

---

### Component 4: HLSL Shader Library (Layer 2 — The Math)

#### [NEW] [SketchCommon.hlsl](file:///d:/Deep Proj/unity/Game/Sketch/Assets/SketchPipeline/Shaders/Include/SketchCommon.hlsl)

Shared utilities across all shaders:

```hlsl
// Vertex input/output structs
struct SketchAttributes { float3 posOS; float3 normalOS; };
struct SketchVaryings  { float4 posCS; float3 normalWS; float3 posWS; float4 screenPos; };

// CBUFFER for SRP Batcher compatibility
CBUFFER_START(SketchGlobals)
    float4 _PaperColor;
    float4 _InkColor;
    float4 _LightDir;       // Main directional light (set from C#)
    float  _StrokeFrequency;
    float  _StrokeThickness;
    float  _NoiseStrength;
    float  _NoiseScale;
    float  _CrossHatchAngle;
CBUFFER_END

// Standard vertex transform (using SRP Core SpaceTransforms.hlsl)
```

---

#### [NEW] [ProceduralNoise.hlsl](file:///d:/Deep Proj/unity/Game/Sketch/Assets/SketchPipeline/Shaders/Include/ProceduralNoise.hlsl)

Pure-math noise for organic line distortion:

```hlsl
// 1. Hash-based pseudo-random (fast, 1 ALU cycle)
float hash21(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

// 2. Value noise (smooth, interpolated hash)
float valueNoise(float2 uv)
{
    float2 i = floor(uv);
    float2 f = frac(uv);
    f = f * f * (3.0 - 2.0 * f);  // Hermite smoothing
    
    float a = hash21(i);
    float b = hash21(i + float2(1, 0));
    float c = hash21(i + float2(0, 1));
    float d = hash21(i + float2(1, 1));
    
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// 3. Multi-octave distortion field
float2 distortionField(float2 uv, float scale, float strength)
{
    float nx = valueNoise(uv * scale) * 2.0 - 1.0;
    float ny = valueNoise(uv * scale + 100.0) * 2.0 - 1.0;
    return float2(nx, ny) * strength;
}
```

---

#### [NEW] [HatchingFunctions.hlsl](file:///d:/Deep Proj/unity/Game/Sketch/Assets/SketchPipeline/Shaders/Include/HatchingFunctions.hlsl)

The core procedural hatching algorithm — **100% branchless**:

```hlsl
// ═══════════════════════════════════════════════════════════
// SINGLE HATCH LINE — generates one set of parallel strokes
// ═══════════════════════════════════════════════════════════
float hatchLine(float2 uv, float angle, float frequency, float thickness, float2 distortion)
{
    // Rotate UV by angle
    float s = sin(angle);
    float c = cos(angle);
    float projected = dot(uv + distortion, float2(s, c));
    
    // Generate sine wave → threshold to sharp line
    float wave = sin(projected * frequency * 6.28318);
    
    // Branchless threshold: step(threshold, wave) returns 0 or 1
    // thickness controls how much of the wave is "ink" vs "paper"
    return 1.0 - step(thickness, wave);
}

// ═══════════════════════════════════════════════════════════
// DENSITY MAPPER — maps light intensity to hatch layers
// Branchless using saturate + step cascade
// ═══════════════════════════════════════════════════════════
//
// Light Value [0-1]:
//   1.0  → Pure paper (no hatching)
//   0.75 → Single hatch begins (light strokes)
//   0.50 → Cross-hatch begins (perpendicular strokes added)  
//   0.25 → Dense cross-hatch (thicker strokes + additional angle)
//   0.0  → Near-solid ink
//
float3 proceduralHatch(float2 screenUV, float NdotL, float frequency, 
                        float thickness, float crossAngle, float2 distortion)
{
    // Remap NdotL from [-1,1] to [0,1]
    float lightValue = saturate(NdotL * 0.5 + 0.5);
    
    // === Layer 1: Primary hatch (45° default) ===
    float hatch1Mask = 1.0 - step(0.75, lightValue);  // Active when lightValue < 0.75
    float hatch1 = hatchLine(screenUV, 0.7854, frequency, thickness, distortion);
    
    // === Layer 2: Cross-hatch (perpendicular) ===
    float hatch2Mask = 1.0 - step(0.50, lightValue);  // Active when lightValue < 0.50
    float hatch2 = hatchLine(screenUV, 0.7854 + crossAngle, frequency, thickness * 0.9, distortion);
    
    // === Layer 3: Dense fill (additional diagonal) ===
    float hatch3Mask = 1.0 - step(0.25, lightValue);  // Active when lightValue < 0.25
    float hatch3 = hatchLine(screenUV, 0.7854 + crossAngle * 0.5, frequency * 1.5, thickness * 1.2, distortion);
    
    // === Composite: OR-combine all active layers ===
    float totalHatch = saturate(hatch1 * hatch1Mask + hatch2 * hatch2Mask + hatch3 * hatch3Mask);
    
    // Lerp between paper and ink based on total hatching
    return lerp(_PaperColor.rgb, _InkColor.rgb, totalHatch);
}
```

**Why this is branchless:**
- `step()` compiles to a single GPU instruction (no divergent warps)
- `saturate()` is free on most GPUs (clamped output modifier)
- `lerp()` is a single MAD instruction
- No `if`, `switch`, or `?:` ternary operators anywhere in the hot path

---

### Component 5: Surface Shaders

#### [NEW] [SketchHatching.shader](file:///d:/Deep Proj/unity/Game/Sketch/Assets/SketchPipeline/Shaders/SketchHatching.shader)

The main override material shader:

```
Shader "SketchPipeline/Hatching"
Tags { "LightMode" = "SketchForward" }

Pass:
  - Vertex: Standard MVP transform via SRP Core
  - Fragment:
    1. Compute world-space normal from interpolated varyings
    2. Calculate NdotL = dot(normalWS, _LightDir.xyz) 
    3. Compute screen-space UV from clip position
    4. Generate distortion field from ProceduralNoise.hlsl
    5. Call proceduralHatch() from HatchingFunctions.hlsl
    6. Output: float4(hatchColor, 1.0)
  
  SRP Batcher: YES (uses CBUFFER)
  Instancing: YES (for batching identical geometry)
```

---

#### [NEW] [SketchNormals.shader](file:///d:/Deep Proj/unity/Game/Sketch/Assets/SketchPipeline/Shaders/SketchNormals.shader)

Simple normal visualization shader:

```
Shader "SketchPipeline/Normals"
Tags { "LightMode" = "SketchNormals" }

Pass:
  - Vertex: Transform position + normal to world space
  - Fragment: Output float4(normalWS * 0.5 + 0.5, 1.0)
    (Encode [-1,1] normals to [0,1] range for storage in RGBA texture)
```

---

#### [NEW] [SketchOutline.shader](file:///d:/Deep Proj/unity/Game/Sketch/Assets/SketchPipeline/Shaders/SketchOutline.shader)

Fullscreen Sobel post-process shader:

```
Shader "SketchPipeline/Outline"
Tags { "LightMode" = "SketchOutline" }

Properties:
  _ColorTex    (the hatched color buffer)
  _DepthTex    (scene depth buffer)
  _NormalsTex  (world normals buffer)
  _OutlineColor, _OutlineThickness
  _DepthThreshold, _NormalThreshold

Pass:
  - Vertex: Fullscreen triangle (3 vertices, no VBO needed)
  - Fragment:
    1. Sample depth at center + 4 neighbors (cross pattern)
    2. Compute depth gradient magnitude (Sobel X + Y kernels)
    3. Sample normals at center + 4 neighbors
    4. Compute normal gradient magnitude  
    5. Combine: edgeStrength = saturate(depthEdge + normalEdge)
    6. Threshold: isEdge = step(_DepthThreshold, edgeStrength)
    7. Composite: lerp(colorSample, _OutlineColor, isEdge)
```

**Sobel Kernel (Optimized 4-tap cross pattern):**

```hlsl
// Instead of full 3x3 Sobel (8 taps), use Robert's Cross (4 taps)
// for better performance with nearly identical quality
float2 texelSize = _DepthTex_TexelSize.xy * _OutlineThickness;

float d_center = SampleDepth(uv);
float d_right  = SampleDepth(uv + float2( texelSize.x, 0));
float d_up     = SampleDepth(uv + float2(0,  texelSize.y));
float d_left   = SampleDepth(uv + float2(-texelSize.x, 0));
float d_down   = SampleDepth(uv + float2(0, -texelSize.y));

float depthEdge = abs(d_right - d_left) + abs(d_up - d_down);

// Optional: Scale threshold by depth to handle distance
float scaledThreshold = _DepthThreshold * (1.0 + d_center * _DepthDistanceScale);
```

---

#### [NEW] [SketchFinalBlit.shader](file:///d:/Deep Proj/unity/Game/Sketch/Assets/SketchPipeline/Shaders/SketchFinalBlit.shader)

Minimal fullscreen blit:

```
Shader "SketchPipeline/FinalBlit"

Pass:
  - Vertex: Fullscreen triangle
  - Fragment: return tex2D(_MainTex, uv);
```

---

### Component 6: Editor Tooling

#### [NEW] [SketchPipelineAssetEditor.cs](file:///d:/Deep Proj/unity/Game/Sketch/Assets/SketchPipeline/Editor/SketchPipelineAssetEditor.cs)

Custom Inspector for the `SketchPipelineAsset`:
- Grouped foldouts for Hatching, Outline, and General settings
- Live preview of parameter changes
- Button to create default materials
- Validation warnings (e.g., if shaders are null)

---

### Component 7: Project Configuration

#### [MODIFY] [GraphicsSettings.asset](file:///d:/Deep Proj/unity/Game/Sketch/ProjectSettings/GraphicsSettings.asset)

After creating the SketchPipelineAsset:
- `m_CustomRenderPipeline` → point to new `SketchPipelineAsset.asset`
- Remove URP global settings reference from `m_RenderPipelineGlobalSettingsMap`

> [!NOTE]
> This will be done via the Unity Editor UI (Edit → Project Settings → Graphics → Scriptable Render Pipeline Settings) after the code compiles. We'll also create the asset via the `[CreateAssetMenu]` attribute right-click workflow.

---

## Execution Order

```mermaid
flowchart LR
    subgraph Phase1["Phase 1: Foundation"]
        A1["Package Config<br/>(manifest.json)"] --> A2["SketchPipelineSettings"]
        A2 --> A3["SketchPipelineAsset"]
        A3 --> A4["SketchPipelineInstance<br/>(clear screen only)"]
    end

    subgraph Phase2["Phase 2: Geometry"]
        B1["SketchCommon.hlsl"] --> B2["ProceduralNoise.hlsl"]
        B2 --> B3["HatchingFunctions.hlsl"]
        B3 --> B4["SketchHatching.shader"]
        B4 --> B5["GeometryPass.cs"]
    end

    subgraph Phase3["Phase 3: Outlines"]
        C1["SketchNormals.shader"] --> C2["NormalsPass.cs"]
        C2 --> C3["SketchOutline.shader"]
        C3 --> C4["OutlinePass.cs"]
    end

    subgraph Phase4["Phase 4: Compositing"]
        D1["SketchFinalBlit.shader"] --> D2["FinalBlitPass.cs"]
        D2 --> D3["Editor Inspector"]
        D3 --> D4["Materials + Asset<br/>Assignment"]
    end

    Phase1 --> Phase2 --> Phase3 --> Phase4

    style Phase1 fill:#1a1a2e,stroke:#7c4dff,color:#fff
    style Phase2 fill:#1b5e20,stroke:#69f0ae,color:#fff
    style Phase3 fill:#b71c1c,stroke:#ff5252,color:#fff
    style Phase4 fill:#4a148c,stroke:#ea80fc,color:#fff
```

---

## Key Technical Decisions

### Why Render Graph over Legacy Command Buffers?
Unity 6.3 strongly pushes RenderGraph. Benefits for this project:
- **Automatic texture lifetime management** — our 4 transient render targets are allocated/recycled by the graph compiler
- **Pass culling** — if outlines are disabled, the NormalsPass and OutlinePass are automatically culled from the DAG
- **Subpass merging** — on mobile GPUs with tile-based rendering, the graph can merge our Geometry + Normals passes into a single tile pass

### Why Override Material instead of Custom ShaderTagId filtering?
Using `DrawingSettings.overrideMaterial` is the simplest mechanism to enforce the "no existing materials" constraint. Every object in the scene—regardless of its authored material—will render with our procedural shader. This means:
- No per-object material setup required
- Works with imported assets immediately
- A single material swap controls the entire aesthetic

### Why 4-Tap Cross Pattern over Full 3×3 Sobel?
- 4 texture samples vs 8 = 2x faster sampling
- For stylized rendering, the precision difference is invisible
- The cross pattern still captures both horizontal and vertical edges
- Can upgrade to full 3×3 later as an option

### SRP Batcher Compatibility
All shaders use a shared `CBUFFER` (`SketchGlobals`) to ensure the SRP Batcher can batch draw calls. Per-object data (transform matrices) is handled through Unity's built-in `UnityPerDraw` CBUFFER automatically.

---

## File Summary

| # | File | Type | Lines (est.) | Purpose |
|---|------|------|-------------|---------|
| 1 | `manifest.json` | JSON | ~50 | Remove URP, add SRP Core |
| 2 | `SketchPipelineSettings.cs` | C# | ~80 | Settings data class |
| 3 | `SketchPipelineAsset.cs` | C# | ~90 | Asset factory |
| 4 | `SketchPipelineInstance.cs` | C# | ~250 | Main render loop |
| 5 | `GeometryPass.cs` | C# | ~120 | Geometry raster pass |
| 6 | `NormalsPass.cs` | C# | ~100 | Normals capture pass |
| 7 | `OutlinePass.cs` | C# | ~130 | Fullscreen Sobel pass |
| 8 | `FinalBlitPass.cs` | C# | ~80 | Blit to screen |
| 9 | `SketchCommon.hlsl` | HLSL | ~60 | Shared structs/constants |
| 10 | `ProceduralNoise.hlsl` | HLSL | ~50 | Noise library |
| 11 | `HatchingFunctions.hlsl` | HLSL | ~90 | Hatching math |
| 12 | `SketchHatching.shader` | Shader | ~120 | Main hatching shader |
| 13 | `SketchNormals.shader` | Shader | ~60 | Normals output shader |
| 14 | `SketchOutline.shader` | Shader | ~140 | Sobel outline shader |
| 15 | `SketchFinalBlit.shader` | Shader | ~40 | Simple blit shader |
| 16 | `SketchPipelineAssetEditor.cs` | C# | ~120 | Custom inspector |
| | **Total** | | **~1,580** | |

---

## Verification Plan

### Compilation Check
- After creating all files, verify the Unity project compiles with zero errors by checking the Console output
- Ensure all shaders compile for the target platform (no HLSL syntax errors)

### Functional Verification
1. **Phase 1 — Clear Screen Test:** After `SketchPipelineInstance` is set up with just a clear-color pass, verify the Game view shows a solid paper-colored background (confirms the SRP is active and rendering)
2. **Phase 2 — Hatching Test:** Place a sphere + directional light in the scene. Verify:
   - Light-facing side shows clean paper (no hatching)
   - Shadow side shows progressive hatching layers
   - Hatching lines have organic distortion (not perfectly straight)
   - No authored material properties leak through
3. **Phase 3 — Outline Test:** Verify:
   - Silhouette edges of the sphere have dark outlines
   - Hard edges on a cube show internal crease lines
   - Outlines scale correctly with the thickness parameter
4. **Phase 4 — Full Pipeline Test:** Load the SampleScene, verify all objects render in sketch style with outlines composited correctly

### Performance Check
- Use Unity Profiler → GPU section to verify frame time is reasonable
- Use Render Graph Viewer to confirm pass structure matches the planned DAG
- Verify SRP Batcher is active (check Frame Debugger for "SRP Batch" indicators)

### Manual Verification
- Tweak all exposed parameters in the Inspector and verify they update in real-time
- Test with multiple object types (sphere, cube, complex mesh)
- Verify the aesthetic matches the reference image style
