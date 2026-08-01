using System;
using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    // One material slot per submesh, so the mesh can be looked at wearing what it will
    // actually wear. Judging a UV layout against flat grey is guesswork; judging it
    // against the texture that is going on it is not.
    public static class PreviewLookView
    {

        public static void Draw(Mesh mesh, ref Material[] materials)
        {
            int subMeshCount = mesh ? mesh.subMeshCount : 0;
            Resize(ref materials, subMeshCount);

            if (subMeshCount == 0)
            {
                EditorGUILayout.LabelField("This mesh has no submeshes.", EditorStyles.miniLabel);
                return;
            }

            for (int subMesh = 0; subMesh < subMeshCount; subMesh++)
            {
                materials[subMesh] = EditorGUILayout.ObjectField(
                    SlotLabel(subMeshCount, subMesh), materials[subMesh], typeof(Material), false) as Material;
            }

            EditorGUILayout.LabelField("Empty slots keep the plain shading.", EditorStyles.miniLabel);
        }

        private static string SlotLabel(int subMeshCount, int subMesh)
            => subMeshCount == 1 ? "Material" : $"Material {subMesh}";

        private static void Resize(ref Material[] materials, int subMeshCount)
        {
            if (materials != null && materials.Length == subMeshCount) return;

            Material[] resized = new Material[subMeshCount];

            if (materials != null)
            {
                int carried = Mathf.Min(materials.Length, subMeshCount);
                Array.Copy(materials, resized, carried);
            }

            materials = resized;
        }
    }
}
