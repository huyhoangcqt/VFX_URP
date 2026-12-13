# VFX Package Builder

> Unity Editor Tool for extracting selected VFX prefabs from an existing Asset Store library into a clean, normalized, reusable VFX library.

## 1. Project Goal

Build a Unity Editor tool that lets artists and developers freely use installed Asset Store packages as a **source library**, then extract selected VFX prefabs into a separate **managed output library**.

The tool must:
- Never move, rename, delete, or modify source Asset Store assets.
- Scan all dependencies of selected VFX prefabs.
- Copy required assets into a dedicated output folder.
- Clone Materials per VFX so each effect can be edited independently.
- Reuse shared resources such as Textures and Shaders across VFX.
- Track source-to-output relationships in a manifest.
- Support repeated extraction without creating unnecessary duplicates.
- Validate the result and export it as a `.unitypackage`.

## 2. Core Architecture

There are two distinct asset areas:

### 2.1 Source Library (read-only)

This is the existing Unity project content, including installed Asset Store packages.

Example:
```text
Assets/
├── AssetStorePackage_A/
├── AssetStorePackage_B/
├── AssetStorePackage_C/
└── ...
```

Rules:
- Treat all source assets as read-only.
- Do not reorganize or normalize source folders.
- Do not modify source Prefabs, Materials, Textures, Shaders, or `.meta` files.
- Read source dependencies and copy assets into Output.
- Never use source assets as the destination for generated or cloned assets.

### 2.2 Managed Output Library

The user chooses one common output root, for example:

```text
Assets/VFX_Library/
├── Shared/
│   ├── Textures/
│   ├── Shaders/
│   ├── Meshes/
│   └── Other/
├── Fire_Explosion/
│   ├── Prefabs/
│   └── Materials/
├── Ice_Explosion/
│   ├── Prefabs/
│   └── Materials/
├── Fire_Aura/
│   ├── Prefabs/
│   └── Materials/
└── VFXManifest.json
```

The output root is managed by this tool. Do not write outside it during extraction.

## 3. User Workflow

1. In the Project window, select one or more VFX Prefab assets.
2. Open the VFX Package Builder Editor Window.
3. Choose or confirm the common Output Folder.
4. Click **Scan Dependencies**.
5. Review selected Prefabs, dependency categories, shared-resource matches, and conflicts.
6. Click **Extract**.
7. The tool copies Prefabs and required dependencies, clones Materials per VFX, reassigns references in output Prefabs, and updates the manifest.
8. Run validation.
9. Export the managed output library as a Unity package.

The tool should support selecting multiple Prefabs in one operation.

## 4. Dependency Discovery and Classification

Use Unity's AssetDatabase APIs, especially:

```csharp
AssetDatabase.GetDependencies(prefabPath, recursive: true);
AssetDatabase.GetAssetPath(asset);
AssetDatabase.AssetPathToGUID(path);
AssetDatabase.GUIDToAssetPath(guid);
AssetDatabase.CopyAsset(sourcePath, destinationPath);
AssetDatabase.CreateAsset(asset, destinationPath);
AssetDatabase.MoveAsset(sourcePath, destinationPath);
AssetDatabase.SaveAssets();
AssetDatabase.Refresh();
```

Prefer **copying** from Source to Output. Do not move source assets.

Classify dependencies using actual asset types and references, not filename extensions alone.

Default policy:

| Asset type | Default action |
|---|---|
| Selected VFX Prefab | Copy into that VFX's `Prefabs/` folder |
| Material | Clone into that VFX's `Materials/` folder |
| Texture | Copy/reuse in `Shared/Textures/` |
| Shader / Shader Graph | Copy/reuse in `Shared/Shaders/` where valid |
| Mesh | Reuse in Shared by default; allow policy override |
| AudioClip | Shared by default; allow policy override |
| Animation assets | Copy into VFX-specific folder by default |
| Nested Prefabs | Preserve dependencies; copy into output and remap references |
| Scripts | Do not blindly copy. Report as external/project dependency and validate availability |
| Unity built-in resources / package resources | Preserve or report external dependency; do not duplicate blindly |
| Unknown asset types | Report for review; do not silently discard |

Important:
- `AssetDatabase.GetDependencies()` provides referenced dependencies, but it does not determine which dependencies are truly required at runtime.
- Include indirect dependencies.
- Do not assume every dependency should be copied.
- Detect dependencies outside the selected source folder.
- Do not copy unrelated assets merely because they share a source directory.

## 5. Material Cloning and Reference Remapping

**Default rule: each VFX owns its own cloned Materials.**

Example source:
```text
Fire.prefab
 ├── Particle A -> Source/Fire.mat
 └── Particle B -> Source/Fire.mat
```

Expected output:
```text
Fire/
├── Prefabs/Fire.prefab
└── Materials/Fire.mat
```

Both Particle Systems in the output Prefab should reference the same cloned `Fire.mat` for that VFX.

If another VFX also uses the same source Material, clone another Material for that other VFX:

```text
Fire/Materials/Fire.mat
Fire_Aura/Materials/Fire.mat
```

The cloned Materials may reference shared Textures and Shaders in `Shared/`.

Implementation requirements:
- Clone Material objects with `Object.Instantiate`.
- Save cloned Materials as `.mat` assets with `AssetDatabase.CreateAsset`.
- Build a source-material-to-output-material map **per VFX extraction**.
- Remap all relevant serialized references in the copied Prefab hierarchy to the cloned Material.
- Preserve multiple references to the same source Material within one VFX as references to one clone.
- Do not modify source Materials or source Prefabs.
- Preserve Material properties, shader assignment, keywords, render queue, and texture references.
- Validate that the output Prefab no longer references source Materials when those Materials are meant to be cloned.

Do not perform unsafe global string replacement in YAML files. Prefer Unity object/serialized-reference APIs and controlled Prefab editing. Save and reconnect Prefabs using supported Unity Editor APIs.

## 6. Shared Resource Resolution

Texture and Shader resources should be stored once in the output Shared folders when they are genuinely the same source asset.

Example:
- Fire uses `Noise.png` and `Particle.shader`.
- Ice uses the same `Noise.png` and `Particle.shader`.

Expected output:
```text
Shared/
├── Textures/Noise.png
└── Shaders/Particle.shader

Fire/
├── Prefabs/Fire.prefab
└── Materials/Fire.mat

Ice/
├── Prefabs/Ice.prefab
└── Materials/Ice.mat
```

Resolution rules:
1. Check the manifest for an existing mapping from source asset identity to output asset.
2. If a valid managed output asset exists and its source identity/content is still compatible, reuse it.
3. If it does not exist, copy it into the appropriate Shared folder and record the mapping.
4. If the source asset has changed, report an update/conflict; do not silently overwrite an output asset that may have been edited by a developer.
5. If two assets have the same name but different identities, do not merge them automatically. Report a conflict and use a collision-safe output name or request user review.

Do not use filename alone as identity.

## 7. Manifest / Registry

Store a manifest at the output root, e.g. `VFXManifest.json`.

The manifest must track:
- Manifest schema version.
- VFX logical name and output folder.
- Source Prefab GUID and source path.
- Output Prefab GUID and output path.
- Per-VFX source Material GUID -> cloned Material GUID/path mappings.
- Shared source asset identity -> output asset GUID/path mappings.
- Dependency type and ownership/action.
- Optional content hash and source package/path metadata.
- Extraction timestamp and tool version.

Illustrative structure:
```json
{
  "schemaVersion": 1,
  "vfxEntries": [
    {
      "name": "Fire",
      "sourcePrefabGuid": "SOURCE_PREFAB_GUID",
      "sourcePrefabPath": "Assets/SomePackage/Fire.prefab",
      "outputPrefabGuid": "OUTPUT_PREFAB_GUID",
      "outputPrefabPath": "Assets/VFX_Library/Fire/Prefabs/Fire.prefab",
      "materials": [
        {
          "sourceGuid": "SOURCE_MATERIAL_GUID",
          "outputGuid": "OUTPUT_MATERIAL_GUID",
          "outputPath": "Assets/VFX_Library/Fire/Materials/Fire.mat"
        }
      ],
      "sharedDependencies": [
        {
          "sourceGuid": "SOURCE_TEXTURE_GUID",
          "outputGuid": "OUTPUT_TEXTURE_GUID",
          "type": "Texture",
          "outputPath": "Assets/VFX_Library/Shared/Textures/Noise.png"
        }
      ]
    }
  ]
}
```

GUID caveat:
- Unity GUIDs are project-local identifiers, not globally unique identifiers.
- Use source GUID as the primary lookup key within the current source project, but also store source path, asset type, and preferably a content hash.
- Never assume a GUID alone proves two assets from different projects are identical.
- Destination GUIDs must be recorded separately because copied/cloned output assets have their own `.meta` files and GUIDs.

The manifest is the source of truth for assets managed by this tool. Do not infer ownership only from folder names.

## 8. Repeated Extraction Behavior

### First extraction
When extracting a VFX for the first time:
- Scan dependencies.
- Copy the Prefab and required nested Prefabs.
- Clone Materials for that VFX.
- Copy eligible shared dependencies into Shared.
- Remap output references.
- Validate.
- Write manifest mappings.

### Subsequent extraction of another VFX
- Scan the new VFX.
- Consult the manifest.
- Reuse compatible shared output assets already registered.
- Clone Materials for the new VFX, even if source Materials are also used by existing VFX.
- Create the new VFX output folder and Prefab.
- Update the manifest.
- Do not duplicate Shared resources unnecessarily.

### Re-extracting an existing VFX
Do not silently overwrite existing output assets.
Provide a preview/diff and explicit modes, such as:
- Skip existing VFX.
- Update selected VFX.
- Extract as a new variant.

If output assets have developer modifications, warn before replacement. Never delete unreferenced assets automatically in V1.

## 9. Editor UI Requirements

Create an EditorWindow, e.g. `VFXPackageBuilderWindow`.

Suggested sections:

### Source Selection
- Show selected Prefabs from the Project selection.
- Allow adding/removing Prefabs.
- Validate that selected objects are project assets and are Prefabs.

### Output Settings
- Output root folder.
- Naming/collision policy.
- Extraction policy options.

### Scan / Review
Show:
- Selected VFX list.
- Dependency totals by type.
- Per-VFX Material clone list.
- Shared resources that will be reused.
- New Shared resources to be copied.
- External dependencies.
- Name/GUID/content conflicts.
- Warnings and errors.

### Actions
- Scan Dependencies
- Extract
- Validate
- Export UnityPackage

Require a successful scan before Extract. Show a clear preview of changes before writing files.

## 10. Validation Requirements

At minimum validate:
- Output Prefabs exist and can be loaded.
- No missing scripts on output Prefabs.
- No missing object references.
- Renderer and ParticleSystemRenderer Material references resolve.
- Cloned Materials exist and reference valid Shaders.
- Texture references resolve.
- Nested Prefab references resolve.
- Output Prefabs do not unintentionally reference source Materials or source assets that should have been copied.
- Manifest paths and GUIDs resolve to existing output assets.
- No accidental duplicate Shared mapping is created.

Validation should produce a readable report with errors, warnings, and informational messages.

## 11. Export

Export the managed output library as a `.unitypackage`.

Use `AssetDatabase.ExportPackage` with:
- The managed output root as the export scope.
- `ExportPackageOptions.Recurse`.
- `ExportPackageOptions.IncludeDependencies` only if required by the chosen export strategy; avoid unintentionally exporting unrelated source assets.

The package must include required `.meta` information through Unity's package export mechanism.

Do not export the entire project or source Asset Store library.

## 12. Safety and Non-Goals

Must:
- Keep Source Library unchanged.
- Keep all generated files under the selected Output root.
- Use AssetDatabase APIs for asset operations.
- Preserve references through Unity APIs.
- Show conflicts before destructive actions.
- Keep a manifest.
- Make extraction repeatable and deterministic.

Not in V1:
- Automatically modifying or cleaning Asset Store packages.
- Automatically deleting unused Shared assets.
- Automatically merging assets based only on names.
- Blindly copying arbitrary scripts or third-party package contents.
- Automatically overwriting developer-edited output assets.
- Runtime Addressables integration (can be a later module).

## 13. Suggested Implementation Order

Implement in small, testable stages:

1. **EditorWindow skeleton** — selection, output folder, basic UI.
2. **Dependency scanner** — collect and classify recursive dependencies; display report only.
3. **Manifest model** — load, validate, save schema version 1.
4. **Shared resolver** — resolve/copy/reuse shared assets.
5. **Material cloner** — clone per VFX and create source-to-output mapping.
6. **Prefab extractor/remapper** — copy Prefabs and safely remap references.
7. **Validation** — detect missing references and source leakage.
8. **Export** — generate `.unitypackage`.
9. **Re-extraction handling** — diff and conflict UI.

Copilot should implement each stage incrementally, compile/test after each stage, and avoid generating one large monolithic class.

## 14. Acceptance Criteria

V1 is complete when:

1. Selecting a VFX Prefab and extracting it leaves all source assets unchanged.
2. The output contains the Prefab, its required dependencies, and a manifest.
3. Every selected VFX has its own cloned Material assets.
4. Multiple Particle Systems within the same VFX that used one source Material point to the same per-VFX clone.
5. Two different VFX using the same source Texture/Shader reuse one compatible Shared output asset.
6. A second extraction does not create duplicate Shared assets.
7. Output Prefabs reference output Materials and intended Shared resources correctly.
8. Validation reports missing or external dependencies.
9. Export creates a Unity package containing only the managed VFX output library and its required content.
10. No operation modifies, moves, renames, or deletes source Asset Store assets.

---

## Copilot Implementation Instruction

Read this README as the source of truth. First inspect the current Unity project structure and Unity version. Then propose a short implementation plan and identify any Unity-version-specific API concerns. Implement the tool incrementally in the order in Section 13.

Do not change the architecture or default policies without explaining the trade-off and asking for confirmation. Do not modify source Asset Store assets. Prioritize safe asset copying, correct GUID/reference handling, per-VFX Material cloning, Shared resource reuse, manifest integrity, and validation.
