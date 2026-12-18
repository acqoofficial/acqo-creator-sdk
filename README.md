# ACQO Creator SDK

A Unity package for user-generated content (UGC) in **any** Unity game. Players or artists build items and
worlds in the Unity Editor without writing code; the SDK checks them, builds an AssetBundle per platform and
signs a manifest. Your game loads that content with a signature and hash check, and removes anything outside an
allow-list before the object is switched on.

**You do not need the ACQO game, its servers or an account.** The SDK was first built for
[ACQO](https://github.com/acqoofficial), a virtual community for artists, which is why the types are named
`Acqo*` and the menu says "ACQO Creator". Treat that as a name, like a prefix: the pipeline (validate, build, sign,
verify, load) is generic. ACQO is one game that uses it; yours can be another.

> Status: preview (0.2.0-preview.1). The API can still change between previews.

## Is it for your game?

| You want to | Works without ACQO |
|---|---|
| Let players make decor, held items, emotes, worlds or rigid wearables (hats, belts) | Yes |
| Check content against a component allow-list, shader rules and a performance budget | Yes |
| Build per-platform AssetBundles and sign them | Yes (your own key, kept on your computer) |
| Load and sanitize user content safely at runtime | Yes |
| Upload to your own backend, try items on your own avatar | Yes, through two small interfaces (below) |
| Skinned clothing for your own character | Not yet: the bone check expects the ACQO avatar skeleton (`AcqoAvatarRig`) |

The ACQO-specific parts are small and listed under [Connect your own backend](#connect-your-own-backend).

## What it does

| Stage | What happens | Code |
|---|---|---|
| Author | Components for items and worlds: `AcqoItem` (wearable, clothing, decor, held item, emote), `AcqoWorld`, `AcqoSpawnPoint`, seats, teleports, interactables, audio zones | `Runtime/` |
| Check | Component allow-list per content kind, shader rules, triangle/texture/bone limits, missing or outside dependencies, a performance rank from Excellent to Very Poor | `AcqoValidator`, `AcqoPerformance`, `AcqoDependencyScanner` |
| Build | One AssetBundle per installed platform (Windows, Android, iOS, WebGL) and `acqo-manifest.json` with each bundle's SHA-256 and size | `AcqoBundleBuilder` |
| Sign | RSA-2048, PKCS#1 v1.5 over SHA-256 of the manifest JSON. Export signs with a key that stays on your computer | `AcqoLocalSigning`, `AcqoContentExport` |
| Load | Verify the signature against trusted keys, check the bundle hash and size, open it, instantiate under an inactive parent, remove disallowed components, replace disallowed shaders, clamp lights, then activate | `AcqoContentVerifier`, `AcqoContentSanitizer`, `AcqoBundleLoader` |

### Default limits

| | Items | Worlds |
|---|---|---|
| Triangles | 20,000 | 1,000,000 |
| Texture source size | 100 MB | 200 MB |
| Rig bones | 1,000 | |
| Lights after sanitizing | | 8, intensity ≤ 8, range ≤ 60 m |
| Bundle size | 256 MB | 256 MB |

Scripts and DLLs are never allowed in content. Lua is checked statically but stays off
(`AcqoLuaPolicy.RuntimeAvailable = false`) until a game ships a sandboxed runtime.

## Install

Requires Unity 6000.6 or newer.

**Package Manager → + → Add package from git URL…**

```
https://github.com/acqoofficial/acqo-creator-sdk.git
```

Or add it to `Packages/manifest.json`:

```json
"com.acqo.creator": "https://github.com/acqoofficial/acqo-creator-sdk.git"
```

## Make content

1. Open the window from the Unity menu bar: **ACQO Creator → Creator SDK** (the menu name is just the SDK's name).
2. Pick a type (wearable, clothing, decor, held item, emote or world) and choose the prefab or scene.
3. Fill in the details, then **Check**. The first time, the SDK offers to create a validation policy
   (`Assets/AcqoValidationPolicy.asset`) that allows your render pipeline's lit shader; add more shaders there.
   Each problem has a code, a plain explanation and, where possible, Auto-fix.
4. Wearables: place the item. With a game that provides an avatar, the SDK opens a fitting room. Without one,
   model the item where it sits on a 1.2 m avatar standing at the origin (feet at 0, facing +Z) and press
   **Use the prefab's placement**.
5. **Build**.
6. **Export to folder…** writes the bundles, `acqo-signed-manifest.json` and `acqo-public-key.json`.

The window walks through seven steps. These are the last ones, for a decor item in a project with no game connected:

| Check | Build | Export |
|---|---|---|
| ![Check](Documentation~/images/sdk-check.png) | ![Build](Documentation~/images/sdk-build.png) | ![Export](Documentation~/images/sdk-export.png) |

## Load content in your game

Import the sample **Load Exported Content** from the Package Manager, or:

```csharp
using Acqo.Creator;

var loader = new AcqoBundleLoader(trustedKeys, allowedShaders: new[] { "Universal Render Pipeline/Lit" },
    fallbackShader: Shader.Find("Universal Render Pipeline/Lit"));

AcqoLoadedContent content = await loader.LoadAsync(signedManifest,
    (entry, token) => DownloadBytesAsync(entry.file, token), parent: transform, token);

// content.Root (items) or content.Scene (worlds); content.Sanitize lists what was removed.
content.Dispose(); // unloads the bundle
```

Ship your own `AcqoTrustedKey[]`. Never take the key from the same place as the content: the sample does that
only to make local testing easy.

## Connect your own backend

The SDK does not know how accounts, storage or avatars work. A game registers them from an Editor script:

| Hook | Interface | Used by |
|---|---|---|
| Sign-in and upload | `IAcqoCreatorAccount` → `AcqoCreatorAccounts.Register(...)` | Step 7 shows **Upload** instead of **Export** |
| Try on an avatar | `IAcqoFittingRoom` → `AcqoFittingRooms.Register(...)` | Step 5 opens your fitting room in Play Mode |
| Reference avatar | `AcqoBaseAvatar.Register(modelPath, heightMetres)` | Optional **ACQO Creator → Base Avatar** menu: a model creators can build clothing on. Skip it if you have none |

Re-check everything on the server. The manifest a creator uploads is only a claim: in ACQO, a scanner reopens each
bundle, recomputes the manifest and signs it only after a person reviews the item. Do the same in your game.

## Tests

Add the package to `testables` in your project's `Packages/manifest.json`, then run
**Window → General → Test Runner → EditMode**:

```json
"testables": ["com.acqo.creator"]
```

## Limits of this preview

- Skinned clothing is checked against the ACQO avatar's bone names. A different character needs a different bone
  list; making it a setting is planned.
- The allow-list, size limits and shader rules are constants in this version. Making them settings per project is planned.
- The ACQO avatar model, its fitting room and the ACQO server stay in the ACQO game, not in this package.
- Cloth physics: the allow-list accepts Magica Cloth 2 components on skinned clothing when that Asset Store package
  is in your project. It is not part of this SDK.

## License

[MIT](LICENSE)
