using System.Collections.Generic;
using MeshesHub.Meshes;
using UnityEngine;

namespace MeshesHub.Uv
{
    // Blender keeps a UV per face corner, so moving one face there can never disturb the
    // face next to it. Unity keeps a UV per vertex, and an imported mesh happily hands
    // one vertex to a face that is selected and to a face that is not. Dragging that
    // vertex would drag a face nobody asked about, out of sight of the panel.
    //
    // So before the first edit the vertices sitting on that boundary are duplicated, the
    // selected side taking the copy. The mesh looks identical, keeps its face order and
    // keeps its face count, and from then on every UV edit is a write into an array.
    public static class UvIsolation
    {

        public static bool Needed(MeshFaces faces, HashSet<int> selectedFaces, int vertexCount)
        {
            if (selectedFaces == null || selectedFaces.Count == 0) return false;

            Mark(faces, selectedFaces, vertexCount, out bool[] usedBySelected, out bool[] usedByRest);

            for (int vertex = 0; vertex < vertexCount; vertex++)
                if (usedBySelected[vertex] && usedByRest[vertex])
                    return true;

            return false;
        }

        // Always returns a new mesh, the source is left alone.
        public static Mesh Isolate(Mesh source, MeshFaces faces, HashSet<int> selectedFaces)
        {
            int vertexCount = source.vertexCount;
            Mark(faces, selectedFaces, vertexCount, out bool[] usedBySelected, out bool[] usedByRest);

            List<int> sourceIndices = new List<int>(vertexCount);
            for (int vertex = 0; vertex < vertexCount; vertex++)
                sourceIndices.Add(vertex);

            int[] copyOf = new int[vertexCount];
            for (int vertex = 0; vertex < vertexCount; vertex++)
                copyOf[vertex] = -1;

            List<int>[] subMeshTriangles = new List<int>[source.subMeshCount];
            List<int> triangles = new List<int>();
            int face = 0;

            for (int subMesh = 0; subMesh < source.subMeshCount; subMesh++)
            {
                source.GetTriangles(triangles, subMesh);
                List<int> rebuilt = new List<int>(triangles.Count);

                for (int corner = 0; corner < triangles.Count; corner += 3, face++)
                {
                    bool selected = selectedFaces.Contains(face);

                    for (int offset = 0; offset < 3; offset++)
                    {
                        int vertex = triangles[corner + offset];

                        if (!selected || !usedByRest[vertex] || !usedBySelected[vertex])
                        {
                            rebuilt.Add(vertex);
                            continue;
                        }

                        if (copyOf[vertex] < 0)
                        {
                            copyOf[vertex] = sourceIndices.Count;
                            sourceIndices.Add(vertex);
                        }

                        rebuilt.Add(copyOf[vertex]);
                    }
                }

                subMeshTriangles[subMesh] = rebuilt;
            }

            return MeshRebuilder.Rebuild(source, sourceIndices, subMeshTriangles);
        }

        private static void Mark(MeshFaces faces, HashSet<int> selectedFaces, int vertexCount,
            out bool[] usedBySelected, out bool[] usedByRest)
        {
            usedBySelected = new bool[vertexCount];
            usedByRest = new bool[vertexCount];

            for (int face = 0; face < faces.FaceCount; face++)
            {
                bool selected = selectedFaces.Contains(face);

                for (int corner = 0; corner < 3; corner++)
                {
                    int vertex = faces.Corner(face, corner);

                    if (selected)
                        usedBySelected[vertex] = true;
                    else
                        usedByRest[vertex] = true;
                }
            }
        }
    }
}
