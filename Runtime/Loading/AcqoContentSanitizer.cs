using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Acqo.Creator
{
    public sealed class AcqoSanitizeReport
    {
        public readonly List<string> RemovedComponents = new();
        public readonly List<string> ReplacedShaders = new();
        public int ClampedValues;
        public bool Changed => RemovedComponents.Count > 0 || ReplacedShaders.Count > 0 || ClampedValues > 0;
    }

    // Game-side defence that does not trust the SDK, the bundle or the scanner:
    // strips every component outside the allow-list, swaps shaders for the
    // game's own compiled copies, and clamps creator-set numbers.
    public static class AcqoContentSanitizer
    {
        public const int MaxWorldLights = 8;
        public const float MaxLightIntensity = 8f;
        public const float MaxLightRange = 60f;

        // Call while root (or a parent) is inactive so no stripped component ever gets OnEnable.
        public static AcqoSanitizeReport Sanitize(GameObject root, AcqoContentKind kind,
            IReadOnlyCollection<string> allowedShaderNames, Shader fallbackShader)
        {
            if (!root)
                throw new ArgumentNullException(nameof(root));

            var report = new AcqoSanitizeReport();
            StripComponents(root, kind, report);
            ReplaceShaders(root, allowedShaderNames, fallbackShader, report);
            ClampValues(root, kind, report);
            return report;
        }

        private static void StripComponents(GameObject root, AcqoContentKind kind, AcqoSanitizeReport report)
        {
            // RequireComponent can block a removal until its dependant is gone, so retry.
            for (int pass = 0; pass < 4; pass++)
            {
                bool pending = false;
                foreach (Component component in root.GetComponentsInChildren<Component>(true))
                {
                    if (!component || component is Transform || AcqoAllowList.IsAllowed(component.GetType(), kind))
                        continue;

                    string name = component.GetType().FullName;
                    Object.DestroyImmediate(component);
                    if (component)
                        pending = true;
                    else if (pass == 0 || !report.RemovedComponents.Contains(name))
                        report.RemovedComponents.Add(name);
                }

                if (!pending)
                    return;
            }

            // Anything left cannot be removed safely: drop the whole object.
            foreach (Component component in root.GetComponentsInChildren<Component>(true))
            {
                if (component && !AcqoAllowList.IsAllowed(component.GetType(), kind))
                {
                    report.RemovedComponents.Add(component.gameObject.name + " (object)");
                    Object.DestroyImmediate(component.gameObject);
                }
            }
        }

        private static void ReplaceShaders(GameObject root, IReadOnlyCollection<string> allowed,
            Shader fallback, AcqoSanitizeReport report)
        {
            var allowedSet = new HashSet<string>(allowed ?? Array.Empty<string>(), StringComparer.Ordinal);
            var cache = new Dictionary<string, Shader>(StringComparer.Ordinal);
            var seen = new HashSet<Material>();
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (!material || !seen.Add(material))
                        continue;

                    string shaderName = material.shader ? material.shader.name : "";
                    Shader local = null;
                    if (allowedSet.Contains(shaderName) && !cache.TryGetValue(shaderName, out local))
                    {
                        local = Shader.Find(shaderName);
                        cache[shaderName] = local;
                    }

                    // Always rebind: the bundle's compiled shader code is never used.
                    Shader target = local ? local : fallback;
                    if (target)
                        material.shader = target;
                    if (!local)
                        report.ReplacedShaders.Add(shaderName);
                }
            }
        }

        private static void ClampValues(GameObject root, AcqoContentKind kind, AcqoSanitizeReport report)
        {
            int lights = 0;
            foreach (Light light in root.GetComponentsInChildren<Light>(true))
            {
                if (++lights > MaxWorldLights || kind != AcqoContentKind.World)
                {
                    light.enabled = false;
                    report.ClampedValues++;
                    continue;
                }

                if (light.intensity > MaxLightIntensity) { light.intensity = MaxLightIntensity; report.ClampedValues++; }
                if (light.range > MaxLightRange) { light.range = MaxLightRange; report.ClampedValues++; }
            }

            foreach (AcqoAudioZone zone in root.GetComponentsInChildren<AcqoAudioZone>(true))
            {
                float volume = Mathf.Clamp01(zone.volume);
                float radius = Mathf.Clamp(zone.radius, 0.5f, AcqoAudioZone.MaxRadius);
                if (volume != zone.volume || radius != zone.radius) report.ClampedValues++;
                zone.volume = volume;
                zone.radius = radius;
            }

            foreach (AcqoInteractable interactable in root.GetComponentsInChildren<AcqoInteractable>(true))
            {
                float distance = Mathf.Clamp(interactable.maxDistance, 0.5f, AcqoInteractable.MaxDistanceLimit);
                if (distance != interactable.maxDistance) report.ClampedValues++;
                interactable.maxDistance = distance;
                interactable.prompt = Truncate(interactable.prompt, 32);
                interactable.eventName = Truncate(interactable.eventName, 32);
            }

            foreach (AcqoTeleport teleport in root.GetComponentsInChildren<AcqoTeleport>(true))
            {
                if (teleport.destination && !teleport.destination.IsChildOf(root.transform))
                {
                    teleport.destination = null;
                    report.ClampedValues++;
                }
            }

            int scripts = 0;
            foreach (AcqoLuaScript script in root.GetComponentsInChildren<AcqoLuaScript>(true))
            {
                if (++scripts > AcqoLuaPolicy.MaxScriptsPerContent || script.source == null ||
                    script.source.Length > AcqoLuaPolicy.MaxSourceChars)
                {
                    script.source = "";
                    report.ClampedValues++;
                }
            }
        }

        private static string Truncate(string value, int max) =>
            string.IsNullOrEmpty(value) ? "" : value.Length <= max ? value : value.Substring(0, max);
    }
}
