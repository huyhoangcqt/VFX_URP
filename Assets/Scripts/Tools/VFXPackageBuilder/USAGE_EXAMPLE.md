# VFX Package Builder - Usage Examples

## Quick Start

### Opening the Tool
1. Go to menu: **Window > VFX > VFX Package Builder**
2. The EditorWindow will appear as a dockable panel

### Basic Single VFX Extraction

**Goal**: Extract a single fire effect prefab from an Asset Store package

**Steps**:
1. In Project window, find and select your VFX prefab (e.g., `Assets/AssetStore/Fire_Explosion/Fire.prefab`)
2. In VFX Package Builder window, click **"Refresh Selection from Project"**
3. Confirm it appears in the Selected Prefabs list
4. Keep output folder as default (`Assets/VFX_Library`)
5. Click **"Scan Dependencies"**
6. Review the scan results:
   - Number of dependencies found
   - Materials to clone
   - Shared resources
7. Click **"Extract"** and confirm
8. Wait for completion (usually 2-5 seconds)
9. Click **"Validate"** to verify results
10. Check the Console for any warnings

**Result**: 
```
Assets/VFX_Library/
├── Fire/
│   ├── Prefabs/Fire.prefab
│   ├── Materials/Fire.mat
│   └── Animations/[animation clips]
├── Shared/
│   ├── Textures/[texture files]
│   └── Shaders/[shader files]
└── VFXManifest.json
```

### Multiple VFX Batch Extraction

**Goal**: Extract multiple fire effects in one operation

**Steps**:
1. In Project window, **multi-select** multiple prefabs:
   - `Fire.prefab`
   - `Fire_Aura.prefab`
   - `Fire_Trail.prefab`
2. Click **"Refresh Selection from Project"** in the tool
3. All three should appear in the list
4. Click **"Scan Dependencies"**
   - Tool will identify that all three use the same `Noise.png` texture
   - Shared resource will appear once in `Shared/Textures/`
5. Click **"Extract"** to extract all three
6. Each VFX gets its own cloned materials
7. Shared texture is reused (no duplication)

**Result**:
```
Assets/VFX_Library/
├── Fire/
│   ├── Prefabs/Fire.prefab
│   └── Materials/Fire.mat
├── Fire_Aura/
│   ├── Prefabs/Fire_Aura.prefab
│   └── Materials/Fire_Aura.mat
├── Fire_Trail/
│   ├── Prefabs/Fire_Trail.prefab
│   └── Materials/Fire_Trail.mat
└── Shared/
    ├── Textures/Noise.png (single copy, shared by all three)
    └── Shaders/Particle.shader
```

### Export to Package

**Goal**: Create a distributable .unitypackage

**Steps**:
1. After extraction and validation complete
2. Click **"Export UnityPackage"**
3. Choose save location and filename (e.g., `My_VFX_Library.unitypackage`)
4. Click Save
5. Unity exports the package (may take 10-30 seconds)
6. Check the Console for success message

**Usage in another project**:
1. Open a different Unity project
2. Import the .unitypackage (Assets > Import Package > Custom Package)
3. All VFX are now available in that project's Assets folder
4. No source Asset Store package needed!

## Advanced Scenarios

### Workflow: Incremental Library Building

**Goal**: Build a reusable library over time

**Day 1 - Initial extraction**:
1. Extract `Fire` effects (3 prefabs, 2 unique textures)
2. Manifest created with 3 entries
3. `Shared/Textures/` contains 2 textures

**Day 2 - Add ice effects**:
1. Select new `Ice` prefabs (also uses same textures)
2. Click Extract
3. Tool checks manifest and **reuses** existing textures
4. New VFX added with their own materials
5. No duplication of textures!

**Day 3 - Inspect library**:
1. Click Validate
2. Report shows:
   - 6 total VFX
   - 2 shared textures
   - Each VFX has independent materials
   - All references valid

### Scenario: Fixing Material Issues

**Problem**: After extraction, a material looks wrong

**Solution**:
1. Select extracted material: `Assets/VFX_Library/Fire/Materials/Fire.mat`
2. Edit properties in Inspector
3. Changes apply to this VFX only
4. Other VFX (Ice, etc.) unaffected because they have separate materials
5. Original source material in Asset Store package unchanged

### Scenario: Shared Shader Updates

**Problem**: Need to update a particle shader used by multiple VFX

**Solution**:
1. The shader is in `Shared/Shaders/` and shared by all VFX
2. Edit the shader
3. Changes affect all VFX that use it
4. This is intentional (shared resource optimization)

**Alternative**: If you need independent shader per VFX:
1. Manually duplicate the shader in each VFX folder
2. Update manifest to track it as VFX-specific
3. Future versions may automate this

## Validation Workflow

### Pre-Export Validation

**Always run before exporting**:
1. After extraction, click **"Validate"**
2. Console shows validation report:

```
=== VFX Library Validation Report ===
Timestamp: 1/15/2024 10:30 AM
Output Folder: Assets/VFX_Library
VFX Entries: 3

[INFO] 15:
  ✓ Validated prefab: Fire.prefab
  ✓ Validated prefab: Ice.prefab
  ✓ Validated prefab: Fire_Aura.prefab
  ℹ Shared resource used by 3 VFX: Assets/VFX_Library/Shared/Textures/Noise.png

[RESULT] VALID ✓
```

### Common Validation Issues

**Issue**: "Material not found at path"
- **Cause**: Cloning failed or manifest corrupted
- **Fix**: Re-run extraction, check disk space

**Issue**: "Renderer references source material"
- **Cause**: Material remapping didn't complete
- **Fix**: Re-run extraction

**Issue**: "Prefab has missing components"
- **Cause**: Scripts missing or moved
- **Fix**: Check if scripts were properly copied, resolve dependencies

**Issue**: "Output prefab not found"
- **Cause**: Prefab copy failed
- **Fix**: Check output folder permissions, re-run extraction

## Command Line / Scripting (Advanced)

### Programmatic Extraction

If you have a specific workflow, you can automate it:

```csharp
using UnityEditor;
using VFXPackageBuilder.Editor;

public class AutoExtractVFX
{
    [MenuItem("Tools/Auto Extract VFX")]
    private static void ExtractAllVFX()
    {
        // Find all VFX prefabs in a folder
        var guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Effects" });
        var prefabs = new System.Collections.Generic.List<GameObject>();
        
        foreach (var guid in guids)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab != null)
                prefabs.Add(prefab);
        }

        // Execute extraction
        var orchestrator = new ExtractionOrchestrator("Assets/VFX_Library");
        if (orchestrator.ExecuteExtraction(prefabs, out var report))
        {
            Debug.Log(report.GetSummary());
            
            // Auto-export
            PackageExporter.ExportLibrary(
                "Assets/VFX_Library", 
                "VFX_Library_Auto.unitypackage"
            );
        }
    }
}
```

## Troubleshooting Guide

### "No prefabs selected" Error

**What it means**: Tool couldn't load any prefabs from the selection

**Fix**:
1. Close and reopen VFX Package Builder window
2. In Project window, click on a .prefab file (make sure it's selected)
3. Try "Refresh Selection from Project" again
4. Ensure selected objects are prefab assets (not scene instances)

### "Scan completed with errors"

**What it means**: Dependency scanning found issues

**Review the messages**:
- **"Could not get GUID for asset"** → Asset may be built-in, check if from Packages
- **"Script dependency"** → Scripts are reported as external, verify they exist
- **"Unknown asset type"** → Unusual asset, review in inspector

**Action**: Fix reported errors before attempting extraction

### "Extraction failed" / "Prefab not found after copy"

**What it means**: Asset copying didn't complete

**Causes**:
- Insufficient disk space
- Folder permission issues
- Asset locked by other process
- Corrupted asset

**Fix**:
1. Check disk space: `Dir C: | Select -Property @{N="FreeGB";E={$_.Used / 1gb}}`
2. Ensure write permissions to `Assets/` folder
3. Close other applications accessing the project
4. Try again or restart Unity

### "Output folder path is invalid"

**What it means**: The path doesn't exist or is outside Assets/

**Fix**:
1. Use "Browse" button to select a folder
2. Ensure path starts with "Assets/"
3. Use "Reset to Default" for `Assets/VFX_Library`

### Material colors look wrong after extraction

**What it means**: Material properties were modified during cloning

**Check**:
1. Compare cloned material with source (open both in Inspector)
2. Verify shader is assigned correctly
3. Check texture references

**Fix** (if textures missing):
1. Manually reassign textures from `Shared/Textures/`
2. Update the extracted material
3. Re-run validation

### Export fails with "Package is empty"

**What it means**: No assets in output folder

**Check**:
1. Verify extraction completed successfully
2. Check if `Assets/VFX_Library/` has subfolders
3. Run validation first

**Fix**:
1. If folder is empty, re-run extraction
2. If validation fails, resolve issues first
3. Try exporting again

## Performance Tips

### For Large Libraries (50+ VFX)

1. **Extract in batches**: 5-10 VFX per batch
   - Prevents long processing times
   - Easier to diagnose issues

2. **Use simpler material setups**: Fewer materials = faster cloning
   - Combine materials where possible
   - Reuse materials within a VFX

3. **Monitor Editor logs**:
   - Check Console for performance warnings
   - Look for missing asset errors

4. **Asset database optimization**:
   - Don't interrupt extraction
   - Close other panels during extraction
   - Wait for "Asset database refresh" message

### Typical Performance Times

| Operation | Time |
|-----------|------|
| Single VFX scan | 100-500ms |
| Material clone | 50-100ms per material |
| Prefab extraction | 200-1000ms per prefab |
| Library validation | 500-2000ms total |
| Package export | 1-10 seconds |

## Best Practices

1. ✅ **Always scan before extracting**
   - Identifies dependencies and issues
   - Shows shared resources

2. ✅ **Always validate after extracting**
   - Catches reference errors
   - Verifies integrity

3. ✅ **Organize source library first**
   - Use logical folder names
   - Clean up unused assets before extraction

4. ✅ **Keep manifest intact**
   - Don't delete VFXManifest.json
   - Enables repeat extraction

5. ✅ **Test in another project**
   - Export and import in clean project
   - Verify all references resolve
   - Confirm VFX behavior

6. ❌ **Don't manually edit output folder**
   - Don't rename VFX folders
   - Don't move assets around
   - Don't delete manifest

7. ❌ **Don't modify source packages**
   - Tool preserves them read-only
   - Any changes would break re-extraction

## Success Indicators

After extraction, you should see:

✅ Output folder structure created
✅ All prefabs copied to `Prefabs/` folders
✅ All materials cloned to `Materials/` folders
✅ Shared textures/shaders in `Shared/`
✅ VFXManifest.json created
✅ Validation reports no errors
✅ Prefabs load in Inspector
✅ Materials display correctly
✅ Package exports without errors

If all indicators are present, extraction was successful! 🎉
