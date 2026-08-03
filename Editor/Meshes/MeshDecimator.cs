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

        public static Mesh Decimate(Mesh source, DecimateSettings settings)
        {
            if (!source) return null;

            MeshFaces faces = new MeshFaces(source);
            int[] welded = faces.Welded;

            int pointCount = 0;
            foreach (int point in welded)
                pointCount = Mathf.Max(pointCount, point + 1);

            if (pointCount == 0 || faces.FaceCount == 0) return null;

            Vector3[] positions = faces.Positions;
            Vector3[] points = new Vector3[pointCount];

            // The first vertex found standing on each point speaks for it. When a seam is
            // collapsed away, one of the sets of UVs that met there is the one that carries
            // on, and this is which one.
            int[] speaksFor = new int[pointCount];
            for (int point = 0; point < pointCount; point++)
                speaksFor[point] = -1;

            for (int vertex = 0; vertex < welded.Length; vertex++)
            {
                points[welded[vertex]] = positions[vertex];

                if (speaksFor[welded[vertex]] < 0)
                    speaksFor[welded[vertex]] = vertex;
            }

            int[] corners = new int[faces.FaceCount * 3];
            int[] subMeshOf = new int[faces.FaceCount];

            for (int face = 0; face < faces.FaceCount; face++)
            {
                subMeshOf[face] = faces.SubMeshOf(face);

                for (int at = 0; at < 3; at++)
                    corners[face * 3 + at] = welded[faces.Corner(face, at)];
            }

            DecimateOutcome outcome = Decimator.Run(points, corners, subMeshOf, settings);

            Mesh result = settings.weldOutput
                ? BuildWelded(source, faces, welded, outcome)
                : BuildKeepingVertices(source, faces, welded, outcome, speaksFor);

            if (!result) return null;

            if (settings.recalculateNormals)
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
        private static Mesh BuildKeepingVertices(Mesh source, MeshFaces faces, int[] welded,
            DecimateOutcome outcome, int[] speaksFor)
        {
            List<int> sourceIndices = new List<int>();
            int[] taken = new int[source.vertexCount];

            for (int vertex = 0; vertex < taken.Length; vertex++)
                taken[vertex] = -1;

            List<int>[] subMeshTriangles = new List<int>[faces.SubMeshCount];
            for (int subMesh = 0; subMesh < subMeshTriangles.Length; subMesh++)
                subMeshTriangles[subMesh] = new List<int>();

            for (int face = 0; face < faces.FaceCount; face++)
            {
                if (!outcome.FaceKept[face]) continue;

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
        private static Mesh BuildWelded(Mesh source, MeshFaces faces, int[] welded, DecimateOutcome outcome)
        {
            int[] taken = new int[outcome.Points.Length];
            for (int point = 0; point < taken.Length; point++)
                taken[point] = -1;

            List<Vector3> positions = new List<Vector3>();
            List<int>[] subMeshTriangles = new List<int>[faces.SubMeshCount];

            for (int subMesh = 0; subMesh < subMeshTriangles.Length; subMesh++)
                subMeshTriangles[subMesh] = new List<int>();

            for (int face = 0; face < faces.FaceCount; face++)
            {
                if (!outcome.FaceKept[face]) continue;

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
