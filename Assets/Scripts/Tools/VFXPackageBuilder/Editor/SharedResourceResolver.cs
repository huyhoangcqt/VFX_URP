using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace VFXPackageBuilder.Editor
{
    /// <summary>
    /// Resolves shared resources (Textures, Shaders, Meshes, etc.) across multiple VFX prefabs.
    /// Copies or reuses existing shared assets based on manifest history and content compatibility.
    /// </summary>
    public class SharedResourceResolver
    {
        private VFXManifest manifest;
        private string sharedFolder;
        private Dictionary<string, string> sourceToOutputMapping; // source GUID -> output path

        public SharedResourceResolver(VFXManifest manifest, string outputRoot)
        {
            this.manifest = manifest;
            this.sharedFolder = Path.Combine(outputRoot, "Shared").Replace("\\", "/");
            this.sourceToOutputMapping = new Dictionary<string, string>();
            
            // Load existing mappings from manifest
            LoadExistingMappings();
        }

        /// <summary>
        /// Copies or reuses a shared resource in the output Shared folder.
        /// </summary>
        public string ResolveSharedResource(AssetDependencyInfo assetInfo, string outputRoot)
        {
            if (assetInfo == null)
                return null;

            // Check if already resolved in this session
            if (sourceToOutputMapping.TryGetValue(assetInfo.AssetGuid, out string cachedOutput))
            {
                if (File.Exists(cachedOutput) &&
                    !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(cachedOutput)) &&
                    IsCompatible(assetInfo.AssetPath, cachedOutput))
                    return cachedOutput;

                Debug.LogError($"Shared asset mapping is stale or modified: {assetInfo.AssetPath} -> {cachedOutput}");
                return null;
            }

            // Check if already in manifest
            var existingMapping = FindMappingInManifest(assetInfo.AssetGuid);
            if (existingMapping != null)
            {
                string existingPath = existingMapping.outputPath;
                if (File.Exists(existingPath) &&
                    AssetDatabase.AssetPathToGUID(existingPath) == existingMapping.outputGuid)
                {
                    if (IsCompatible(assetInfo.AssetPath, existingPath))
                    {
                        sourceToOutputMapping[assetInfo.AssetGuid] = existingPath;
                        return existingPath;
                    }

                    Debug.LogError($"Shared asset conflict: {assetInfo.AssetPath} differs from managed output " +
                        $"{existingPath}. The output was not overwritten.");
                    return null;
                }
            }

            // Copy the asset to Shared folder
            string outputPath = CopyToSharedFolder(assetInfo, outputRoot);
            
            if (!string.IsNullOrEmpty(outputPath))
            {
                sourceToOutputMapping[assetInfo.AssetGuid] = outputPath;
            }

            return outputPath;
        }

        /// <summary>
        /// Copies an asset to the appropriate Shared subfolder based on its type.
        /// </summary>
        private string CopyToSharedFolder(AssetDependencyInfo assetInfo, string outputRoot)
        {
            string subfolderName = GetSharedSubfolder(assetInfo.AssetType);
            string subfolderPath = Path.Combine(sharedFolder, subfolderName).Replace("\\", "/");

            Directory.CreateDirectory(subfolderPath);

            // Generate output filename (avoid conflicts)
            string outputFilename = Path.GetFileName(assetInfo.AssetPath);
            string outputPath = Path.Combine(subfolderPath, outputFilename).Replace("\\", "/");
            
            // Handle filename collisions
            outputPath = ResolveFileNameCollision(outputPath, assetInfo.AssetGuid);

            try
            {
                if (!AssetDatabase.CopyAsset(assetInfo.AssetPath, outputPath))
                {
                    Debug.LogError($"AssetDatabase.CopyAsset returned false: {assetInfo.AssetPath} -> {outputPath}");
                    return null;
                }

                AssetDatabase.ImportAsset(outputPath, ImportAssetOptions.ForceSynchronousImport);
                if (string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(outputPath)))
                {
                    Debug.LogError($"Copied shared resource has no output GUID: {outputPath}");
                    return null;
                }

                Debug.Log($"Copied shared resource: {assetInfo.AssetPath} -> {outputPath}");
                return outputPath;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"Failed to copy shared resource {assetInfo.AssetPath}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Determines the Shared subfolder for an asset type.
        /// </summary>
        private string GetSharedSubfolder(AssetType assetType)
        {
            switch (assetType)
            {
                case AssetType.Texture:
                    return "Textures";
                case AssetType.Shader:
                case AssetType.ShaderGraph:
                    return "Shaders";
                case AssetType.Mesh:
                    return "Meshes";
                case AssetType.AudioClip:
                    return "Audio";
                case AssetType.Animation:
                    return "Animations";
                default:
                    return "Other";
            }
        }

        /// <summary>
        /// Checks if a source asset is compatible with an existing output asset.
        /// Uses content hash and type checking.
        /// </summary>
        private bool IsCompatible(string sourcePath, string outputPath)
        {
            if (!File.Exists(sourcePath) || !File.Exists(outputPath))
                return false;

            try
            {
                string sourceHash = GetFileHash(sourcePath);
                string outputHash = GetFileHash(outputPath);
                return sourceHash == outputHash;
            }
            catch (System.Exception exception)
            {
                Debug.LogError($"Failed to compare shared asset contents: {exception.Message}");
                return false;
            }
        }

        /// <summary>
        /// Gets a simple hash of file content.
        /// </summary>
        private string GetFileHash(string filePath)
        {
            using (var sha256 = System.Security.Cryptography.SHA256.Create())
            using (var stream = File.OpenRead(filePath))
            {
                byte[] hash = sha256.ComputeHash(stream);
                return System.BitConverter.ToString(hash).Replace("-", string.Empty);
            }
        }

        /// <summary>
        /// Resolves filename collisions by appending a suffix.
        /// </summary>
        private string ResolveFileNameCollision(string outputPath, string sourceGuid)
        {
            if (!File.Exists(outputPath))
                return outputPath;

            // Keep same-named assets with different source GUIDs separate and deterministic.
            string directory = Path.GetDirectoryName(outputPath);
            string filename = Path.GetFileNameWithoutExtension(outputPath);
            string extension = Path.GetExtension(outputPath);
            string suffix = sourceGuid.Length > 8 ? sourceGuid.Substring(0, 8) : sourceGuid;
            string uniquePath = Path.Combine(directory, $"{filename}_{suffix}{extension}").Replace("\\", "/");
            int collisionIndex = 1;
            while (File.Exists(uniquePath))
            {
                uniquePath = Path.Combine(directory,
                    $"{filename}_{suffix}_{collisionIndex}{extension}").Replace("\\", "/");
                collisionIndex++;
            }

            Debug.LogWarning($"Shared asset name collision. Using unique path: {uniquePath}");
            return uniquePath;
        }

        /// <summary>
        /// Loads existing shared resource mappings from the manifest.
        /// </summary>
        private void LoadExistingMappings()
        {
            if (manifest == null || manifest.vfxEntries == null)
                return;

            foreach (var entry in manifest.vfxEntries)
            {
                if (entry == null || entry.sharedDependencies == null)
                    continue;

                foreach (var shared in entry.sharedDependencies)
                {
                    if (shared != null && !string.IsNullOrEmpty(shared.sourceGuid) &&
                        !sourceToOutputMapping.ContainsKey(shared.sourceGuid) &&
                        !string.IsNullOrEmpty(shared.outputPath) &&
                        shared.outputPath.StartsWith(sharedFolder + "/", System.StringComparison.OrdinalIgnoreCase) &&
                        File.Exists(shared.outputPath) &&
                        AssetDatabase.AssetPathToGUID(shared.outputPath) == shared.outputGuid)
                    {
                        sourceToOutputMapping[shared.sourceGuid] = shared.outputPath;
                    }
                }
            }
        }

        /// <summary>
        /// Finds an existing shared resource mapping by source GUID.
        /// </summary>
        private SharedDependencyMapping FindMappingInManifest(string sourceGuid)
        {
            if (manifest == null || manifest.vfxEntries == null)
                return null;

            foreach (var entry in manifest.vfxEntries)
            {
                if (entry == null || entry.sharedDependencies == null)
                    continue;

                var mapping = entry.sharedDependencies.FirstOrDefault(m => m.sourceGuid == sourceGuid);
                if (mapping != null)
                    return mapping;
            }
            return null;
        }

        /// <summary>
        /// Registers a shared resource in the manifest for a VFX entry.
        /// </summary>
        public void RegisterSharedResource(VFXEntry vfxEntry, AssetDependencyInfo sourceAsset, 
            string outputPath, string assetType)
        {
            if (vfxEntry == null || sourceAsset == null || string.IsNullOrEmpty(outputPath))
                return;

            var mapping = new SharedDependencyMapping
            {
                sourceGuid = sourceAsset.AssetGuid,
                sourcePath = sourceAsset.AssetPath,
                outputGuid = AssetDatabase.AssetPathToGUID(outputPath),
                outputPath = outputPath,
                type = assetType
            };

            var existing = vfxEntry.sharedDependencies.FirstOrDefault(m => m.sourceGuid == mapping.sourceGuid);
            if (existing != null)
            {
                existing.sourcePath = mapping.sourcePath;
                existing.outputGuid = mapping.outputGuid;
                existing.outputPath = mapping.outputPath;
                existing.type = mapping.type;
            }
            else
            {
                vfxEntry.sharedDependencies.Add(mapping);
            }
        }

        public bool TryGetOutputPath(string sourceGuid, out string outputPath)
        {
            return sourceToOutputMapping.TryGetValue(sourceGuid, out outputPath) &&
                   !string.IsNullOrEmpty(outputPath) && File.Exists(outputPath);
        }

        /// <summary>
        /// Gets all registered mappings for this session.
        /// </summary>
        public Dictionary<string, string> GetMappings() => new Dictionary<string, string>(sourceToOutputMapping);
    }
}
