using System.Collections.Generic;
using UnityEngine;

namespace MeshesHub.Meshes
{
    // A mesh flattened into a list of triangles addressed by a single index that runs
    // across every submesh, which is what a face selection needs in order to talk about
    // a face at all. Read once and kept until the mesh underneath it changes.
    public class MeshFaces
    {

        // Positions this close together are treated as the same point when working out
        // which faces touch. Imported meshes split vertices at every UV and normal seam,
        // so going by vertex index alone would leave a flat face looking disconnected.
        private const float WELD_PRECISION = 10000f;

        private Vector3[] _positions;
        private readonly int[] _corners;
        private readonly int[] _subMeshOf;

        private int[][] _neighbours;
        private int[] _welded;

        public int FaceCount => _subMeshOf.Length;
        public int SubMeshCount { get; }
        public Vector3[] Positions => _positions;

        // Counts up every time the vertices move under the same faces. Anything built out of
        // the positions, the selection overlays above all, watches this to know it has to be
        // built again without having to compare the arrays to find out.
        public int PositionVersion { get; private set; }

        // Vertices standing on the same point share one of these, whatever the mesh
        // split them into. Anything asking whether two faces touch has to go through
        // here rather than compare vertex indices.
        public int[] Welded => _welded ??= WeldedIndices();

        public MeshFaces(Mesh mesh)
        {
            _positions = mesh.vertices;
            SubMeshCount = mesh.subMeshCount;

            List<int> corners = new List<int>();
            List<int> subMeshOf = new List<int>();
            List<int> triangles = new List<int>();

            for (int subMesh = 0; subMesh < SubMeshCount; subMesh++)
            {
                mesh.GetTriangles(triangles, subMesh);
                corners.AddRange(triangles);

                for (int face = 0; face < triangles.Count / 3; face++)
                    subMeshOf.Add(subMesh);
            }

            _corners = corners.ToArray();
            _subMeshOf = subMeshOf.ToArray();
        }

        // The same faces with their vertices somewhere else, which is what a drag on the
        // handles leaves behind: the triangles are the same triangles, filed under the same
        // submeshes, and the vertices that were standing on one another still are, since a
        // move carries all of them together by design. So the face list stands and only its
        // copy of the positions is taken again.
        //
        // This is what makes dragging a big mesh affordable. Building a MeshFaces reads every
        // triangle of every submesh and copies every vertex, and the welded map behind it is
        // a pass over every vertex again; doing all of that on every mouse event of a drag,
        // which is what throwing the whole thing away amounted to, is most of the work in a
        // drag on anything large.
        //
        // False when the vertex count has changed, since then it is a different mesh and the
        // faces really do have to be read again.
        public bool Reposition(Vector3[] positions)
        {
            if (positions == null || positions.Length != _positions.Length) return false;

            _positions = positions;
            PositionVersion++;

            return true;
        }

        public int SubMeshOf(int face) => _subMeshOf[face];

        public int Corner(int face, int corner) => _corners[face * 3 + corner];

        public Vector3 Normal(int face)
        {
            Vector3 a = _positions[_corners[face * 3]];
            Vector3 b = _positions[_corners[face * 3 + 1]];
            Vector3 c = _positions[_corners[face * 3 + 2]];

            return Vector3.Cross(b - a, c - a).normalized;
        }

        public Vector3 Centroid(int face)
        {
            Vector3 a = _positions[_corners[face * 3]];
            Vector3 b = _positions[_corners[face * 3 + 1]];
            Vector3 c = _positions[_corners[face * 3 + 2]];

            return (a + b + c) / 3f;
        }

        // Faces sharing an edge, built the first time something asks for it.
        public int[] Neighbours(int face)
        {
            _neighbours ??= BuildNeighbours();
            return _neighbours[face];
        }

        public static long EdgeKey(int a, int b)
        {
            int low = Mathf.Min(a, b);
            int high = Mathf.Max(a, b);

            return ((long)low << 32) | (uint)high;
        }

        private int[][] BuildNeighbours()
        {
            int[] welded = Welded;
            Dictionary<long, List<int>> edgeToFaces = new Dictionary<long, List<int>>();

            for (int face = 0; face < FaceCount; face++)
            {
                for (int corner = 0; corner < 3; corner++)
                {
                    long edge = EdgeKey(welded[_corners[face * 3 + corner]],
                        welded[_corners[face * 3 + (corner + 1) % 3]]);

                    if (!edgeToFaces.TryGetValue(edge, out List<int> touching))
                    {
                        touching = new List<int>();
                        edgeToFaces.Add(edge, touching);
                    }

                    touching.Add(face);
                }
            }

            List<int>[] gathered = new List<int>[FaceCount];
            for (int face = 0; face < FaceCount; face++)
                gathered[face] = new List<int>();

            foreach (List<int> touching in edgeToFaces.Values)
            {
                if (touching.Count < 2) continue;

                foreach (int face in touching)
                    foreach (int other in touching)
                        if (other != face && !gathered[face].Contains(other))
                            gathered[face].Add(other);
            }

            int[][] result = new int[FaceCount][];
            for (int face = 0; face < FaceCount; face++)
                result[face] = gathered[face].ToArray();

            return result;
        }

        private int[] WeldedIndices()
        {
            Dictionary<Vector3Int, int> claimed = new Dictionary<Vector3Int, int>();
            int[] welded = new int[_positions.Length];

            for (int i = 0; i < _positions.Length; i++)
            {
                Vector3 position = _positions[i];
                Vector3Int key = new Vector3Int(
                    Mathf.RoundToInt(position.x * WELD_PRECISION),
                    Mathf.RoundToInt(position.y * WELD_PRECISION),
                    Mathf.RoundToInt(position.z * WELD_PRECISION));

                if (!claimed.TryGetValue(key, out int canonical))
                {
                    canonical = claimed.Count;
                    claimed.Add(key, canonical);
                }

                welded[i] = canonical;
            }

            return welded;
        }
    }
}
