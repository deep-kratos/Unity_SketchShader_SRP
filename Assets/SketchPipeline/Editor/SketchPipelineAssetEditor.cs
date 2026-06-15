using UnityEditor;
using UnityEngine;

namespace SketchPipeline.Editor
{
    /// <summary>
    /// Custom Inspector for SketchPipelineAsset.
    /// Provides organized foldouts and live parameter validation.
    /// </summary>
    [CustomEditor(typeof(SketchPipelineAsset))]
    public class SketchPipelineAssetEditor : UnityEditor.Editor
    {
        // ── Serialized properties ──
        private SerializedProperty m_Settings;
        private SerializedProperty m_HatchingShader;
        private SerializedProperty m_NormalsShader;
        private SerializedProperty m_OutlineShader;
        private SerializedProperty m_FinalBlitShader;

        // ── Foldout states ──
        private bool m_ShowShaders = true;
        private bool m_ShowGeneral = true;
        private bool m_ShowHatching = true;
        private bool m_ShowDistanceLOD = true;
        private bool m_ShowOutlines = true;
        private bool m_ShowAA = true;

        private void OnEnable()
        {
            m_Settings = serializedObject.FindProperty("m_Settings");
            m_HatchingShader = serializedObject.FindProperty("m_HatchingShader");
            m_NormalsShader = serializedObject.FindProperty("m_NormalsShader");
            m_OutlineShader = serializedObject.FindProperty("m_OutlineShader");
            m_FinalBlitShader = serializedObject.FindProperty("m_FinalBlitShader");
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            // ── Header ──
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Sketch Render Pipeline", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Procedural Manga/Sketch Renderer", EditorStyles.miniLabel);
            EditorGUILayout.Space(8);

            // ── Shader References ──
            m_ShowShaders = EditorGUILayout.Foldout(m_ShowShaders, "Shader References", true, EditorStyles.foldoutHeader);
            if (m_ShowShaders)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.PropertyField(m_HatchingShader, new GUIContent("Hatching Shader"));
                EditorGUILayout.PropertyField(m_NormalsShader, new GUIContent("Normals Shader"));
                EditorGUILayout.PropertyField(m_OutlineShader, new GUIContent("Outline Shader"));
                EditorGUILayout.PropertyField(m_FinalBlitShader, new GUIContent("Final Blit Shader"));

                // Validation warnings
                if (m_HatchingShader.objectReferenceValue == null ||
                    m_NormalsShader.objectReferenceValue == null ||
                    m_OutlineShader.objectReferenceValue == null ||
                    m_FinalBlitShader.objectReferenceValue == null)
                {
                    EditorGUILayout.HelpBox(
                        "One or more shaders are not assigned. The pipeline will not render correctly.",
                        MessageType.Warning);
                }

                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space(4);

            // ── General Settings ──
            m_ShowGeneral = EditorGUILayout.Foldout(m_ShowGeneral, "General", true, EditorStyles.foldoutHeader);
            if (m_ShowGeneral)
            {
                EditorGUI.indentLevel++;
                DrawProperty("qualityLevel", "Quality Preset");
                DrawProperty("paperColor", "Paper Color");
                DrawProperty("inkColor", "Ink Color");
                DrawProperty("enableOutlines", "Enable Outlines");

                // Quick preset button
                if (GUILayout.Button("Apply Quality Preset"))
                {
                    var asset = (SketchPipelineAsset)target;
                    asset.Settings.ApplyQualityPreset();
                    EditorUtility.SetDirty(asset);
                }

                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space(4);

            // ── Hatching Settings ──
            m_ShowHatching = EditorGUILayout.Foldout(m_ShowHatching, "Hatching", true, EditorStyles.foldoutHeader);
            if (m_ShowHatching)
            {
                EditorGUI.indentLevel++;
                DrawProperty("strokeFrequency", "Stroke Frequency");
                DrawProperty("strokeThickness", "Stroke Thickness");
                DrawProperty("noiseStrength", "Noise Distortion");
                DrawProperty("noiseScale", "Noise Scale");
                DrawProperty("crossHatchAngle", "Cross-Hatch Angle (°)");
                DrawProperty("maxHatchLayers", "Max Hatch Layers");
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space(4);

            // ── Distance LOD ──
            m_ShowDistanceLOD = EditorGUILayout.Foldout(m_ShowDistanceLOD, "Distance Detail LOD", true, EditorStyles.foldoutHeader);
            if (m_ShowDistanceLOD)
            {
                EditorGUI.indentLevel++;
                DrawProperty("enableDistanceLOD", "Enable Distance LOD");
                DrawProperty("lodNearDistance", "Near Distance (full detail)");
                DrawProperty("lodFarDistance", "Far Distance (min detail)");
                DrawProperty("lodFarDetailFactor", "Far Detail Factor");

                EditorGUILayout.HelpBox(
                    "Close objects show maximum hatching detail. " +
                    "Far objects gracefully reduce to fewer, simpler strokes. " +
                    "Ideal for Intel UHD 630 performance.",
                    MessageType.Info);

                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space(4);

            // ── Outline Settings ──
            m_ShowOutlines = EditorGUILayout.Foldout(m_ShowOutlines, "Outlines", true, EditorStyles.foldoutHeader);
            if (m_ShowOutlines)
            {
                EditorGUI.indentLevel++;
                DrawProperty("outlineMode", "Outline Mode");
                DrawProperty("outlineColor", "Outline Color");
                DrawProperty("outlineThickness", "Outline Thickness");
                DrawProperty("depthThreshold", "Depth Threshold");
                DrawProperty("normalThreshold", "Normal Threshold");
                DrawProperty("depthDistanceScaling", "Scale by Distance");

                EditorGUILayout.HelpBox(
                    "Screen-Space: Fixed pixel width (consistent look). " +
                    "World-Space: Scales with camera distance (thinner when far).",
                    MessageType.Info);

                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space(4);

            // ── Anti-Aliasing ──
            m_ShowAA = EditorGUILayout.Foldout(m_ShowAA, "Anti-Aliasing", true, EditorStyles.foldoutHeader);
            if (m_ShowAA)
            {
                EditorGUI.indentLevel++;
                DrawProperty("enableLineAA", "Enable Line AA");
                DrawProperty("aaSmoothWidth", "Smooth Width (px)");

                EditorGUILayout.HelpBox(
                    "Uses smoothstep-based anti-aliasing on hatching lines. " +
                    "Nearly zero GPU cost — replaces step() with smoothstep(). " +
                    "Essential for Intel UHD 630 where MSAA is too expensive.",
                    MessageType.Info);

                EditorGUI.indentLevel--;
            }

            serializedObject.ApplyModifiedProperties();
        }

        /// <summary>
        /// Helper to draw a property from the nested settings object.
        /// </summary>
        private void DrawProperty(string propertyName, string label)
        {
            var prop = m_Settings.FindPropertyRelative(propertyName);
            if (prop != null)
            {
                EditorGUILayout.PropertyField(prop, new GUIContent(label));
            }
            else
            {
                EditorGUILayout.LabelField(label, $"[Property '{propertyName}' not found]");
            }
        }
    }
}
