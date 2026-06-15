# Unity Sketch SRP: Real-Time Manga-Style Procedural Hatching & Outline Shader

A lightweight, premium **custom Scriptable Render Pipeline (SRP)** for Unity 6 (and above) designed to render real-time manga-style cross-hatching and edge outlines. The pipeline is optimized to run efficiently on integrated GPUs, specifically targeting hardware tiers like the Intel UHD 630. It leverages **Unity's Render Graph API** for stateless, multi-pass rendering, minimal allocations, and optimal GPU execution.

> [!WARNING]
> **This project is NOT production-ready.** It contains bugs, incomplete SRP features, and experimental APIs that may break your existing game project. Please only use or evaluate this system in a **new, clean project**.

---

## 🎨 Demo Showcases

Below are in-engine renders demonstrating the procedural cross-hatching, outlines, and lighting interactions on a test scene containing geometric primitives and the classic Blender Suzanne monkey head.

| Single Light & Outline Mode | High-Frequency Hatching & Smooth Tapering |
| :---: | :---: |
| ![Sketch Render Demo 1](Assets/SketchPipeline/Documentation~/render_demo_1.png) | ![Sketch Render Demo 2](Assets/SketchPipeline/Documentation~/render_demo_2.png) |

---

## 🏗️ Core Architecture & Render Graph Pipeline

Unlike standard forward pipelines, the **Sketch SRP** employs a stateless, graph-driven pass architecture. It splits rendering into dedicated passes that generate intermediate buffers to be post-processed into the final hand-drawn comic style.

### Render Pass Diagram

```mermaid
graph TD
    A[Culling & Setup] --> B[Pass 1: Geometry Pass]
    A --> C[Pass 2: Normals Pass]
    B -->|Writes Hatching & Depth| D[Pass 3: Outline Post-Process]
    C -->|Writes Encoded Normals| D
    D -->|Writes Composited Image| E[Pass 4: Final Blit Pass]
    E -->|Copies to Backbuffer| F[Screen / Game View]
    
    style A fill:#374151,stroke:#e5e7eb,stroke-width:1px,color:#fff
    style B fill:#be185d,stroke:#fbcfe8,stroke-width:1px,color:#fff
    style C fill:#1d4ed8,stroke:#bfdbfe,stroke-width:1px,color:#fff
    style D fill:#6b21a8,stroke:#f3e8ff,stroke-width:1px,color:#fff
    style E fill:#047857,stroke:#a7f3d0,stroke-width:1px,color:#fff
    style F fill:#111827,stroke:#e5e7eb,stroke-width:1px,color:#fff
```


### Detailed Render Pass Walkthrough

1. **Pass 1: Geometry (Hatching) Pass**
   - Renders all opaque scene geometry using `SketchHatching.shader` via a material override.
   - Computes shading (Lambertian diffuse mapping) and projects screen-space hatching lines wiggled by a value noise field.
   - Outputs color to `SketchColorRT` and depth to `SketchDepthRT`.
2. **Pass 2: Normals Pass**
   - Renders opaque geometry using `SketchNormals.shader`.
   - Encodes world-space normals: $Normal_{stored} = Normal_{world} \times 0.5 + 0.5$.
   - Writes to a half-float texture `SketchNormalsRT`.
3. **Pass 3: Outline Post-Process Pass**
   - Executes a fullscreen pass using `SketchOutline.shader`.
   - Performs Sobel/Laplacian edge detection on `SketchDepthRT` and `SketchNormalsRT`.
   - Blends the detected lines with the color from `SketchColorRT` to output the final black-and-white comic composite to `SketchCompositeRT`.
4. **Pass 4: Final Blit Pass**
   - Copies `SketchCompositeRT` directly to the active camera backbuffer (`BuiltinRenderTextureType.CameraTarget`).

---

## 🧮 Mathematical Foundations & Core Working

The entire rendering system is procedural and math-based, completely avoiding textures to ensure low memory bandwidth and maximize cache hits on low-end GPUs.

### 1. Lambertian Tonal Mapping
To evaluate lighting, we compute the Lambertian term (dot product of normal and light direction) in the fragment shader:

$$N \cdot L = \text{dot}(Normal_{World}, LightDir_{World})$$

The raw $N \cdot L$ (which ranges from $[-1, 1]$) is mapped to a positive tonal range $[0, 1]$ using a half-Lambert remapping function:

$$Tonal = \text{saturate}(N \cdot L \times 0.5 + 0.5)$$

* **$Tonal = 0.0$**: Deepest shadow (dense cross-hatching, maximum ink coverage).
* **$Tonal = 1.0$**: Brightest highlight (unhatched paper color).

---

### 2. View-Independent Screen-Space Hatching
Traditional object-space UVs cause hatching density to scale awkwardly with mesh scale. To maintain an "illustrative paper" feel, strokes are projected in screen space. The screen coordinates are normalized and scaled to control the base hatching density:

$$UV_{screen} = \frac{Pos_{Clip}.xy}{Pos_{Clip}.w} \times \frac{\text{Resolution}_{Screen}}{100.0}$$

To make the hatching look organic and hand-drawn, a 2D vector field displacement (noise distortion) is applied:

$$\Delta UV = \text{distortionField}(UV_{screen}, \text{Scale}, \text{Strength})$$

---

### 3. Phase-Locked Noise Distortion & Line Projection
To prevent the displacement amplitude from stretching when the stroke frequency changes, the offset is normalized by the stroke frequency. The UV coordinates are then rotated by an angle $\theta$ (which adapts dynamically to the light direction in view space to orient lines perpendicular to illumination) and projected onto a 1D axis:

$$\text{Projected} = \left(UV_{screen} + \frac{\Delta UV}{\max(\text{Frequency}, 0.01)}\right) \cdot \begin{pmatrix} \cos\theta \\ \sin\theta \end{pmatrix}$$

This 1D projected coordinate is converted into a periodic sine wave representing parallel lines:

$$\text{Wave} = \sin(\text{Projected} \times \text{Frequency} \times 2\pi)$$

---

### 4. Dynamic Line Tapering & Layer Thresholding
To represent smooth gradients, the shader uses a multi-layered hatching engine (supporting up to 4 overlapping layers). Each layer represents lines at a different angle, fading in progressively as illumination decreases:

```
Tonal Scale:
[1.0] ════════════════════ Highlight (No Hatching)
      │
[0.8] ── Layer 1 (Primary Hatch) starts fading in
      │   T_1 = saturate((0.80 - Tonal) / 0.80) * MaxThickness
[0.55] ── Layer 2 (Cross Hatch) starts fading in
      │   T_2 = saturate((0.55 - Tonal) / 0.55) * MaxThickness
[0.35] ── Layer 3 (Diagonal Hatch) starts fading in
      │   T_3 = saturate((0.35 - Tonal) / 0.35) * MaxThickness
[0.15] ── Layer 4 (Dense Fill) starts fading in
      │   T_4 = saturate((0.15 - Tonal) / 0.15) * MaxThickness
[0.0] ════════════════════ Ambient Shadow (Solid Ink)
```

The layers are combined branchlessly in the shader using a cumulative saturating addition:

$$\text{TotalInk} = \text{saturate}(I_1 + I_2 + I_3 + I_4)$$

To fill in crevices and extremely dark ambient occlusion areas, a shadow clamp forces the color to solid ink if $Tonal < 0.1$:

$$\text{TotalInk} = \max(\text{TotalInk}, 1.0 - \text{smoothstep}(0.0, 0.10, Tonal))$$

Final pixel colors are computed as a linear interpolation between paper and ink color:

$$\text{Color}_{pixel} = \text{lerp}(Color_{Paper}, Color_{Ink}, \text{TotalInk})$$

---

### 5. Hardware-Friendly Anti-Aliasing (AA)
Procedural thresholding via `step()` causes severe pixel aliasing (jagged edges) on lower-resolution screens and iGPUs. We resolve this by estimating the screen-space derivative of the projected coordinate and using a smooth transition filter (`smoothstep`):

$$\text{PixelWidth} = \text{fwidth}(\text{Projected} \times \text{Frequency} \times 2\pi) \times \text{AASmoothWidth}$$

$$\text{SoftEdge} = \text{smoothstep}(\text{Threshold} - \text{PixelWidth}, \text{Threshold} + \text{PixelWidth}, \text{Wave})$$

This provides a nearly zero-overhead, hardware-accelerated anti-aliasing solution.

---

### 6. Outline Post-Process (Edge Detection)
Outlines are extracted by performing edge-detection kernels on the depth and normal buffers. The system provides two modes of outline thickness:
1. **Screen-Space Mode**: Outlines have a constant pixel width regardless of distance.
2. **World-Space Mode**: Outlines are scaled by the inverse of scene depth, making closer objects look thicker and maintaining clarity for distant objects:
   
   $$\text{ScaleFactor} = \frac{1.0}{\max(Depth_{Eye} \times 0.1, 0.01)}$$

Two quality configurations are supported:
* **4-Tap Cross Pattern (Optimized)**: Computes a discrete relative Laplacian on depth:
  
  $$\text{Laplacian} = \frac{|D_{Left} + D_{Right} - 2D_{Center}| + |D_{Up} + D_{Down} - 2D_{Center}|}{D_{Center}}$$
  
  And angular normal divergence:
  
  $$\Delta N = (1 - N_{Left} \cdot N_{Right}) + (1 - N_{Up} \cdot N_{Down})$$
  
* **8-Tap Sobel Pattern (High Quality)**: Convolves a full $3\times3$ Sobel filter on depth and each component of normal, capturing micro-crevices.

---

### 7. Distance-Based LOD (Level of Detail)
To prevent far-away objects from rendering as noisy blocks of black ink, the shader dynamically scales down the stroke frequency and caps the maximum active layers based on camera distance:

$$\text{LODFactor} = \text{lerp}\left(1.0, \text{FarDetailMultiplier}, \text{saturate}\left(\frac{Dist - Dist_{Near}}{Dist_{Far} - Dist_{Near}}\right)\right)$$

$$\text{Frequency}_{effective} = \text{Frequency}_{base} \times \text{LODFactor}$$

$$\text{Layers}_{effective} = \text{lerp}(2.0, \text{MaxLayers}, \text{LODFactor})$$

---

## ⚙️ How to Install & Configure

This system is packaged according to the **Unity Package Manager (UPM)** standards.

### Installation via Git URL
1. Open Unity.
2. Open the **Package Manager** (`Window > Package Manager`).
3. Click the **+** icon in the top-left corner and select **Add package from git URL...**
4. Paste the following URL:
   ```text
   https://github.com/deep-kratos/Unity_SketchShader_SRP.git?path=/Assets/SketchPipeline
   ```
5. Click **Add**.

### Configuration
1. **Create the Pipeline Asset**:
   - Right-click in your project window and select `Create > Rendering > Sketch Pipeline Asset`.
   - This creates a `SketchPipelineAsset` config file.
2. **Assign the Shader References**:
   - Select the created `SketchPipelineAsset`.
   - Assign the shaders from the package:
     - *Hatching Shader*: `SketchPipeline/Hatching`
     - *Normals Shader*: `SketchPipeline/Normals`
     - *Outline Shader*: `SketchPipeline/Outline`
     - *Final Blit Shader*: `SketchPipeline/FinalBlit`
3. **Activate the SRP**:
   - Go to `Edit > Project Settings > Graphics`.
   - Drag and drop your `SketchPipelineAsset` into the **Scriptable Render Pipeline Settings** slot.
