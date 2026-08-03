using System.Collections.Generic;
using UnityEngine;

namespace MeshesHub.Meshes
{
    // What a decimation left behind. Points are the welded positions, moved to wherever
    // their collapses put them; PointRemap says which surviving point each original one
    // ended up inside, following through however many collapses it took.
    public class DecimateOutcome
    {

        public Vector3[] Points { get; }
        public int[] PointRemap { get; }
        public bool[] FaceKept { get; }
        public int PointsLeft { get; }
        public int FacesLeft { get; }

        public DecimateOutcome(Vector3[] points, int[] pointRemap, bool[] faceKept, int pointsLeft, int facesLeft)
        {
            Points = points;
            PointRemap = pointRemap;
            FaceKept = faceKept;
            PointsLeft = pointsLeft;
            FacesLeft = facesLeft;
        }
    }

    // Quadric error edge collapse. Every edge is priced by what moving its two ends into one
    // point would cost, the cheapest is taken, the prices around it are worked out again, and
    // that repeats until the mesh is as small as it was asked to be. It keeps the shape far
    // better than dropping faces or snapping to a grid, because the price of a collapse is
    // the distance the surface would move, so flat areas go first and corners go last.
    //
    // No Mesh anywhere in here, deliberately, the same way SubMeshFiling has none: what goes
    // in is arrays of positions and corner indices, so the whole thing compiles and runs
    // under the shim harness outside Unity, which is the only way any of it gets tested.
    //
    // It works on welded points, never on vertices. An imported mesh splits a corner into one
    // vertex per face meeting there, and collapsing those would move one copy and leave the
    // others behind, opening the mesh along every seam it has.
    public class Decimator
    {

        // How hard a border plane pulls compared to the faces around it. This is a penalty
        // and not a lock, so the number decides how much the outline is allowed to drift,
        // and it drifts by about the reciprocal of it. Measured on a curved sheet with a
        // flat outline, over a span of two units: let go entirely the edge is dragged .128
        // in, at a thousand it is .0015, and from a hundred thousand it stops registering at
        // four decimal places. Higher still changes nothing and only crowds the solve, which
        // is already summing squared coordinates.
        private const double BORDER_WEIGHT = 100000d;

        // A collapse whose best point lands further than this many edge lengths from the
        // middle of the edge is taking the answer of a nearly singular solve seriously. That
        // is where spikes come from, so the ends of the edge are used instead.
        private const float BEST_POINT_REACH = 4f;

        private readonly Vector3[] _points;
        private readonly int[] _corners;
        private readonly int[] _subMeshOf;
        private readonly DecimateScope _scope;

        private readonly Quadric[] _quadrics;
        private readonly bool[] _pointAlive;
        private readonly int[] _remap;
        private readonly int[] _version;
        private readonly List<int>[] _facesOf;
        private readonly bool[] _faceAlive;

        private readonly List<Collapse> _heap = new List<Collapse>();
        // A set rather than a list. Late in a heavy reduction the point that keeps winning
        // has swallowed hundreds of others and carries their faces with it, and walking that
        // list to ask whether a neighbour is already in it turns the last stretch of the run
        // quadratic just as the neighbourhoods are at their largest.
        private readonly HashSet<int> _touched = new HashSet<int>();
        private readonly HashSet<(int, int, int)> _triangles = new HashSet<(int, int, int)>();

        private int _pointsLeft;
        private int _facesLeft;

        private int FaceCount => _subMeshOf.Length;

        private int PointCount => _points.Length;

        public static DecimateOutcome Run(Vector3[] points, int[] corners, int[] subMeshOf, DecimateSettings settings)
            => Run(points, corners, subMeshOf, settings, null);

        // selected is the faces the collapse may touch, or null for the whole mesh, which is
        // the same thing said the short way. Everything below reads the scope rather than the
        // set, so there is one path through here whichever it was.
        public static DecimateOutcome Run(Vector3[] points, int[] corners, int[] subMeshOf,
            DecimateSettings settings, HashSet<int> selected)
            => new Decimator(points, corners, subMeshOf, new DecimateScope(points, corners, subMeshOf, selected))
                .Reduce(settings);

        private Decimator(Vector3[] points, int[] corners, int[] subMeshOf, DecimateScope scope)
        {
            _scope = scope;
            // Copied, since collapsing moves them and the caller still needs the mesh it
            // handed over if the decimation is thrown away.
            _points = (Vector3[])points.Clone();
            _corners = (int[])corners.Clone();
            _subMeshOf = subMeshOf;

            _quadrics = new Quadric[PointCount];
            _pointAlive = new bool[PointCount];
            _remap = new int[PointCount];
            _version = new int[PointCount];
            _facesOf = new List<int>[PointCount];
            _faceAlive = new bool[FaceCount];

            for (int point = 0; point < PointCount; point++)
            {
                _remap[point] = point;
                _facesOf[point] = new List<int>();
            }

            for (int face = 0; face < FaceCount; face++)
                _faceAlive[face] = true;
        }

        private DecimateOutcome Reduce(DecimateSettings settings)
        {
            BuildFaces();
            BuildQuadrics(settings);
            BuildHeap();

            int targetFaces = settings.TargetFaces(_facesLeft);
            int targetPoints = settings.TargetPoints(_pointsLeft);

            while (_facesLeft > targetFaces || _pointsLeft > targetPoints)
            {
                if (!TryCheapestCollapse()) break;
            }

            return new DecimateOutcome(_points, FlattenedRemap(), _faceAlive, _pointsLeft, _facesLeft);
        }

        // A point nothing is standing on does not count towards the vertex target and must
        // not, or a mesh carrying loose vertices can never reach one. A face with no area
        // has no plane to build a quadric from, so the scope threw it out already rather than
        // letting it poison everything that touches it with a zero normal.
        //
        // The two counts are of what is inside the scope, never of the whole mesh. They are
        // what the target is measured against, and asking to keep half of a selection has to
        // mean half of that selection and not half of the model it was made on.
        private void BuildFaces()
        {
            for (int face = 0; face < FaceCount; face++)
            {
                _faceAlive[face] = _scope.FaceAlive(face);
                if (!_faceAlive[face]) continue;

                for (int at = 0; at < 3; at++)
                    _facesOf[_corners[face * 3 + at]].Add(face);

                if (_scope.FaceInside(face))
                    _facesLeft++;
            }

            for (int point = 0; point < PointCount; point++)
            {
                if (_facesOf[point].Count == 0) continue;

                // Alive means it exists and has faces on it. Whether it may be moved is the
                // scope's business and is asked separately, in Push.
                _pointAlive[point] = true;

                if (_scope.PointFree(point))
                    _pointsLeft++;
            }
        }

        // Only the faces inside the scope are worth pricing. A quadric is read in exactly one
        // place, when an edge with both ends free is priced, and a point touched by anything
        // outside the scope is not free, so every plane a face outside it would add lands on
        // a point nothing will ever ask about. On a small selection over a large model that
        // is the difference between one pass over the part being worked on and one over the
        // whole model.
        private void BuildQuadrics(DecimateSettings settings)
        {
            for (int face = 0; face < FaceCount; face++)
            {
                if (!_faceAlive[face] || !_scope.FaceInside(face)) continue;

                Vector3 corner = _points[_corners[face * 3]];
                Vector3 normal = Normal(face);
                double offset = -Vector3.Dot(normal, corner);

                // Weighted by area, so the plane of a big flat panel counts for more than
                // the plane of the sliver next to it and the panel keeps its shape.
                Quadric quadric = Quadric.FromPlane(normal.x, normal.y, normal.z, offset, Area(face));

                for (int at = 0; at < 3; at++)
                    _quadrics[_corners[face * 3 + at]] += quadric;
            }

            AddEdgeConstraints(settings);
        }

        // Edges that are not simply between two faces of the same material get a plane of
        // their own, standing up out of the surface along the edge. Nothing stops a border
        // vertex sliding along its own outline otherwise, and an outline that crawls inwards
        // is the most visible thing a decimator can do to a mesh.
        private void AddEdgeConstraints(DecimateSettings settings)
        {
            if (!settings.keepBorders && !settings.keepSeams) return;

            Dictionary<long, EdgeUse> uses = new Dictionary<long, EdgeUse>();

            for (int face = 0; face < FaceCount; face++)
            {
                // Same reasoning as the quadrics. An edge with both ends free is shared only
                // by faces inside the scope, so leaving the rest out cannot change how many
                // faces any edge that matters here is counted as having.
                if (!_faceAlive[face] || !_scope.FaceInside(face)) continue;

                for (int at = 0; at < 3; at++)
                {
                    int from = _corners[face * 3 + at];
                    int to = _corners[face * 3 + (at + 1) % 3];
                    long key = EdgeKey(from, to);

                    if (!uses.TryGetValue(key, out EdgeUse use))
                    {
                        uses.Add(key, new EdgeUse { From = from, To = to, Face = face, Count = 1, SubMesh = _subMeshOf[face] });
                        continue;
                    }

                    use.Count++;
                    use.Seam |= _subMeshOf[face] != use.SubMesh;
                    uses[key] = use;
                }
            }

            foreach (EdgeUse use in uses.Values)
            {
                // Anything not shared by exactly two faces is an edge of the mesh as far as
                // this is concerned, which takes in both an open border and the awkward
                // places where three faces meet along one line.
                bool border = use.Count != 2;

                if (border && !settings.keepBorders) continue;
                if (!border && !(use.Seam && settings.keepSeams)) continue;

                Constrain(use);
            }
        }

        private void Constrain(EdgeUse use)
        {
            Vector3 along = _points[use.To] - _points[use.From];
            float length = along.magnitude;

            if (length <= 0f) return;

            // Perpendicular to the face and containing the edge, so the penalty is for
            // moving off the line rather than for moving along it.
            Vector3 normal = Vector3.Cross(along / length, Normal(use.Face));
            float size = normal.magnitude;

            if (size <= 0f) return;

            normal /= size;
            double offset = -Vector3.Dot(normal, _points[use.From]);
            Quadric quadric = Quadric.FromPlane(normal.x, normal.y, normal.z, offset, BORDER_WEIGHT * length * length);

            _quadrics[use.From] += quadric;
            _quadrics[use.To] += quadric;
        }

        private void BuildHeap()
        {
            HashSet<long> seen = new HashSet<long>();

            for (int face = 0; face < FaceCount; face++)
            {
                if (!_faceAlive[face] || !_scope.FaceInside(face)) continue;

                for (int at = 0; at < 3; at++)
                {
                    int from = _corners[face * 3 + at];
                    int to = _corners[face * 3 + (at + 1) % 3];

                    if (seen.Add(EdgeKey(from, to)))
                        Push(from, to);
                }
            }
        }

        private bool TryCheapestCollapse()
        {
            while (_heap.Count > 0)
            {
                Collapse cheapest = Pop();

                // Stale. Either an end has already been swallowed by something else, or its
                // quadric has grown since this price was worked out, so the price is a lie.
                // Cheaper to leave these in the heap and drop them here than to go and find
                // them every time something changes.
                if (!_pointAlive[cheapest.Into] || !_pointAlive[cheapest.From]) continue;
                if (_version[cheapest.Into] != cheapest.IntoVersion) continue;
                if (_version[cheapest.From] != cheapest.FromVersion) continue;

                if (WouldFold(cheapest.Into, cheapest.From, cheapest.Position)) continue;

                Apply(cheapest);
                return true;
            }

            return false;
        }

        // Every face that is not one of the two dying along this edge has to still face the
        // way it did, and no two of them may end up being the same triangle. A collapse that
        // turns one over is how a decimated mesh ends up with black patches and geometry
        // poking through itself, and it is always avoidable: there is another edge to take
        // instead.
        private bool WouldFold(int into, int from, Vector3 position)
        {
            if (Folds(_facesOf[into], into, from, position)) return true;
            if (Folds(_facesOf[from], into, from, position)) return true;

            return WouldDuplicate(into, from);
        }

        // Two faces landing on the same three points is a bag: a surface with no inside, no
        // volume and nothing to see. The turn test above cannot catch it, and the plainest
        // case is the last one that matters. Collapsing any edge of a tetrahedron leaves the
        // two faces that did not die standing on the same three points wound opposite ways,
        // and since the faces of a tetrahedron already sit at better than a right angle to
        // each other, the reversed one reads as having turned towards where it was rather
        // than away. So the test passes, the collapse is taken, and the next one empties the
        // mesh. Asking directly whether a triangle would be duplicated is what catches it.
        private bool WouldDuplicate(int into, int from)
        {
            _triangles.Clear();

            return Duplicates(_facesOf[into], into, from) || Duplicates(_facesOf[from], into, from);
        }

        private bool Duplicates(List<int> faces, int into, int from)
        {
            foreach (int face in faces)
            {
                if (!_faceAlive[face]) continue;

                int a = Lands(_corners[face * 3], into, from);
                int b = Lands(_corners[face * 3 + 1], into, from);
                int c = Lands(_corners[face * 3 + 2], into, from);

                // Dies in the collapse, so it cannot be a duplicate of anything.
                if (a == b || b == c || a == c) continue;

                // Wound either way it is the same triangle, so the three go in sorted.
                int low = Mathf.Min(a, Mathf.Min(b, c));
                int high = Mathf.Max(a, Mathf.Max(b, c));

                if (!_triangles.Add((low, a + b + c - low - high, high)))
                    return true;
            }

            return false;
        }

        private int Lands(int point, int into, int from) => point == from ? into : point;

        private bool Folds(List<int> faces, int into, int from, Vector3 position)
        {
            foreach (int face in faces)
            {
                if (!_faceAlive[face]) continue;

                int a = _corners[face * 3];
                int b = _corners[face * 3 + 1];
                int c = _corners[face * 3 + 2];

                bool holdsInto = a == into || b == into || c == into;
                bool holdsFrom = a == from || b == from || c == from;

                // Dies in the collapse, so which way it would have faced is nobody's
                // business.
                if (holdsInto && holdsFrom) continue;

                Vector3 first = Moved(a, into, from, position);
                Vector3 second = Moved(b, into, from, position);
                Vector3 third = Moved(c, into, from, position);

                Vector3 after = Vector3.Cross(second - first, third - first);

                // Collapsed to a line. Not a fold yet, but the next collapse to touch it
                // would be working off a normal that means nothing.
                if (after.sqrMagnitude <= 0f) return true;
                if (Vector3.Dot(after.normalized, Normal(face)) <= 0f) return true;
            }

            return false;
        }

        private Vector3 Moved(int point, int into, int from, Vector3 position)
            => point == into || point == from ? position : _points[point];

        private void Apply(Collapse collapse)
        {
            int into = collapse.Into;
            int from = collapse.From;

            _points[into] = collapse.Position;
            _quadrics[into] += _quadrics[from];
            _pointAlive[from] = false;
            _remap[from] = into;
            _pointsLeft--;

            foreach (int face in _facesOf[from])
            {
                if (!_faceAlive[face]) continue;

                bool held = false;

                for (int at = 0; at < 3; at++)
                {
                    if (_corners[face * 3 + at] == from)
                        _corners[face * 3 + at] = into;
                    else if (_corners[face * 3 + at] == into)
                        held = true;
                }

                // It had both ends of the edge, so it has just been folded shut.
                if (held)
                {
                    _faceAlive[face] = false;
                    _facesLeft--;
                    continue;
                }

                _facesOf[into].Add(face);
            }

            _facesOf[from].Clear();
            _version[into]++;

            Reprice(into);
        }

        // The point that survived has a different quadric and a different position, so every
        // edge leaving it is worth something else now. Its neighbours keep their own quadrics,
        // which is why only this one's version needs bumping.
        private void Reprice(int into)
        {
            List<int> faces = _facesOf[into];
            int kept = 0;

            _touched.Clear();

            for (int at = 0; at < faces.Count; at++)
            {
                int face = faces[at];
                if (!_faceAlive[face]) continue;

                faces[kept++] = face;

                for (int corner = 0; corner < 3; corner++)
                {
                    int point = _corners[face * 3 + corner];

                    if (point != into && _pointAlive[point])
                        _touched.Add(point);
                }
            }

            faces.RemoveRange(kept, faces.Count - kept);

            foreach (int point in _touched)
                Push(into, point);
        }

        private void Push(int first, int second)
        {
            if (first == second) return;
            if (!_pointAlive[first] || !_pointAlive[second]) return;

            // The one gate on the whole scoped feature. An edge with either end pinned is
            // never priced, so it can never be the cheapest thing available and can never be
            // taken, and nothing outside the scope is touched by anything downstream of here.
            if (!_scope.PointFree(first) || !_scope.PointFree(second)) return;

            Quadric merged = _quadrics[first] + _quadrics[second];
            Vector3 position = BestPoint(merged, first, second);

            Insert(new Collapse
            {
                Into = first,
                From = second,
                IntoVersion = _version[first],
                FromVersion = _version[second],
                Position = position,
                Error = merged.Error(position)
            });
        }

        private Vector3 BestPoint(Quadric merged, int first, int second)
        {
            Vector3 start = _points[first];
            Vector3 end = _points[second];
            Vector3 middle = (start + end) * .5f;

            if (merged.TryBestPoint(out Vector3 best))
            {
                float reach = Vector3.Distance(start, end) * BEST_POINT_REACH;

                if (reach <= 0f || Vector3.Distance(best, middle) <= reach)
                    return best;
            }

            double atStart = merged.Error(start);
            double atEnd = merged.Error(end);
            double atMiddle = merged.Error(middle);

            if (atStart <= atEnd && atStart <= atMiddle) return start;

            return atEnd <= atMiddle ? end : middle;
        }

        // Following the chain all the way down, so a point that was swallowed by a point that
        // was swallowed itself lands on whatever is actually left at the end of it.
        private int[] FlattenedRemap()
        {
            int[] flattened = new int[PointCount];

            for (int point = 0; point < PointCount; point++)
            {
                int landed = point;

                while (_remap[landed] != landed)
                    landed = _remap[landed];

                flattened[point] = landed;
            }

            return flattened;
        }

        private float Area(int face)
        {
            Vector3 a = _points[_corners[face * 3]];
            Vector3 b = _points[_corners[face * 3 + 1]];
            Vector3 c = _points[_corners[face * 3 + 2]];

            return Vector3.Cross(b - a, c - a).magnitude;
        }

        private Vector3 Normal(int face)
        {
            Vector3 a = _points[_corners[face * 3]];
            Vector3 b = _points[_corners[face * 3 + 1]];
            Vector3 c = _points[_corners[face * 3 + 2]];

            return Vector3.Cross(b - a, c - a).normalized;
        }

        private static long EdgeKey(int first, int second)
        {
            int low = Mathf.Min(first, second);
            int high = Mathf.Max(first, second);

            return ((long)low << 32) | (uint)high;
        }

        // A plain binary heap. A sorted list would be simpler and is quadratic on the number
        // of collapses, which on a hundred thousand faces is the difference between a second
        // and a coffee.
        private void Insert(Collapse collapse)
        {
            _heap.Add(collapse);

            int at = _heap.Count - 1;

            while (at > 0)
            {
                int parent = (at - 1) / 2;
                if (_heap[parent].Error <= _heap[at].Error) break;

                (_heap[parent], _heap[at]) = (_heap[at], _heap[parent]);
                at = parent;
            }
        }

        private Collapse Pop()
        {
            Collapse cheapest = _heap[0];
            int last = _heap.Count - 1;

            _heap[0] = _heap[last];
            _heap.RemoveAt(last);

            int at = 0;

            while (true)
            {
                int left = at * 2 + 1;
                int right = left + 1;
                int smallest = at;

                if (left < _heap.Count && _heap[left].Error < _heap[smallest].Error)
                    smallest = left;

                if (right < _heap.Count && _heap[right].Error < _heap[smallest].Error)
                    smallest = right;

                if (smallest == at) break;

                (_heap[smallest], _heap[at]) = (_heap[at], _heap[smallest]);
                at = smallest;
            }

            return cheapest;
        }

        private struct Collapse
        {
            public int Into;
            public int From;
            public int IntoVersion;
            public int FromVersion;
            public Vector3 Position;
            public double Error;
        }

        private struct EdgeUse
        {
            public int From;
            public int To;
            public int Face;
            public int Count;
            public int SubMesh;
            public bool Seam;
        }
    }
}
