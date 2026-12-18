using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Acqo.Creator.Editor
{
    // Walks everything a prefab or scene would pull into its bundle. Creator code
    // must never ship: the only scripts allowed are ACQO's own allow-listed
    // components, and native/managed binaries are rejected outright.
    public static class AcqoDependencyScanner
    {
        private static readonly HashSet<string> BlockedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".dll", ".so", ".a", ".aar", ".jar", ".bundle", ".framework", ".dylib", ".exe",
            ".asmdef", ".asmref", ".rsp", ".jslib", ".jspre", ".java", ".kt", ".swift",
            ".m", ".mm", ".c", ".cpp", ".h", ".js", ".boo", ".bat", ".cmd", ".ps1", ".sh", ".py"
        };

        public static List<AcqoValidationIssue> Scan(string assetPath, AcqoContentKind kind, AcqoValidationPolicy policy)
        {
            var issues = new List<AcqoValidationIssue>();
            if (string.IsNullOrEmpty(assetPath))
            {
                issues.Add(new AcqoValidationIssue("ASSET_UNSAVED", "Save the content as an asset first.", null));
                return issues;
            }

            var allowedShaders = new HashSet<Shader>();
            if (policy && policy.shaders != null)
            {
                foreach (AcqoShaderRule rule in policy.shaders)
                    if (rule != null && rule.shader)
                        allowedShaders.Add(rule.shader);
            }

            foreach (string dependency in AssetDatabase.GetDependencies(assetPath, true))
            {
                string extension = Path.GetExtension(dependency);
                if (BlockedExtensions.Contains(extension))
                {
                    issues.Add(new AcqoValidationIssue("BINARY_NOT_ALLOWED",
                        $"{dependency} is code or a binary and cannot be uploaded.",
                        AssetDatabase.LoadMainAssetAtPath(dependency)));
                    continue;
                }

                if (extension.Equals(".cs", StringComparison.OrdinalIgnoreCase))
                {
                    var script = AssetDatabase.LoadAssetAtPath<MonoScript>(dependency);
                    Type type = script ? script.GetClass() : null;
                    if (!IsAllowedScript(type, dependency, kind))
                    {
                        issues.Add(new AcqoValidationIssue("SCRIPT_NOT_ALLOWED",
                            $"{dependency} is a script. Use ACQO components or a Lua script instead.", script));
                    }
                    continue;
                }

                if (AssetDatabase.GetMainAssetTypeAtPath(dependency) == typeof(Shader))
                {
                    var shader = AssetDatabase.LoadAssetAtPath<Shader>(dependency);
                    if (shader && !allowedShaders.Contains(shader))
                    {
                        issues.Add(new AcqoValidationIssue("SHADER_NOT_IN_POLICY",
                            $"Shader {shader.name} is not in the ACQO shader list.", shader));
                    }
                }
            }

            return issues;
        }

        // A script dependency means the bundle names a type; the code itself
        // always comes from the game build. Allowed: ACQO's allow-listed
        // components, and Unity-owned data types (ScriptableObjects such as
        // URP settings) that scenes reference. Creator scripts in Assets and any
        // other MonoBehaviour are rejected.
        private static bool IsAllowedScript(Type type, string path, AcqoContentKind kind)
        {
            if (type == null)
                return false;
            if (AcqoAllowList.IsAllowed(type, kind))
                return true;
            return path.StartsWith("Packages/com.unity.", StringComparison.Ordinal) &&
                   !typeof(Component).IsAssignableFrom(type);
        }
    }
}
