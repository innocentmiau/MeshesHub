using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace MeshesHub.Meshes
{
    // Several meshes made into one. This was the first feature the package was asked for
    // and it is the one the rest of it feeds off: what comes out is an ordinary working
    // mesh, so the buried faces can be taken out of it and one set of UVs laid over the
    // whole thing before it is written out as an FBX.
    public static class MeshCombiner
    {

        // Above this many vertices the result needs the wide index buffer. Under it, the
        // narrow one is kept, since it is half the memory and every platform takes it.
        private const int NARROW_INDEX_LIMIT = 65535;

        // A mesh made out of the list and nothing else. Null when it could not be done, with
        // problem saying why in words worth showing.
        public static Mesh Combine(CombineSettings settings, out string problem)
            => Build(null, settings, out problem);

        // The list going into a mesh that is already open. It comes first and goes in
        // untouched, so its faces keep the numbers they had and a selection made before the
        // add still means what it did. The pivot is left where it is for the same reason:
        // moving it would shift everything that was already there.
        public static Mesh AddTo(Mesh open, CombineSettings settings, out string problem)
            => Build(open, settings, out problem);

        private static Mesh Build(Mesh open, CombineSettings settings, out string problem)
        {
            problem = null;

            if (settings.MeshCount == 0)
            {
                problem = "Nothing to combine. Drop some meshes in first.";
                return null;
            }

            List<CombineInstance> instances = new List<CombineInstance>();
            long vertexCount = 0;

            if (open)
            {
                vertexCount = open.vertexCount;

                for (int subMesh = 0; subMesh < open.subMeshCount; subMesh++)
                {
                    instances.Add(new CombineInstance
                    {
                        mesh = open,
                        subMeshIndex = subMesh,
                        transform = Matrix4x4.identity
                    });
                }
            }

            foreach (CombineEntry entry in settings.entries)
            {
                if (!entry.mesh) continue;

                Matrix4x4 placement = settings.place ? entry.Placement : Matrix4x4.identity;
                vertexCount += entry.mesh.vertexCount;

                // One instance per submesh rather than per mesh, so a source that came in
                // split by material can come out the same way.
                for (int subMesh = 0; subMesh < entry.mesh.subMeshCount; subMesh++)
                {
                    instances.Add(new CombineInstance
                    {
                        mesh = entry.mesh,
                        subMeshIndex = subMesh,
                        transform = placement
                    });
                }
            }

            Mesh result = new Mesh { name = "Combined" };

            // Set before the combine and never after: assigning the index format resets
            // the submesh count and throws the index buffer away with it.
            result.indexFormat = vertexCount > NARROW_INDEX_LIMIT ? IndexFormat.UInt32 : IndexFormat.UInt16;

            try
            {
                // Flattening is the recipe's business. Adding to a mesh never does it, or
                // the mesh that was open would lose the split it arrived with.
                result.CombineMeshes(instances.ToArray(), !open && settings.mergeSubMeshes, true);
            }
            catch (Exception exception)
            {
                UnityEngine.Object.DestroyImmediate(result);

                // A mesh with Read/Write off is the likely reason and the one worth naming,
                // since the fix is a checkbox on the model importer.
                problem = Unreadable(settings) ?? exception.Message;
                return null;
            }

            if (!open)
                MovePivot(result, settings.pivot);

            result.RecalculateBounds();

            return result;
        }

        // Blend shapes do not survive the combine, so it is worth saying so before the fact
        // rather than leaving them to be missed afterwards.
        public static bool AnyBlendShapes(CombineSettings settings)
        {
            foreach (CombineEntry entry in settings.entries)
                if (entry.mesh && entry.mesh.blendShapeCount > 0)
                    return true;

            return false;
        }

        private static void MovePivot(Mesh mesh, CombinePivot pivot)
        {
            if (pivot == CombinePivot.KEEP) return;

            Bounds bounds = mesh.bounds;
            Vector3 shift = pivot == CombinePivot.BOUNDS_BASE
                ? new Vector3(bounds.center.x, bounds.min.y, bounds.center.z)
                : bounds.center;

            if (shift == Vector3.zero) return;

            Vector3[] positions = mesh.vertices;

            for (int at = 0; at < positions.Length; at++)
                positions[at] -= shift;

            mesh.vertices = positions;
        }

        private static string Unreadable(CombineSettings settings)
        {
            StringBuilder names = new StringBuilder();

            foreach (CombineEntry entry in settings.entries)
            {
                if (!entry.mesh || entry.mesh.isReadable) continue;

                if (names.Length > 0)
                    names.Append(", ");

                names.Append(entry.mesh.name);
            }

            if (names.Length == 0) return null;

            return $"These meshes cannot be read: {names}.\n\nTurn on Read/Write Enabled on the model "
                + "importer for them, apply, and try again.";
        }
    }
}
