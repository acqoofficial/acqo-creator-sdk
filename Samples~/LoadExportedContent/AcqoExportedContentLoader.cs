using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Acqo.Creator;
using UnityEngine;

namespace Acqo.Creator.Samples
{
    /// <summary>
    /// Loads a folder made by the SDK's Export step: checks the signature and hashes, opens the bundle for this
    /// platform and removes anything outside the allow-list before the object is switched on.
    ///
    /// For testing only, this sample trusts the public key found next to the content. A real game ships its
    /// own list of trusted keys and never takes a key from the same place as the content.
    /// </summary>
    public sealed class AcqoExportedContentLoader : MonoBehaviour
    {
        [Tooltip("Folder that holds acqo-signed-manifest.json, acqo-public-key.json and the .acqobundle files.")]
        public string folder = "";
        [Tooltip("Shader names content may use. Anything else is replaced by the fallback shader.")]
        public string[] allowedShaders = { "Universal Render Pipeline/Lit", "Standard" };
        public bool loadOnStart = true;

        private AcqoLoadedContent loaded;
        private CancellationTokenSource cancel;

        private async void Start()
        {
            if (loadOnStart)
                await LoadAsync();
        }

        public async Task LoadAsync()
        {
            Unload();
            cancel = new CancellationTokenSource();
            try
            {
                var signed = JsonUtility.FromJson<AcqoSignedManifest>(File.ReadAllText(Path.Combine(folder, "acqo-signed-manifest.json")));
                var key = JsonUtility.FromJson<AcqoTrustedKey>(File.ReadAllText(Path.Combine(folder, "acqo-public-key.json")));
                Shader fallback = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                var loader = new AcqoBundleLoader(new[] { key }, allowedShaders, fallback);

                loaded = await loader.LoadAsync(signed,
                    (entry, token) => Task.FromResult(File.ReadAllBytes(Path.Combine(folder, Path.GetFileName(entry.file)))),
                    transform, cancel.Token);

                Debug.Log($"[ACQO] Loaded \"{loaded.Manifest.displayName}\" ({loaded.Kind})" +
                          (loaded.Sanitize != null && loaded.Sanitize.Changed
                              ? $" · removed {loaded.Sanitize.RemovedComponents.Count} component(s), replaced {loaded.Sanitize.ReplacedShaders.Count} shader(s)"
                              : ""));
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                Debug.LogError("[ACQO] Could not load content: " + exception.Message);
            }
        }

        public void Unload()
        {
            cancel?.Cancel();
            cancel?.Dispose();
            cancel = null;
            loaded?.Dispose();
            loaded = null;
        }

        private void OnDestroy() => Unload();
    }
}
