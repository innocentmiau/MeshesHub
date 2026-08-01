using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MeshesHub.Meshes
{
    // Builds a new mesh whose vertices are picked out of a source mesh by index. Every
    // operation in this package needs that: projecting UVs splits vertices, deleting
    // faces drops them, and both have to carry every other stream along untouched or
    // the mesh quietly loses its colours, its other UV sets or its skinning.
    public static class MeshRebuilder
    {

        public const int UV_CHANNELS = 8;

        // sourceIndices maps each vertex of the result back to the vertex of the source
        // it was taken from, so the same source vertex may appear more than once.
        // subMeshTriangles are already indices into that new vertex list.
        public static Mesh Rebuild(Mesh source, List<int> sourceIndices, List<int>[] subMeshTriangles)
        {
            Mesh result = new Mesh();
            result.name = source.name;

            // Set before anything else: assigning indexFormat resets subMeshCount and
            // throws away the index buffer.
            result.indexFormat = sourceIndices.Count > 65535 ? IndexFormat.UInt32 : source.indexFormat;

            int sourceVertexCount = source.vertexCount;

            result.vertices = Pick(source.vertices, sourceIndices);

            Vector3[] normals = source.normals;
            if (normals.Length == sourceVertexCount)
                result.normals = Pick(normals, sourceIndices);

            Vector4[] tangents = source.tangents;
            if (tangents.Length == sourceVertexCount)
                result.tangents = Pick(tangents, sourceIndices);

            Color32[] colors = source.colors32;
            if (colors.Length == sourceVertexCount)
                result.colors32 = Pick(colors, sourceIndices);

            CopyUvChannels(source, result, sourceIndices);
            CopySkinning(source, result, sourceIndices);

            result.subMeshCount = subMeshTriangles.Length;
            for (int subMesh = 0; subMesh < subMeshTriangles.Length; subMesh++)
                result.SetTriangles(subMeshTriangles[subMesh], subMesh, false);

            CopyBlendShapes(source, result, sourceIndices);

            result.RecalculateBounds();
            return result;
        }

        // Splits every triangle into its own three vertices. What an automatic unwrap
        // hands back is one UV per corner rather than one per vertex, so the mesh has to
        // come apart before those UVs can be put on it.
        public static List<int> UnweldedIndices(Mesh source, out List<int>[] subMeshTriangles)
        {
            List<int> sourceIndices = new List<int>();
            subMeshTriangles = new List<int>[source.subMeshCount];

            List<int> triangles = new List<int>();
            for (int subMesh = 0; subMesh < source.subMeshCount; subMesh++)
            {
                source.GetTriangles(triangles, subMesh);
                List<int> rebuilt = new List<int>(triangles.Count);

                foreach (int corner in triangles)
                {
                    rebuilt.Add(sourceIndices.Count);
                    sourceIndices.Add(corner);
                }

                subMeshTriangles[subMesh] = rebuilt;
            }

            return sourceIndices;
        }

        private static void CopyUvChannels(Mesh source, Mesh result, List<int> sourceIndices)
        {
            for (int channel = 0; channel < UV_CHANNELS; channel++)
            {
                int dimension = source.GetVertexAttributeDimension((VertexAttribute)((int)VertexAttribute.TexCoord0 + channel));
                if (dimension == 0) continue;

                // Reading a 2D channel back as Vector4 and writing it out again would
                // widen it to four floats a vertex for nothing, so each channel is
                // carried at the width it already had.
                if (dimension == 2)
                {
                    List<Vector2> values = new List<Vector2>();
                    source.GetUVs(channel, values);
                    result.SetUVs(channel, Pick(values, sourceIndices));
                    continue;
                }

                if (dimension == 3)
                {
                    List<Vector3> values = new List<Vector3>();
                    source.GetUVs(channel, values);
                    result.SetUVs(channel, Pick(values, sourceIndices));
                    continue;
                }

                List<Vector4> wide = new List<Vector4>();
                source.GetUVs(channel, wide);
                result.SetUVs(channel, Pick(wide, sourceIndices));
            }
        }

        // Carried as the four influence form. A mesh authored with more influences per
        // vertex than that comes through as its four strongest, which is a real loss but
        // a visible and bounded one, and this tool is aimed at static geometry.
        private static void CopySkinning(Mesh source, Mesh result, List<int> sourceIndices)
        {
            BoneWeight[] boneWeights = source.boneWeights;
            if (boneWeights.Length != source.vertexCount) return;

            result.boneWeights = Pick(boneWeights, sourceIndices);
            result.bindposes = source.bindposes;
        }

        private static void CopyBlendShapes(Mesh source, Mesh result, List<int> sourceIndices)
        {
            int shapeCount = source.blendShapeCount;
            if (shapeCount == 0) return;

            int sourceVertexCount = source.vertexCount;
            Vector3[] deltaVertices = new Vector3[sourceVertexCount];
            Vector3[] deltaNormals = new Vector3[sourceVertexCount];
            Vector3[] deltaTangents = new Vector3[sourceVertexCount];

            for (int shape = 0; shape < shapeCount; shape++)
            {
                string shapeName = source.GetBlendShapeName(shape);
                int frameCount = source.GetBlendShapeFrameCount(shape);

                for (int frame = 0; frame < frameCount; frame++)
                {
                    source.GetBlendShapeFrameVertices(shape, frame, deltaVertices, deltaNormals, deltaTangents);
                    result.AddBlendShapeFrame(shapeName, source.GetBlendShapeFrameWeight(shape, frame),
                        Pick(deltaVertices, sourceIndices),
                        Pick(deltaNormals, sourceIndices),
                        Pick(deltaTangents, sourceIndices));
                }
            }
        }

        private static T[] Pick<T>(T[] values, List<int> sourceIndices)
        {
            T[] picked = new T[sourceIndices.Count];
            for (int i = 0; i < sourceIndices.Count; i++)
                picked[i] = values[sourceIndices[i]];

            return picked;
        }

        private static List<T> Pick<T>(List<T> values, List<int> sourceIndices)
        {
            List<T> picked = new List<T>(sourceIndices.Count);
            for (int i = 0; i < sourceIndices.Count; i++)
                picked.Add(values[sourceIndices[i]]);

            return picked;
        }
    }
}
