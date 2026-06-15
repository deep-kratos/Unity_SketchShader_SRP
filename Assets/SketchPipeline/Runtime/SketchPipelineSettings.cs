using System;
using UnityEngine;

namespace SketchPipeline
{
    /// <summary>
    /// Quality presets targeting specific hardware tiers.
    /// Intel UHD 630 should use Low or Medium.
    /// </summary>
    public enum SketchQualityLevel
    {
        Low,      // 2 hatch layers, 2-tap outline, no distance detail boost
        Medium,   // 3 hatch layers, 4-tap outline, mild distance detail
        High,     // 4 hatch layers, 4-tap outline, full distance detail
        Ultra     // 4 hatch layers, 8-tap full Sobel, maximum distance detail
    }

    /// <summary>
    /// Outline thickness mode — screen-space (fixed pixel width) or
    /// world-space (scales with camera distance).
    /// </summary>
    public enum OutlineMode
    {
        ScreenSpace,  // Fixed pixel width regardless of distance
        WorldSpace    // Scales with camera distance (thinner when far)
    }

    [Serializable]
    public class SketchPipelineSettings
    {
        // ═══════════════════════════════════════════════════
        // GENERAL
        // ═══════════════════════════════════════════════════

        [Header("General")]
        [Tooltip("Master quality preset. Low targets Intel UHD 630 and similar iGPUs.")]
        public SketchQualityLevel qualityLevel = SketchQualityLevel.Medium;

        [Tooltip("Background color (paper color for empty areas).")]
        public Color paperColor = Color.white;

        [Tooltip("Primary ink color for hatching strokes.")]
        public Color inkColor = Color.black;

        [Tooltip("Enable outline post-processing pass.")]
        public bool enableOutlines = true;

        // ═══════════════════════════════════════════════════
        // HATCHING
        // ═══════════════════════════════════════════════════

        [Header("Hatching — Stroke Generation")]
        [Tooltip("Base frequency of hatching strokes (lines per screen unit). Higher = denser lines.")]
        [Range(20f, 200f)]
        public float strokeFrequency = 80f;

        [Tooltip("Thickness of each stroke line (0 = hairline, 1 = solid fill).")]
        [Range(0.05f, 0.95f)]
        public float strokeThickness = 0.4f;

        [Tooltip("Amount of organic noise distortion applied to stroke lines. Simulates hand-drawn imperfection.")]
        [Range(0f, 0.5f)]
        public float noiseStrength = 0.12f;

        [Tooltip("Scale of the noise pattern. Higher = finer, more frequent wobble.")]
        [Range(5f, 100f)]
        public float noiseScale = 25f;

        [Header("Hatching — Cross-Hatch Behavior")]
        [Tooltip("Angle offset (degrees) between primary and secondary hatch layers.")]
        [Range(30f, 150f)]
        public float crossHatchAngle = 90f;

        [Tooltip("Maximum hatch layers based on quality. Overridden by quality preset.")]
        [Range(1, 4)]
        public int maxHatchLayers = 3;

        // ═══════════════════════════════════════════════════
        // DISTANCE DETAIL LOD
        // ═══════════════════════════════════════════════════

        [Header("Distance Detail LOD")]
        [Tooltip("Enable distance-based detail scaling. Close objects get more hatching detail.")]
        public bool enableDistanceLOD = true;

        [Tooltip("Distance (units) at which maximum detail is shown.")]
        [Range(0.5f, 5f)]
        public float lodNearDistance = 2f;

        [Tooltip("Distance (units) at which minimum detail is shown.")]
        [Range(10f, 200f)]
        public float lodFarDistance = 50f;

        [Tooltip("Detail multiplier at maximum distance. 0.3 = 30% of close-up detail.")]
        [Range(0.1f, 1f)]
        public float lodFarDetailFactor = 0.3f;

        // ═══════════════════════════════════════════════════
        // OUTLINES
        // ═══════════════════════════════════════════════════

        [Header("Outlines")]
        [Tooltip("Outline rendering mode.")]
        public OutlineMode outlineMode = OutlineMode.ScreenSpace;

        [Tooltip("Outline color.")]
        public Color outlineColor = Color.black;

        [Tooltip("Outline thickness in pixels (screen-space) or world units (world-space).")]
        [Range(0.5f, 5f)]
        public float outlineThickness = 1.5f;

        [Tooltip("Depth discontinuity threshold for edge detection. Lower = more edges detected.")]
        [Range(0.01f, 1f)]
        public float depthThreshold = 0.08f;

        [Tooltip("Normal discontinuity threshold. Lower = more internal edges.")]
        [Range(0.1f, 2f)]
        public float normalThreshold = 0.4f;

        [Tooltip("Scale depth threshold by distance to camera. Prevents thin-line loss at distance.")]
        public bool depthDistanceScaling = true;

        // ═══════════════════════════════════════════════════
        // ANTI-ALIASING
        // ═══════════════════════════════════════════════════

        [Header("Anti-Aliasing (Built-in)")]
        [Tooltip("Enable smoothstep-based line anti-aliasing. Nearly free on GPU.")]
        public bool enableLineAA = true;

        [Tooltip("AA smoothing width in pixels. Higher = softer edges but slightly blurrier.")]
        [Range(0.5f, 3f)]
        public float aaSmoothWidth = 1.2f;

        /// <summary>
        /// Applies quality preset overrides to relevant settings.
        /// Call this after changing qualityLevel.
        /// </summary>
        public void ApplyQualityPreset()
        {
            switch (qualityLevel)
            {
                case SketchQualityLevel.Low:
                    maxHatchLayers = 2;
                    enableDistanceLOD = false;
                    enableLineAA = true;
                    aaSmoothWidth = 1.0f;
                    break;
                case SketchQualityLevel.Medium:
                    maxHatchLayers = 3;
                    enableDistanceLOD = true;
                    enableLineAA = true;
                    aaSmoothWidth = 1.2f;
                    break;
                case SketchQualityLevel.High:
                    maxHatchLayers = 4;
                    enableDistanceLOD = true;
                    enableLineAA = true;
                    aaSmoothWidth = 1.5f;
                    break;
                case SketchQualityLevel.Ultra:
                    maxHatchLayers = 4;
                    enableDistanceLOD = true;
                    enableLineAA = true;
                    aaSmoothWidth = 2.0f;
                    break;
            }
        }
    }
}
