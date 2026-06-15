using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace SketchPipeline
{
    /// <summary>
    /// The execution brain of the Sketch SRP.
    /// Orchestrates culling, RenderGraph recording, and pass execution per camera.
    /// Optimized for Intel UHD 630 — minimal allocations, efficient pass structure.
    /// </summary>
    public class SketchPipelineInstance : RenderPipeline
    {
        // ═══════════════════════════════════════════════════
        // FIELDS
        // ═══════════════════════════════════════════════════

        private readonly SketchPipelineAsset m_Asset;
        private readonly RenderGraph m_RenderGraph;

        // Runtime materials — created once, reused every frame
        private Material m_HatchingMaterial;
        private Material m_NormalsMaterial;
        private Material m_OutlineMaterial;
        private Material m_FinalBlitMaterial;

        // Reusable ShaderTagId for our custom pass tags
        private static readonly ShaderTagId s_SketchForwardTag = new ShaderTagId("SketchForward");
        private static readonly ShaderTagId s_SketchNormalsTag = new ShaderTagId("SketchNormals");

        // Cached property IDs for shader uniforms (avoid string lookups)
        private static readonly int s_PaperColorId = Shader.PropertyToID("_PaperColor");
        private static readonly int s_InkColorId = Shader.PropertyToID("_InkColor");
        private static readonly int s_LightDirId = Shader.PropertyToID("_MainLightDir");
        private static readonly int s_StrokeFrequencyId = Shader.PropertyToID("_StrokeFrequency");
        private static readonly int s_StrokeThicknessId = Shader.PropertyToID("_StrokeThickness");
        private static readonly int s_NoiseStrengthId = Shader.PropertyToID("_NoiseStrength");
        private static readonly int s_NoiseScaleId = Shader.PropertyToID("_NoiseScale");
        private static readonly int s_CrossHatchAngleId = Shader.PropertyToID("_CrossHatchAngle");
        private static readonly int s_MaxHatchLayersId = Shader.PropertyToID("_MaxHatchLayers");
        private static readonly int s_EnableDistanceLODId = Shader.PropertyToID("_EnableDistanceLOD");
        private static readonly int s_LODNearDistId = Shader.PropertyToID("_LODNearDist");
        private static readonly int s_LODFarDistId = Shader.PropertyToID("_LODFarDist");
        private static readonly int s_LODFarDetailId = Shader.PropertyToID("_LODFarDetail");
        private static readonly int s_EnableLineAAId = Shader.PropertyToID("_EnableLineAA");
        private static readonly int s_AASmoothWidthId = Shader.PropertyToID("_AASmoothWidth");
        private static readonly int s_OutlineColorId = Shader.PropertyToID("_OutlineColor");
        private static readonly int s_OutlineThicknessId = Shader.PropertyToID("_OutlineThickness");
        private static readonly int s_DepthThresholdId = Shader.PropertyToID("_DepthThreshold");
        private static readonly int s_NormalThresholdId = Shader.PropertyToID("_NormalThreshold");
        private static readonly int s_DepthDistScaleId = Shader.PropertyToID("_DepthDistanceScale");
        private static readonly int s_OutlineModeId = Shader.PropertyToID("_OutlineMode");
        private static readonly int s_ColorTexId = Shader.PropertyToID("_ColorTex");
        private static readonly int s_DepthTexId = Shader.PropertyToID("_DepthTex");
        private static readonly int s_NormalsTexId = Shader.PropertyToID("_NormalsTex");
        private static readonly int s_MainTexId = Shader.PropertyToID("_MainTex");

        // ═══════════════════════════════════════════════════
        // CONSTRUCTOR
        // ═══════════════════════════════════════════════════

        public SketchPipelineInstance(SketchPipelineAsset asset)
        {
            m_Asset = asset;
            m_RenderGraph = new RenderGraph("SketchRenderGraph");

            // Create runtime materials from shader references
            CreateMaterials();

            // Tell Unity we handle our own global illumination (none for sketch style)
            GraphicsSettings.useScriptableRenderPipelineBatching = true;
        }

        private void CreateMaterials()
        {
            if (m_Asset.HatchingShader != null)
                m_HatchingMaterial = CoreUtils.CreateEngineMaterial(m_Asset.HatchingShader);

            if (m_Asset.NormalsShader != null)
                m_NormalsMaterial = CoreUtils.CreateEngineMaterial(m_Asset.NormalsShader);

            if (m_Asset.OutlineShader != null)
                m_OutlineMaterial = CoreUtils.CreateEngineMaterial(m_Asset.OutlineShader);

            if (m_Asset.FinalBlitShader != null)
                m_FinalBlitMaterial = CoreUtils.CreateEngineMaterial(m_Asset.FinalBlitShader);
        }

        // ═══════════════════════════════════════════════════
        // MAIN RENDER LOOP
        // ═══════════════════════════════════════════════════

        protected override void Render(ScriptableRenderContext context, List<Camera> cameras)
        {
            for (int i = 0; i < cameras.Count; i++)
            {
                RenderCamera(context, cameras[i]);
            }

            m_RenderGraph.EndFrame();
        }

#pragma warning disable CS0618, CS0672 // Obsolete override still required
        protected override void Render(ScriptableRenderContext context, Camera[] cameras)
        {
            for (int i = 0; i < cameras.Length; i++)
            {
                RenderCamera(context, cameras[i]);
            }

            m_RenderGraph.EndFrame();
        }
#pragma warning restore CS0618, CS0672

        private void RenderCamera(ScriptableRenderContext context, Camera camera)
        {
            // Notify the engine about camera rendering lifecycle
            BeginCameraRendering(context, camera);

#if UNITY_EDITOR
            if (camera.cameraType == CameraType.SceneView)
            {
                ScriptableRenderContext.EmitWorldGeometryForSceneView(camera);
            }
#endif

            // ── CULLING ──
            if (!camera.TryGetCullingParameters(out ScriptableCullingParameters cullingParams))
            {
                EndCameraRendering(context, camera);
                return;
            }

            CullingResults cullingResults = context.Cull(ref cullingParams);

            // ── SETUP ──
            context.SetupCameraProperties(camera);
            UploadGlobalShaderData(camera);

            // ── COMMAND BUFFER ──
            CommandBuffer cmd = CommandBufferPool.Get("SketchPipeline");

            // ── RENDER GRAPH ──
            var renderGraphParams = new RenderGraphParameters
            {
                scriptableRenderContext = context,
                commandBuffer = cmd,
                currentFrameIndex = Time.frameCount,
                rendererListCulling = true
            };

            m_RenderGraph.BeginRecording(renderGraphParams);

            // Resolve actual target texture dimensions to avoid RenderGraph size validation mismatches
            int width = camera.pixelWidth;
            int height = camera.pixelHeight;
            if (camera.targetTexture != null)
            {
                width = camera.targetTexture.width;
                height = camera.targetTexture.height;
            }
            else if (camera.activeTexture != null)
            {
                width = camera.activeTexture.width;
                height = camera.activeTexture.height;
            }

            // Create shared render targets
            var cameraTargetDesc = new TextureDesc(width, height)
            {
                colorFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm,
                depthBufferBits = DepthBits.None,
                clearBuffer = true,
                clearColor = m_Asset.Settings.paperColor,
                name = "SketchColorRT"
            };

            var depthDesc = new TextureDesc(width, height)
            {
                depthBufferBits = DepthBits.Depth32,
                clearBuffer = true,
                name = "SketchDepthRT"
            };

            var normalsDesc = new TextureDesc(width, height)
            {
                colorFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat,
                depthBufferBits = DepthBits.None,
                clearBuffer = true,
                clearColor = Color.clear,
                name = "SketchNormalsRT"
            };

            var compositeDesc = new TextureDesc(width, height)
            {
                colorFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm,
                depthBufferBits = DepthBits.None,
                clearBuffer = false,
                name = "SketchCompositeRT"
            };

            TextureHandle colorRT = m_RenderGraph.CreateTexture(cameraTargetDesc);
            TextureHandle depthRT = m_RenderGraph.CreateTexture(depthDesc);
            TextureHandle normalsRT = m_RenderGraph.CreateTexture(normalsDesc);
            TextureHandle compositeRT = m_RenderGraph.CreateTexture(compositeDesc);
            RenderTargetIdentifier targetId = BuiltinRenderTextureType.CameraTarget;
            if (camera.targetTexture != null)
            {
                targetId = camera.targetTexture;
            }

            RenderTargetInfo backbufferInfo = new RenderTargetInfo
            {
                width = width,
                height = height,
                volumeDepth = 1,
                msaaSamples = 1,
                format = UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB
            };
            TextureHandle backbuffer = m_RenderGraph.ImportBackbuffer(targetId, backbufferInfo);

            // ── PASS 1: GEOMETRY (Hatching) ──
            RecordGeometryPass(camera, cullingResults, colorRT, depthRT);

            // ── PASS 2: NORMALS ──
            if (m_Asset.Settings.enableOutlines)
            {
                RecordNormalsPass(camera, cullingResults, normalsRT, depthRT);
            }

            // ── PASS 3: OUTLINE POST-PROCESS ──
            if (m_Asset.Settings.enableOutlines && m_OutlineMaterial != null)
            {
                RecordOutlinePass(colorRT, depthRT, normalsRT, compositeRT);
            }
            else
            {
                // Skip outline — composite is just the color
                compositeRT = colorRT;
            }

            // ── PASS 4: FINAL BLIT ──
            RecordFinalBlitPass(compositeRT, backbuffer);

            // ── EXECUTE ──
            m_RenderGraph.EndRecordingAndExecute();

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);

#if UNITY_EDITOR
            if (camera.cameraType == CameraType.SceneView)
            {
                context.DrawUIOverlay(camera);
            }
#endif

            context.Submit();

#if UNITY_EDITOR
            if (UnityEditor.Handles.ShouldRenderGizmos())
            {
                context.DrawGizmos(camera, GizmoSubset.PreImageEffects);
                context.DrawGizmos(camera, GizmoSubset.PostImageEffects);
            }
#endif

            EndCameraRendering(context, camera);
        }

        // ═══════════════════════════════════════════════════
        // PASS RECORDING
        // ═══════════════════════════════════════════════════

        // ── Data containers for each pass ──
        private class GeometryPassData
        {
            public RendererListHandle rendererListHandle;
        }

        private class NormalsPassData
        {
            public RendererListHandle rendererListHandle;
        }

        private class OutlinePassData
        {
            public TextureHandle colorTex;
            public TextureHandle depthTex;
            public TextureHandle normalsTex;
            public Material outlineMaterial;
        }

        private class FinalBlitPassData
        {
            public TextureHandle sourceTex;
            public Material blitMaterial;
        }

        // ── GEOMETRY PASS ──
        private void RecordGeometryPass(Camera camera, CullingResults cullingResults,
            TextureHandle colorRT, TextureHandle depthRT)
        {
            // Build renderer list with material override
            var sortingSettings = new SortingSettings(camera)
            {
                criteria = SortingCriteria.CommonOpaque
            };

            var drawingSettings = new DrawingSettings(s_SketchForwardTag, sortingSettings);
            drawingSettings.SetShaderPassName(1, new ShaderTagId("UniversalForward"));
            drawingSettings.SetShaderPassName(2, new ShaderTagId("UniversalForwardOnly"));
            drawingSettings.SetShaderPassName(3, new ShaderTagId("ForwardBase"));
            drawingSettings.SetShaderPassName(4, new ShaderTagId("SRPDefaultUnlit"));
            drawingSettings.SetShaderPassName(5, new ShaderTagId("LightweightForward"));

            if (m_HatchingMaterial != null)
            {
                drawingSettings.overrideMaterial = m_HatchingMaterial;
                drawingSettings.overrideMaterialPassIndex = 0;
            }

            var filteringSettings = new FilteringSettings(RenderQueueRange.opaque);

            var rendererListParams = new RendererListParams(cullingResults, drawingSettings, filteringSettings);
            RendererListHandle rendererListHandle = m_RenderGraph.CreateRendererList(rendererListParams);

            using (var builder = m_RenderGraph.AddRasterRenderPass<GeometryPassData>(
                "Sketch Geometry Pass", out var passData))
            {
                passData.rendererListHandle = rendererListHandle;

                builder.SetRenderAttachment(colorRT, 0);
                builder.SetRenderAttachmentDepth(depthRT);
                builder.UseRendererList(passData.rendererListHandle);
                builder.AllowPassCulling(false);

                builder.SetRenderFunc((GeometryPassData data, RasterGraphContext ctx) =>
                {
                    ctx.cmd.DrawRendererList(data.rendererListHandle);
                });
            }
        }

        // ── NORMALS PASS ──
        private void RecordNormalsPass(Camera camera, CullingResults cullingResults,
            TextureHandle normalsRT, TextureHandle depthRT)
        {
            var sortingSettings = new SortingSettings(camera)
            {
                criteria = SortingCriteria.CommonOpaque
            };

            var drawingSettings = new DrawingSettings(s_SketchNormalsTag, sortingSettings);
            drawingSettings.SetShaderPassName(1, new ShaderTagId("UniversalForward"));
            drawingSettings.SetShaderPassName(2, new ShaderTagId("UniversalForwardOnly"));
            drawingSettings.SetShaderPassName(3, new ShaderTagId("ForwardBase"));
            drawingSettings.SetShaderPassName(4, new ShaderTagId("SRPDefaultUnlit"));
            drawingSettings.SetShaderPassName(5, new ShaderTagId("LightweightForward"));

            if (m_NormalsMaterial != null)
            {
                drawingSettings.overrideMaterial = m_NormalsMaterial;
                drawingSettings.overrideMaterialPassIndex = 0;
            }

            var filteringSettings = new FilteringSettings(RenderQueueRange.opaque);

            var rendererListParams = new RendererListParams(cullingResults, drawingSettings, filteringSettings);
            RendererListHandle rendererListHandle = m_RenderGraph.CreateRendererList(rendererListParams);

            using (var builder = m_RenderGraph.AddRasterRenderPass<NormalsPassData>(
                "Sketch Normals Pass", out var passData))
            {
                passData.rendererListHandle = rendererListHandle;

                builder.SetRenderAttachment(normalsRT, 0);
                builder.SetRenderAttachmentDepth(depthRT, AccessFlags.Read);
                builder.UseRendererList(passData.rendererListHandle);
                builder.AllowPassCulling(false);

                builder.SetRenderFunc((NormalsPassData data, RasterGraphContext ctx) =>
                {
                    ctx.cmd.DrawRendererList(data.rendererListHandle);
                });
            }
        }

        // ── OUTLINE PASS ──
        private void RecordOutlinePass(TextureHandle colorRT, TextureHandle depthRT,
            TextureHandle normalsRT, TextureHandle compositeRT)
        {
            using (var builder = m_RenderGraph.AddRasterRenderPass<OutlinePassData>(
                "Sketch Outline Pass", out var passData))
            {
                passData.colorTex = colorRT;
                passData.depthTex = depthRT;
                passData.normalsTex = normalsRT;
                passData.outlineMaterial = m_OutlineMaterial;

                builder.UseTexture(colorRT);
                builder.UseTexture(depthRT);
                builder.UseTexture(normalsRT);
                builder.SetRenderAttachment(compositeRT, 0);
                builder.AllowPassCulling(false);

                builder.SetRenderFunc((OutlinePassData data, RasterGraphContext ctx) =>
                {
                    // Bind textures to the outline material
                    data.outlineMaterial.SetTexture(s_ColorTexId, data.colorTex);
                    data.outlineMaterial.SetTexture(s_DepthTexId, data.depthTex);
                    data.outlineMaterial.SetTexture(s_NormalsTexId, data.normalsTex);

                    // Draw fullscreen triangle
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, data.outlineMaterial, 0,
                        MeshTopology.Triangles, 3);
                });
            }
        }

        // ── FINAL BLIT PASS ──
        private void RecordFinalBlitPass(TextureHandle sourceRT, TextureHandle backbuffer)
        {
            using (var builder = m_RenderGraph.AddRasterRenderPass<FinalBlitPassData>(
                "Sketch Final Blit", out var passData))
            {
                passData.sourceTex = sourceRT;
                passData.blitMaterial = m_FinalBlitMaterial;

                builder.UseTexture(sourceRT);
                builder.SetRenderAttachment(backbuffer, 0);
                builder.AllowPassCulling(false);

                builder.SetRenderFunc((FinalBlitPassData data, RasterGraphContext ctx) =>
                {
                    if (data.blitMaterial != null)
                    {
                        data.blitMaterial.SetTexture(s_MainTexId, data.sourceTex);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, data.blitMaterial, 0,
                            MeshTopology.Triangles, 3);
                    }
                });
            }
        }

        // ═══════════════════════════════════════════════════
        // GLOBAL SHADER DATA
        // ═══════════════════════════════════════════════════

        private void UploadGlobalShaderData(Camera camera)
        {
            var settings = m_Asset.Settings;

            // Find the main directional light
            Light mainLight = RenderSettings.sun;
            if (mainLight == null)
            {
                // Fallback: Find the first active directional light in the scene
                Light[] lights = Object.FindObjectsOfType<Light>();
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i].type == LightType.Directional && lights[i].enabled)
                    {
                        mainLight = lights[i];
                        break;
                    }
                }
            }

            Vector4 lightDir = Vector4.zero;
            if (mainLight != null)
            {
                lightDir = -mainLight.transform.forward;
                lightDir.w = 0f;
            }
            else
            {
                // Fallback: top-down light
                lightDir = new Vector4(0f, 1f, 0f, 0f);
            }

            // Upload all uniforms as globals (shared across all shaders via CBUFFER)
            Shader.SetGlobalColor(s_PaperColorId, settings.paperColor);
            Shader.SetGlobalColor(s_InkColorId, settings.inkColor);
            Shader.SetGlobalVector(s_LightDirId, lightDir);
            Shader.SetGlobalFloat(s_StrokeFrequencyId, settings.strokeFrequency);
            Shader.SetGlobalFloat(s_StrokeThicknessId, settings.strokeThickness);
            Shader.SetGlobalFloat(s_NoiseStrengthId, settings.noiseStrength);
            Shader.SetGlobalFloat(s_NoiseScaleId, settings.noiseScale);
            Shader.SetGlobalFloat(s_CrossHatchAngleId, settings.crossHatchAngle * Mathf.Deg2Rad);
            Shader.SetGlobalInt(s_MaxHatchLayersId, settings.maxHatchLayers);
            Shader.SetGlobalFloat(s_EnableDistanceLODId, settings.enableDistanceLOD ? 1f : 0f);
            Shader.SetGlobalFloat(s_LODNearDistId, settings.lodNearDistance);
            Shader.SetGlobalFloat(s_LODFarDistId, settings.lodFarDistance);
            Shader.SetGlobalFloat(s_LODFarDetailId, settings.lodFarDetailFactor);
            Shader.SetGlobalFloat(s_EnableLineAAId, settings.enableLineAA ? 1f : 0f);
            Shader.SetGlobalFloat(s_AASmoothWidthId, settings.aaSmoothWidth);

            // Outline settings
            Shader.SetGlobalColor(s_OutlineColorId, settings.outlineColor);
            Shader.SetGlobalFloat(s_OutlineThicknessId, settings.outlineThickness);
            Shader.SetGlobalFloat(s_DepthThresholdId, settings.depthThreshold);
            Shader.SetGlobalFloat(s_NormalThresholdId, settings.normalThreshold);
            Shader.SetGlobalFloat(s_DepthDistScaleId, settings.depthDistanceScaling ? 1f : 0f);
            Shader.SetGlobalFloat(s_OutlineModeId, settings.outlineMode == OutlineMode.WorldSpace ? 1f : 0f);
        }

        // ═══════════════════════════════════════════════════
        // CLEANUP
        // ═══════════════════════════════════════════════════

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                CoreUtils.Destroy(m_HatchingMaterial);
                CoreUtils.Destroy(m_NormalsMaterial);
                CoreUtils.Destroy(m_OutlineMaterial);
                CoreUtils.Destroy(m_FinalBlitMaterial);

                m_RenderGraph?.Cleanup();
            }

            base.Dispose(disposing);
        }
    }
}
