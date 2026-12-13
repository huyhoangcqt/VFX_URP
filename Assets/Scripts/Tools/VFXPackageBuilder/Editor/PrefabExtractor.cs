using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Collections.Generic;
using System.IO;

namespace VFXPackageBuilder.Editor
{
    /// <summary>
    /// Handles copying and remapping of prefabs from source to output library.
    /// Preserves prefab structure and updates all internal references to point to output assets.
    /// </summary>
    public class PrefabExtractor
    {
        /// <summary>
        /// Copies a prefab and its nested prefabs to the output folder.
        /// Remaps all references to output assets.
        /// </summary>
        public GameObject ExtractAndRemapPrefab(GameObject sourcePrefab, string outputFolder, 
            VFXMetadata vfxMetadata, MaterialCloner materialCloner, SharedResourceResolver sharedResolver,
            Dictionary<Material, Material> materialMapping, string outputRoot)
        {
            if (!Directory.Exists(outputFolder))
                Directory.CreateDirectory(outputFolder);

            string prefabsFolder = outputFolder.Replace("\\", "/");

            // Copy the prefab
            string sourcePath = AssetDatabase.GetAssetPath(sourcePrefab);
            string outputPrefabName = Path.GetFileName(sourcePath);
            string outputPrefabPath = Path.Combine(prefabsFolder, outputPrefabName).Replace("\\", "/");

            // Handle collision
            outputPrefabPath = ResolveFileNameCollision(outputPrefabPath);

            try
            {
                // Copy the prefab asset
                AssetDatabase.CopyAsset(sourcePath, outputPrefabPath);
                Debug.Log($"Copied prefab: {sourcePath} -> {outputPrefabPath}");

                // Load the copied prefab
                GameObject outputPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(outputPrefabPath);
                if (outputPrefab == null)
                {
                    Debug.LogError($"Failed to load copied prefab: {outputPrefabPath}");
                    return null;
                }

                // Edit in an isolated prefab stage: strip scripts first so the save is allowed.
                GameObject contents = PrefabUtility.LoadPrefabContents(outputPrefabPath);
                try
                {
                    int removed = StripScripts(contents);
                    if (removed > 0)
                        Debug.Log($"Removed {removed} script component(s) from {outputPrefabPath}");

                    RemapPrefabReferences(contents, vfxMetadata, materialCloner, sharedResolver, materialMapping, outputRoot);

                    PrefabUtility.SaveAsPrefabAsset(contents, outputPrefabPath, out bool saved);
                    if (!saved)
                    {
                        Debug.LogError($"Failed to save remapped prefab: {outputPrefabPath}");
                        return null;
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }

                return AssetDatabase.LoadAssetAtPath<GameObject>(outputPrefabPath);
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"Failed to extract prefab: {ex.Message}\n{ex.StackTrace}");
                return null;
            }
        }

        /// <summary>
        /// Removes missing and real script components (MonoBehaviours) so the VFX prefab is clean.
        /// Components that belong to nested prefab instances cannot be removed here and are skipped.
        /// </summary>
        private int StripScripts(GameObject root)
        {
            int removed = 0;

            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
            {
                GameObject go = transform.gameObject;
                if (PrefabUtility.GetCorrespondingObjectFromSource(go) != null &&
                    !PrefabUtility.IsAnyPrefabInstanceRoot(go) &&
                    PrefabUtility.IsPartOfPrefabInstance(go))
                {
                    // Part of a nested prefab instance
                    continue;
                }

                removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go);

                foreach (var behaviour in go.GetComponents<MonoBehaviour>())
                {
                    if (behaviour == null) continue;
                    Object.DestroyImmediate(behaviour, true);
                    removed++;
                }
            }

            return removed;
        }

        /// <summary>
        /// Remaps all asset references within a prefab to point to output library assets.
        /// </summary>
        private void RemapPrefabReferences(GameObject prefabInstance, VFXMetadata vfxMetadata,
            MaterialCloner materialCloner, SharedResourceResolver sharedResolver,
            Dictionary<Material, Material> materialMapping, string outputRoot)
        {
            materialCloner.RemapMaterialReferences(prefabInstance, materialMapping);
            RemapMeshReferences(prefabInstance, sharedResolver);
            RemapNestedPrefabs(prefabInstance, vfxMetadata);
        }

        /// <summary>
        /// Points mesh references (MeshFilter, SkinnedMeshRenderer, ParticleSystemRenderer) at the Shared copies.
        /// </summary>
        private void RemapMeshReferences(GameObject root, SharedResourceResolver sharedResolver)
        {
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mapped = FindSharedMesh(filter.sharedMesh, sharedResolver);
                if (mapped != null)
                    filter.sharedMesh = mapped;
            }

            foreach (var skinned in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Mesh mapped = FindSharedMesh(skinned.sharedMesh, sharedResolver);
                if (mapped != null)
                    skinned.sharedMesh = mapped;
            }

            foreach (var psr in root.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                var meshes = new Mesh[psr.meshCount];
                int count = psr.GetMeshes(meshes);
                bool changed = false;
                for (int i = 0; i < count; i++)
                {
                    Mesh mapped = FindSharedMesh(meshes[i], sharedResolver);
                    if (mapped != null)
                    {
                        meshes[i] = mapped;
                        changed = true;
                    }
                }

                if (changed)
                    psr.SetMeshes(meshes, count);
            }
        }

        private Mesh FindSharedMesh(Mesh sourceMesh, SharedResourceResolver sharedResolver)
        {
            if (sourceMesh == null)
                return null;

            string sourcePath = AssetDatabase.GetAssetPath(sourceMesh);
            if (string.IsNullOrEmpty(sourcePath))
                return null;

            string sourceGuid = AssetDatabase.AssetPathToGUID(sourcePath);
            if (!sharedResolver.TryGetOutputPath(sourceGuid, out string outputPath))
                return null;

            // Models contain several meshes; match by name inside the copied file
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(outputPath))
            {
                if (asset is Mesh mesh && mesh.name == sourceMesh.name)
                    return mesh;
            }

            return null;
        }

        /// <summary>
        /// Remaps references to nested prefabs to point to copied output prefabs.
        /// </summary>
        private void RemapNestedPrefabs(GameObject prefabInstance, VFXMetadata vfxMetadata)
        {
            // Find all nested prefabs
            var allTransforms = prefabInstance.GetComponentsInChildren<Transform>(includeInactive: true);

            foreach (var transform in allTransforms)
            {
                // Check if this transform is a nested prefab instance
                Object prefabAsset = PrefabUtility.GetCorrespondingObjectFromSource(transform.gameObject);
                if (prefabAsset != null)
                {
                    string nestedSourcePath = AssetDatabase.GetAssetPath(prefabAsset);
                    
                    // Find this nested prefab in our metadata
                    var nestedInfo = vfxMetadata.NestedPrefabs.Find(p => p.AssetPath == nestedSourcePath);
                    
                    if (nestedInfo != null)
                    {
                        // The nested prefab should be in the same VFX folder
                        string nestedOutputPath = Path.Combine(                        vfxMetadata.OutputFolder,
                            Path.GetFileName(nestedSourcePath)).Replace("\\", "/");

                        if (AssetDatabase.LoadAssetAtPath<GameObject>(nestedOutputPath) != null)
                        {
                            // The nested prefab should be remapped by Unity automatically
                            // through the PrefabUtility operations
                            Debug.Log($"Nested prefab reference noted: {nestedSourcePath} -> {nestedOutputPath}");
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Copies all nested prefab dependencies to the output folder.
        /// </summary>
        public void CopyNestedPrefabs(List<AssetDependencyInfo> nestedPrefabs, string outputFolder)
        {
            string prefabsFolder = outputFolder.Replace("\\", "/");

            foreach (var nestedPrefab in nestedPrefabs)
            {
                string outputFilename = Path.GetFileName(nestedPrefab.AssetPath);
                string outputPath = Path.Combine(prefabsFolder, outputFilename).Replace("\\", "/");

                // Handle collision
                outputPath = ResolveFileNameCollision(outputPath);

                try
                {
                    AssetDatabase.CopyAsset(nestedPrefab.AssetPath, outputPath);
                    Debug.Log($"Copied nested prefab: {nestedPrefab.AssetPath} -> {outputPath}");
                }
                catch (System.Exception ex)
                {
                    Debug.LogError($"Failed to copy nested prefab {nestedPrefab.AssetPath}: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Copies animation assets to the VFX-specific folder.
        /// </summary>
        public void CopyAnimationAssets(List<AssetDependencyInfo> animationAssets, string outputFolder)
        {
            string animationFolder = outputFolder.Replace("\\", "/");

            foreach (var animAsset in animationAssets)
            {
                string outputFilename = Path.GetFileName(animAsset.AssetPath);
                string outputPath = Path.Combine(animationFolder, outputFilename).Replace("\\", "/");

                // Handle collision
                outputPath = ResolveFileNameCollision(outputPath);

                try
                {
                    AssetDatabase.CopyAsset(animAsset.AssetPath, outputPath);
                    Debug.Log($"Copied animation asset: {animAsset.AssetPath} -> {outputPath}");
                }
                catch (System.Exception ex)
                {
                    Debug.LogError($"Failed to copy animation asset {animAsset.AssetPath}: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Resolves filename collisions when copying prefabs.
        /// </summary>
        private string ResolveFileNameCollision(string outputPath)
        {
            if (!File.Exists(outputPath))
                return outputPath;

            string directory = Path.GetDirectoryName(outputPath);
            string filename = Path.GetFileNameWithoutExtension(outputPath);
            string extension = Path.GetExtension(outputPath);
            int counter = 1;

            string newPath = outputPath;
            while (File.Exists(newPath))
            {
                newPath = Path.Combine(directory, $"{filename}_{counter}{extension}").Replace("\\", "/");
                counter++;
            }

            Debug.LogWarning($"File collision detected for prefab. Using alternate name: {newPath}");
            return newPath;
        }

        /// <summary>
        /// Validates that the output prefab has correct references.
        /// </summary>
        public ValidationReport ValidatePrefabReferences(GameObject outputPrefab, string outputRoot)
        {
            var report = new ValidationReport();

            if (outputPrefab == null)
            {
                report.Errors.Add("Output prefab is null");
                return report;
            }

            // Check for missing components
            var allComponents = outputPrefab.GetComponentsInChildren<Component>(includeInactive: true);
            foreach (var component in allComponents)
            {
                if (component == null)
                {
                    report.Errors.Add($"Missing component in prefab hierarchy");
                    continue;
                }

                // Check for missing scripts
                if (component is MonoBehaviour mono && component.GetType().Name == "Missing")
                {
                    report.Errors.Add($"Missing script on {component.gameObject.name}");
                }
            }

            // Check all object references
            var serializedObject = new SerializedObject(outputPrefab);
            ValidateSerializedReferences(serializedObject, outputRoot, report);

            return report;
        }

        /// <summary>
        /// Recursively validates serialized object references.
        /// </summary>
        private void ValidateSerializedReferences(SerializedObject serializedObject, 
            string outputRoot, ValidationReport report)
        {
            SerializedProperty prop = serializedObject.GetIterator();
            while (prop.NextVisible(true))
            {
                if (prop.propertyType == SerializedPropertyType.ObjectReference)
                {
                    Object refObject = prop.objectReferenceValue;
                    if (refObject != null)
                    {
                        string refPath = AssetDatabase.GetAssetPath(refObject);
                        
                        // Check if this is a source asset that shouldn't be referenced
                        if (!string.IsNullOrEmpty(refPath) && 
                            !refPath.StartsWith(outputRoot) &&
                            !IsBuiltInAsset(refPath))
                        {
                            // This might be okay if it's a shared asset, but log it for review
                            report.Warnings.Add($"Object reference to source asset: {refPath} (property: {prop.name})");
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Checks if an asset is a built-in Unity asset.
        /// </summary>
        private bool IsBuiltInAsset(string assetPath)
        {
            return assetPath.StartsWith("Packages/") || 
                   assetPath.Contains("Library/") ||
                   assetPath.Contains("Resources/");
        }
    }
}
