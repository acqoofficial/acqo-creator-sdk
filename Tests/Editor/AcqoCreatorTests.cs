using System;
using System.Security.Cryptography;
using System.Text;
using Acqo.Creator.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Acqo.Creator.Tests
{
    /// <summary>The SDK's trust boundary: signed manifests, bundle hashes, the component allow-list and Lua.</summary>
    public sealed class AcqoCreatorTests
    {
        private static string Manifest(string kind = "decor") => JsonUtility.ToJson(new AcqoContentManifest
        {
            contentId = "7e57a7e5-0000-4000-8000-00000000a7e5", kind = kind, displayName = "Test",
            bundles = new[] { new AcqoBundleEntry { platform = "windows", file = "windows.acqobundle", sha256 = new string('0', 64), bytes = 1 } }
        });

        [Test]
        public void SignedManifest_VerifiesAndRejectsTampering()
        {
            using RSA rsa = RSA.Create(2048);
            RSAParameters pub = rsa.ExportParameters(false);
            AcqoTrustedKey[] keys =
            {
                new AcqoTrustedKey { keyId = "unit", modulusBase64 = Convert.ToBase64String(pub.Modulus), exponentBase64 = Convert.ToBase64String(pub.Exponent) }
            };
            string json = Manifest();
            string signature = Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(json), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

            Assert.AreEqual("decor", AcqoContentVerifier.VerifyManifest(new AcqoSignedManifest { manifestJson = json, signature = signature, keyId = "unit" }, keys).kind);
            Assert.Throws<AcqoVerificationException>(() => AcqoContentVerifier.VerifyManifest(
                new AcqoSignedManifest { manifestJson = json.Replace("decor", "world"), signature = signature, keyId = "unit" }, keys));
            Assert.Throws<AcqoVerificationException>(() => AcqoContentVerifier.VerifyManifest(
                new AcqoSignedManifest { manifestJson = json, signature = signature, keyId = "other" }, keys));
            Assert.Throws<AcqoVerificationException>(() => AcqoContentVerifier.VerifyManifest(
                new AcqoSignedManifest { manifestJson = json, signature = "not base64!", keyId = "unit" }, keys));
            Assert.Throws<AcqoVerificationException>(() => AcqoContentVerifier.VerifyManifest(
                new AcqoSignedManifest { manifestJson = json, signature = "", keyId = "unit" }, keys));
        }

        [Test]
        public void SignedManifest_RejectsUnknownKind()
        {
            using RSA rsa = RSA.Create(2048);
            RSAParameters pub = rsa.ExportParameters(false);
            AcqoTrustedKey[] keys = { new AcqoTrustedKey { keyId = "unit", modulusBase64 = Convert.ToBase64String(pub.Modulus), exponentBase64 = Convert.ToBase64String(pub.Exponent) } };
            string json = Manifest("script");
            string signature = Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(json), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
            Assert.Throws<AcqoVerificationException>(() => AcqoContentVerifier.VerifyManifest(
                new AcqoSignedManifest { manifestJson = json, signature = signature, keyId = "unit" }, keys));
        }

        [Test]
        public void LocalSigning_SignsWhatTheVerifierAccepts()
        {
            string json = Manifest();
            AcqoSignedManifest signed = AcqoLocalSigning.Sign(json);
            AcqoTrustedKey key = AcqoLocalSigning.PublicKey();
            StringAssert.StartsWith("local-", key.keyId);
            Assert.AreEqual(key.keyId, signed.keyId);
            Assert.AreEqual("decor", AcqoContentVerifier.VerifyManifest(signed, new[] { key }).kind);
        }

        [Test]
        public void BundleHash_AndSize_MustMatch()
        {
            byte[] data = Encoding.UTF8.GetBytes("bundle");
            var entry = new AcqoBundleEntry { platform = "windows", file = "windows.acqobundle", sha256 = AcqoContentVerifier.Sha256Hex(data), bytes = data.Length };
            Assert.DoesNotThrow(() => AcqoContentVerifier.VerifyBundle(data, entry));
            data[0] ^= 1;
            Assert.Throws<AcqoVerificationException>(() => AcqoContentVerifier.VerifyBundle(data, entry));
            Assert.Throws<AcqoVerificationException>(() => AcqoContentVerifier.VerifyBundle(new byte[] { 1, 2 }, entry));
        }

        [Test]
        public void AllowList_KeepsScriptsAndLightsOutOfWearables()
        {
            Assert.IsTrue(AcqoAllowList.IsAllowed(typeof(MeshRenderer), AcqoContentKind.RigidWearable));
            Assert.IsFalse(AcqoAllowList.IsAllowed(typeof(Light), AcqoContentKind.RigidWearable));
            Assert.IsFalse(AcqoAllowList.IsAllowed(typeof(Camera), AcqoContentKind.World));
            Assert.IsFalse(AcqoAllowList.IsAllowed(typeof(AcqoCreatorTests), AcqoContentKind.Decor));
            Assert.IsTrue(AcqoAllowList.IsAllowed(typeof(Light), AcqoContentKind.World));
        }

        [Test]
        public void ContentKindKeys_RoundTrip()
        {
            foreach (AcqoContentKind kind in Enum.GetValues(typeof(AcqoContentKind)))
            {
                Assert.IsTrue(AcqoAllowList.TryParseKey(AcqoAllowList.Key(kind), out AcqoContentKind parsed));
                Assert.AreEqual(kind, parsed);
            }
            Assert.IsFalse(AcqoAllowList.TryParseKey("script", out _));
        }

        [Test]
        public void Lua_IsOffUntilAGameCanRunIt() => Assert.IsFalse(AcqoLuaPolicy.RuntimeAvailable);

        [TestCase("os.execute('x')")]
        [TestCase("local f = load('x')")]
        [TestCase("setmetatable({}, {})")]
        public void Lua_StaticCheckFlagsSandboxEscapes(string source) =>
            CollectionAssert.IsNotEmpty(AcqoLuaPolicy.Check(source));
    }
}
