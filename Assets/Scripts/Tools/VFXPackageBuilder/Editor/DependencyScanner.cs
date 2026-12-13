using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System.Linq;
using System.IO;

namespace VFXPackageBuilder.Editor
{
    /// <summary>
    /// Scans and classifies dependencies of selected VFX prefabs.
    /// Categorizes assets by type and determines default handling policy.
    /// </summary>
    public class DependencyScanner
    {
        private Dictionary<string, AssetDependencyInfo> discoveredDependencies;
        private HashSet<string> processedGuids;

        public DependencyScanner()
        {
            discoveredDependencies = new Dictionary<string, AssetDependencyInfo>();
            processedGuids = new HashSet<string>();
        }

        /// <summary>
        /// Scans all dependencies of selected prefabs and returns analysis results.
        /// </summary>
        public ScanResults ScanPrefabs(List<GameObject> prefabs, string outputRoot)
        {
            Reset();
            
            var scanResults = new ScanResults();
            var vfxMetadataList = new List<VFXMetadata>();

            foreach (var prefab in prefabs)
            {
                if (prefab == null) continue;

                string prefabPath = AssetDatabase.GetAssetPath(prefab);
                string prefabGuid = AssetDatabase.AssetPathToGUID(prefabPath);
                
                if (string.IsNullOrEmpty(prefabPath))
                {
                    scanResults.Messages.Add($"ERROR: Prefab {prefab.name} is not a project asset.");
                    scanResults.HasErrors = true;
                    continue;
                }

                // Scan recursive dependencies
                var vfxMetadata = ScanPrefabDependencies(prefab, prefabPath, prefabGuid, outputRoot, scanResults);
                vfxMetadataList.Add(vfxMetadata);
                scanResults.VFXMetadataList.Add(vfxMetadata);

                scanResults.TotalDependencies += vfxMetadata.AllDependencies.Count;
                scanResults.MaterialsToClone += vfxMetadata.MaterialsToCopyAndClone.Count;
            }

            // Identify shared resources across VFX
            IdentifySharedResources(vfxMetadataList, scanResults);

            scanResults.SharedResourcesToCopy = discoveredDependencies
                .Values
                .Count(d => d.AssetType == AssetType.Texture ||
                            d.AssetType == AssetType.Shader ||
                            d.AssetType == AssetType.ShaderGraph ||
                            d.AssetType == AssetType.Mesh);

            return scanResults;
        }

        /// <summary>
        /// Scans dependencies of a single prefab.
        /// </summary>
        private VFXMetadata ScanPrefabDependencies(GameObject prefab, string prefabPath, 
            string prefabGuid, string outputRoot, ScanResults scanResults)
        {
            var metadata = new VFXMetadata
            {
                VFXName = prefab.name,
                SourcePrefabPath = prefabPath,
                SourcePrefabGuid = prefabGuid,
                OutputFolder = Path.Combine(outputRoot, prefab.name).Replace("\\", "/")
            };

            // Get all dependencies recursively
            string[] dependencies = AssetDatabase.GetDependencies(prefabPath, recursive: true);

            foreach (string depPath in dependencies)
            {
                // Skip the prefab itself
                if (depPath.Equals(prefabPath))
                    continue;

                // Skip editor-only assets
                if (depPath.Contains("/Editor/") || depPath.Contains("\\Editor\\"))
                    continue;

                ClassifyDependency(depPath, metadata, scanResults);
            }

            return metadata;
        }

        /// <summary>
        /// Classifies a dependency based on its asset type and characteristics.
        /// </summary>
        private void ClassifyDependency(string depPath, VFXMetadata vfxMetadata, ScanResults scanResults)
        {
            if (string.IsNullOrEmpty(depPath))
                return;

            string guid = AssetDatabase.AssetPathToGUID(depPath);
            if (string.IsNullOrEmpty(guid))
            {
                // This might be a built-in resource
                scanResults.Messages.Add($"WARNING: Could not get GUID for {depPath}. May be built-in.");
                scanResults.HasWarnings = true;
                return;
            }

            AssetDependencyInfo depInfo;
            if (processedGuids.Contains(guid))
            {
                depInfo = discoveredDependencies[guid];
            }
            else
            {
                depInfo = new AssetDependencyInfo
                {
                    AssetPath = depPath,
                    AssetGuid = guid,
                    AssetType = DetermineAssetType(depPath)
                };

                processedGuids.Add(guid);
                discoveredDependencies[guid] = depInfo;
            }

            vfxMetadata.AllDependencies.Add(depInfo);

            // Classify by policy
            switch (depInfo.AssetType)
            {
                case AssetType.Material:
                    vfxMetadata.MaterialsToCopyAndClone.Add(depInfo);
                    break;

                case AssetType.Texture:
                    vfxMetadata.SharedTextures.Add(depInfo);
                    break;

                case AssetType.Shader:
                case AssetType.ShaderGraph:
                    vfxMetadata.SharedShaders.Add(depInfo);
                    break;

                case AssetType.Mesh:
                    vfxMetadata.SharedMeshes.Add(depInfo);
                    break;

                case AssetType.AudioClip:
                    vfxMetadata.SharedAudioClips.Add(depInfo);
                    break;

                case AssetType.Animation:
                    vfxMetadata.AnimationAssets.Add(depInfo);
                    break;

                case AssetType.NestedPrefab:
                    vfxMetadata.NestedPrefabs.Add(depInfo);
                    break;

                case AssetType.MonoScript:
                    vfxMetadata.ExternalDependencies.Add(depInfo);
                    scanResults.Messages.Add($"WARNING: Script dependency {depPath} - verify availability in output environment.");
                    scanResults.HasWarnings = true;
                    break;

                case AssetType.Unknown:
                    vfxMetadata.UnknownAssets.Add(depInfo);
                    scanResults.Messages.Add($"WARNING: Unknown asset type for {depPath}");
                    scanResults.HasWarnings = true;
                    break;

                default:
                    vfxMetadata.OtherDependencies.Add(depInfo);
                    break;
            }
        }

        /// <summary>
        /// Determines the asset type based on file extension and content inspection.
        /// </summary>
        private AssetType DetermineAssetType(string assetPath)
        {
            // Package Manager assets are external; Assets/Packages remains a copyable project asset path.
            if (assetPath.StartsWith("Library/") || assetPath.StartsWith("Packages/"))
            {
                return AssetType.Unknown;
            }

            var obj = AssetDatabase.LoadAssetAtPath<Object>(assetPath);

            // Check actual object type
            if (obj is Material)
                return AssetType.Material;
            if (obj is Texture || obj is Texture2D || obj is Cubemap)
                return AssetType.Texture;
            if (obj is Shader)
                return AssetType.Shader;
            if (obj is Mesh)
                return AssetType.Mesh;
            if (obj is AudioClip)
                return AssetType.AudioClip;
            if (obj is AnimationClip)
                return AssetType.Animation;
            if (obj is MonoScript)
                return AssetType.MonoScript;
            if (obj is GameObject)
            {
                // Check if it's a prefab
                PrefabAssetType prefabType = PrefabUtility.GetPrefabAssetType(obj);
                if (prefabType == PrefabAssetType.Regular || prefabType == PrefabAssetType.Variant)
                    return AssetType.NestedPrefab;
            }

            // Check by file extension as fallback
            string extension = Path.GetExtension(assetPath).ToLower();
            switch (extension)
            {
                case ".mat":
                    return AssetType.Material;
                case ".png":
                case ".jpg":
                case ".jpeg":
                case ".tga":
                case ".psd":
                case ".tif":
                case ".tiff":
                case ".exr":
                case ".hdr":
                case ".cubemap":
                    return AssetType.Texture;
                case ".shader":
                    return AssetType.Shader;
                case ".shadergraph":
                    return AssetType.ShaderGraph;
                case ".anim":
                    return AssetType.Animation;
                case ".fbx":
                case ".obj":
                case ".blend":
                case ".dae":
                case ".3ds":
                case ".max":
                    return AssetType.Mesh;
                case ".cs":
                    return AssetType.MonoScript;
                default:
                    return AssetType.Unknown;
            }
        }

        /// <summary>
        /// Identifies shared resources used by multiple VFX prefabs.
        /// </summary>
        private void IdentifySharedResources(List<VFXMetadata> vfxList, ScanResults scanResults)
        {
            // Count how many VFX use each resource
            var resourceUsageCount = new Dictionary<string, int>();

            foreach (var vfx in vfxList)
            {
                var sharedResources = new HashSet<string>(
                    vfx.SharedTextures.Select(t => t.AssetGuid)
                        .Union(vfx.SharedShaders.Select(s => s.AssetGuid))
                );

                foreach (var guid in sharedResources)
                {
                    if (!resourceUsageCount.ContainsKey(guid))
                        resourceUsageCount[guid] = 0;
                    resourceUsageCount[guid]++;
                }
            }

            // Report shared resources
            foreach (var kvp in resourceUsageCount.Where(k => k.Value > 1))
            {
                if (discoveredDependencies.TryGetValue(kvp.Key, out var dep))
                {
                    scanResults.Messages.Add($"INFO: Shared resource used by {kvp.Value} VFX: {dep.AssetPath}");
                }
            }
        }

        private void Reset()
        {
            discoveredDependencies.Clear();
            processedGuids.Clear();
        }
    }

    /// <summary>
    /// Asset type enumeration for classification.
    /// </summary>
    public enum AssetType
    {
        Unknown,
        Material,
        Texture,
        Shader,
        ShaderGraph,
        Mesh,
        AudioClip,
        Animation,
        NestedPrefab,
        MonoScript,
        SceneAsset,
        Other
    }

    /// <summary>
    /// Information about a discovered dependency.
    /// </summary>
    public class AssetDependencyInfo
    {
        public string AssetPath { get; set; }
        public string AssetGuid { get; set; }
        public AssetType AssetType { get; set; }
        
        public override string ToString() => $"{AssetType}: {AssetPath}";
    }

    /// <summary>
    /// Metadata for a single VFX prefab and its dependencies.
    /// </summary>
    public class VFXMetadata
    {
        public string VFXName { get; set; }
        public string SourcePrefabPath { get; set; }
        public string SourcePrefabGuid { get; set; }
        public string OutputFolder { get; set; }

        public List<AssetDependencyInfo> AllDependencies { get; set; } = new List<AssetDependencyInfo>();
        public List<AssetDependencyInfo> MaterialsToCopyAndClone { get; set; } = new List<AssetDependencyInfo>();
        public List<AssetDependencyInfo> SharedTextures { get; set; } = new List<AssetDependencyInfo>();
        public List<AssetDependencyInfo> SharedShaders { get; set; } = new List<AssetDependencyInfo>();
        public List<AssetDependencyInfo> SharedMeshes { get; set; } = new List<AssetDependencyInfo>();
        public List<AssetDependencyInfo> SharedAudioClips { get; set; } = new List<AssetDependencyInfo>();
        public List<AssetDependencyInfo> AnimationAssets { get; set; } = new List<AssetDependencyInfo>();
        public List<AssetDependencyInfo> NestedPrefabs { get; set; } = new List<AssetDependencyInfo>();
        public List<AssetDependencyInfo> ExternalDependencies { get; set; } = new List<AssetDependencyInfo>();
        public List<AssetDependencyInfo> UnknownAssets { get; set; } = new List<AssetDependencyInfo>();
        public List<AssetDependencyInfo> OtherDependencies { get; set; } = new List<AssetDependencyInfo>();
    }
}
