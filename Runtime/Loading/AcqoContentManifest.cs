using System;

namespace Acqo.Creator
{
    // Written by the SDK after a build, re-derived by the server scanner, and
    // signed by the server on approval. The game trusts only signed manifests.
    [Serializable]
    public sealed class AcqoContentManifest
    {
        public const int CurrentSchema = 1;

        public int schema = CurrentSchema;
        public string contentId = "";
        public string kind = "";
        public string displayName = "";
        public string sdkVersion = "";
        public string unityVersion = "";
        public string assetPath = "";
        public AcqoBundleEntry[] bundles = Array.Empty<AcqoBundleEntry>();
        public AcqoContentStats stats = new();
        public string[] componentTypes = Array.Empty<string>();
    }

    [Serializable]
    public sealed class AcqoBundleEntry
    {
        // Platform keys: windows, android, ios, webgl.
        public string platform = "";
        public string file = "";
        public string sha256 = "";
        public long bytes;
    }

    [Serializable]
    public sealed class AcqoContentStats
    {
        public long triangles;
        public long textureSourceBytes;
        public int materials;
        public int skinnedRenderers;
        public int rigBones;
        public int lights;
        public int audioZones;
        public int luaScripts;
        public string performanceRank = "";
    }

    // What the server returns for published content.
    [Serializable]
    public sealed class AcqoSignedManifest
    {
        public string manifestJson = "";
        public string signature = "";
        public string keyId = "";
    }
}
