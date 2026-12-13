# VFX Package Builder - Quick Start Guide

## 🚀 Get Started in 2 Minutes

### Step 1: Open the Tool
In Unity Editor:
```
Menu: Window > VFX > VFX Package Builder
```

A floating window will appear on your screen.

### Step 2: Select Your VFX Prefab
1. In the **Project window**, find your VFX prefab (e.g., `Fire.prefab`)
2. Click to select it
3. In the **VFX Package Builder** window, click **"Refresh Selection from Project"**
4. You should see your prefab appear in the list

### Step 3: Scan Dependencies
1. Click the **"Scan Dependencies"** button
2. Wait 2-5 seconds
3. Review the results showing:
   - Total dependencies found
   - Materials to clone
   - Shared resources
   - Any warnings

### Step 4: Extract
1. Click **"Extract"** button
2. Confirm the dialog
3. Watch the Console for progress messages
4. Wait for completion (typically 5-30 seconds)

**What happens automatically:**
- ✓ Materials are cloned for your VFX
- ✓ Shared resources copied to `Shared/` folder
- ✓ Prefab copied and references updated
- ✓ Manifest created to track everything

### Step 5: Validate
1. Click **"Validate"** to check everything is correct
2. Console should show: **[RESULT] VALID ✓**
3. If errors appear, they'll be clearly listed

### Step 6: Export (Optional)
1. Click **"Export UnityPackage"**
2. Choose where to save your `.unitypackage` file
3. Done! You can now import this package in other projects

## 📁 Output Folder Structure

Your extracted VFX will be organized like this:

```
Assets/VFX_Library/
├── Fire/                          (your VFX folder)
│   ├── Prefabs/
│   │   └── Fire.prefab           (your prefab, remapped)
│   └── Materials/
│       └── Fire.mat              (cloned, editable)
│
└── Shared/                        (shared by all VFX)
    ├── Textures/
    │   └── [texture files]
    └── Shaders/
        └── [shader files]
```

## ⚠️ Common Pitfalls

| Issue | Fix |
|-------|-----|
| "No prefabs selected" | Select a .prefab file in Project first |
| "Scan failed" | Check Console for error messages; most are warnings only |
| Validation shows warnings | Usually harmless; only errors block export |
| Package export fails | Run Validate first to check integrity |

## ✅ Success Indicators

After extraction, you should see:

- ✓ Folder created: `Assets/VFX_Library/YourVFX/`
- ✓ Prefab copied to `Prefabs/` folder
- ✓ Material cloned to `Materials/` folder
- ✓ File: `Assets/VFX_Library/VFXManifest.json` exists
- ✓ Validation reports "VALID"
- ✓ Prefab loads in Inspector without errors

## 🔍 What Just Happened?

The tool:

1. **Scanned** your prefab for all dependencies
2. **Identified** which assets are unique to your VFX vs shared
3. **Cloned** your materials so you can edit independently
4. **Copied** textures/shaders to a shared folder
5. **Remapped** all references in the prefab
6. **Recorded** everything in a manifest for future extractions
7. **Validated** all references are correct

Your source assets are **completely untouched**.

## 📚 Want More Details?

- **Technical Architecture**: Read `IMPLEMENTATION_GUIDE.md`
- **Advanced Workflows**: See `USAGE_EXAMPLE.md`
- **Implementation Details**: Check `IMPLEMENTATION_SUMMARY.md`
- **Original Requirements**: Review `VFX_Package_Builder_README.md`

## 🎯 Typical Workflows

### Extract Multiple VFX in One Go
1. Select 3-5 VFX prefabs in Project (Ctrl+Click)
2. Refresh Selection
3. Click Scan and Extract
4. All extracted with shared resources automatically optimized

### Create Portable VFX Library
1. Extract all your VFX using the tool
2. Click "Export UnityPackage"
3. Save `MyVFXLibrary.unitypackage`
4. Share or archive the file
5. Import in any other project to use the VFX

### Edit Extracted Material
1. Navigate to `Assets/VFX_Library/YourVFX/Materials/`
2. Select the .mat file
3. Edit in Inspector (colors, textures, shader parameters)
4. Changes apply immediately to your VFX only
5. Other VFX unaffected (they have separate materials)

## ⏱️ Timing

| Operation | Time |
|-----------|------|
| Scan single VFX | 1-3 seconds |
| Extract single VFX | 2-10 seconds |
| Validate library | 1-5 seconds |
| Export package | 5-30 seconds |

## 🐛 Something Wrong?

Check the Console for detailed error messages:
- **Window > General > Console** (Ctrl+Shift+C)
- Messages are prefixed with `[VFX Package Builder]`
- Errors show what went wrong
- Warnings are informational

## 📖 Documentation Map

```
Your VFX Library Files:
├── VFX_Package_Builder_README.md      ← Original requirements
├── IMPLEMENTATION_GUIDE.md             ← Technical deep-dive
├── USAGE_EXAMPLE.md                    ← Practical examples
├── IMPLEMENTATION_SUMMARY.md           ← Feature overview
└── QUICK_START.md                      ← You are here!

Generated Library:
└── Assets/VFX_Library/
    ├── Fire/Prefabs/Fire.prefab       ← Your extracted VFX
    ├── Fire/Materials/Fire.mat        ← Cloned material
    ├── Shared/Textures/              ← Shared resources
    └── VFXManifest.json              ← Extraction metadata
```

## 🎉 You're Ready!

You now have everything you need to:
- Extract VFX prefabs from Asset Store packages
- Manage material dependencies independently
- Build portable VFX libraries
- Share VFX across projects via .unitypackage
- Maintain organized VFX asset structure

**Start by opening the tool and trying a single VFX extraction.**

Questions? Check the documentation files above or review Console output for error details.

Happy VFX building! 🚀
