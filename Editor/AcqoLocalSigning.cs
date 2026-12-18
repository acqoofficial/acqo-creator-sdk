using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Acqo.Creator.Editor
{
    /// <summary>
    /// Signs builds with a key that never leaves this computer, so content can be verified and loaded by
    /// <see cref="AcqoContentVerifier"/> and <see cref="AcqoBundleLoader"/> without a server.
    /// The private key lives in UserSettings/ (per user, not committed by Unity's default .gitignore).
    /// A game should trust this key only for local testing, never in a release build.
    /// </summary>
    public static class AcqoLocalSigning
    {
        public const string KeyFile = "UserSettings/AcqoCreator/local-signing-key.json";

        [Serializable]
        private sealed class StoredKey
        {
            public string keyId = "";
            public string modulus = "", exponent = "", d = "", p = "", q = "", dp = "", dq = "", inverseQ = "";
        }

        public static bool HasKey => File.Exists(KeyFile);

        /// <summary>The public half, for a game's trusted-key list.</summary>
        public static AcqoTrustedKey PublicKey()
        {
            StoredKey key = LoadOrCreate();
            return new AcqoTrustedKey { keyId = key.keyId, modulusBase64 = key.modulus, exponentBase64 = key.exponent };
        }

        /// <summary>RSASSA-PKCS1-v1_5 with SHA-256 over the UTF-8 manifest JSON, the same format the verifier checks.</summary>
        public static AcqoSignedManifest Sign(string manifestJson)
        {
            if (string.IsNullOrEmpty(manifestJson))
                throw new ArgumentException("Nothing to sign.", nameof(manifestJson));
            StoredKey key = LoadOrCreate();
            using RSA rsa = RSA.Create();
            rsa.ImportParameters(new RSAParameters
            {
                Modulus = B(key.modulus), Exponent = B(key.exponent), D = B(key.d), P = B(key.p), Q = B(key.q),
                DP = B(key.dp), DQ = B(key.dq), InverseQ = B(key.inverseQ)
            });
            byte[] signature = rsa.SignData(Encoding.UTF8.GetBytes(manifestJson), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return new AcqoSignedManifest { manifestJson = manifestJson, signature = Convert.ToBase64String(signature), keyId = key.keyId };
        }

        /// <summary>Makes a new key. Content signed with the old one no longer verifies against the new public key.</summary>
        public static void ResetKey()
        {
            if (File.Exists(KeyFile))
                File.Delete(KeyFile);
        }

        private static StoredKey LoadOrCreate()
        {
            if (File.Exists(KeyFile))
            {
                var stored = JsonUtility.FromJson<StoredKey>(File.ReadAllText(KeyFile));
                if (stored != null && !string.IsNullOrEmpty(stored.modulus) && !string.IsNullOrEmpty(stored.d))
                    return stored;
            }

            using RSA rsa = RSA.Create(2048);
            RSAParameters p = rsa.ExportParameters(true);
            var key = new StoredKey
            {
                keyId = "local-" + Guid.NewGuid().ToString("N").Substring(0, 8),
                modulus = S(p.Modulus), exponent = S(p.Exponent), d = S(p.D), p = S(p.P), q = S(p.Q),
                dp = S(p.DP), dq = S(p.DQ), inverseQ = S(p.InverseQ)
            };
            Directory.CreateDirectory(Path.GetDirectoryName(KeyFile));
            File.WriteAllText(KeyFile, JsonUtility.ToJson(key, true));
            return key;
        }

        private static string S(byte[] bytes) => Convert.ToBase64String(bytes);
        private static byte[] B(string text) => Convert.FromBase64String(text);
    }

    /// <summary>
    /// Writes a build to a folder anyone can load: the bundles, the signed manifest and the public key.
    /// </summary>
    public static class AcqoContentExport
    {
        public const string SignedManifestFile = "acqo-signed-manifest.json";
        public const string PublicKeyFile = "acqo-public-key.json";

        /// <summary>Copies the build to <paramref name="target"/>. Returns the number of bundles written.</summary>
        public static int Export(AcqoBuildResult build, string target)
        {
            if (build?.Manifest?.bundles == null || !build.Succeeded)
                throw new InvalidOperationException("Build the content first.");
            if (string.IsNullOrEmpty(target))
                throw new ArgumentException("Pick a folder.", nameof(target));
            Directory.CreateDirectory(target);

            int written = 0;
            foreach (AcqoBundleEntry entry in build.Manifest.bundles)
            {
                if (entry == null || string.IsNullOrEmpty(entry.file))
                    continue;
                string source = Path.Combine(build.OutputDirectory, entry.file);
                if (!File.Exists(source))
                    throw new FileNotFoundException("A bundle is missing from the build folder. Build again.", source);
                File.Copy(source, Path.Combine(target, Path.GetFileName(entry.file)), overwrite: true);
                written++;
            }

            AcqoSignedManifest signed = AcqoLocalSigning.Sign(JsonUtility.ToJson(build.Manifest));
            File.WriteAllText(Path.Combine(target, SignedManifestFile), JsonUtility.ToJson(signed, true));
            File.WriteAllText(Path.Combine(target, PublicKeyFile), JsonUtility.ToJson(AcqoLocalSigning.PublicKey(), true));
            return written;
        }
    }
}
