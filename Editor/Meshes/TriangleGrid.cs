using UnityEngine;

namespace MeshesHub.Meshes
{
    // The mesh's own triangles dropped into a uniform grid, so a ray can ask what stands
    // in its way without being measured against every triangle in the mesh. Built once
    // per search and thrown away with it.
    //
    // It only ever answers whether something is in the way, never what or how far, which
    // is all the hidden face search asks and is what lets a query stop dead at the first
    // triangle it meets instead of sorting out the nearest.
    public class TriangleGrid
    {

        // Cells to aim for per triangle. Above one, because the triangles of a model are
        // never spread evenly through its bounding box: they cluster, and a cluster lands
        // in a handful of cells however many cells there are. Paying for a few more cells
        // is far cheaper than measuring a ray against every triangle in the crowded ones.
        private const int CELLS_PER_FACE = 8;

        // Two flat arrays of ints each this long is the ceiling on what the grid costs in
        // memory, which a mesh would need well over half a million faces to reach.
        private const int MAX_CELLS = 2000000;

        private const int MAX_CELLS_PER_AXIS = 512;

        // Guards the division, nothing more. A triangle small enough to fall under this
        // is treated as missed, which can only ever leave a face counted visible.
        private const float PARALLEL_EPSILON = .000000000001f;

        private readonly MeshFaces _faces;
        private readonly Vector3[] _positions;

        private readonly Vector3 _min;
        private readonly Vector3 _size;
        private readonly Vector3 _cellSize;
        private readonly Vector3Int _cells;

        private readonly int[] _bucketStart;
        private readonly int[] _bucketFaces;

        // A triangle spanning several cells must not be measured twice by the same ray.
        // Stamping the visit number is cheaper than clearing a flag array once per ray.
        private readonly int[] _visited;
        private int _visit;

        public Vector3 Size => _size;

        public TriangleGrid(MeshFaces faces)
        {
            _faces = faces;
            _positions = faces.Positions;

            MeasureBounds(out _min, out Vector3 max);
            _size = max - _min;

            // A flat mesh has no thickness at all on one axis, and dividing by a cell size
            // of zero would put every boundary at infinity.
            Vector3 padding = _size * .001f + Vector3.one * .000001f;
            _min -= padding;
            _size += padding * 2f;

            _cells = Resolution(faces.FaceCount);
            _cellSize = new Vector3(_size.x / _cells.x, _size.y / _cells.y, _size.z / _cells.z);
            _visited = new int[faces.FaceCount];

            Fill(out _bucketStart, out _bucketFaces);
        }

        // True when something in the mesh stands between this point and the outside, going
        // that way. The face the ray came from is left out of it, since a ray leaving a
        // surface always starts a hair away from the surface it left.
        public bool Blocked(Vector3 origin, Vector3 direction, int ignoreFace)
        {
            if (direction.sqrMagnitude <= 0f) return false;
            if (!Entry(origin, direction, out float start)) return false;

            _visit++;

            Vector3Int cell = CellOf(origin + direction * start);

            int stepX = direction.x >= 0f ? 1 : -1;
            int stepY = direction.y >= 0f ? 1 : -1;
            int stepZ = direction.z >= 0f ? 1 : -1;

            float nextX = NextBoundary(origin.x, direction.x, _min.x, _cellSize.x, cell.x);
            float nextY = NextBoundary(origin.y, direction.y, _min.y, _cellSize.y, cell.y);
            float nextZ = NextBoundary(origin.z, direction.z, _min.z, _cellSize.z, cell.z);

            float acrossX = CellSpan(direction.x, _cellSize.x);
            float acrossY = CellSpan(direction.y, _cellSize.y);
            float acrossZ = CellSpan(direction.z, _cellSize.z);

            while (true)
            {
                if (BlockedIn(Index(cell.x, cell.y, cell.z), origin, direction, ignoreFace)) return true;

                // Step into whichever neighbouring cell the ray reaches first. Leaving the
                // grid on any side means it got out without meeting anything.
                if (nextX <= nextY && nextX <= nextZ)
                {
                    cell.x += stepX;
                    if (cell.x < 0 || cell.x >= _cells.x) return false;

                    nextX += acrossX;
                    continue;
                }

                if (nextY <= nextZ)
                {
                    cell.y += stepY;
                    if (cell.y < 0 || cell.y >= _cells.y) return false;

                    nextY += acrossY;
                    continue;
                }

                cell.z += stepZ;
                if (cell.z < 0 || cell.z >= _cells.z) return false;

                nextZ += acrossZ;
            }
        }

        private bool BlockedIn(int cell, Vector3 origin, Vector3 direction, int ignoreFace)
        {
            for (int at = _bucketStart[cell]; at < _bucketStart[cell + 1]; at++)
            {
                int face = _bucketFaces[at];

                if (face == ignoreFace) continue;
                if (_visited[face] == _visit) continue;

                _visited[face] = _visit;

                if (Hits(face, origin, direction)) return true;
            }

            return false;
        }

        // Moller Trumbore, taking a hit from either side. A face pointing away still
        // stands in the way of a ray trying to leave, and a wall is a wall whichever way
        // round it was built.
        private bool Hits(int face, Vector3 origin, Vector3 direction)
        {
            Vector3 corner = _positions[_faces.Corner(face, 0)];
            Vector3 edgeA = _positions[_faces.Corner(face, 1)] - corner;
            Vector3 edgeB = _positions[_faces.Corner(face, 2)] - corner;

            Vector3 across = Vector3.Cross(direction, edgeB);
            float determinant = Vector3.Dot(edgeA, across);

            if (determinant > -PARALLEL_EPSILON && determinant < PARALLEL_EPSILON) return false;

            float inverse = 1f / determinant;
            Vector3 fromCorner = origin - corner;

            float baryU = Vector3.Dot(fromCorner, across) * inverse;
            if (baryU < 0f || baryU > 1f) return false;

            Vector3 sideways = Vector3.Cross(fromCorner, edgeA);
            float baryV = Vector3.Dot(direction, sideways) * inverse;
            if (baryV < 0f || baryU + baryV > 1f) return false;

            // Behind the ray does not count, which is what keeps the surface the ray was
            // lifted off from blocking it.
            return Vector3.Dot(edgeB, sideways) * inverse > 0f;
        }

        // How far along the ray the grid begins. A ray starting inside begins at zero, and
        // one that never comes in at all is no ray of ours.
        private bool Entry(Vector3 origin, Vector3 direction, out float start)
        {
            start = 0f;
            float end = float.MaxValue;

            for (int axis = 0; axis < 3; axis++)
            {
                float from = _min[axis];
                float to = _min[axis] + _size[axis];
                float at = origin[axis];
                float along = direction[axis];

                if (along == 0f)
                {
                    if (at < from || at > to) return false;
                    continue;
                }

                float first = (from - at) / along;
                float second = (to - at) / along;

                if (first > second)
                    (first, second) = (second, first);

                start = Mathf.Max(start, first);
                end = Mathf.Min(end, second);

                if (start > end) return false;
            }

            return true;
        }

        // Cells are cubes, so the divisions fall where the mesh is long and do not pile up
        // across its short side. The count is worked back from the volume: pick the cell
        // size that would land the wanted number of cells in this bounding box, then take
        // as many of them as each axis holds.
        private Vector3Int Resolution(int faceCount)
        {
            float wanted = Mathf.Min(Mathf.Max(1, faceCount) * (float)CELLS_PER_FACE, MAX_CELLS);
            float volume = Mathf.Max(_size.x * _size.y * _size.z, .000000001f);
            float perUnit = Mathf.Pow(wanted / volume, 1f / 3f);

            return new Vector3Int(
                AxisCells(_size.x * perUnit),
                AxisCells(_size.y * perUnit),
                AxisCells(_size.z * perUnit));
        }

        private static int AxisCells(float wanted) => Mathf.Clamp(Mathf.RoundToInt(wanted), 1, MAX_CELLS_PER_AXIS);

        // Counted first and filled second, so the whole grid is two flat arrays instead of
        // a list per cell. A dense mesh has tens of thousands of cells and that many small
        // lists is most of the time the search would take.
        private void Fill(out int[] bucketStart, out int[] bucketFaces)
        {
            int cellCount = _cells.x * _cells.y * _cells.z;
            bucketStart = new int[cellCount + 1];

            for (int face = 0; face < _faces.FaceCount; face++)
            {
                CellRange(face, out Vector3Int from, out Vector3Int to);

                for (int z = from.z; z <= to.z; z++)
                    for (int y = from.y; y <= to.y; y++)
                        for (int x = from.x; x <= to.x; x++)
                            bucketStart[Index(x, y, z) + 1]++;
            }

            for (int cell = 0; cell < cellCount; cell++)
                bucketStart[cell + 1] += bucketStart[cell];

            bucketFaces = new int[bucketStart[cellCount]];
            int[] filled = new int[cellCount];

            for (int face = 0; face < _faces.FaceCount; face++)
            {
                CellRange(face, out Vector3Int from, out Vector3Int to);

                for (int z = from.z; z <= to.z; z++)
                    for (int y = from.y; y <= to.y; y++)
                        for (int x = from.x; x <= to.x; x++)
                        {
                            int cell = Index(x, y, z);
                            bucketFaces[bucketStart[cell] + filled[cell]] = face;
                            filled[cell]++;
                        }
            }
        }

        private void CellRange(int face, out Vector3Int from, out Vector3Int to)
        {
            Vector3 a = _positions[_faces.Corner(face, 0)];
            Vector3 b = _positions[_faces.Corner(face, 1)];
            Vector3 c = _positions[_faces.Corner(face, 2)];

            from = CellOf(Vector3.Min(a, Vector3.Min(b, c)));
            to = CellOf(Vector3.Max(a, Vector3.Max(b, c)));
        }

        private void MeasureBounds(out Vector3 min, out Vector3 max)
        {
            min = Vector3.zero;
            max = Vector3.zero;

            if (_faces.FaceCount == 0) return;

            min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            max = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            // Taken off the corners the faces actually use rather than off the whole
            // vertex array, so a vertex left over from an earlier edit and standing miles
            // away cannot stretch the grid around nothing.
            for (int face = 0; face < _faces.FaceCount; face++)
            {
                for (int corner = 0; corner < 3; corner++)
                {
                    Vector3 point = _positions[_faces.Corner(face, corner)];
                    min = Vector3.Min(min, point);
                    max = Vector3.Max(max, point);
                }
            }
        }

        private Vector3Int CellOf(Vector3 point)
            => new Vector3Int(
                Mathf.Clamp(Mathf.FloorToInt((point.x - _min.x) / _cellSize.x), 0, _cells.x - 1),
                Mathf.Clamp(Mathf.FloorToInt((point.y - _min.y) / _cellSize.y), 0, _cells.y - 1),
                Mathf.Clamp(Mathf.FloorToInt((point.z - _min.z) / _cellSize.z), 0, _cells.z - 1));

        private int Index(int x, int y, int z) => (z * _cells.y + y) * _cells.x + x;

        // Distance along the ray to the far side of the cell it is in. An axis the ray
        // does not move on is never the one that runs out first.
        private static float NextBoundary(float origin, float direction, float min, float cellSize, int cell)
        {
            if (direction == 0f) return float.MaxValue;

            float boundary = min + (direction > 0f ? cell + 1 : cell) * cellSize;
            return (boundary - origin) / direction;
        }

        private static float CellSpan(float direction, float cellSize)
            => direction == 0f ? float.MaxValue : Mathf.Abs(cellSize / direction);
    }
}
