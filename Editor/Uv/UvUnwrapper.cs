using System.Collections.Generic;
using MeshesHub.Meshes;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace MeshesHub.Uv
{
    // The automatic unwraps, both of which come out of the xatlas implementation Unity
    // already ships behind the Unwrapping class. Nothing here talks to an external tool.
    public static class UvUnwrapper
    {

        // Cuts the mesh into islands and packs them. Pass null for selectedFaces to
        // unwrap everything. Returns null when Unity would not unwrap the geometry,
        // which it will not do for triangles it considers degenerate.
        public static Mesh Automatic(Mesh source, UvToolSettings settings, HashSet<int> selectedFaces)
        {
            List<int> includedFaces = IncludedFaces(source, selectedFaces);
            if (includedFaces.Count == 0) return null;

            // Unwrapping runs on a mesh holding only the faces being worked on. Vertices
            // are shared between those faces exactly as they were, because an unwrap that
            // could not tell which triangles touch would make an island out of each one.
            Mesh island = BuildIsland(source, includedFaces, out List<int> islandSources);
            Vector2[] perCorner = Unwrapping.GeneratePerTriangleUV(island, BuildParam(settings));
            Object.DestroyImmediate(island);

            if (perCorner == null || perCorner.Length != includedFaces.Count * 3) return null;

            List<Vector2> existing = new List<Vector2>();
            source.GetUVs(settings.channel, existing);
            bool hasExisting = existing.Count == source.vertexCount;

            HashSet<int> included = new HashSet<int>(includedFaces);
            Dictionary<int, int> unwrapOrder = new Dictionary<int, int>();
            for (int i = 0; i < includedFaces.Count; i++)
                unwrapOrder.Add(includedFaces[i], i);

            UvVertexClaimer claimer = new UvVertexClaimer();
            List<int>[] subMeshTriangles = new List<int>[source.subMeshCount];
            List<int> triangles = new List<int>();
            int face = 0;

            for (int subMesh = 0; subMesh < source.subMeshCount; subMesh++)
            {
                source.GetTriangles(triangles, subMesh);
                List<int> rebuilt = new List<int>(triangles.Count);

                for (int corner = 0; corner < triangles.Count; corner += 3, face++)
                {
                    bool unwrapped = included.Contains(face);
                    int slot = unwrapped ? unwrapOrder[face] : -1;

                    for (int offset = 0; offset < 3; offset++)
                    {
                        int vertex = triangles[corner + offset];
                        Vector2 uv = unwrapped
                            ? perCorner[slot * 3 + offset]
                            : hasExisting ? existing[vertex] : Vector2.zero;

                        rebuilt.Add(claimer.Claim(vertex, uv));
                    }
                }

                subMeshTriangles[subMesh] = rebuilt;
            }

            Mesh result = MeshRebuilder.Rebuild(source, claimer.SourceIndices, subMeshTriangles);
            result.SetUVs(settings.channel, claimer.Uvs);

            if (settings.channel == 0 && source.HasVertexAttribute(VertexAttribute.Tangent))
                result.RecalculateTangents();

            return result;
        }

        // Writes the lightmap set, which always means UV1. Always the whole mesh: a
        // lightmap set that covered only part of it would leave the rest unlit.
        public static Mesh Lightmap(Mesh source, UvToolSettings settings)
        {
            Mesh result = Object.Instantiate(source);
            result.name = source.name;

            Unwrapping.GenerateSecondaryUVSet(result, BuildParam(settings));
            return result;
        }

        private static List<int> IncludedFaces(Mesh source, HashSet<int> selectedFaces)
        {
            List<int> included = new List<int>();
            List<int> triangles = new List<int>();
            int face = 0;

            for (int subMesh = 0; subMesh < source.subMeshCount; subMesh++)
            {
                source.GetTriangles(triangles, subMesh);

                for (int corner = 0; corner < triangles.Count; corner += 3, face++)
                    if (selectedFaces == null || selectedFaces.Contains(face))
                        included.Add(face);
            }

            return included;
        }

        private static Mesh BuildIsland(Mesh source, List<int> includedFaces, out List<int> islandSources)
        {
            Vector3[] positions = source.vertices;
            Vector3[] normals = source.normals;
            bool hasNormals = normals.Length == positions.Length;

            Dictionary<int, int> claimed = new Dictionary<int, int>();
            islandSources = new List<int>();
            List<int> islandTriangles = new List<int>(includedFaces.Count * 3);

            int[] corners = FaceCorners(source);

            foreach (int face in includedFaces)
            {
                for (int offset = 0; offset < 3; offset++)
                {
                    int vertex = corners[face * 3 + offset];

                    if (!claimed.TryGetValue(vertex, out int mapped))
                    {
                        mapped = islandSources.Count;
                        claimed.Add(vertex, mapped);
                        islandSources.Add(vertex);
                    }

                    islandTriangles.Add(mapped);
                }
            }

            Mesh island = new Mesh();
            island.hideFlags = HideFlags.HideAndDontSave;
            island.indexFormat = islandSources.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;

            Vector3[] islandPositions = new Vector3[islandSources.Count];
            for (int i = 0; i < islandSources.Count; i++)
                islandPositions[i] = positions[islandSources[i]];

            island.vertices = islandPositions;

            if (hasNormals)
            {
                Vector3[] islandNormals = new Vector3[islandSources.Count];
                for (int i = 0; i < islandSources.Count; i++)
                    islandNormals[i] = normals[islandSources[i]];

                island.normals = islandNormals;
            }

            island.SetTriangles(islandTriangles, 0, false);
            island.RecalculateBounds();

            return island;
        }

        private static int[] FaceCorners(Mesh source)
        {
            List<int> corners = new List<int>();
            List<int> triangles = new List<int>();

            for (int subMesh = 0; subMesh < source.subMeshCount; subMesh++)
            {
                source.GetTriangles(triangles, subMesh);
                corners.AddRange(triangles);
            }

            return corners.ToArray();
        }

        // The importer shows the two error terms as percentages and the margin in pixels
        // of a 1024 map, while UnwrapParam wants all three as fractions. Converting here
        // keeps the numbers in the window the ones people already know.
        private static UnwrapParam BuildParam(UvToolSettings settings)
        {
            UnwrapParam.SetDefaults(out UnwrapParam unwrapParam);

            unwrapParam.hardAngle = settings.hardAngle;
            unwrapParam.angleError = settings.angleError / 100f;
            unwrapParam.areaError = settings.areaError / 100f;
            unwrapParam.packMargin = settings.packMargin / 1024f;

            return unwrapParam;
        }
    }
}
