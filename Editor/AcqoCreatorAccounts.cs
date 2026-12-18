using System;
using System.Threading;
using System.Threading.Tasks;

namespace Acqo.Creator.Editor
{
    public sealed class AcqoUploadRequest
    {
        public AcqoContentManifest Manifest;
        public string BuildDirectory;
        public string Description;
        public string Category;
        public string[] Tags;
        public byte[] ThumbnailPng;
    }

    public sealed class AcqoUploadReceipt
    {
        public string ContentId;
        public string Status;
        public string Message;
    }

    // The SDK package does not know how ACQO accounts or storage work. The
    // game project registers an implementation (Supabase sign-in, quotas,
    // upload) so the package stays free of game code and server secrets.
    public interface IAcqoCreatorAccount
    {
        bool IsSignedIn { get; }
        string AccountLabel { get; }
        void OpenSignIn();
        Task<AcqoUploadReceipt> UploadAsync(AcqoUploadRequest request, IProgress<float> progress, CancellationToken token);
    }

    public static class AcqoCreatorAccounts
    {
        public static IAcqoCreatorAccount Current { get; private set; }

        public static void Register(IAcqoCreatorAccount account) => Current = account;
    }
}
