using System;
using System.Collections.Generic;

namespace MeshesHub.Meshes
{
    // Where everything ended up after faces were moved between submeshes. Both maps are old
    // number to new number, and a submesh that was left empty and dropped comes back as
    // minus one, so the materials picked for the others can be shuffled down with them.
    public struct Refiling
    {

        public int[] Faces;
        public int[] SubMeshes;
        public int SubMeshCount;

        public static Refiling Nothing => new Refiling();

        public bool Happened => Faces != null;
    }

    // Which submesh every face belongs to, worked out on its own so it can be run and
    // checked outside Unity. Nothing here touches a Mesh: it is index bookkeeping, and the
    // kind that is invisible until faces are clicked and the wrong ones light up.
    public static class SubMeshFiling
    {

        // Files every face where `destinationOf` says it now belongs, walking the submeshes
        // in order, and hands back where each face and each slot ended up.
        //
        // A face is numbered by where it sits in the triangle lists, so moving one renumbers
        // every face after it. Everything holding a face number, the selection above all,
        // has to come back through the map.
        //
        // A slot everything has moved out of goes, rather than staying on as a material with
        // nothing wearing it. Removal keeps its empty submeshes, because there the slots are
        // a fact about the mesh that arrived and dropping one would shift the materials under
        // it; here the whole point of the operation is which slot things are in, and a slot
        // nothing is in is one the window would show and the export would write for nobody.
        public static Refiling Plan(MeshFaces faces, int subMeshCount, Func<int, int> destinationOf,
            List<List<int>> triangles)
        {
            int faceCount = faces.FaceCount;
            int[] faceMap = new int[faceCount];
            int[] subMeshMap = new int[subMeshCount];

            triangles.Clear();
            int placed = 0;

            for (int subMesh = 0; subMesh < subMeshCount; subMesh++)
            {
                List<int> corners = new List<int>();

                for (int face = 0; face < faceCount; face++)
                {
                    if (destinationOf(face) != subMesh) continue;

                    corners.Add(faces.Corner(face, 0));
                    corners.Add(faces.Corner(face, 1));
                    corners.Add(faces.Corner(face, 2));

                    faceMap[face] = placed++;
                }

                if (corners.Count == 0)
                {
                    subMeshMap[subMesh] = -1;
                    continue;
                }

                subMeshMap[subMesh] = triangles.Count;
                triangles.Add(corners);
            }

            return new Refiling { Faces = faceMap, SubMeshes = subMeshMap, SubMeshCount = triangles.Count };
        }
    }
}
