using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MeshesHub.Meshes
{
    // The Mesh side of a decimation. Everything that decides anything lives in Decimator,
    // which has no Mesh in it and can be run outside Unity; this is the part that turns a
    // mesh into points and corners on the way in and back into a mesh on the way out.
    public static class MeshDecimator
    {

        // What the panel needs to say how much of the mesh a decimation would touch and
        // whether it could touch anything at all, without doing one. The same class the
        // collapse itself is built on, so the two cannot come to different answers.
        public static DecimateScope Scope(Mesh source, HashSet<int> selected)
        {
            if (!Read(source, out MeshFaces _, out int[] _, out Vector3[] points,
                    out int[] corners, out int[] subMeshOf, out int[] _))
                return null;

            return new DecimateScope(points, corners, subMeshOf, selected);
        }

        // A mesh taken apart into the plain arrays everything below here works on. False when
        // there is nothing to work on at all.
        private static bool Read(Mesh source, out MeshFaces faces, out int[] welded, out Vector3[] points,
            out int[] corners, out int[] subMeshOf, out int[] speaksFor)
        {
            faces = null;
            welded = null;
            points = null;
            corners = null;
            subMeshOf = null;
            speaksFor = null;

            if (!source) return false;

            faces = new MeshFaces(source);
            welded = faces.Welded;

            int pointCount = 0;
            foreach (int point in welded)
                pointCount = Mathf.Max(pointCount, point + 1);

            if (pointCount == 0 || faces.FaceCount == 0) return false;

            Vector3[] positions = faces.Positions;
            points = new Vector3[pointCount];

            // The first vertex found standing on each point speaks for it. When a seam is
            // collapsed away, one of the sets of UVs that met there is the one that carries
            // on, and this is which one.
            speaksFor = new int[pointCount];
            for (int point = 0; point < pointCount; point++)
                speaksFor[point] = -1;

            for (int vertex = 0; vertex < welded.Length; vertex++)
            {
                points[welded[vertex]] = positions[vertex];

                if (speaksFor[welded[vertex]] < 0)
                    speaksFor[welded[vertex]] = vertex;
            }

            corners = new int[faces.FaceCount * 3];
            subMeshOf = new int[faces.FaceCount];

            for (int face = 0; face < faces.FaceCount; face++)
            {
                subMeshOf[face] = faces.SubMeshOf(face);

                for (int at = 0; at < 3; at++)
                    corners[face * 3 + at] = welded[faces.Corner(face, at)];
            }

            return true;
        }

        // Minus one is a face that did not survive, which is what everything reading the map
        // has to check first.
        private static int[] NoFacesYet(int faceCount)
        {
            int[] map = new int[faceCount];

            for (int face = 0; face < faceCount; face++)
                map[face] = -1;

            return map;
        }

        public static Mesh Decimate(Mesh source, DecimateSettings settings)
            => Decimate(source, settings, null, out int[] _);

        // selected is which faces may be touched, or null for all of them. faceMap says where
        // each face of the source ended up, or minus one for one that is gone, so a selection
        // can follow the mesh through instead of being thrown away: picking a part, simplifying
        // it, looking at it and simplifying it again is the whole point of scoping this, and
        // that is unusable if the selection dies on the first press.
        public static Mesh Decimate(Mesh source, DecimateSettings settings, HashSet<int> selected,
            out int[] faceMap)
        {
            faceMap = null;

            if (!Read(source, out MeshFaces faces, out int[] welded, out Vector3[] points,
                    out int[] corners, out int[] subMeshOf, out int[] speaksFor))
                return null;

            DecimateOutcome outcome = Decimator.Run(points, corners, subMeshOf, settings, selected);

            // WeldsOutput, not weldOutput: a scoped run can never take the welded path,
            // since that one rebuilds every vertex in the mesh with nothing on it and would
            // strip the UVs off faces that were deliberately left out of the selection.
            Mesh result = settings.WeldsOutput
                ? BuildWelded(source, faces, welded, outcome, out faceMap)
                : BuildKeepingVertices(source, faces, welded, outcome, speaksFor, out faceMap);

            if (!result) return null;

            // The welded path carries no normals at all, so there is nothing there for the
            // toggle to preserve and it has no say. Left to it, turning Recalculate Normals
            // off while dropping the UVs hands back a mesh with no normals whatsoever, which
            // draws solid black. No tangents on that path either: they are worked out from
            // the UVs, and it has none.
            if (settings.WeldsOutput)
            {
                result.RecalculateNormals();
            }
            else if (settings.recalculateNormals)
            {
                result.RecalculateNormals();
                result.RecalculateTangents();
            }

            result.RecalculateBounds();
            return result;
        }

        // Vertices that survived keep the vertex they were, so their UVs, colours, skinning
        // and blend shapes come through untouched. Only the ones whose point was swallowed
        // are moved onto whatever is speaking for the point that swallowed it.
        //
        // This is also what carries a scoped decimation's untouched half across: a point
        // outside the scope was never moved, so it maps to itself and the vertex standing on
        // it is handed over exactly as it arrived, every stream included. Nothing outside the
        // selection is recalculated, only copied.
        private static Mesh BuildKeepingVertices(Mesh source, MeshFaces faces, int[] welded,
            DecimateOutcome outcome, int[] speaksFor, out int[] faceMap)
        {
            List<int> sourceIndices = new List<int>();
            int[] taken = new int[source.vertexCount];

            for (int vertex = 0; vertex < taken.Length; vertex++)
                taken[vertex] = -1;

            List<int>[] subMeshTriangles = new List<int>[faces.SubMeshCount];
            for (int subMesh = 0; subMesh < subMeshTriangles.Length; subMesh++)
                subMeshTriangles[subMesh] = new List<int>();

            faceMap = NoFacesYet(faces.FaceCount);
            int kept = 0;

            for (int face = 0; face < faces.FaceCount; face++)
            {
                if (!outcome.FaceKept[face]) continue;

                // Faces are numbered submesh by submesh and the rebuild keeps them in that
                // order, so the number a surviving face comes out with is simply how many
                // survived ahead of it.
                faceMap[face] = kept++;

                List<int> triangles = subMeshTriangles[faces.SubMeshOf(face)];

                for (int at = 0; at < 3; at++)
                {
                    int vertex = faces.Corner(face, at);
                    int landed = outcome.PointRemap[welded[vertex]];

                    // Its own point is gone, so it wears whatever speaks for the one it
                    // ended up inside.
                    if (landed != welded[vertex])
                        vertex = speaksFor[landed];

                    if (taken[vertex] < 0)
                    {
                        taken[vertex] = sourceIndices.Count;
                        sourceIndices.Add(vertex);
                    }

                    triangles.Add(taken[vertex]);
                }
            }

            if (sourceIndices.Count == 0) return null;

            Mesh result = MeshRebuilder.Rebuild(source, sourceIndices, subMeshTriangles);

            // Rebuild took the positions the vertices had before any of this. Collapsing
            // moves them, so the moved ones go on afterwards.
            Vector3[] moved = new Vector3[sourceIndices.Count];
            for (int at = 0; at < sourceIndices.Count; at++)
                moved[at] = outcome.Points[outcome.PointRemap[welded[sourceIndices[at]]]];

            result.vertices = moved;
            return result;
        }

        // One vertex per point and nothing else on it. This is the collider shape: no UVs to
        // split a corner into three copies, so what the vertex count says is what PhysX will
        // be handed. Skinning and blend shapes do not come through, which is fine for what it
        // is for and is said in the panel.
        private static Mesh BuildWelded(Mesh source, MeshFaces faces, int[] welded, DecimateOutcome outcome,
            out int[] faceMap)
        {
            int[] taken = new int[outcome.Points.Length];
            for (int point = 0; point < taken.Length; point++)
                taken[point] = -1;

            List<Vector3> positions = new List<Vector3>();
            List<int>[] subMeshTriangles = new List<int>[faces.SubMeshCount];

            for (int subMesh = 0; subMesh < subMeshTriangles.Length; subMesh++)
                subMeshTriangles[subMesh] = new List<int>();

            faceMap = NoFacesYet(faces.FaceCount);
            int kept = 0;

            for (int face = 0; face < faces.FaceCount; face++)
            {
                if (!outcome.FaceKept[face]) continue;

                faceMap[face] = kept++;

                List<int> triangles = subMeshTriangles[faces.SubMeshOf(face)];

                for (int at = 0; at < 3; at++)
                {
                    int landed = outcome.PointRemap[welded[faces.Corner(face, at)]];

                    if (taken[landed] < 0)
                    {
                        taken[landed] = positions.Count;
                        positions.Add(outcome.Points[landed]);
                    }

                    triangles.Add(taken[landed]);
                }
            }

            if (positions.Count == 0) return null;

            Mesh result = new Mesh { name = source.name };
            result.indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            result.SetVertices(positions);
            result.subMeshCount = subMeshTriangles.Length;

            for (int subMesh = 0; subMesh < subMeshTriangles.Length; subMesh++)
                result.SetTriangles(subMeshTriangles[subMesh], subMesh, false);

            return result;
        }
    }
}
