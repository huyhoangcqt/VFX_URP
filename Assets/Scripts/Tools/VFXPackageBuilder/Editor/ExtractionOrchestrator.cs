using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System.IO;

namespace VFXPackageBuilder.Editor
{
    /// <summary>
    /// Orchestrates the entire extraction workflow, coordinating all stages.
    /// Manages manifest, calls appropriate processors, and ensures data consistency.
    /// </summary>
    public class ExtractionOrchestrator
    {
        private VFXManifest manifest;
        private string outputRoot;
        private List<VFXMetadata> vfxMetadataList;
        private DependencyScanner dependencyScanner;
        private SharedResourceResolver sharedResolver;
        private PrefabExtractor prefabExtractor;

        public ExtractionOrchestrator(string outputRoot)
        {
            this.outputRoot = outputRoot;
            this.vfxMetadataList = new List<VFXMetadata>();
            this.dependencyScanner = new DependencyScanner();
            this.prefabExtractor = new PrefabExtractor();
        }

        /// <summary>
        /// Executes the full extraction workflow for selected prefabs.
        /// </summary>
        public bool ExecuteExtraction(List<GameObject> selectedPrefabs, out ExtractionReport report)
        {
            report = new ExtractionReport();

            if (selectedPrefabs == null || selectedPrefabs.Count == 0)
            {
                report.AddError("No prefabs selected for extraction");
                return false;
            }

            // Step 1: Load or create manifest
            if (!LoadOrCreateManifest())
            {
                report.AddError("Failed to load/create manifest");
                return false;
            }

            // Step 2: Scan dependencies
            var scanResults = dependencyScanner.ScanPrefabs(selectedPrefabs, outputRoot);
            if (scanResults.HasErrors)
            {
                report.AddError("Dependency scan failed");
                report.Messages.AddRange(scanResults.Messages);
                return false;
            }

            // Step 3: Initialize shared resolver
            sharedResolver = new SharedResourceResolver(manifest, outputRoot);

            // Step 4: Extract each VFX
            bool allExtractionsSucceeded = true;
            foreach (var prefab in selectedPrefabs)
            {
                if (!ExtractVFX(prefab, report))
                {
                    allExtractionsSucceeded = false;
                    report.AddError(prefab == null
                        ? "Failed to extract a null VFX prefab"
                        : $"Failed to extract VFX: {prefab.name}");
                }
            }

            // Step 5: Save updated manifest
            try
            {
                manifest.Save(outputRoot);
                report.AddInfo("Manifest saved successfully");
            }
            catch (System.Exception ex)
            {
                report.AddError($"Failed to save manifest: {ex.Message}");
                return false;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Step 6: Validate results
            var validator = new VFXLibraryValidator(manifest, outputRoot);
            var validationReport = validator.ValidateLibrary();
            
            report.ValidationErrors = validationReport.Errors;
            report.ValidationWarnings = validationReport.Warnings;

            if (!validationReport.IsValid)
            {
                report.AddWarning("Validation found issues - review validation report");
            }

            report.Success = allExtractionsSucceeded && validationReport.IsValid;
            if (report.Success)
                report.AddInfo("Extraction completed successfully");
            else
                report.AddError("Extraction completed with errors. Review the report before using the output.");
            return report.Success;
        }

        /// <summary>
        /// Loads or creates the manifest file.
        /// </summary>
        private bool LoadOrCreateManifest()
        {
            try
            {
                if (!Directory.Exists(outputRoot))
                    Directory.CreateDirectory(outputRoot);

                manifest = VFXManifest.LoadOrCreate(outputRoot);
                Debug.Log($"Manifest loaded/created: {manifest.vfxEntries.Count} existing entries");
                return true;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"Failed to load/create manifest: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Extracts a single VFX prefab and all its dependencies.
        /// </summary>
        private bool ExtractVFX(GameObject sourcePrefab, ExtractionReport report)
        {
            if (sourcePrefab == null)
                return false;

            string prefabPath = AssetDatabase.GetAssetPath(sourcePrefab);
            if (string.IsNullOrEmpty(prefabPath))
            {
                report.AddError($"{sourcePrefab.name}: Not a project asset");
                return false;
            }

            string prefabGuid = AssetDatabase.AssetPathToGUID(prefabPath);
            report.AddInfo($"Extracting VFX: {sourcePrefab.name}");

            // Check if already extracted
            var existingEntry = manifest.FindEntry(prefabGuid);
            if (existingEntry != null)
            {
                report.AddWarning($"{sourcePrefab.name}: Already extracted. Skipping (re-extraction not yet implemented)");
                return true;
            }

            // Create manifest entry
            var vfxEntry = manifest.GetOrCreateEntry(sourcePrefab.name, prefabGuid, prefabPath);
            string vfxOutputFolder = Path.Combine(outputRoot, sourcePrefab.name).Replace("\\", "/");

            // Scan dependencies
            var scanResults = dependencyScanner.ScanPrefabs(
                new List<GameObject> { sourcePrefab }, 
                outputRoot
            );

            if (scanResults.HasErrors || scanResults.VFXMetadataList.Count != 1)
            {
                report.AddError($"{sourcePrefab.name}: Dependency scan failed");
                return false;
            }
            var vfxMetadata = scanResults.VFXMetadataList[0];

            // Create folder structure
            if (!CreateFolderStructure(vfxOutputFolder))
            {
                report.AddError($"{sourcePrefab.name}: Failed to create output folder");
                return false;
            }

            // Clone materials
            var materialCloner = new MaterialCloner(vfxOutputFolder);
            var clonedMaterials = new Dictionary<Material, Material>();

            if (vfxMetadata.MaterialsToCopyAndClone.Count > 0)
            {
                clonedMaterials = materialCloner.CloneMaterials(
                    vfxMetadata.MaterialsToCopyAndClone,
                    sharedResolver,
                    outputRoot
                );
                if (clonedMaterials.Count != vfxMetadata.MaterialsToCopyAndClone.Count)
                {
                    report.AddError($"{sourcePrefab.name}: Failed to clone all source materials.");
                    return false;
                }

                materialCloner.RegisterClonedMaterials(vfxEntry, clonedMaterials);
                report.AddInfo($"{sourcePrefab.name}: Cloned {clonedMaterials.Count} materials");
            }

            // Copy shared textures and shaders once per source GUID, reusing valid manifest mappings.
            foreach (var sharedAsset in vfxMetadata.SharedTextures)
            {
                string outputPath = sharedResolver.ResolveSharedResource(sharedAsset, outputRoot);
                if (string.IsNullOrEmpty(outputPath))
                {
                    report.AddError($"{sourcePrefab.name}: Failed to resolve shared texture {sharedAsset.AssetPath}");
                    return false;
                }

                sharedResolver.RegisterSharedResource(vfxEntry, sharedAsset, outputPath, "Texture");
            }

            foreach (var shader in vfxMetadata.SharedShaders)
            {
                string outputPath = sharedResolver.ResolveSharedResource(shader, outputRoot);
                if (string.IsNullOrEmpty(outputPath))
                {
                    report.AddError($"{sourcePrefab.name}: Failed to resolve shared shader {shader.AssetPath}");
                    return false;
                }

                sharedResolver.RegisterSharedResource(vfxEntry, shader, outputPath, shader.AssetType.ToString());
            }

            foreach (var mesh in vfxMetadata.SharedMeshes)
            {
                string outputPath = sharedResolver.ResolveSharedResource(mesh, outputRoot);
                if (string.IsNullOrEmpty(outputPath))
                {
                    report.AddError($"{sourcePrefab.name}: Failed to resolve shared mesh {mesh.AssetPath}");
                    return false;
                }

                sharedResolver.RegisterSharedResource(vfxEntry, mesh, outputPath, "Mesh");
            }

            report.AddInfo($"{sourcePrefab.name}: Copied shared resources ({vfxMetadata.SharedTextures.Count + vfxMetadata.SharedShaders.Count + vfxMetadata.SharedMeshes.Count})");

            if (!materialCloner.RemapSharedResources(clonedMaterials, vfxMetadata, sharedResolver, out List<string> remapErrors))
            {
                foreach (string error in remapErrors)
                    report.AddError($"{sourcePrefab.name}: {error}");
                return false;
            }

            // Copy nested prefabs
            if (vfxMetadata.NestedPrefabs.Count > 0)
            {
                prefabExtractor.CopyNestedPrefabs(vfxMetadata.NestedPrefabs, vfxOutputFolder);
                report.AddInfo($"{sourcePrefab.name}: Copied {vfxMetadata.NestedPrefabs.Count} nested prefab(s)");
            }

            // Copy animation assets
            if (vfxMetadata.AnimationAssets.Count > 0)
            {
                prefabExtractor.CopyAnimationAssets(vfxMetadata.AnimationAssets, vfxOutputFolder);
            }

            // Extract and remap main prefab
            GameObject outputPrefab = prefabExtractor.ExtractAndRemapPrefab(
                sourcePrefab,
                vfxOutputFolder,
                vfxMetadata,
                materialCloner,
                sharedResolver,
                clonedMaterials,
                outputRoot
            );

            if (outputPrefab == null)
            {
                report.AddError($"{sourcePrefab.name}: Failed to extract prefab");
                return false;
            }

            // Update manifest with output prefab info
            vfxEntry.outputPrefabGuid = AssetDatabase.AssetPathToGUID(
                AssetDatabase.GetAssetPath(outputPrefab)
            );
            vfxEntry.outputPrefabPath = AssetDatabase.GetAssetPath(outputPrefab);
            vfxEntry.extractionTime = System.DateTime.UtcNow.ToString("O");

            report.AddInfo($"{sourcePrefab.name}: Extraction complete");
            return true;
        }

        /// <summary>
        /// Creates the folder structure for a VFX output.
        /// </summary>
        private bool CreateFolderStructure(string vfxFolder)
        {
            try
            {
                Directory.CreateDirectory(vfxFolder);
                Directory.CreateDirectory(Path.Combine(outputRoot, "Shared", "Textures"));
                Directory.CreateDirectory(Path.Combine(outputRoot, "Shared", "Shaders"));
                return true;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"Failed to create folder structure: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Gets the manifest after extraction (for validation/export).
        /// </summary>
        public VFXManifest GetManifest() => manifest;
    }

    /// <summary>
    /// Report of extraction results.
    /// </summary>
    public class ExtractionReport
    {
        public bool Success { get; set; }
        public List<string> Messages { get; set; } = new List<string>();
        public List<string> ValidationErrors { get; set; } = new List<string>();
        public List<string> ValidationWarnings { get; set; } = new List<string>();

        public void AddInfo(string message)
        {
            Messages.Add($"[INFO] {message}");
            Debug.Log($"[VFX Package Builder] {message}");
        }

        public void AddWarning(string message)
        {
            Messages.Add($"[WARNING] {message}");
            Debug.LogWarning($"[VFX Package Builder] {message}");
        }

        public void AddError(string message)
        {
            Messages.Add($"[ERROR] {message}");
            Debug.LogError($"[VFX Package Builder] {message}");
        }

        public string GetSummary()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("\n=== Extraction Report ===");
            sb.AppendLine($"Status: {(Success ? "SUCCESS ✓" : "FAILED ✗")}");
            sb.AppendLine($"Total Messages: {Messages.Count}");
            sb.AppendLine($"Validation Errors: {ValidationErrors.Count}");
            sb.AppendLine($"Validation Warnings: {ValidationWarnings.Count}");

            if (Messages.Count > 0)
            {
                sb.AppendLine("\nMessages:");
                foreach (var msg in Messages)
                    sb.AppendLine($"  {msg}");
            }

            return sb.ToString();
        }
    }
}
