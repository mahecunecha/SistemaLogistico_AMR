This file is a merged representation of a subset of the codebase, containing specifically included files and files not matching ignore patterns, combined into a single document by Repomix.
The content has been processed where comments have been removed, empty lines have been removed, content has been compressed (code blocks are separated by ⋮---- delimiter).

# File Summary

## Purpose
This file contains a packed representation of a subset of the repository's contents that is considered the most important context.
It is designed to be easily consumable by AI systems for analysis, code review,
or other automated processes.

## File Format
The content is organized as follows:
1. This summary section
2. Repository information
3. Directory structure
4. Repository files (if enabled)
5. Multiple file entries, each consisting of:
  a. A header with the file path (## File: path/to/file)
  b. The full contents of the file in a code block

## Usage Guidelines
- This file should be treated as read-only. Any changes should be made to the
  original repository files, not this packed version.
- When processing this file, use the file path to distinguish
  between different files in the repository.
- Be aware that this file may contain sensitive information. Handle it with
  the same level of security as you would the original repository.

## Notes
- Some files may have been excluded based on .gitignore rules and Repomix's configuration
- Binary files are not included in this packed representation. Please refer to the Repository Structure section for a complete list of file paths, including binary files
- Only files matching these patterns are included: Assets/Scripts/**/*.cs, Assets/**/*.json, manifiesto.json, Packages/manifest.json, ProjectSettings/ProjectVersion.txt
- Files matching these patterns are excluded: **/*.meta, **/Plugins/**, **/Funplay*/**, **/TextMesh Pro/**
- Files matching patterns in .gitignore are excluded
- Files matching default ignore patterns are excluded
- Code comments have been removed from supported file types
- Empty lines have been removed from all files
- Content has been compressed - code blocks are separated by ⋮---- delimiter
- Files are sorted by Git change count (files with more changes are at the bottom)

# Directory Structure
```
Assets/
  StreamingAssets/
    lote_260_pallets.json
    lote_30_pallets.json
    lote_450_pallets.json
    manifiesto.json
Packages/
  manifest.json
ProjectSettings/
  ProjectVersion.txt
```

# Files

## File: Assets/StreamingAssets/lote_260_pallets.json
```json
{
    "id_lote": "LOTE-ERP-260",
    "total_pallets": 260,
    "peso_total_kg": 221000,
    "pedidos": [
        {
            "id_pallet": "PAL-8491",
            "nombre_producto": "CRubia Aguila (Lata 330ml)",
            "codigo_sku": "AGU-RUB-330",
            "peso_kg": 850,
            "coordenada_bodega": "P1-C1-F1"
        },
        {
            "id_pallet": "PAL-8492",
            "nombre_producto": "CNegra ClubColombia (Botella 330ml)",
            "codigo_sku": "CLU-NEG-330",
            "peso_kg": 850,
            "coordenada_bodega": "P1-C2-F1"
        },
        {
            "id_pallet": "PAL-8493",
            "nombre_producto": "CEspecial Oktoberfest (Barril 50L)",
            "codigo_sku": "OKT-BAR-50L",
            "peso_kg": 920,
            "coordenada_bodega": "P2-C4-F1"
        }
    ]
}
```

## File: Assets/StreamingAssets/lote_30_pallets.json
```json
{
    "id_lote": "LOTE-ERP-030",
    "total_pallets": 30,
    "peso_total_kg": 25500,
    "pedidos": [
        {
            "id_pallet": "PAL-8491",
            "nombre_producto": "CRubia Aguila (Lata 330ml)",
            "codigo_sku": "AGU-RUB-330",
            "peso_kg": 850,
            "coordenada_bodega": "P1-C1-F1"
        },
        {
            "id_pallet": "PAL-8492",
            "nombre_producto": "CNegra ClubColombia (Botella 330ml)",
            "codigo_sku": "CLU-NEG-330",
            "peso_kg": 850,
            "coordenada_bodega": "P1-C2-F1"
        },
        {
            "id_pallet": "PAL-8493",
            "nombre_producto": "CEspecial Oktoberfest (Barril 50L)",
            "codigo_sku": "OKT-BAR-50L",
            "peso_kg": 920,
            "coordenada_bodega": "P2-C4-F1"
        }
    ]
}
```

## File: Assets/StreamingAssets/lote_450_pallets.json
```json
{
    "id_lote": "LOTE-ERP-450",
    "total_pallets": 450,
    "peso_total_kg": 382500,
    "pedidos": [
        {
            "id_pallet": "PAL-8491",
            "nombre_producto": "CRubia Aguila (Lata 330ml)",
            "codigo_sku": "AGU-RUB-330",
            "peso_kg": 850,
            "coordenada_bodega": "P1-C1-F1"
        },
        {
            "id_pallet": "PAL-8492",
            "nombre_producto": "CNegra ClubColombia (Botella 330ml)",
            "codigo_sku": "CLU-NEG-330",
            "peso_kg": 850,
            "coordenada_bodega": "P1-C2-F1"
        },
        {
            "id_pallet": "PAL-8493",
            "nombre_producto": "CEspecial Oktoberfest (Barril 50L)",
            "codigo_sku": "OKT-BAR-50L",
            "peso_kg": 920,
            "coordenada_bodega": "P2-C4-F1"
        }
    ]
}
```

## File: ProjectSettings/ProjectVersion.txt
```
m_EditorVersion: 2022.3.62f3
m_EditorVersionWithRevision: 2022.3.62f3 (96770f904ca7)
```

## File: Assets/StreamingAssets/manifiesto.json
```json
{
    "pedidos": [
        {
            "id_pallet": "PAL-8491",
            "nombre_producto": "CRubia Aguila (Lata 330ml)",
            "codigo_sku": "AGU-RUB-330",
            "peso_kg": 850,
            "coordenada_bodega": "P1-C1-F1"
        },
        {
            "id_pallet": "PAL-8492",
            "nombre_producto": "CNegra ClubColombia (Botella 330ml)",
            "codigo_sku": "CLU-NEG-330",
            "peso_kg": 850,
            "coordenada_bodega": "P1-C2-F1"
        },
        {
            "id_pallet": "PAL-8493",
            "nombre_producto": "CEspecial Oktoberfest (Barril 50L)",
            "codigo_sku": "OKT-BAR-50L",
            "peso_kg": 920,
            "coordenada_bodega": "P2-C4-F1"
        }
    ]
}
```

## File: Packages/manifest.json
```json
{
  "dependencies": {
    "com.gamebooom.unity.mcp": "https://github.com/FunplayAI/funplay-unity-mcp.git#v0.7.8",
    "com.unity.ai.navigation": "1.1.7",
    "com.unity.cinemachine": "3.1.7",
    "com.unity.ide.visualstudio": "2.0.29",
    "com.unity.inputsystem": "1.14.2",
    "com.unity.recorder": "4.0.3",
    "com.unity.render-pipelines.universal": "14.0.12",
    "com.unity.test-framework": "1.1.33",
    "com.unity.textmeshpro": "3.0.9",
    "com.unity.toolchain.linux-x86_64": "2.0.11",
    "com.unity.toolchain.win-x86_64-linux-x86_64": "2.0.11",
    "com.unity.ugui": "1.0.0",
    "com.unity.modules.ai": "1.0.0",
    "com.unity.modules.androidjni": "1.0.0",
    "com.unity.modules.animation": "1.0.0",
    "com.unity.modules.assetbundle": "1.0.0",
    "com.unity.modules.audio": "1.0.0",
    "com.unity.modules.cloth": "1.0.0",
    "com.unity.modules.director": "1.0.0",
    "com.unity.modules.imageconversion": "1.0.0",
    "com.unity.modules.imgui": "1.0.0",
    "com.unity.modules.jsonserialize": "1.0.0",
    "com.unity.modules.particlesystem": "1.0.0",
    "com.unity.modules.physics": "1.0.0",
    "com.unity.modules.physics2d": "1.0.0",
    "com.unity.modules.screencapture": "1.0.0",
    "com.unity.modules.terrain": "1.0.0",
    "com.unity.modules.terrainphysics": "1.0.0",
    "com.unity.modules.tilemap": "1.0.0",
    "com.unity.modules.ui": "1.0.0",
    "com.unity.modules.uielements": "1.0.0",
    "com.unity.modules.umbra": "1.0.0",
    "com.unity.modules.unityanalytics": "1.0.0",
    "com.unity.modules.unitywebrequest": "1.0.0",
    "com.unity.modules.unitywebrequestassetbundle": "1.0.0",
    "com.unity.modules.unitywebrequestaudio": "1.0.0",
    "com.unity.modules.unitywebrequesttexture": "1.0.0",
    "com.unity.modules.unitywebrequestwww": "1.0.0",
    "com.unity.modules.vehicles": "1.0.0",
    "com.unity.modules.video": "1.0.0",
    "com.unity.modules.vr": "1.0.0",
    "com.unity.modules.wind": "1.0.0",
    "com.unity.modules.xr": "1.0.0"
  }
}
```
