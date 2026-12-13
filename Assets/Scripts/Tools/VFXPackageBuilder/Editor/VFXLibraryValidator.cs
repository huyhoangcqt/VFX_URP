using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System.IO;

namespace VFXPackageBuilder.Editor
{
    /// <summary>
    /// Validates the extracted VFX library to ensure all assets are correct and references are intact.
    /// </summary>
    public class VFXLibraryValidator
    {
        private VFXManifest manifest;
        private string outputRoot;

        public VFXLibraryValidator(VFXManifest manifest, string outputRoot)
        {
            this.manifest = manifest;
            this.outputRoot = outputRoot;
        }

        /// <summary>
        /// Performs comprehensive validation of the extracted library.
        /// </summary>
        public ValidationReport ValidateLibrary()
        {
            var report = new ValidationReport();

            // 1. Validate manifest integrity
            ValidateManifestIntegrity(report);

            // 2. Validate each VFX entry
            foreach (var entry in manifest.vfxEntries)
            {
                ValidateVFXEntry(entry, report);
            }

            // 3. Validate folder structure
            ValidateFolderStructure(report);

            // 4. Check for orphaned assets
            CheckForOrphanedAssets(report);

            return report;
        }

        /// <summary>
        /// Validates the manifest itself.
        /// </summary>
        private void ValidateManifestIntegrity(ValidationReport report)
        {
            if (manifest == null)
            {
                report.Errors.Add("Manifest is null");
                return;
            }

            if (manifest.schemaVersion != 1)
            {
                report.Warnings.Add($"Manifest schema version {manifest.schemaVersion} may not be fully supported");
            }

            if (manifest.vfxEntries.Count == 0)
            {
                report.Warnings.Add("Manifest contains no VFX entries");
            }

            // Check for duplicate entries
            var nameSet = new HashSet<string>();
            foreach (var entry in manifest.vfxEntries)
            {
                if (string.IsNullOrEmpty(entry.name))
                {
                    report.Errors.Add("VFX entry has empty name");
                    continue;
                }

                if (!nameSet.Add(entry.name))
                {
                    report.Errors.Add($"Duplicate VFX entry name: {entry.name}");
                }
            }
        }

        /// <summary>
        /// Validates a single VFX entry.
        /// </summary>
        private void ValidateVFXEntry(VFXEntry entry, ValidationReport report)
        {
            report.Infos.Add($"Validating VFX: {entry.name}");

            // Check output prefab exists
            if (string.IsNullOrEmpty(entry.outputPrefabPath))
            {
                report.Errors.Add($"{entry.name}: Output prefab path is empty");
                return;
            }

            if (!File.Exists(entry.outputPrefabPath))
            {
                report.Errors.Add($"{entry.name}: Output prefab not found at {entry.outputPrefabPath}");
                return;
            }

            // Load and validate the prefab
            GameObject outputPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(entry.outputPrefabPath);
            if (outputPrefab == null)
            {
                report.Errors.Add($"{entry.name}: Failed to load output prefab");
                return;
            }

            // Check materials exist
            foreach (var materialMapping in entry.materials)
            {
                if (!File.Exists(materialMapping.outputPath))
                {
                    report.Errors.Add($"{entry.name}: Material not found at {materialMapping.outputPath}");
                }
                else
                {
                    var material = AssetDatabase.LoadAssetAtPath<Material>(materialMapping.outputPath);
                    if (material == null)
                    {
                        report.Errors.Add($"{entry.name}: Failed to load material at {materialMapping.outputPath}");
                    }
                    else
                    {
                        // Check if material has valid shader
                        if (material.shader == null)
                        {
                            report.Errors.Add($"{entry.name}: Material '{material.name}' has missing shader");
                        }
                    }
                }
            }

            // Check shared dependencies exist
            foreach (var sharedDep in entry.sharedDependencies)
            {
                if (!File.Exists(sharedDep.outputPath))
                {
                    report.Errors.Add($"{entry.name}: Shared dependency not found at {sharedDep.outputPath}");
                }
                else
                {
                    var asset = AssetDatabase.LoadAssetAtPath<Object>(sharedDep.outputPath);
                    if (asset == null)
                    {
                        report.Errors.Add($"{entry.name}: Failed to load shared asset at {sharedDep.outputPath}");
                    }
                }
            }

            // Validate prefab references
            var prefabReport = ValidatePrefabAsset(outputPrefab);
            report.Errors.AddRange(prefabReport.Errors);
            report.Warnings.AddRange(prefabReport.Warnings);
            report.Infos.AddRange(prefabReport.Infos);
        }

        /// <summary>
        /// Validates a prefab asset for missing references and proper setup.
        /// </summary>
        private ValidationReport ValidatePrefabAsset(GameObject prefab)
        {
            var report = new ValidationReport();

            // Check for missing components
            var allComponents = prefab.GetComponentsInChildren<Component>(includeInactive: true);
            var missingCount = 0;

            foreach (var comp in allComponents)
            {
                if (comp == null)
                    missingCount++;
            }

            if (missingCount > 0)
            {
                report.Errors.Add($"Prefab '{prefab.name}' has {missingCount} missing components");
            }

            // Check renderers and their materials
            var renderers = prefab.GetComponentsInChildren<Renderer>(includeInactive: true);
            foreach (var renderer in renderers)
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null)
                    {
                        report.Warnings.Add($"Renderer '{renderer.name}' has null material at index {i}");
                    }
                    else
                    {
                        string matPath = AssetDatabase.GetAssetPath(materials[i]);
                        if (string.IsNullOrEmpty(matPath))
                        {
                            report.Warnings.Add($"Renderer '{renderer.name}' uses built-in or dynamic material");
                        }
                        else if (!matPath.StartsWith(outputRoot))
                        {
                            report.Warnings.Add($"Renderer '{renderer.name}' references source material: {matPath}");
                        }
                    }
                }
            }

            // Check particle system renderers
            var particleRenderers = prefab.GetComponentsInChildren<ParticleSystemRenderer>(includeInactive: true);
            foreach (var particleRenderer in particleRenderers)
            {
                var materials = particleRenderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null)
                    {
                        report.Warnings.Add($"ParticleSystemRenderer '{particleRenderer.name}' has null material at index {i}");
                    }
                    else
                    {
                        string matPath = AssetDatabase.GetAssetPath(materials[i]);
                        if (string.IsNullOrEmpty(matPath))
                        {
                            report.Infos.Add($"ParticleSystemRenderer '{particleRenderer.name}' uses built-in material");
                        }
                        else if (!matPath.StartsWith(outputRoot))
                        {
                            report.Warnings.Add($"ParticleSystemRenderer '{particleRenderer.name}' references source material: {matPath}");
                        }
                    }
                }
            }

            report.Infos.Add($"Validated prefab: {prefab.name}");
            return report;
        }

        /// <summary>
        /// Validates the folder structure matches the manifest.
        /// </summary>
        private void ValidateFolderStructure(ValidationReport report)
        {
            if (!Directory.Exists(outputRoot))
            {
                report.Errors.Add($"Output root directory not found: {outputRoot}");
                return;
            }

            string sharedFolder = Path.Combine(outputRoot, "Shared").Replace("\\", "/");
            if (!Directory.Exists(sharedFolder))
            {
                report.Warnings.Add("Shared folder not found");
            }

            foreach (var entry in manifest.vfxEntries)
            {
                string vfxFolder = Path.Combine(outputRoot, entry.name).Replace("\\", "/");
                if (!Directory.Exists(vfxFolder))
                {
                    report.Warnings.Add($"VFX folder not found: {vfxFolder}");
                }
            }
        }

        /// <summary>
        /// Checks for assets in the output folder that are not referenced by the manifest.
        /// </summary>
        private void CheckForOrphanedAssets(ValidationReport report)
        {
            var manifestedAssets = new HashSet<string>();

            // Collect all assets referenced in manifest
            foreach (var entry in manifest.vfxEntries)
            {
                if (!string.IsNullOrEmpty(entry.outputPrefabPath))
                    manifestedAssets.Add(entry.outputPrefabPath);

                foreach (var mat in entry.materials)
                {
                    if (!string.IsNullOrEmpty(mat.outputPath))
                        manifestedAssets.Add(mat.outputPath);
                }

                foreach (var shared in entry.sharedDependencies)
                {
                    if (!string.IsNullOrEmpty(shared.outputPath))
                        manifestedAssets.Add(shared.outputPath);
                }
            }

            // Find actual files in output folder
            var outputFiles = Directory.GetFiles(outputRoot, "*", System.IO.SearchOption.AllDirectories);
            
            foreach (var file in outputFiles)
            {
                // Skip meta files and manifest
                if (file.EndsWith(".meta") || file.EndsWith("VFXManifest.json"))
                    continue;

                string normalizedPath = file.Replace("\\", "/");
                if (!manifestedAssets.Contains(normalizedPath))
                {
                    // Check if it's in a known folder structure
                    if (!normalizedPath.Contains("/Shared/") &&
                        !normalizedPath.EndsWith(".prefab") &&
                        !normalizedPath.EndsWith(".mat"))
                    {
                        report.Infos.Add($"Potentially orphaned asset: {normalizedPath}");
                    }
                }
            }
        }

        /// <summary>
        /// Generates a human-readable validation report summary.
        /// </summary>
        public string GenerateReport(ValidationReport report)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("\n=== VFX Library Validation Report ===");
            sb.AppendLine($"Timestamp: {System.DateTime.Now:g}");
            sb.AppendLine($"Output Folder: {outputRoot}");
            sb.AppendLine($"VFX Entries: {manifest.vfxEntries.Count}");

            if (report.Errors.Count > 0)
            {
                sb.AppendLine($"\n[ERRORS] {report.Errors.Count}:");
                foreach (var error in report.Errors)
                    sb.AppendLine($"  ✗ {error}");
            }

            if (report.Warnings.Count > 0)
            {
                sb.AppendLine($"\n[WARNINGS] {report.Warnings.Count}:");
                foreach (var warning in report.Warnings)
                    sb.AppendLine($"  ⚠ {warning}");
            }

            if (report.Infos.Count > 0 && report.Errors.Count == 0)
            {
                sb.AppendLine($"\n[INFO] {report.Infos.Count}:");
                foreach (var info in report.Infos)
                    sb.AppendLine($"  ℹ {info}");
            }

            sb.AppendLine($"\n[RESULT] {(report.IsValid ? "VALID ✓" : "INVALID ✗")}");
            sb.AppendLine("====================================\n");

            return sb.ToString();
        }
    }
}
