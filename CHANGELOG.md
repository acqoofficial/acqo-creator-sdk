# Changelog

## [0.2.0-preview.1] - 2026-12-18

### Added
- Export step: when no account is connected, the SDK signs the build with a key kept on this computer
  (`UserSettings/AcqoCreator/`) and writes the bundles, `acqo-signed-manifest.json` and `acqo-public-key.json` to a folder.
- `AcqoLocalSigning` and `AcqoContentExport` for scripted exports.
- Rigid wearables can be placed without a game avatar: "Use the prefab's placement" takes the pose from the prefab.
- Sample "Load Exported Content": verify and load an exported folder at runtime.
- EditMode tests for manifest signatures, bundle hashes, local signing, the allow-list and the Lua check.
- A project without a validation policy gets a button to create one that allows its lit shader
  (`AcqoValidationPolicy.CreateDefaultAsset`).

### Fixed
- `AcqoBundleLoader` no longer calls `Destroy` outside Play Mode, so editor tools and tests can load content.

## [0.1.0-preview.1] - 2026-12-08

### Added
- First preview: item and world components, validator, performance rank, dependency scanner,
  AssetBundle builder per platform, signed-manifest verifier, sanitizer and bundle loader.
