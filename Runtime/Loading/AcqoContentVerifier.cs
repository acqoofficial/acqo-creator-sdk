using System;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Acqo.Creator
{
    // A server public key the game ships with. Only the server signing worker
    // holds the private key; it is never in Unity or in a client build.
    [Serializable]
    public sealed class AcqoTrustedKey
    {
        public string keyId = "";
        public string modulusBase64 = "";
        public string exponentBase64 = "AQAB";
    }

    public sealed class AcqoVerificationException : Exception
    {
        public AcqoVerificationException(string message) : base(message) { }
    }

    public static class AcqoContentVerifier
    {
        public const long MaxBundleBytes = 256L * 1024 * 1024;

        // RSASSA-PKCS1-v1_5 with SHA-256 over the UTF-8 manifest JSON.
        public static AcqoContentManifest VerifyManifest(AcqoSignedManifest signed, AcqoTrustedKey[] keys)
        {
            if (signed == null || string.IsNullOrEmpty(signed.manifestJson) || string.IsNullOrEmpty(signed.signature))
                throw new AcqoVerificationException("Manifest is not signed.");

            AcqoTrustedKey key = keys == null ? null : Array.Find(keys, k => k != null && k.keyId == signed.keyId);
            if (key == null)
                throw new AcqoVerificationException("Manifest is signed by an unknown key.");

            byte[] data = Encoding.UTF8.GetBytes(signed.manifestJson);
            byte[] signature;
            try
            {
                signature = Convert.FromBase64String(signed.signature);
            }
            catch (FormatException)
            {
                throw new AcqoVerificationException("Manifest signature is malformed.");
            }

            using (RSA rsa = RSA.Create())
            {
                rsa.ImportParameters(new RSAParameters
                {
                    Modulus = Convert.FromBase64String(key.modulusBase64),
                    Exponent = Convert.FromBase64String(key.exponentBase64)
                });
                if (!rsa.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                    throw new AcqoVerificationException("Manifest signature does not match.");
            }

            AcqoContentManifest manifest = JsonUtility.FromJson<AcqoContentManifest>(signed.manifestJson);
            if (manifest == null || manifest.schema != AcqoContentManifest.CurrentSchema ||
                !AcqoAllowList.TryParseKey(manifest.kind, out _))
                throw new AcqoVerificationException("Manifest schema or content kind is not supported.");
            return manifest;
        }

        public static void VerifyBundle(byte[] bundle, AcqoBundleEntry entry)
        {
            if (bundle == null || entry == null)
                throw new AcqoVerificationException("Bundle is missing.");
            if (bundle.LongLength != entry.bytes || bundle.LongLength > MaxBundleBytes)
                throw new AcqoVerificationException("Bundle size does not match the manifest.");
            if (!string.Equals(Sha256Hex(bundle), entry.sha256, StringComparison.Ordinal))
                throw new AcqoVerificationException("Bundle hash does not match the manifest.");
        }

        public static string Sha256Hex(byte[] data)
        {
            using SHA256 sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(data);
            var text = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash)
                text.Append(b.ToString("x2"));
            return text.ToString();
        }

        public static string PlatformKey(RuntimePlatform platform) => platform switch
        {
            RuntimePlatform.Android => "android",
            RuntimePlatform.IPhonePlayer => "ios",
            RuntimePlatform.WebGLPlayer => "webgl",
            _ => "windows"
        };
    }
}
