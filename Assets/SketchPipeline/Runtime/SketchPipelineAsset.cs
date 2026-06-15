using UnityEngine;
using UnityEngine.Rendering;

namespace SketchPipeline
{
    /// <summary>
    /// ScriptableObject factory that creates and configures the SketchPipelineInstance.
    /// Assign this asset in Project Settings > Graphics > Scriptable Render Pipeline Settings.
    /// Create via: Assets > Create > Rendering > Sketch Pipeline Asset.
    /// </summary>
    [CreateAssetMenu(menuName = "Rendering/Sketch Pipeline Asset", fileName = "SketchPipelineAsset")]
    public class SketchPipelineAsset : RenderPipelineAsset<SketchPipelineInstance>
    {
        // ═══════════════════════════════════════════════════
        // CONFIGURATION
        // ═══════════════════════════════════════════════════

        [SerializeField]
        private SketchPipelineSettings m_Settings = new SketchPipelineSettings();

        [Header("Shader References")]
        [Tooltip("The procedural hatching surface shader.")]
        [SerializeField]
        private Shader m_HatchingShader;

        [Tooltip("The world-space normals capture shader.")]
        [SerializeField]
        private Shader m_NormalsShader;

        [Tooltip("The fullscreen Sobel outline post-process shader.")]
        [SerializeField]
        private Shader m_OutlineShader;

        [Tooltip("The simple final blit shader.")]
        [SerializeField]
        private Shader m_FinalBlitShader;

        // ═══════════════════════════════════════════════════
        // PUBLIC API
        // ═══════════════════════════════════════════════════

        public SketchPipelineSettings Settings => m_Settings;
        public Shader HatchingShader => m_HatchingShader;
        public Shader NormalsShader => m_NormalsShader;
        public Shader OutlineShader => m_OutlineShader;
        public Shader FinalBlitShader => m_FinalBlitShader;

        // ═══════════════════════════════════════════════════
        // FACTORY
        // ═══════════════════════════════════════════════════

        protected override RenderPipeline CreatePipeline()
        {
            return new SketchPipelineInstance(this);
        }

        // ═══════════════════════════════════════════════════
        // VALIDATION
        // ═══════════════════════════════════════════════════

        protected override void OnValidate()
        {
            base.OnValidate();
            // Clamp settings to valid ranges
            m_Settings.strokeFrequency = Mathf.Clamp(m_Settings.strokeFrequency, 20f, 200f);
            m_Settings.strokeThickness = Mathf.Clamp(m_Settings.strokeThickness, 0.05f, 0.95f);
            m_Settings.noiseStrength = Mathf.Clamp(m_Settings.noiseStrength, 0f, 0.5f);
            m_Settings.noiseScale = Mathf.Clamp(m_Settings.noiseScale, 5f, 100f);
            m_Settings.crossHatchAngle = Mathf.Clamp(m_Settings.crossHatchAngle, 30f, 150f);
            m_Settings.maxHatchLayers = Mathf.Clamp(m_Settings.maxHatchLayers, 1, 4);
            m_Settings.outlineThickness = Mathf.Clamp(m_Settings.outlineThickness, 0.5f, 5f);
            m_Settings.depthThreshold = Mathf.Clamp(m_Settings.depthThreshold, 0.01f, 1f);
            m_Settings.normalThreshold = Mathf.Clamp(m_Settings.normalThreshold, 0.1f, 2f);
            m_Settings.aaSmoothWidth = Mathf.Clamp(m_Settings.aaSmoothWidth, 0.5f, 3f);
            m_Settings.lodNearDistance = Mathf.Clamp(m_Settings.lodNearDistance, 0.5f, 5f);
            m_Settings.lodFarDistance = Mathf.Max(m_Settings.lodFarDistance, m_Settings.lodNearDistance + 1f);

            // Warn about missing shaders
            if (m_HatchingShader == null)
                Debug.LogWarning("[SketchPipeline] Hatching shader is not assigned!", this);
            if (m_NormalsShader == null)
                Debug.LogWarning("[SketchPipeline] Normals shader is not assigned!", this);
            if (m_OutlineShader == null)
                Debug.LogWarning("[SketchPipeline] Outline shader is not assigned!", this);
            if (m_FinalBlitShader == null)
                Debug.LogWarning("[SketchPipeline] Final blit shader is not assigned!", this);
        }
    }
}
