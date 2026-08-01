using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeshesHub.Meshes
{
    // What an operation took out of the mesh, for the line shown afterwards.
    public struct RemovalReport
    {

        public int Faces;
        public int Vertices;

        public bool NothingHappened => Faces == 0 && Vertices == 0;
    }

    // Taking geometry out of a mesh. Every removal here goes through MeshRebuilder, so
    // the colours, the other UV sets, the skinning and the blend shapes come along rather
    // than being quietly dropped, and a vertex nothing points at any more leaves with the
    // faces that were pointing at it.
    public static class MeshSurgery
    {

        // Two corners closer together than this share of the mesh are the same point, and
        // the triangle strung between them has no surface to it. Kept relative because a
        // mesh authored in centimetres would otherwise have every triangle look degenerate.
        private const float DEGENERATE_SHARE = .000001f;

        // Null when the removal would have changed nothing, so the caller can say so
        // instead of pushing a step onto the history that puts back what is already there.
        public static Mesh RemoveFaces(Mesh source, HashSet<int> facesToRemove, out RemovalReport report)
            => Rebuild(source, facesToRemove, false, out report);

        // Puts those faces in that submesh, which is what a material slot is. A target one
        // past the end is a new slot.
        //
        // Nothing about the geometry changes: the vertices are where they were and so are
        // the triangles, only the list each triangle is filed under. Faces are numbered off
        // those lists though, so moving one renumbers them, which is what the maps that come
        // back are for.
        public static Refiling AssignSubMesh(Mesh mesh, MeshFaces faces, HashSet<int> moving, int target)
        {
            int subMeshCount = Mathf.Max(mesh.subMeshCount, target + 1);

            return Refile(mesh, faces, subMeshCount,
                face => moving.Contains(face) ? target : faces.SubMeshOf(face));
        }

        // Everything from that submesh onwards goes into the one named. This is what a mesh
        // added to the open one goes through: the piece that arrives wears what is already
        // on the mesh rather than bringing a slot of its own, which is one material, one
        // draw call, and an export that looks like the preview did.
        public static Refiling MergeSubMeshesFrom(Mesh mesh, MeshFaces faces, int from, int into)
        {
            if (from <= into || from >= mesh.subMeshCount) return Refiling.Nothing;

            return Refile(mesh, faces, from, face => faces.SubMeshOf(face) >= from ? into : faces.SubMeshOf(face));
        }

        // The filing itself is worked out in SubMeshFiling, which has no Mesh in it and can
        // be checked outside Unity. All that is left here is writing the lists out.
        private static Refiling Refile(Mesh mesh, MeshFaces faces, int subMeshCount, Func<int, int> destinationOf)
        {
            List<List<int>> triangles = new List<List<int>>();
            Refiling refiling = SubMeshFiling.Plan(faces, subMeshCount, destinationOf, triangles);

            mesh.subMeshCount = triangles.Count;

            for (int subMesh = 0; subMesh < triangles.Count; subMesh++)
                mesh.SetTriangles(triangles[subMesh], subMesh, false);

            return refiling;
        }

        // The tidy up pass: triangles with no area, and vertices left behind by whatever
        // took their faces away. An import or a hand edit leaves both, and neither shows
        // up in the view while both ride along in the file.
        public static Mesh CleanUp(Mesh source, out RemovalReport report)
            => Rebuild(source, null, true, out report);

        private static Mesh Rebuild(Mesh source, HashSet<int> facesToRemove, bool dropDegenerates, out RemovalReport report)
        {
            int vertexCount = source.vertexCount;
            Vector3[] positions = source.vertices;
            float tolerance = source.bounds.size.magnitude * DEGENERATE_SHARE;

            // Where each source vertex ended up in the result, or -1 while no face has
            // asked for it. A vertex no surviving face asks for is never given a place,
            // which is how the loose ones are dropped without a pass of their own.
            int[] newIndexOf = new int[vertexCount];
            for (int vertex = 0; vertex < vertexCount; vertex++)
                newIndexOf[vertex] = -1;

            List<int> sourceIndices = new List<int>(vertexCount);
            List<int>[] subMeshTriangles = new List<int>[source.subMeshCount];
            List<int> triangles = new List<int>();

            int face = 0;
            int removedFaces = 0;

            // Faces are numbered across the submeshes in this order everywhere else in the
            // package, so the walk has to be the same one or a selection would delete the
            // wrong triangles on any mesh with more than one material.
            for (int subMesh = 0; subMesh < source.subMeshCount; subMesh++)
            {
                source.GetTriangles(triangles, subMesh);
                List<int> kept = new List<int>(triangles.Count);

                for (int corner = 0; corner < triangles.Count; corner += 3, face++)
                {
                    if (facesToRemove?.Contains(face) ?? false)
                    {
                        removedFaces++;
                        continue;
                    }

                    if (dropDegenerates && IsDegenerate(positions, triangles[corner],
                            triangles[corner + 1], triangles[corner + 2], tolerance))
                    {
                        removedFaces++;
                        continue;
                    }

                    for (int offset = 0; offset < 3; offset++)
                    {
                        int vertex = triangles[corner + offset];

                        if (newIndexOf[vertex] < 0)
                        {
                            newIndexOf[vertex] = sourceIndices.Count;
                            sourceIndices.Add(vertex);
                        }

                        kept.Add(newIndexOf[vertex]);
                    }
                }

                // An emptied submesh is kept rather than folded away, so the material
                // slots of anything already wearing this mesh still line up.
                subMeshTriangles[subMesh] = kept;
            }

            report = new RemovalReport { Faces = removedFaces, Vertices = vertexCount - sourceIndices.Count };
            if (report.NothingHappened) return null;

            return MeshRebuilder.Rebuild(source, sourceIndices, subMeshTriangles);
        }

        private static bool IsDegenerate(Vector3[] positions, int a, int b, int c, float tolerance)
        {
            if (a == b || b == c || a == c) return true;

            return SamePoint(positions[a], positions[b], tolerance)
                || SamePoint(positions[b], positions[c], tolerance)
                || SamePoint(positions[a], positions[c], tolerance);
        }

        private static bool SamePoint(Vector3 a, Vector3 b, float tolerance)
            => (a - b).sqrMagnitude <= tolerance * tolerance;
    }
}
