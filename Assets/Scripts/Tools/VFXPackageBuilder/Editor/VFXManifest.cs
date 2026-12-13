using System.Collections.Generic;
using UnityEngine;
using System.IO;

namespace VFXPackageBuilder.Editor
{
    /// <summary>
    /// Serializable manifest for tracking VFX extraction metadata.
    /// Stored as JSON at the output root to maintain extraction history and prevent duplicates.
    /// </summary>
    [System.Serializable]
    public class VFXManifest
    {
        public int schemaVersion = 1;
        public List<VFXEntry> vfxEntries = new List<VFXEntry>();
        public string lastExtractionTime;
        public string toolVersion = "1.0.0";

        /// <summary>
        /// Loads or creates a manifest at the specified path.
        /// </summary>
        public static VFXManifest LoadOrCreate(string outputRoot)
        {
            string manifestPath = Path.Combine(outputRoot, "VFXManifest.json").Replace("\\", "/");
            
            if (File.Exists(manifestPath))
            {
                try
                {
                    string json = File.ReadAllText(manifestPath);
                    var manifest = JsonUtility.FromJson<VFXManifest>(json);
                    if (manifest != null)
                        return manifest;
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"Failed to load manifest from {manifestPath}: {ex.Message}. Creating new one.");
                }
            }

            return new VFXManifest();
        }

        /// <summary>
        /// Saves the manifest to JSON at the output root.
        /// </summary>
        public void Save(string outputRoot)
        {
            if (!Directory.Exists(outputRoot))
                Directory.CreateDirectory(outputRoot);

            string manifestPath = Path.Combine(outputRoot, "VFXManifest.json").Replace("\\", "/");
            lastExtractionTime = System.DateTime.UtcNow.ToString("O");
            
            // Use a custom JSON serializer for better formatting
            string json = SerializeToJson();
            File.WriteAllText(manifestPath, json);
            Debug.Log($"Manifest saved to {manifestPath}");
        }

        /// <summary>
        /// Finds an existing VFX entry by source prefab GUID.
        /// </summary>
        public VFXEntry FindEntry(string sourcePrefabGuid)
        {
            foreach (var entry in vfxEntries)
            {
                if (entry.sourcePrefabGuid == sourcePrefabGuid)
                    return entry;
            }
            return null;
        }

        /// <summary>
        /// Finds or creates a VFX entry for the specified prefab.
        /// </summary>
        public VFXEntry GetOrCreateEntry(string vfxName, string sourcePrefabGuid, string sourcePrefabPath)
        {
            var existing = FindEntry(sourcePrefabGuid);
            if (existing != null)
                return existing;

            var newEntry = new VFXEntry
            {
                name = vfxName,
                sourcePrefabGuid = sourcePrefabGuid,
                sourcePrefabPath = sourcePrefabPath
            };

            vfxEntries.Add(newEntry);
            return newEntry;
        }

        private string SerializeToJson()
        {
            // Manual JSON serialization for better formatting
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine($"  \"schemaVersion\": {schemaVersion},");
            sb.AppendLine($"  \"toolVersion\": \"{toolVersion}\",");
            sb.AppendLine($"  \"lastExtractionTime\": \"{lastExtractionTime}\",");
            sb.AppendLine("  \"vfxEntries\": [");

            for (int i = 0; i < vfxEntries.Count; i++)
            {
                sb.Append(vfxEntries[i].ToJson(2));
                if (i < vfxEntries.Count - 1)
                    sb.Append(",");
                sb.AppendLine();
            }

            sb.AppendLine("  ]");
            sb.AppendLine("}");

            return sb.ToString();
        }
    }

    /// <summary>
    /// Entry for a single extracted VFX prefab in the manifest.
    /// </summary>
    [System.Serializable]
    public class VFXEntry
    {
        public string name;
        public string sourcePrefabGuid;
        public string sourcePrefabPath;
        public string outputPrefabGuid;
        public string outputPrefabPath;
        public List<MaterialMapping> materials = new List<MaterialMapping>();
        public List<SharedDependencyMapping> sharedDependencies = new List<SharedDependencyMapping>();
        public string extractionTime;

        public string ToJson(int indentLevel = 0)
        {
            var indent = new string(' ', indentLevel);
            var innerIndent = new string(' ', indentLevel + 2);
            var sb = new System.Text.StringBuilder();

            sb.AppendLine(indent + "{");
            sb.AppendLine($"{innerIndent}\"name\": \"{JsonHelper.EscapeJson(name)}\",");
            sb.AppendLine($"{innerIndent}\"sourcePrefabGuid\": \"{JsonHelper.EscapeJson(sourcePrefabGuid)}\",");
            sb.AppendLine($"{innerIndent}\"sourcePrefabPath\": \"{JsonHelper.EscapeJson(sourcePrefabPath)}\",");
            sb.AppendLine($"{innerIndent}\"outputPrefabGuid\": \"{JsonHelper.EscapeJson(outputPrefabGuid)}\",");
            sb.AppendLine($"{innerIndent}\"outputPrefabPath\": \"{JsonHelper.EscapeJson(outputPrefabPath)}\",");
            sb.AppendLine($"{innerIndent}\"extractionTime\": \"{JsonHelper.EscapeJson(extractionTime)}\",");

            sb.AppendLine($"{innerIndent}\"materials\": [");
            for (int i = 0; i < materials.Count; i++)
            {
                sb.Append(materials[i].ToJson(indentLevel + 4));
                if (i < materials.Count - 1)
                    sb.Append(",");
                sb.AppendLine();
            }
            sb.AppendLine($"{innerIndent}],");

            sb.AppendLine($"{innerIndent}\"sharedDependencies\": [");
            for (int i = 0; i < sharedDependencies.Count; i++)
            {
                sb.Append(sharedDependencies[i].ToJson(indentLevel + 4));
                if (i < sharedDependencies.Count - 1)
                    sb.Append(",");
                sb.AppendLine();
            }
            sb.Append($"{innerIndent}]");

            sb.Append(indent + "}");
            return sb.ToString();
        }
    }

    /// <summary>
    /// Mapping of source material to cloned material for a VFX.
    /// </summary>
    [System.Serializable]
    public class MaterialMapping
    {
        public string sourceGuid;
        public string sourcePath;
        public string outputGuid;
        public string outputPath;

        public string ToJson(int indentLevel = 0)
        {
            var indent = new string(' ', indentLevel);
            var sb = new System.Text.StringBuilder();

            sb.Append(indent + "{");
            sb.Append($"\"sourceGuid\": \"{JsonHelper.EscapeJson(sourceGuid)}\", ");
            sb.Append($"\"sourcePath\": \"{JsonHelper.EscapeJson(sourcePath)}\", ");
            sb.Append($"\"outputGuid\": \"{JsonHelper.EscapeJson(outputGuid)}\", ");
            sb.Append($"\"outputPath\": \"{JsonHelper.EscapeJson(outputPath)}\"");
            sb.Append("}");

            return sb.ToString();
        }
    }

    /// <summary>
    /// Mapping of shared resources (textures, shaders, etc.) used by VFX.
    /// </summary>
    [System.Serializable]
    public class SharedDependencyMapping
    {
        public string sourceGuid;
        public string sourcePath;
        public string outputGuid;
        public string outputPath;
        public string type; // "Texture", "Shader", "Mesh", etc.

        public string ToJson(int indentLevel = 0)
        {
            var indent = new string(' ', indentLevel);
            var sb = new System.Text.StringBuilder();

            sb.Append(indent + "{");
            sb.Append($"\"sourceGuid\": \"{JsonHelper.EscapeJson(sourceGuid)}\", ");
            sb.Append($"\"sourcePath\": \"{JsonHelper.EscapeJson(sourcePath)}\", ");
            sb.Append($"\"outputGuid\": \"{JsonHelper.EscapeJson(outputGuid)}\", ");
            sb.Append($"\"outputPath\": \"{JsonHelper.EscapeJson(outputPath)}\", ");
            sb.Append($"\"type\": \"{JsonHelper.EscapeJson(type)}\"");
            sb.Append("}");

            return sb.ToString();
        }
    }

    /// <summary>
    /// Helper to escape JSON strings.
    /// </summary>
    public static class JsonHelper
    {
        public static string EscapeJson(string str)
        {
            if (string.IsNullOrEmpty(str))
                return string.Empty;

            return str.Replace("\\", "\\\\")
                      .Replace("\"", "\\\"")
                      .Replace("\n", "\\n")
                      .Replace("\r", "\\r")
                      .Replace("\t", "\\t");
        }
    }
}

