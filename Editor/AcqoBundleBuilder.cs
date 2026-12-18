using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Acqo.Creator.Editor
{
    public enum AcqoBuildPlatform
    {
        Windows,
        Android,
        iOS,
        WebGL
    }

    public sealed class AcqoPlatformBuild
    {
        public AcqoBuildPlatform Platform;
        public bool Built;
        public string Message = "";
        public AcqoBundleEntry Entry;
    }

    public sealed class AcqoBuildResult
    {
        public string OutputDirectory = "";
        public AcqoContentManifest Manifest;
        public readonly List<AcqoPlatformBuild> Platforms = new();
        public readonly List<AcqoValidationIssue> Issues = new();
        public bool Succeeded => Issues.Count == 0 && Platforms.Exists(p => p.Built);
    }

    // Builds one AssetBundle per platform from a validated prefab (Item) or
    // saved scene (World) and writes acqo-manifest.json next to them. The
    // server re-derives the manifest from the uploaded bytes; this copy is
    // only what the creator claims.
    public static class AcqoBundleBuilder
    {
        public const string SdkVersion = "0.2.0-preview.1";
        public const string ManifestFile = "acqo-manifest.json";
        public const string BuildRoot = "Library/AcqoBuilds";

        public static readonly AcqoBuildPlatform[] DefaultPlatforms =
            { AcqoBuildPlatform.Windows, AcqoBuildPlatform.Android, AcqoBuildPlatform.iOS };

        public static AcqoBuildResult Build(string assetPath, AcqoValidationReport report, string displayName,
            AcqoValidationPolicy policy, IEnumerable<AcqoBuildPlatform> platforms)
        {
            var result = new AcqoBuildResult();
            if (report == null || !report.Passed)
            {
                result.Issues.Add(new AcqoValidationIssue("CHECK_REQUIRED", "Pass the ACQO check before building.", null));
                return result;
            }

            if (report.Rank == AcqoPerformanceRank.VeryPoor)
            {
                result.Issues.Add(new AcqoValidationIssue("PERFORMANCE_VERY_POOR",
                    "Reduce triangles, materials or textures: Very Poor content cannot be uploaded.", null));
                return result;
            }

            bool world = report.Kind == AcqoContentKind.World;
            if (string.IsNullOrEmpty(assetPath) ||
                (world ? !assetPath.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)
                       : !assetPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)))
            {
                result.Issues.Add(new AcqoValidationIssue("ASSET_UNSAVED",
                    world ? "Save the world scene first." : "Save the item as a prefab first.", null));
                return result;
            }

            if (world)
            {
                var scene = EditorSceneManager.GetSceneByPath(assetPath);
                if (scene.IsValid() && scene.isDirty)
                {
                    result.Issues.Add(new AcqoValidationIssue("ASSET_UNSAVED", "Save the world scene first.", null));
                    return result;
                }
            }

            result.Issues.AddRange(AcqoDependencyScanner.Scan(assetPath, report.Kind, policy));
            if (result.Issues.Count > 0)
                return result;

            string guid = AssetDatabase.AssetPathToGUID(assetPath);
            string output = Path.GetFullPath(Path.Combine(BuildRoot, guid));
            if (Directory.Exists(output))
                Directory.Delete(output, true);
            Directory.CreateDirectory(output);
            result.OutputDirectory = output;

            var entries = new List<AcqoBundleEntry>();
            foreach (AcqoBuildPlatform platform in platforms)
            {
                AcqoPlatformBuild build = BuildPlatform(assetPath, platform, output);
                result.Platforms.Add(build);
                if (build.Built)
                    entries.Add(build.Entry);
            }

            var types = new List<string>(report.ComponentTypes);
            types.Sort(StringComparer.Ordinal);
            result.Manifest = new AcqoContentManifest
            {
                contentId = guid,
                kind = AcqoAllowList.Key(report.Kind),
                displayName = displayName ?? "",
                sdkVersion = SdkVersion,
                unityVersion = Application.unityVersion,
                assetPath = assetPath,
                bundles = entries.ToArray(),
                stats = report.ToStats(),
                componentTypes = types.ToArray()
            };
            File.WriteAllText(Path.Combine(output, ManifestFile), JsonUtility.ToJson(result.Manifest, true));
            return result;
        }

        public static string Key(AcqoBuildPlatform platform) => platform switch
        {
            AcqoBuildPlatform.Android => "android",
            AcqoBuildPlatform.iOS => "ios",
            AcqoBuildPlatform.WebGL => "webgl",
            _ => "windows"
        };

        public static bool IsInstalled(AcqoBuildPlatform platform)
        {
            (BuildTarget target, BuildTargetGroup group) = Target(platform);
            return BuildPipeline.IsBuildTargetSupported(group, target);
        }

        private static AcqoPlatformBuild BuildPlatform(string assetPath, AcqoBuildPlatform platform, string output)
        {
            var build = new AcqoPlatformBuild { Platform = platform };
            (BuildTarget target, BuildTargetGroup group) = Target(platform);
            if (!BuildPipeline.IsBuildTargetSupported(group, target))
            {
                build.Message = "Platform module not installed (Unity Hub > Add modules)";
                return build;
            }

            string key = Key(platform);
            // Scene bundles cannot be built into Library, so stage in the project Temp folder.
            string temp = Path.GetFullPath(Path.Combine("Temp", "AcqoBuild", Path.GetFileName(output) + "_" + key));
            if (Directory.Exists(temp))
                Directory.Delete(temp, true);
            Directory.CreateDirectory(temp);
            var bundle = new AssetBundleBuild { assetBundleName = "content", assetNames = new[] { assetPath } };
            const BuildAssetBundleOptions options = BuildAssetBundleOptions.ChunkBasedCompression |
                                                    BuildAssetBundleOptions.StrictMode |
                                                    BuildAssetBundleOptions.ForceRebuildAssetBundle |
                                                    BuildAssetBundleOptions.DisableLoadAssetByFileName |
                                                    BuildAssetBundleOptions.DisableLoadAssetByFileNameWithExtension;
            try
            {
                AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(temp, new[] { bundle }, options, target);
                string built = Path.Combine(temp, "content");
                if (!manifest || !File.Exists(built))
                {
                    build.Message = "Build failed. See the Console.";
                    return build;
                }

                string file = key + ".acqobundle";
                string destination = Path.Combine(output, file);
                File.Move(built, destination);
                byte[] bytes = File.ReadAllBytes(destination);
                build.Entry = new AcqoBundleEntry
                {
                    platform = key, file = file, bytes = bytes.LongLength, sha256 = AcqoContentVerifier.Sha256Hex(bytes)
                };
                build.Built = true;
                build.Message = EditorUtility.FormatBytes(bytes.LongLength);
            }
            catch (Exception exception)
            {
                build.Message = exception.Message;
            }
            finally
            {
                if (Directory.Exists(temp))
                    Directory.Delete(temp, true);
            }

            return build;
        }

        private static (BuildTarget, BuildTargetGroup) Target(AcqoBuildPlatform platform) => platform switch
        {
            AcqoBuildPlatform.Android => (BuildTarget.Android, BuildTargetGroup.Android),
            AcqoBuildPlatform.iOS => (BuildTarget.iOS, BuildTargetGroup.iOS),
            AcqoBuildPlatform.WebGL => (BuildTarget.WebGL, BuildTargetGroup.WebGL),
            _ => (BuildTarget.StandaloneWindows64, BuildTargetGroup.Standalone)
        };
    }
}
