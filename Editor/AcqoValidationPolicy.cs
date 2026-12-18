using System;
using UnityEngine;

namespace Acqo.Creator.Editor
{
    [Serializable]
    public sealed class AcqoShaderRule
    {
        public Shader shader;
        [Tooltip("Shader color property. Leave blank for a shader without an emission color.")]
        public string emissionColorProperty;
        [Tooltip("Additional color properties used for secondary emission layers.")]
        public string[] additionalEmissionColorProperties = Array.Empty<string>();
        [Tooltip("Shader scalar property. Leave blank for a shader without a separate emission strength.")]
        public string emissionStrengthProperty;
    }

    [CreateAssetMenu(menuName = "ACQO/Local Validation Policy", fileName = "AcqoValidationPolicy")]
    public sealed class AcqoValidationPolicy : ScriptableObject
    {
        public const string DefaultAssetPath = "Assets/AcqoValidationPolicy.asset";

        public AcqoShaderRule[] shaders = Array.Empty<AcqoShaderRule>();

        /// <summary>
        /// A policy that allows the lit shader of the project's render pipeline (URP Lit, else Standard), saved at
        /// <see cref="DefaultAssetPath"/>. Used when a project has no policy yet. Returns the existing asset if one is there.
        /// </summary>
        public static AcqoValidationPolicy CreateDefaultAsset()
        {
            var existing = UnityEditor.AssetDatabase.LoadAssetAtPath<AcqoValidationPolicy>(DefaultAssetPath);
            if (existing)
                return existing;
            bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            Shader lit = (srp ? Shader.Find("Universal Render Pipeline/Lit") : null) ?? Shader.Find("Standard");
            var policy = CreateInstance<AcqoValidationPolicy>();
            policy.shaders = lit
                ? new[] { new AcqoShaderRule { shader = lit, emissionColorProperty = "_EmissionColor" } }
                : Array.Empty<AcqoShaderRule>();
            UnityEditor.AssetDatabase.CreateAsset(policy, DefaultAssetPath);
            UnityEditor.AssetDatabase.SaveAssets();
            return policy;
        }
    }
}
