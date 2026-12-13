using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System.IO;

namespace VFXPackageBuilder.Editor
{
    /// <summary>
    /// Exports the managed VFX output library as a Unity package.
    /// Only includes the output root and its contents, excluding unrelated source assets.
    /// </summary>
    public class PackageExporter
    {
        /// <summary>
        /// Exports the VFX library as a .unitypackage file.
        /// </summary>
        public static bool ExportLibrary(string outputRoot, string outputPackagePath)
        {
            if (!Directory.Exists(outputRoot))
            {
                Debug.LogError($"Output folder not found: {outputRoot}");
                return false;
            }

            if (string.IsNullOrEmpty(outputPackagePath))
            {
                Debug.LogError("Output package path is empty");
                return false;
            }

            try
            {
                if (!ValidatePackage(outputRoot, out string validationError))
                {
                    Debug.LogError(validationError);
                    return false;
                }

                Debug.Log($"Exporting managed VFX library from {outputRoot} to {outputPackagePath}");

                // Keep the scope on the managed output; dependencies can include source-library assets.
                AssetDatabase.ExportPackage(
                    new[] { outputRoot },
                    outputPackagePath,
                    ExportPackageOptions.Recurse
                );

                Debug.Log($"Package exported successfully: {outputPackagePath}");
                return true;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"Failed to export package: {ex.Message}\n{ex.StackTrace}");
                return false;
            }
        }

        /// <summary>
        /// Collects all assets within the output folder that should be exported.
        /// </summary>
        private static List<string> GetAssetsToExport(string outputRoot)
        {
            var assets = new List<string>();
            var assetFiles = Directory.GetFiles(outputRoot, "*.*", SearchOption.AllDirectories);

            foreach (var filePath in assetFiles)
            {
                // Skip meta files and other non-asset files
                if (filePath.EndsWith(".meta"))
                    continue;

                // Convert to relative project path
                string relativePath = GetRelativeProjectPath(filePath);
                if (!string.IsNullOrEmpty(relativePath))
                {
                    assets.Add(relativePath);
                }
            }

            return assets;
        }

        /// <summary>
        /// Converts a file system path to a project-relative path.
        /// </summary>
        private static string GetRelativeProjectPath(string filePath)
        {
            string fullPath = Path.GetFullPath(filePath).Replace("\\", "/");
            string dataPath = Path.GetFullPath(Application.dataPath).Replace("\\", "/");
            string projectRoot = Path.GetDirectoryName(dataPath);

            if (fullPath.StartsWith(projectRoot))
            {
                return fullPath.Substring(projectRoot.Length + 1);
            }

            return null;
        }

        /// <summary>
        /// Validates the package before export.
        /// </summary>
        public static bool ValidatePackage(string outputRoot, out string errorMessage)
        {
            errorMessage = null;

            if (!Directory.Exists(outputRoot))
            {
                errorMessage = $"Output folder does not exist: {outputRoot}";
                return false;
            }

            // Check if output root has any files
            var files = Directory.GetFiles(outputRoot, "*.*", SearchOption.AllDirectories);
            if (files.Length == 0)
            {
                errorMessage = "Output folder is empty";
                return false;
            }

            // Check if manifest exists
            string manifestPath = Path.Combine(outputRoot, "VFXManifest.json").Replace("\\", "/");
            if (!File.Exists(manifestPath))
            {
                errorMessage = "VFXManifest.json not found in output folder";
                return false;
            }

            return true;
        }

        /// <summary>
        /// Gets information about the package to be exported.
        /// </summary>
        public static PackageInfo GetPackageInfo(string outputRoot)
        {
            var info = new PackageInfo();
            info.OutputRoot = outputRoot;
            info.TotalAssets = Directory.GetFiles(outputRoot, "*", SearchOption.AllDirectories).Length;

            if (Directory.Exists(Path.Combine(outputRoot, "Shared")))
                info.HasSharedResources = true;

            var vfxDirs = Directory.GetDirectories(outputRoot);
            foreach (var dir in vfxDirs)
            {
                string dirName = Path.GetFileName(dir);
                if (dirName != "Shared")
                    info.VFXCount++;
            }

            return info;
        }

        /// <summary>
        /// Package information summary.
        /// </summary>
        public class PackageInfo
        {
            public string OutputRoot { get; set; }
            public int TotalAssets { get; set; }
            public int VFXCount { get; set; }
            public bool HasSharedResources { get; set; }

            public override string ToString()
            {
                return $"Package: {Path.GetFileName(OutputRoot)}\n" +
                       $"  VFX Entries: {VFXCount}\n" +
                       $"  Shared Resources: {(HasSharedResources ? "Yes" : "No")}\n" +
                       $"  Total Assets: {TotalAssets}";
            }
        }
    }
}
