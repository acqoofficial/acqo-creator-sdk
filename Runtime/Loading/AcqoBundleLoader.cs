using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Acqo.Creator
{
    public sealed class AcqoLoadedContent : IDisposable
    {
        public AcqoContentManifest Manifest { get; internal set; }
        public AcqoContentKind Kind { get; internal set; }
        public GameObject Root { get; internal set; }
        public Scene Scene { get; internal set; }
        public AcqoSanitizeReport Sanitize { get; internal set; }
        internal AssetBundle Bundle;

        public void Dispose()
        {
            if (Root)
                AcqoBundleLoader.Release(Root);
            if (Scene.IsValid() && Scene.isLoaded)
                SceneManager.UnloadSceneAsync(Scene);
            if (Bundle)
                Bundle.Unload(true);
            Bundle = null;
        }
    }

    // Loads creator content only after the signature, size and hash checks
    // pass, then sanitizes it before any of it becomes active.
    public sealed class AcqoBundleLoader
    {
        private readonly AcqoTrustedKey[] trustedKeys;
        private readonly IReadOnlyCollection<string> allowedShaders;
        private readonly Shader fallbackShader;

        // Destroy is not allowed outside Play Mode (editor tools and tests load content too).
        internal static void Release(Object target)
        {
            if (!target)
                return;
            if (Application.isPlaying)
                Object.Destroy(target);
            else
                Object.DestroyImmediate(target);
        }

        public AcqoBundleLoader(AcqoTrustedKey[] trustedKeys, IReadOnlyCollection<string> allowedShaders,
            Shader fallbackShader)
        {
            this.trustedKeys = trustedKeys ?? throw new ArgumentNullException(nameof(trustedKeys));
            this.allowedShaders = allowedShaders ?? Array.Empty<string>();
            this.fallbackShader = fallbackShader;
        }

        // fetchBundle receives the manifest entry for this platform and returns its bytes.
        public async Task<AcqoLoadedContent> LoadAsync(AcqoSignedManifest signed,
            Func<AcqoBundleEntry, CancellationToken, Task<byte[]>> fetchBundle, Transform parent,
            CancellationToken token)
        {
            AcqoContentManifest manifest = AcqoContentVerifier.VerifyManifest(signed, trustedKeys);
            AcqoAllowList.TryParseKey(manifest.kind, out AcqoContentKind kind);
            string platform = AcqoContentVerifier.PlatformKey(Application.platform);
            AcqoBundleEntry entry = Array.Find(manifest.bundles, b => b != null && b.platform == platform)
                ?? throw new AcqoVerificationException($"This content has no {platform} build.");

            byte[] bytes = await fetchBundle(entry, token);
            token.ThrowIfCancellationRequested();
            AcqoContentVerifier.VerifyBundle(bytes, entry);

            AssetBundle bundle = await Await(AssetBundle.LoadFromMemoryAsync(bytes), token);
            if (!bundle)
                throw new AcqoVerificationException("The bundle could not be opened.");

            var loaded = new AcqoLoadedContent { Manifest = manifest, Kind = kind, Bundle = bundle };
            try
            {
                if (kind == AcqoContentKind.World)
                    await LoadWorld(loaded, token);
                else
                    await LoadItem(loaded, parent, token);
                return loaded;
            }
            catch
            {
                loaded.Dispose();
                throw;
            }
        }

        private async Task LoadItem(AcqoLoadedContent loaded, Transform parent, CancellationToken token)
        {
            AssetBundleRequest request = loaded.Bundle.LoadAllAssetsAsync<GameObject>();
            await Await(request, token);
            GameObject prefab = null;
            foreach (Object asset in request.allAssets)
            {
                if (asset is GameObject go && go.GetComponent<AcqoItem>())
                {
                    prefab = go;
                    break;
                }
            }

            if (!prefab)
                throw new AcqoVerificationException("The bundle has no ACQO Item.");

            // Instantiate under an inactive holder: nothing activates before sanitizing.
            var holder = new GameObject("ACQO Content (loading)");
            holder.SetActive(false);
            GameObject instance = Object.Instantiate(prefab, holder.transform);
            loaded.Sanitize = AcqoContentSanitizer.Sanitize(instance, loaded.Kind, allowedShaders, fallbackShader);
            instance.transform.SetParent(parent, false);
            Release(holder);
            loaded.Root = instance;
        }

        private async Task LoadWorld(AcqoLoadedContent loaded, CancellationToken token)
        {
            string[] scenes = loaded.Bundle.GetAllScenePaths();
            if (scenes.Length != 1)
                throw new AcqoVerificationException("A world bundle must contain exactly one scene.");

            // Scene objects activate as the scene integrates, so a world is
            // sanitized in sceneLoaded (before any Start or Update runs). The
            // server scanner rejects disallowed built-in components beforehand.
            Exception failure = null;
            void OnLoaded(Scene scene, LoadSceneMode mode)
            {
                if (scene.path != scenes[0])
                    return;
                SceneManager.sceneLoaded -= OnLoaded;
                loaded.Scene = scene;
                GameObject[] roots = scene.GetRootGameObjects();
                if (roots.Length != 1 || !roots[0].GetComponent<AcqoWorld>())
                {
                    foreach (GameObject root in roots)
                        root.SetActive(false);
                    failure = new AcqoVerificationException("A world must have a single ACQO World root.");
                    return;
                }

                roots[0].SetActive(false);
                loaded.Sanitize = AcqoContentSanitizer.Sanitize(roots[0], AcqoContentKind.World, allowedShaders, fallbackShader);
                roots[0].SetActive(true);
                loaded.Root = roots[0];
            }

            SceneManager.sceneLoaded += OnLoaded;
            try
            {
                await Await(SceneManager.LoadSceneAsync(scenes[0], new LoadSceneParameters(LoadSceneMode.Additive)), token);
            }
            finally
            {
                SceneManager.sceneLoaded -= OnLoaded;
            }

            if (failure != null)
                throw failure;
            if (!loaded.Root)
                throw new AcqoVerificationException("The world scene did not load.");
        }

        private static Task<AsyncOperation> Await(AsyncOperation op, CancellationToken token)
        {
            var tcs = new TaskCompletionSource<AsyncOperation>();
            if (op.isDone)
                tcs.TrySetResult(op);
            else
                op.completed += o => tcs.TrySetResult(o);
            token.Register(() => tcs.TrySetCanceled());
            return tcs.Task;
        }

        private static async Task<AssetBundle> Await(AssetBundleCreateRequest op, CancellationToken token)
        {
            await Await((AsyncOperation)op, token);
            return op.assetBundle;
        }
    }
}
