using System.Collections.Generic;
using MeshesHub.Meshes;
using UnityEngine;
using UnityEngine.Rendering;

namespace MeshesHub.Uv
{
    // Projects UVs onto a mesh from a shape wrapped around it. This is the cheap answer
    // to a model that arrived with no UVs at all: a box projection is enough to get a
    // normal map and a roughness map reading on it, without a trip out to a modelling
    // package and back.
    public static class UvProjector
    {

        private static readonly Vector2 UV_CENTER = new Vector2(.5f, .5f);

        // Always returns a new mesh, the source is left alone. Pass null for selectedFaces
        // to project the whole mesh; otherwise only those faces are touched and every
        // other face keeps the UV it already had on this channel.
        public static Mesh Project(Mesh source, UvToolSettings settings, HashSet<int> selectedFaces)
        {
            Vector3[] positions = source.vertices;
            Bounds bounds = Fitted(source, positions, selectedFaces);

            bool angular = settings.mode == UvToolMode.CYLINDRICAL || settings.mode == UvToolMode.SPHERICAL;
            float[] rawU = angular ? AngularU(positions, bounds, settings.axis) : null;

            List<Vector2> existing = new List<Vector2>();
            source.GetUVs(settings.channel, existing);
            bool hasExisting = existing.Count == source.vertexCount;

            // One scale for every face rather than one per axis, so the texels stay the
            // same size all over. A long thin mesh then leaves its narrow sides short of
            // the edge of the texture, which is the right way round for a detail map.
            float extent = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (extent <= 0f) extent = 1f;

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
                    int a = triangles[corner];
                    int b = triangles[corner + 1];
                    int c = triangles[corner + 2];

                    if (selectedFaces != null && !selectedFaces.Contains(face))
                    {
                        rebuilt.Add(claimer.Claim(a, Existing(existing, hasExisting, a)));
                        rebuilt.Add(claimer.Claim(b, Existing(existing, hasExisting, b)));
                        rebuilt.Add(claimer.Claim(c, Existing(existing, hasExisting, c)));
                        continue;
                    }

                    TriangleKeys(settings, positions, rawU, a, b, c, out int keyA, out int keyB, out int keyC);

                    rebuilt.Add(claimer.Claim(a, Laid(settings, positions[a], bounds, extent, rawU, a, keyA)));
                    rebuilt.Add(claimer.Claim(b, Laid(settings, positions[b], bounds, extent, rawU, b, keyB)));
                    rebuilt.Add(claimer.Claim(c, Laid(settings, positions[c], bounds, extent, rawU, c, keyC)));
                }

                subMeshTriangles[subMesh] = rebuilt;
            }

            Mesh result = MeshRebuilder.Rebuild(source, claimer.SourceIndices, subMeshTriangles);
            result.SetUVs(settings.channel, claimer.Uvs);

            // Tangents are derived from UV0, so replacing that channel leaves whatever
            // the mesh already had pointing the wrong way. That shows up the moment a
            // normal map goes on it, which is the whole reason for laying UVs down.
            if (settings.channel == 0 && source.HasVertexAttribute(VertexAttribute.Tangent))
                result.RecalculateTangents();

            return result;
        }

        // Projecting a selection fits it to the part being worked on rather than to the
        // whole model, which is the point of selecting in the first place: one wall of a
        // building should fill its texture instead of taking up the sliver of the layout
        // that its share of the whole building would come to.
        private static Bounds Fitted(Mesh source, Vector3[] positions, HashSet<int> selectedFaces)
        {
            if (selectedFaces == null || selectedFaces.Count == 0) return source.bounds;

            bool started = false;
            Bounds bounds = new Bounds();
            List<int> triangles = new List<int>();
            int face = 0;

            for (int subMesh = 0; subMesh < source.subMeshCount; subMesh++)
            {
                source.GetTriangles(triangles, subMesh);

                for (int corner = 0; corner < triangles.Count; corner += 3, face++)
                {
                    if (!selectedFaces.Contains(face)) continue;

                    for (int offset = 0; offset < 3; offset++)
                    {
                        Vector3 position = positions[triangles[corner + offset]];

                        if (!started)
                        {
                            bounds = new Bounds(position, Vector3.zero);
                            started = true;
                            continue;
                        }

                        bounds.Encapsulate(position);
                    }
                }
            }

            return started ? bounds : source.bounds;
        }

        private static Vector2 Existing(List<Vector2> existing, bool hasExisting, int vertex)
            => hasExisting ? existing[vertex] : Vector2.zero;

        private static Vector2 Laid(UvToolSettings settings, Vector3 position, Bounds bounds, float extent,
            float[] rawU, int vertex, int key)
        {
            Vector2 uv = ProjectedUv(settings, position - bounds.center, extent, rawU?[vertex] ?? 0f, key);

            float radians = settings.rotation * Mathf.Deg2Rad;
            Vector2 centered = uv - UV_CENTER;
            Vector2 turned = new Vector2(
                centered.x * Mathf.Cos(radians) - centered.y * Mathf.Sin(radians),
                centered.x * Mathf.Sin(radians) + centered.y * Mathf.Cos(radians)) + UV_CENTER;

            return new Vector2(turned.x * settings.tiling.x + settings.offset.x,
                turned.y * settings.tiling.y + settings.offset.y);
        }

        private static void TriangleKeys(UvToolSettings settings, Vector3[] positions, float[] rawU,
            int a, int b, int c, out int keyA, out int keyB, out int keyC)
        {
            if (settings.mode == UvToolMode.BOX)
            {
                // The whole triangle goes on one face of the box, chosen by where it
                // faces, so a projected face never folds across two sides of the cube.
                int box = DominantFace(Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]));
                keyA = box;
                keyB = box;
                keyC = box;
                return;
            }

            if (rawU == null)
            {
                keyA = 0;
                keyB = 0;
                keyC = 0;
                return;
            }

            // A triangle straddling the wrap has corners at both ends of the 0 to 1
            // range, and read literally its UVs run backwards across the whole texture.
            // The corners on the low side get their own copy a full turn along instead.
            float min = Mathf.Min(rawU[a], Mathf.Min(rawU[b], rawU[c]));
            float max = Mathf.Max(rawU[a], Mathf.Max(rawU[b], rawU[c]));
            bool crossesSeam = max - min > .5f;

            keyA = crossesSeam && rawU[a] < .5f ? 1 : 0;
            keyB = crossesSeam && rawU[b] < .5f ? 1 : 0;
            keyC = crossesSeam && rawU[c] < .5f ? 1 : 0;
        }

        private static Vector2 ProjectedUv(UvToolSettings settings, Vector3 local, float extent, float rawU, int key)
        {
            switch (settings.mode)
            {
                case UvToolMode.BOX:
                    return BoxUv(local, extent, key);

                case UvToolMode.PLANAR:
                    return PlanarUv(local, extent, settings.axis);

                case UvToolMode.CYLINDRICAL:
                    return new Vector2(rawU + key, AlongAxis(local, settings.axis) / extent + .5f);

                default:
                    float radius = local.magnitude;
                    float lean = radius <= 0f ? 0f : Mathf.Clamp(AlongAxis(local, settings.axis) / radius, -1f, 1f);
                    return new Vector2(rawU + key, 1f - Mathf.Acos(lean) / Mathf.PI);
            }
        }

        // Six faces rather than three, so the two sides facing opposite ways along an
        // axis do not come out mirrored into each other.
        private static Vector2 BoxUv(Vector3 local, float extent, int face)
        {
            switch (face)
            {
                case 0: return new Vector2(-local.z, local.y) / extent + UV_CENTER;
                case 1: return new Vector2(local.z, local.y) / extent + UV_CENTER;
                case 2: return new Vector2(local.x, -local.z) / extent + UV_CENTER;
                case 3: return new Vector2(local.x, local.z) / extent + UV_CENTER;
                case 4: return new Vector2(local.x, local.y) / extent + UV_CENTER;
                default: return new Vector2(-local.x, local.y) / extent + UV_CENTER;
            }
        }

        private static Vector2 PlanarUv(Vector3 local, float extent, UvAxis axis)
        {
            switch (axis)
            {
                case UvAxis.X: return new Vector2(-local.z, local.y) / extent + UV_CENTER;
                case UvAxis.Y: return new Vector2(local.x, -local.z) / extent + UV_CENTER;
                default: return new Vector2(local.x, local.y) / extent + UV_CENTER;
            }
        }

        private static float[] AngularU(Vector3[] positions, Bounds bounds, UvAxis axis)
        {
            float[] rawU = new float[positions.Length];

            for (int i = 0; i < positions.Length; i++)
            {
                Vector2 around = AroundAxis(positions[i] - bounds.center, axis);
                rawU[i] = Mathf.Repeat(Mathf.Atan2(around.y, around.x) / (Mathf.PI * 2f) + .5f, 1f);
            }

            return rawU;
        }

        private static Vector2 AroundAxis(Vector3 local, UvAxis axis)
        {
            switch (axis)
            {
                case UvAxis.X: return new Vector2(local.y, local.z);
                case UvAxis.Y: return new Vector2(local.x, local.z);
                default: return new Vector2(local.x, local.y);
            }
        }

        private static float AlongAxis(Vector3 local, UvAxis axis)
        {
            switch (axis)
            {
                case UvAxis.X: return local.x;
                case UvAxis.Y: return local.y;
                default: return local.z;
            }
        }

        private static int DominantFace(Vector3 normal)
        {
            float x = Mathf.Abs(normal.x);
            float y = Mathf.Abs(normal.y);
            float z = Mathf.Abs(normal.z);

            if (x >= y && x >= z)
                return normal.x >= 0f ? 0 : 1;

            if (y >= z)
                return normal.y >= 0f ? 2 : 3;

            return normal.z >= 0f ? 4 : 5;
        }
    }
}
