using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using System.IO;

namespace VFXPackageBuilder.Editor
{
    /// <summary>
    /// Main EditorWindow for VFX Package Builder tool.
    /// Manages VFX prefab selection, output folder configuration, and orchestrates extraction workflow.
    /// </summary>
    public class VFXPackageBuilderWindow : EditorWindow
    {
        private List<GameObject> selectedPrefabs = new List<GameObject>();
        private string outputFolderPath = "Assets/VFX_Library";
        private Vector2 scrollPosition = Vector2.zero;
        
        // UI state
        private bool showSourceSelection = true;
        private bool showOutputSettings = true;
        private bool showScanResults = false;
        
        // Workflow state
        private DependencyScanner dependencyScanner;
        private ScanResults lastScanResults;
        private string lastScannedOutputFolder;
        
        private const string WINDOW_TITLE = "VFX Package Builder";
        private const string DEFAULT_OUTPUT_FOLDER = "Assets/VFX_Library";

        [MenuItem("Tools/VFX/VFX Package Builder")]
        public static void ShowWindow()
        {
            GetWindow<VFXPackageBuilderWindow>(WINDOW_TITLE);
        }

        private void OnEnable()
        {
            dependencyScanner = new DependencyScanner();
            outputFolderPath = EditorPrefs.GetString(OutputFolderPrefKey, DEFAULT_OUTPUT_FOLDER);
        }

        private string OutputFolderPrefKey => "VFXPackageBuilder.OutputFolder." + Application.dataPath;

        private void SaveOutputFolder()
        {
            EditorPrefs.SetString(OutputFolderPrefKey, outputFolderPath);
        }

        private void OnGUI()
        {
            GUILayout.Label(WINDOW_TITLE, EditorStyles.boldLabel);
            
            EditorGUILayout.Space();
            
            scrollPosition = GUILayout.BeginScrollView(scrollPosition);
            
            DrawSourceSelection();
            EditorGUILayout.Space();
            
            DrawOutputSettings();
            EditorGUILayout.Space();
            
            DrawActionButtons();
            EditorGUILayout.Space();
            
            if (showScanResults && lastScanResults != null)
            {
                DrawScanResults();
            }
            
            GUILayout.EndScrollView();
        }

        private void DrawSourceSelection()
        {
            showSourceSelection = EditorGUILayout.Foldout(showSourceSelection, "Source Selection", true);
            
            if (!showSourceSelection)
                return;
            
            EditorGUILayout.LabelField("Selected VFX Prefabs:", EditorStyles.boldLabel);
            
            EditorGUI.indentLevel++;
            
            if (selectedPrefabs.Count == 0)
            {
                EditorGUILayout.HelpBox("No prefabs selected. Select one or more VFX prefabs in the Project window.", MessageType.Info);
            }
            else
            {
                for (int i = 0; i < selectedPrefabs.Count; i++)
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.ObjectField(selectedPrefabs[i], typeof(GameObject), false);
                    
                    if (GUILayout.Button("Remove", GUILayout.Width(70)))
                    {
                        selectedPrefabs.RemoveAt(i);
                        return;
                    }
                    EditorGUILayout.EndHorizontal();
                }
            }
            
            EditorGUILayout.Space();
            
            if (GUILayout.Button("Refresh Selection from Project", GUILayout.Height(30)))
            {
                RefreshSelectionFromProject();
            }
            
            if (GUILayout.Button("Clear Selection", GUILayout.Height(25)))
            {
                selectedPrefabs.Clear();
                InvalidateScan();
            }
            
            EditorGUI.indentLevel--;
        }

        private void DrawOutputSettings()
        {
            showOutputSettings = EditorGUILayout.Foldout(showOutputSettings, "Output Settings", true);
            
            if (!showOutputSettings)
                return;
            
            EditorGUI.indentLevel++;
            
            EditorGUILayout.LabelField("Output Root Folder:", EditorStyles.label);
            
            EditorGUILayout.BeginHorizontal();
            string newOutputFolderPath = EditorGUILayout.TextField(outputFolderPath);
            if (newOutputFolderPath != outputFolderPath)
            {
                outputFolderPath = newOutputFolderPath;
                SaveOutputFolder();
                InvalidateScan();
            }
            
            if (GUILayout.Button("Browse", GUILayout.Width(70)))
            {
                string selectedPath = EditorUtility.OpenFolderPanel("Select Output Folder", "Assets", "");
                
                if (!string.IsNullOrEmpty(selectedPath))
                {
                    // Convert absolute path to relative project path
                    if (selectedPath.StartsWith(Application.dataPath))
                    {
                        selectedPath = "Assets" + selectedPath.Substring(Application.dataPath.Length);
                        outputFolderPath = selectedPath;
                        SaveOutputFolder();
                        InvalidateScan();
                    }
                    else
                    {
                        EditorUtility.DisplayDialog("Invalid Output Folder",
                            "Choose a folder inside this Unity project's Assets folder.", "OK");
                    }
                }
            }
            EditorGUILayout.EndHorizontal();
            
            EditorGUILayout.HelpBox($"Output will be organized under:\n{outputFolderPath}/Shared/\n{outputFolderPath}/[VFX_Name]/", MessageType.Info);
            
            if (GUILayout.Button("Delete VFX Library", GUILayout.Height(25)))
            {
                DeleteVFXLibrary();
            }

            if (GUILayout.Button("Reset to Default", GUILayout.Height(25)))
            {
                outputFolderPath = DEFAULT_OUTPUT_FOLDER;
                SaveOutputFolder();
                InvalidateScan();
            }
            
            EditorGUI.indentLevel--;
        }

        private void DeleteVFXLibrary()
        {
            string path = (outputFolderPath ?? string.Empty).Trim().TrimEnd('/');
            if (!path.StartsWith("Assets/") || !AssetDatabase.IsValidFolder(path))
            {
                EditorUtility.DisplayDialog("Delete VFX Library",
                    $"Folder does not exist or is not a valid sub-folder of Assets:\n{path}", "OK");
                return;
            }

            if (!EditorUtility.DisplayDialog("Delete VFX Library",
                $"Delete the entire folder and everything inside it (including the manifest)?\n\n{path}\n\nThis cannot be undone.",
                "Delete", "Cancel"))
                return;

            if (AssetDatabase.DeleteAsset(path))
            {
                AssetDatabase.Refresh();
                InvalidateScan();
                Debug.Log($"Deleted VFX library: {path}");
            }
            else
            {
                EditorUtility.DisplayDialog("Delete VFX Library", $"Failed to delete:\n{path}", "OK");
            }
        }

        private void DrawActionButtons()
        {
            EditorGUILayout.LabelField("Actions:", EditorStyles.boldLabel);
            
            EditorGUI.BeginDisabledGroup(selectedPrefabs.Count == 0);
            
            if (GUILayout.Button("Scan Dependencies", GUILayout.Height(35)))
            {
                ScanDependencies();
            }
            
            EditorGUI.EndDisabledGroup();
            
            EditorGUI.BeginDisabledGroup(lastScanResults == null || lastScanResults.HasErrors ||
                lastScannedOutputFolder != outputFolderPath);
            
            if (GUILayout.Button("Extract", GUILayout.Height(35)))
            {
                Extract();
            }
            
            EditorGUI.EndDisabledGroup();
            
            EditorGUI.BeginDisabledGroup(!Directory.Exists(outputFolderPath));
            if (GUILayout.Button("Validate", GUILayout.Height(35)))
            {
                ValidateExtraction();
            }
            EditorGUI.EndDisabledGroup();
            
            EditorGUI.BeginDisabledGroup(!Directory.Exists(outputFolderPath));
            if (GUILayout.Button("Export UnityPackage", GUILayout.Height(35)))
            {
                ExportPackage();
            }
            
            EditorGUI.EndDisabledGroup();
        }

        private void DrawScanResults()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Scan Results:", EditorStyles.boldLabel);
            
            if (lastScanResults.HasErrors)
            {
                EditorGUILayout.HelpBox("Scan completed with errors. Review below.", MessageType.Error);
            }
            else if (lastScanResults.HasWarnings)
            {
                EditorGUILayout.HelpBox("Scan completed with warnings.", MessageType.Warning);
            }
            else
            {
                EditorGUILayout.HelpBox("Scan completed successfully.", MessageType.Info);
            }
            
            EditorGUILayout.LabelField($"Total Dependencies Found: {lastScanResults.TotalDependencies}", EditorStyles.label);
            EditorGUILayout.LabelField($"Materials to Clone: {lastScanResults.MaterialsToClone}", EditorStyles.label);
            EditorGUILayout.LabelField($"Shared Resources to Copy: {lastScanResults.SharedResourcesToCopy}", EditorStyles.label);
        }

        private void RefreshSelectionFromProject()
        {
            selectedPrefabs.Clear();
            
            var selectedObjects = Selection.objects;
            foreach (var obj in selectedObjects)
            {
                if (obj is GameObject go)
                {
                    string assetPath = AssetDatabase.GetAssetPath(go);
                    if (!string.IsNullOrEmpty(assetPath) && assetPath.EndsWith(".prefab"))
                    {
                        selectedPrefabs.Add(go);
                    }
                }
            }
            InvalidateScan();
            
            if (selectedPrefabs.Count > 0)
            {
                EditorUtility.DisplayDialog("Selection Refresh", 
                    $"Loaded {selectedPrefabs.Count} prefab(s) from selection.", "OK");
            }
            else
            {
                EditorUtility.DisplayDialog("Selection Empty", 
                    "No prefabs found in current selection. Please select prefab assets in the Project window.", "OK");
            }
        }

        private void ScanDependencies()
        {
            if (selectedPrefabs.Count == 0)
            {
                EditorUtility.DisplayDialog("No Selection", "Please select one or more VFX prefabs first.", "OK");
                return;
            }
            
            if (!TryValidateOutputFolder(out string outputRoot))
            {
                InvalidateScan();
                return;
            }

            lastScanResults = dependencyScanner.ScanPrefabs(selectedPrefabs, outputRoot);
            lastScannedOutputFolder = outputFolderPath;
            showScanResults = true;
            
            Debug.Log($"[VFX Package Builder] Scan complete. Found {lastScanResults.TotalDependencies} dependencies.");
        }

        private void Extract()
        {
            if (lastScanResults == null || lastScanResults.HasErrors)
            {
                EditorUtility.DisplayDialog("Cannot Extract", 
                    "Please run Scan Dependencies first and ensure no errors exist.", "OK");
                return;
            }

            if (lastScannedOutputFolder != outputFolderPath)
            {
                EditorUtility.DisplayDialog("Scan Required",
                    "The output folder changed. Scan dependencies again before extracting.", "OK");
                return;
            }
            
            int result = EditorUtility.DisplayDialogComplex("Confirm Extraction", 
                $"Extract {selectedPrefabs.Count} VFX prefab(s) to {outputFolderPath}?\n\n" +
                "This will copy assets and create/update the manifest.",
                "Extract", "Cancel", "");
            
            if (result == 0)
            {
                if (!TryValidateOutputFolder(out string outputRoot))
                    return;

                try
                {
                    var orchestrator = new ExtractionOrchestrator(outputRoot);
                    bool succeeded = orchestrator.ExecuteExtraction(selectedPrefabs, out ExtractionReport report);
                    Debug.Log(report.GetSummary());

                    string message = report.GetSummary();
                    if (report.ValidationErrors.Count > 0)
                    {
                        message += "\nValidation errors:\n" +
                            string.Join("\n", report.ValidationErrors.ToArray());
                    }

                    EditorUtility.DisplayDialog(
                        succeeded ? "Extraction Complete" : "Extraction Failed",
                        message,
                        "OK");
                }
                catch (System.Exception exception)
                {
                    Debug.LogException(exception);
                    EditorUtility.DisplayDialog("Extraction Failed",
                        $"Extraction stopped due to an unexpected error:\n{exception.Message}", "OK");
                }
            }
        }

        private void ValidateExtraction()
        {
            if (!TryValidateOutputFolder(out string outputRoot))
                return;

            string manifestPath = Path.Combine(outputRoot, "VFXManifest.json");
            if (!File.Exists(manifestPath))
            {
                EditorUtility.DisplayDialog("Manifest Not Found",
                    $"No extraction manifest was found at:\n{manifestPath}", "OK");
                return;
            }

            try
            {
                AssetDatabase.Refresh();
                var manifest = VFXManifest.LoadOrCreate(outputRoot);
                var validator = new VFXLibraryValidator(manifest, outputRoot);
                ValidationReport report = validator.ValidateLibrary();
                string summary = validator.GenerateReport(report);
                Debug.Log(summary);
                EditorUtility.DisplayDialog(
                    report.IsValid ? "Validation Passed" : "Validation Found Issues",
                    summary,
                    "OK");
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Validation Failed",
                    $"Validation stopped due to an unexpected error:\n{exception.Message}", "OK");
            }
        }

        private void ExportPackage()
        {
            if (!TryValidateOutputFolder(out string outputRoot))
                return;

            if (!PackageExporter.ValidatePackage(outputRoot, out string validationError))
            {
                EditorUtility.DisplayDialog("Cannot Export Package", validationError, "OK");
                return;
            }

            string packagePath = EditorUtility.SaveFilePanel("Export VFX Package", 
                Application.dataPath, $"{Path.GetFileName(outputRoot)}.unitypackage", "unitypackage");
            
            if (string.IsNullOrEmpty(packagePath))
                return;

            if (PackageExporter.ExportLibrary(outputRoot, packagePath))
            {
                EditorUtility.DisplayDialog("Export Complete",
                    $"Unity package exported to:\n{packagePath}", "OK");
            }
            else
            {
                EditorUtility.DisplayDialog("Export Failed",
                    "The Unity package could not be exported. Check the Console for details.", "OK");
            }
        }

        private bool TryValidateOutputFolder(out string outputRoot)
        {
            outputRoot = outputFolderPath.Trim().Replace("\\", "/").TrimEnd('/');
            if (outputRoot == "Assets" ||
                !outputRoot.StartsWith("Assets/", System.StringComparison.Ordinal) ||
                outputRoot.Contains("/../") ||
                outputRoot.EndsWith("/..") ||
                outputRoot.Contains("/./"))
            {
                EditorUtility.DisplayDialog("Invalid Output Folder",
                    "Output folder must be a project folder below Assets/ and cannot contain relative path segments.",
                    "OK");
                return false;
            }

            return true;
        }

        private void InvalidateScan()
        {
            lastScanResults = null;
            lastScannedOutputFolder = null;
            showScanResults = false;
        }
    }

    /// <summary>
    /// Placeholder for scan results to be populated by DependencyScanner.
    /// </summary>
    public class ScanResults
    {
        public int TotalDependencies { get; set; }
        public int MaterialsToClone { get; set; }
        public int SharedResourcesToCopy { get; set; }
        public bool HasErrors { get; set; }
        public bool HasWarnings { get; set; }
        public List<string> Messages { get; set; } = new List<string>();
        public List<VFXMetadata> VFXMetadataList { get; set; } = new List<VFXMetadata>();
    }
}
