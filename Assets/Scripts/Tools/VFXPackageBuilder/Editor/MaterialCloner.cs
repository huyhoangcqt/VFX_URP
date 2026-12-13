using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace VFXPackageBuilder.Editor
{
    /// <summary>
    /// Clones materials per VFX prefab to allow independent editing.
    /// Each VFX gets its own cloned material instances even if they reference the same source material.
    /// </summary>
    public class MaterialCloner
    {
        private string materialsFolder;
        private Dictionary<string, Material> sourceToCloneMapping; // Per-VFX mapping

        public MaterialCloner(string vfxOutputFolder)
        {
            this.materialsFolder = Path.Combine(vfxOutputFolder, "Materials").Replace("\\", "/");
            this.sourceToCloneMapping = new Dictionary<string, Material>();
        }

        /// <summary>
        /// Clones all materials used by a VFX and returns a source-to-clone mapping.
        /// </summary>
        public Dictionary<Material, Material> CloneMaterials(List<AssetDependencyInfo> materials, 
            SharedResourceResolver sharedResolver, string outputRoot)
        {
            var clonedMaterials = new Dictionary<Material, Material>();

            if (!Directory.Exists(materialsFolder))
                Directory.CreateDirectory(materialsFolder);

            // Load source materials and clone them
            foreach (var materialInfo in materials)
            {
                Material sourceMaterial = AssetDatabase.LoadAssetAtPath<Material>(materialInfo.AssetPath);
                if (sourceMaterial == null)
                {
                    Debug.LogWarning($"Could not load source material: {materialInfo.AssetPath}");
                    continue;
                }

                // Clone the material
                Material clonedMaterial = CloneMaterial(sourceMaterial, materialInfo, outputRoot);
                if (clonedMaterial != null)
                {
                    clonedMaterials[sourceMaterial] = clonedMaterial;
                    sourceToCloneMapping[materialInfo.AssetGuid] = clonedMaterial;
                }
            }

            return clonedMaterials;
        }

        public bool RemapSharedResources(
            Dictionary<Material, Material> materialMapping,
            VFXMetadata metadata,
            SharedResourceResolver sharedResolver,
            out List<string> errors)
        {
            errors = new List<string>();
            var sharedShaderGuids = new HashSet<string>(metadata.SharedShaders.Select(asset => asset.AssetGuid));
            var sharedTextureGuids = new HashSet<string>(metadata.SharedTextures.Select(asset => asset.AssetGuid));

            foreach (var pair in materialMapping)
            {
                Material source = pair.Key;
                Material clone = pair.Value;

                if (source.shader != null)
                {
                    string shaderPath = AssetDatabase.GetAssetPath(source.shader);
                    string shaderGuid = AssetDatabase.AssetPathToGUID(shaderPath);
                    if (sharedShaderGuids.Contains(shaderGuid))
                    {
                        if (!sharedResolver.TryGetOutputPath(shaderGuid, out string outputPath))
                        {
                            errors.Add($"No Shared output mapping for shader: {shaderPath}");
                        }
                        else
                        {
                            Shader outputShader = LoadShader(outputPath);
                            if (outputShader == null)
                            {
                                errors.Add($"Could not load copied shader: {outputPath}");
                            }
                            else
                            {
                                clone.shader = outputShader;
                            }
                        }
                    }
                }

                foreach (string propertyName in source.GetTexturePropertyNames())
                {
                    Texture sourceTexture = source.GetTexture(propertyName);
                    if (sourceTexture == null)
                        continue;

                    string texturePath = AssetDatabase.GetAssetPath(sourceTexture);
                    string textureGuid = AssetDatabase.AssetPathToGUID(texturePath);
                    if (!sharedTextureGuids.Contains(textureGuid))
                        continue;

                    if (!sharedResolver.TryGetOutputPath(textureGuid, out string outputPath))
                    {
                        errors.Add($"No Shared output mapping for texture: {texturePath}");
                        continue;
                    }

                    Texture outputTexture = AssetDatabase.LoadAssetAtPath<Texture>(outputPath);
                    if (outputTexture == null)
                    {
                        errors.Add($"Could not load copied texture: {outputPath}");
                        continue;
                    }

                    if (clone.HasProperty(propertyName))
                        clone.SetTexture(propertyName, outputTexture);
                }

                EditorUtility.SetDirty(clone);
            }

            if (errors.Count == 0)
                AssetDatabase.SaveAssets();

            return errors.Count == 0;
        }

        private Shader LoadShader(string assetPath)
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(assetPath);
            if (shader != null)
                return shader;

            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(assetPath))
            {
                shader = asset as Shader;
                if (shader != null)
                    return shader;
            }

            return null;
        }

        /// <summary>
        /// Clones a single material and saves it to the VFX's Materials folder.
        /// </summary>
        private Material CloneMaterial(Material sourceMaterial, AssetDependencyInfo materialInfo, string outputRoot)
        {
            // Create a new material instance
            Material clonedMaterial = Object.Instantiate(sourceMaterial);
            clonedMaterial.name = sourceMaterial.name;

            // Generate output path
            string outputFilename = Path.GetFileName(materialInfo.AssetPath);
            string clonedPath = Path.Combine(materialsFolder, outputFilename).Replace("\\", "/");
            
            // Handle collisions
            clonedPath = ResolveFileNameCollision(clonedPath);

            try
            {
                // Save the cloned material as an asset
                AssetDatabase.CreateAsset(clonedMaterial, clonedPath);
                Debug.Log($"Cloned material: {materialInfo.AssetPath} -> {clonedPath}");
                return clonedMaterial;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"Failed to clone material {materialInfo.AssetPath}: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Resolves filename collisions when cloning materials.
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

            Debug.LogWarning($"File collision detected for material. Using alternate name: {newPath}");
            return newPath;
        }

        /// <summary>
        /// Gets the cloned material for a source material in this VFX context.
        /// </summary>
        public Material GetClonedMaterial(Material sourceMaterial)
        {
            if (sourceMaterial == null)
                return null;

            // Try to find in our mapping
            foreach (var kvp in sourceToCloneMapping)
            {
                if (kvp.Value.name == sourceMaterial.name)
                {
                    return kvp.Value;
                }
            }

            return null;
        }

        /// <summary>
        /// Remaps material references within a prefab to use cloned materials.
        /// </summary>
        public void RemapMaterialReferences(GameObject prefab, Dictionary<Material, Material> materialMapping)
        {
            if (prefab == null || materialMapping == null || materialMapping.Count == 0)
                return;

            // Find all renderers in the prefab hierarchy
            var renderers = prefab.GetComponentsInChildren<Renderer>(includeInactive: true);
            
            foreach (var renderer in renderers)
            {
                RemapRendererMaterials(renderer, materialMapping);
            }

            // Find all particle system renderers
            var particleRenderers = prefab.GetComponentsInChildren<ParticleSystemRenderer>(includeInactive: true);
            
            foreach (var particleRenderer in particleRenderers)
            {
                RemapParticleSystemRendererMaterials(particleRenderer, materialMapping);
            }
        }

        /// <summary>
        /// Remaps materials on a standard renderer.
        /// </summary>
        private void RemapRendererMaterials(Renderer renderer, Dictionary<Material, Material> materialMapping)
        {
            var materials = renderer.sharedMaterials;
            bool changed = false;

            for (int i = 0; i < materials.Length; i++)
            {
                Material original = materials[i];
                if (original != null && materialMapping.TryGetValue(original, out Material cloned))
                {
                    materials[i] = cloned;
                    changed = true;
                }
            }

            if (changed)
            {
                renderer.sharedMaterials = materials;
                Debug.Log($"Remapped materials on renderer: {renderer.name}");
            }
        }

        /// <summary>
        /// Remaps materials on a particle system renderer.
        /// </summary>
        private void RemapParticleSystemRendererMaterials(ParticleSystemRenderer particleRenderer, 
            Dictionary<Material, Material> materialMapping)
        {
            var materials = particleRenderer.sharedMaterials;
            bool changed = false;

            for (int i = 0; i < materials.Length; i++)
            {
                Material original = materials[i];
                if (original != null && materialMapping.TryGetValue(original, out Material cloned))
                {
                    materials[i] = cloned;
                    changed = true;
                }
            }

            if (changed)
            {
                particleRenderer.sharedMaterials = materials;
                Debug.Log($"Remapped materials on particle system renderer: {particleRenderer.name}");
            }
        }

        /// <summary>
        /// Registers cloned materials in the manifest for a VFX entry.
        /// </summary>
        public void RegisterClonedMaterials(VFXEntry vfxEntry, Dictionary<Material, Material> materialMapping)
        {
            foreach (var kvp in materialMapping)
            {
                Material source = kvp.Key;
                Material cloned = kvp.Value;

                string sourceGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
                string sourcePath = AssetDatabase.GetAssetPath(source);
                string clonedGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(cloned));
                string clonedPath = AssetDatabase.GetAssetPath(cloned);

                var mapping = new MaterialMapping
                {
                    sourceGuid = sourceGuid,
                    sourcePath = sourcePath,
                    outputGuid = clonedGuid,
                    outputPath = clonedPath
                };

                // Avoid duplicates
                if (!vfxEntry.materials.Any(m => m.outputGuid == clonedGuid))
                {
                    vfxEntry.materials.Add(mapping);
                }
            }
        }

        /// <summary>
        /// Validates that cloned materials don't reference source materials.
        /// </summary>
        public ValidationReport ValidateNoSourceReferences(GameObject prefab, 
            Dictionary<Material, Material> clonedMaterials, string outputRoot)
        {
            var report = new ValidationReport();
            var allowedSourcePaths = new HashSet<string>();

            // Collect all cloned material paths
            var clonedMaterialPaths = new HashSet<string>();
            foreach (var cloned in clonedMaterials.Values)
            {
                string path = AssetDatabase.GetAssetPath(cloned);
                if (!string.IsNullOrEmpty(path))
                    clonedMaterialPaths.Add(path);
            }

            // Check all renderer materials
            var renderers = prefab.GetComponentsInChildren<Renderer>(includeInactive: true);
            foreach (var renderer in renderers)
            {
                foreach (var mat in renderer.sharedMaterials)
                {
                    if (mat == null) continue;

                    string matPath = AssetDatabase.GetAssetPath(mat);
                    
                    // Should only reference cloned materials in output or shared resources
                    if (!string.IsNullOrEmpty(matPath) && !matPath.StartsWith(outputRoot))
                    {
                        report.Errors.Add($"Renderer '{renderer.name}' references source material: {matPath}");
                    }
                }
            }

            // Check all particle system renderers
            var particleRenderers = prefab.GetComponentsInChildren<ParticleSystemRenderer>(includeInactive: true);
            foreach (var particleRenderer in particleRenderers)
            {
                foreach (var mat in particleRenderer.sharedMaterials)
                {
                    if (mat == null) continue;

                    string matPath = AssetDatabase.GetAssetPath(mat);
                    
                    if (!string.IsNullOrEmpty(matPath) && !matPath.StartsWith(outputRoot))
                    {
                        report.Errors.Add($"ParticleSystemRenderer '{particleRenderer.name}' references source material: {matPath}");
                    }
                }
            }

            return report;
        }
    }

    /// <summary>
    /// Report of validation results.
    /// </summary>
    public class ValidationReport
    {
        public List<string> Errors { get; set; } = new List<string>();
        public List<string> Warnings { get; set; } = new List<string>();
        public List<string> Infos { get; set; } = new List<string>();

        public bool IsValid => Errors.Count == 0;

        public void Print()
        {
            if (Errors.Count > 0)
            {
                Debug.LogError($"=== Validation Errors ({Errors.Count}) ===");
                foreach (var error in Errors)
                    Debug.LogError(error);
            }

            if (Warnings.Count > 0)
            {
                Debug.LogWarning($"=== Validation Warnings ({Warnings.Count}) ===");
                foreach (var warning in Warnings)
                    Debug.LogWarning(warning);
            }

            if (Infos.Count > 0)
            {
                Debug.Log($"=== Validation Info ({Infos.Count}) ===");
                foreach (var info in Infos)
                    Debug.Log(info);
            }
        }
    }
}
