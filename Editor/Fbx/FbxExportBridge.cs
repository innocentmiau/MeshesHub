using MeshesHub.Output;
using UnityEditor;
using UnityEditor.Formats.Fbx.Exporter;
using UnityEngine;

namespace MeshesHub.Fbx
{
    // The only place in the package that names Unity's FBX Exporter. Its assembly is
    // constrained to the define that the exporter package brings with it, so when the
    // package is absent this whole assembly is skipped rather than failing to compile
    // on a reference it cannot resolve. That is what makes the exporter optional:
    // a version define alone supplies the symbol but not the assembly reference.
    [InitializeOnLoad]
    public static class FbxExportBridge
    {

        static FbxExportBridge()
        {
            MeshOutput.RegisterFbxExporter(Export);
        }

        private static void Export(GameObject source, string absolutePath)
        {
            ModelExporter.ExportObject(absolutePath, source);
        }
    }
}
