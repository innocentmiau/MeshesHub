using System.Collections.Generic;
using UnityEngine;

namespace MeshesHub.Meshes
{
    // Which part of a mesh a decimation is allowed to touch, worked out once and read by both
    // the panel and the collapse itself. Sharing it is the point: the panel says up front how
    // much can be simplified and whether anything can be at all, and if it worked that out any
    // other way than the run does it would eventually promise something the run would not do.
    //
    // Nothing is selected is not a case in here. The whole mesh is every face selected, so the
    // scoped path and the plain one are the same path with a different answer to one question.
    // No Mesh anywhere, so it runs under the shim harness with everything else.
    public class DecimateScope
    {

        private readonly bool[] _faceAlive;
        private readonly bool[] _faceInside;
        private readonly bool[] _pointFree;

        // Faces the collapse is allowed to change, ignoring the ones with no area to them.
        public int Faces { get; }

        // Points it is allowed to move, which is fewer than the points those faces stand on:
        // see PointFree.
        public int Points { get; }

        // Whether there is a single edge in here worth trying. A handful of faces picked far
        // apart from each other has none, and saying so is much better than a button that
        // looks like it did nothing.
        public bool AnyCollapsible { get; }

        public bool FaceAlive(int face) => _faceAlive[face];

        public bool FaceInside(int face) => _faceInside[face];

        // A point may only move when every face standing on it is one this is allowed to
        // change. That one rule is what makes a scoped decimation safe: a collapse destroys
        // one end of an edge and reshapes every face touching either end, so if both ends are
        // free then every face involved is inside the scope, and nothing outside it can be
        // moved, reshaped or dropped. The ring of points around the edge of a selection is
        // therefore pinned, which is also what keeps the simplified part stitched to the rest
        // with no crack along the join.
        public bool PointFree(int point) => _pointFree[point];

        public DecimateScope(Vector3[] points, int[] corners, int[] subMeshOf, HashSet<int> selected)
        {
            int faceCount = subMeshOf.Length;

            _faceAlive = new bool[faceCount];
            _faceInside = new bool[faceCount];
            _pointFree = new bool[points.Length];

            bool[] used = new bool[points.Length];

            for (int point = 0; point < _pointFree.Length; point++)
                _pointFree[point] = true;

            int inside = 0;

            for (int face = 0; face < faceCount; face++)
            {
                int a = corners[face * 3];
                int b = corners[face * 3 + 1];
                int c = corners[face * 3 + 2];

                // The same test the collapse uses to throw a face out before it starts, so a
                // triangle with no area is not counted here as something that could be
                // simplified and then quietly ignored.
                if (a == b || b == c || a == c) continue;
                if (Vector3.Cross(points[b] - points[a], points[c] - points[a]).sqrMagnitude <= 0f) continue;

                _faceAlive[face] = true;
                _faceInside[face] = selected == null || selected.Contains(face);

                if (_faceInside[face])
                    inside++;

                for (int at = 0; at < 3; at++)
                {
                    int point = corners[face * 3 + at];
                    used[point] = true;

                    if (!_faceInside[face])
                        _pointFree[point] = false;
                }
            }

            Faces = inside;

            int free = 0;

            for (int point = 0; point < _pointFree.Length; point++)
            {
                if (!used[point])
                {
                    // Nothing stands on it, so it is not a point this could ever reduce and
                    // must not be counted towards a budget it can never reach.
                    _pointFree[point] = false;
                    continue;
                }

                if (_pointFree[point])
                    free++;
            }

            Points = free;
            AnyCollapsible = FindCollapsible(corners, faceCount);
        }

        // One edge with both ends free is all it takes. Only the faces inside the scope are
        // worth walking, since an edge with both ends free has none outside it by definition.
        private bool FindCollapsible(int[] corners, int faceCount)
        {
            for (int face = 0; face < faceCount; face++)
            {
                if (!_faceAlive[face] || !_faceInside[face]) continue;

                for (int at = 0; at < 3; at++)
                {
                    int from = corners[face * 3 + at];
                    int to = corners[face * 3 + (at + 1) % 3];

                    if (from != to && _pointFree[from] && _pointFree[to]) return true;
                }
            }

            return false;
        }
    }
}
