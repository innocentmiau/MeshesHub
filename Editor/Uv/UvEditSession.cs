using System;
using System.Collections.Generic;
using MeshesHub.Meshes;
using UnityEngine;
using UnityEngine.Rendering;

namespace MeshesHub.Uv
{
    // The UVs of the selected faces, turned into something that can be pointed at and
    // dragged. This is Blender's UV editor with sync selection off: what shows up in UV
    // space is exactly the faces picked in the 3D view, and nothing else moves.
    //
    // A point here is one vertex of the mesh, because a vertex is the smallest thing
    // Unity lets a UV hang off. Two points can sit on the same spot, which is what a
    // sewn seam looks like, and the weld option decides whether picking one takes the
    // other along.
    //
    // Selection is kept as corner numbers rather than point numbers on purpose. Corners
    // are counted off the selected face list, so they survive the mesh being rebuilt
    // underneath, which is what happens the first time an edit needs vertices split.
    public class UvEditSession
    {

        private const float COINCIDENT_PRECISION = 100000f;

        private Mesh _mesh;
        private int _channel = -1;
        private bool _weld = true;

        private readonly List<Vector2> _uvs = new List<Vector2>();
        private readonly List<int> _gathered = new List<int>();
        private readonly HashSet<int> _selectedCorners = new HashSet<int>();

        private int[] _faceIndices = Array.Empty<int>();
        private int[] _cornerPoint = Array.Empty<int>();
        private int[] _pointVertex = Array.Empty<int>();
        private int[] _pointIsland = Array.Empty<int>();
        private bool[] _pointSelected = Array.Empty<bool>();
        private List<int>[] _pointCorners = Array.Empty<List<int>>();
        private UvEdge[] _edges = Array.Empty<UvEdge>();

        // Which points stand on which spot, thrown away whenever the UVs move. Looking
        // this up rather than scanning every point is what keeps clicking an island on a
        // dense mesh from being a search through everything twice over.
        private Dictionary<Vector2Int, List<int>> _spots;

        public Mesh Mesh => _mesh;
        public int Channel => _channel;
        public bool Weld => _weld;
        public int FaceCount => _faceIndices.Length;
        public int PointCount => _pointVertex.Length;
        public int EdgeCount => _edges.Length;
        public int IslandCount { get; private set; }

        // The channel has to actually be there. A mesh with nothing on UV3 would come up
        // as every point stacked on the origin, which says nothing and edits into a mess.
        public bool HasUvs => _mesh && _uvs.Count == _mesh.vertexCount;

        public bool HasSelection => _selectedCorners.Count > 0;

        public bool Matches(Mesh mesh, IReadOnlyList<int> selectedFaces, int channel, bool weld)
            => _mesh == mesh && _channel == channel && _weld == weld && SameFaces(selectedFaces);

        public void Rebuild(Mesh mesh, MeshFaces faces, IReadOnlyList<int> selectedFaces, int channel, bool weld)
        {
            bool sameFaces = SameFaces(selectedFaces);

            if (!sameFaces || channel != _channel)
                _selectedCorners.Clear();

            _mesh = mesh;
            _channel = channel;
            _weld = weld;

            _uvs.Clear();
            _faceIndices = Array.Empty<int>();
            _cornerPoint = Array.Empty<int>();
            _pointVertex = Array.Empty<int>();
            _pointIsland = Array.Empty<int>();
            _pointSelected = Array.Empty<bool>();
            _pointCorners = Array.Empty<List<int>>();
            _edges = Array.Empty<UvEdge>();
            _spots = null;
            IslandCount = 0;

            if (!mesh || faces == null || selectedFaces == null || selectedFaces.Count == 0) return;

            mesh.GetUVs(channel, _uvs);
            if (_uvs.Count != mesh.vertexCount) return;

            BuildPoints(faces, selectedFaces);
            BuildIslands();
            BuildEdges();
            RefreshSelected();

            // A face picked in the 3D view arrives selected in here too, so the first
            // thing anyone tries, dragging what they just picked, works. Only for a face
            // list that actually changed: a mesh rebuilt underneath keeps its selection.
            if (!sameFaces)
                SelectAll();
        }

        public Vector2 PointUv(int point) => _uvs[_pointVertex[point]];

        public bool PointSelected(int point) => _pointSelected[point];

        public int IslandOf(int point) => _pointIsland[point];

        public int FacePoint(int face, int corner) => _cornerPoint[face * 3 + corner];

        public UvEdge Edge(int edge) => _edges[edge];

        public bool FaceSelected(int face)
            => _selectedCorners.Contains(face * 3) && _selectedCorners.Contains(face * 3 + 1)
                && _selectedCorners.Contains(face * 3 + 2);

        public bool EdgeSelected(int edge) => _pointSelected[_edges[edge].A] && _pointSelected[_edges[edge].B];

        public Vector2 FaceCenter(int face)
            => (PointUv(_cornerPoint[face * 3]) + PointUv(_cornerPoint[face * 3 + 1])
                + PointUv(_cornerPoint[face * 3 + 2])) / 3f;

        // Faces whose three corners are all in, which are the ones a drag actually
        // carries. Given as mesh face numbers so the window can split them off the rest.
        public HashSet<int> MovingFaces()
        {
            HashSet<int> moving = new HashSet<int>();

            for (int face = 0; face < _faceIndices.Length; face++)
                if (FaceSelected(face))
                    moving.Add(_faceIndices[face]);

            return moving;
        }

        public Rect SelectionBounds()
        {
            bool started = false;
            float minU = 0f, minV = 0f, maxU = 0f, maxV = 0f;

            for (int point = 0; point < _pointVertex.Length; point++)
            {
                if (!_pointSelected[point]) continue;

                Vector2 uv = PointUv(point);

                if (!started)
                {
                    minU = uv.x;
                    maxU = uv.x;
                    minV = uv.y;
                    maxV = uv.y;
                    started = true;
                    continue;
                }

                minU = Mathf.Min(minU, uv.x);
                maxU = Mathf.Max(maxU, uv.x);
                minV = Mathf.Min(minV, uv.y);
                maxV = Mathf.Max(maxV, uv.y);
            }

            return started ? Rect.MinMaxRect(minU, minV, maxU, maxV) : new Rect(0f, 0f, 0f, 0f);
        }

        public Rect Bounds()
        {
            if (_pointVertex.Length == 0) return new Rect(0f, 0f, 1f, 1f);

            Vector2 first = PointUv(0);
            float minU = first.x, minV = first.y, maxU = first.x, maxV = first.y;

            for (int point = 1; point < _pointVertex.Length; point++)
            {
                Vector2 uv = PointUv(point);

                minU = Mathf.Min(minU, uv.x);
                maxU = Mathf.Max(maxU, uv.x);
                minV = Mathf.Min(minV, uv.y);
                maxV = Mathf.Max(maxV, uv.y);
            }

            return Rect.MinMaxRect(minU, minV, maxU, maxV);
        }

        public Vector2 Pivot()
        {
            Rect bounds = SelectionBounds();
            return bounds.center;
        }

        public void SelectPoint(int point, UvSelectMode mode)
        {
            Gather(point);
            Apply(mode);
        }

        public void SelectEdge(int edge, UvSelectMode mode)
        {
            _gathered.Clear();
            AddCorners(_edges[edge].A);
            AddCorners(_edges[edge].B);
            Apply(mode);
        }

        public void SelectFace(int face, UvSelectMode mode)
        {
            _gathered.Clear();

            for (int corner = 0; corner < 3; corner++)
                AddCorners(_cornerPoint[face * 3 + corner]);

            Apply(mode);
        }

        public void SelectIsland(int point, UvSelectMode mode)
        {
            int island = _pointIsland[point];
            _gathered.Clear();

            for (int other = 0; other < _pointVertex.Length; other++)
                if (_pointIsland[other] == island)
                    _gathered.AddRange(_pointCorners[other]);

            Apply(mode);
        }

        public void SelectAll()
        {
            _selectedCorners.Clear();

            for (int corner = 0; corner < _cornerPoint.Length; corner++)
                _selectedCorners.Add(corner);

            RefreshSelected();
        }

        public void ClearSelection()
        {
            _selectedCorners.Clear();
            RefreshSelected();
        }

        public void InvertSelection()
        {
            HashSet<int> before = new HashSet<int>(_selectedCorners);
            _selectedCorners.Clear();

            for (int corner = 0; corner < _cornerPoint.Length; corner++)
                if (!before.Contains(corner))
                    _selectedCorners.Add(corner);

            RefreshSelected();
        }

        // The rubber band. Faces and islands go by their middle, the way a rectangle
        // select over a dense layout is meant to feel.
        public void SelectInRect(Rect uvRect, UvElementMode element, UvSelectMode mode)
        {
            _gathered.Clear();

            switch (element)
            {
                case UvElementMode.FACE:
                    for (int face = 0; face < _faceIndices.Length; face++)
                        if (uvRect.Contains(FaceCenter(face)))
                            for (int corner = 0; corner < 3; corner++)
                                AddCorners(_cornerPoint[face * 3 + corner]);

                    break;

                case UvElementMode.ISLAND:
                    HashSet<int> islands = new HashSet<int>();

                    for (int point = 0; point < _pointVertex.Length; point++)
                        if (uvRect.Contains(PointUv(point)))
                            islands.Add(_pointIsland[point]);

                    for (int point = 0; point < _pointVertex.Length; point++)
                        if (islands.Contains(_pointIsland[point]))
                            _gathered.AddRange(_pointCorners[point]);

                    break;

                case UvElementMode.EDGE:
                    for (int edge = 0; edge < _edges.Length; edge++)
                    {
                        if (!uvRect.Contains(PointUv(_edges[edge].A))) continue;
                        if (!uvRect.Contains(PointUv(_edges[edge].B))) continue;

                        AddCorners(_edges[edge].A);
                        AddCorners(_edges[edge].B);
                    }

                    break;

                default:
                    for (int point = 0; point < _pointVertex.Length; point++)
                        if (uvRect.Contains(PointUv(point)))
                            AddCorners(point);

                    break;
            }

            Apply(mode);
        }

        public void Move(Vector2 delta)
        {
            for (int point = 0; point < _pointVertex.Length; point++)
                if (_pointSelected[point])
                    _uvs[_pointVertex[point]] += delta;

            Write();
        }

        public void Rotate(float degrees)
        {
            Vector2 pivot = Pivot();
            float radians = degrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);

            for (int point = 0; point < _pointVertex.Length; point++)
            {
                if (!_pointSelected[point]) continue;

                Vector2 centered = PointUv(point) - pivot;
                _uvs[_pointVertex[point]] = new Vector2(
                    centered.x * cos - centered.y * sin,
                    centered.x * sin + centered.y * cos) + pivot;
            }

            Write();
        }

        public void Scale(Vector2 factor)
        {
            Vector2 pivot = Pivot();

            for (int point = 0; point < _pointVertex.Length; point++)
            {
                if (!_pointSelected[point]) continue;

                Vector2 centered = PointUv(point) - pivot;
                _uvs[_pointVertex[point]] = new Vector2(centered.x * factor.x, centered.y * factor.y) + pivot;
            }

            Write();
        }

        // Lays what is selected into the 0 to 1 square without stretching it, which is
        // the answer to a projection that came out mostly off the texture.
        public void Fit()
        {
            Rect bounds = SelectionBounds();
            if (bounds.width <= 0f && bounds.height <= 0f) return;

            float extent = Mathf.Max(bounds.width, bounds.height);
            if (extent <= 0f) return;

            float scale = 1f / extent;
            Vector2 offset = new Vector2(.5f, .5f) - bounds.center * scale;

            for (int point = 0; point < _pointVertex.Length; point++)
                if (_pointSelected[point])
                    _uvs[_pointVertex[point]] = PointUv(point) * scale + offset;

            Write();
        }

        public void Snap(int divisions)
        {
            if (divisions <= 0) return;

            float step = 1f / divisions;

            for (int point = 0; point < _pointVertex.Length; point++)
            {
                if (!_pointSelected[point]) continue;

                Vector2 uv = PointUv(point);
                _uvs[_pointVertex[point]] = new Vector2(
                    Mathf.Round(uv.x / step) * step,
                    Mathf.Round(uv.y / step) * step);
            }

            Write();
        }

        // Tangents come off UV0, so a mesh whose UV0 has just been dragged around has
        // tangents pointing the wrong way until this runs. Once at the end of a drag
        // rather than on every mouse move.
        public void FinishEdit()
        {
            if (!_mesh || _channel != 0) return;
            if (!_mesh.HasVertexAttribute(VertexAttribute.Tangent)) return;

            _mesh.RecalculateTangents();
        }

        private void Write()
        {
            _spots = null;
            _mesh.SetUVs(_channel, _uvs);
        }

        private void BuildPoints(MeshFaces faces, IReadOnlyList<int> selectedFaces)
        {
            _faceIndices = new int[selectedFaces.Count];
            for (int face = 0; face < selectedFaces.Count; face++)
                _faceIndices[face] = selectedFaces[face];

            _cornerPoint = new int[selectedFaces.Count * 3];

            Dictionary<int, int> pointOfVertex = new Dictionary<int, int>();
            List<int> pointVertex = new List<int>();
            List<List<int>> pointCorners = new List<List<int>>();

            for (int face = 0; face < _faceIndices.Length; face++)
            {
                for (int corner = 0; corner < 3; corner++)
                {
                    int vertex = faces.Corner(_faceIndices[face], corner);

                    if (!pointOfVertex.TryGetValue(vertex, out int point))
                    {
                        point = pointVertex.Count;
                        pointOfVertex.Add(vertex, point);
                        pointVertex.Add(vertex);
                        pointCorners.Add(new List<int>());
                    }

                    int cornerId = face * 3 + corner;
                    _cornerPoint[cornerId] = point;
                    pointCorners[point].Add(cornerId);
                }
            }

            _pointVertex = pointVertex.ToArray();
            _pointCorners = pointCorners.ToArray();
            _pointSelected = new bool[_pointVertex.Length];
        }

        // An island is what reads as one piece in UV space: points held together by a
        // face, plus points that merely stand on the same spot, since a seam sewn back
        // together looks continuous and is expected to move as one.
        private void BuildIslands()
        {
            int[] parent = new int[_pointVertex.Length];
            for (int point = 0; point < parent.Length; point++)
                parent[point] = point;

            for (int face = 0; face < _faceIndices.Length; face++)
            {
                Union(parent, _cornerPoint[face * 3], _cornerPoint[face * 3 + 1]);
                Union(parent, _cornerPoint[face * 3], _cornerPoint[face * 3 + 2]);
            }

            Dictionary<Vector2Int, int> atSpot = new Dictionary<Vector2Int, int>();
            for (int point = 0; point < parent.Length; point++)
            {
                Vector2Int key = SpotKey(PointUv(point));

                if (atSpot.TryGetValue(key, out int first))
                {
                    Union(parent, first, point);
                    continue;
                }

                atSpot.Add(key, point);
            }

            _pointIsland = new int[parent.Length];
            Dictionary<int, int> numbered = new Dictionary<int, int>();

            for (int point = 0; point < parent.Length; point++)
            {
                int root = Find(parent, point);

                if (!numbered.TryGetValue(root, out int island))
                {
                    island = numbered.Count;
                    numbered.Add(root, island);
                }

                _pointIsland[point] = island;
            }

            IslandCount = numbered.Count;
        }

        private void BuildEdges()
        {
            HashSet<long> seen = new HashSet<long>();
            List<UvEdge> edges = new List<UvEdge>();

            for (int face = 0; face < _faceIndices.Length; face++)
            {
                for (int corner = 0; corner < 3; corner++)
                {
                    int a = _cornerPoint[face * 3 + corner];
                    int b = _cornerPoint[face * 3 + (corner + 1) % 3];

                    if (!seen.Add(MeshFaces.EdgeKey(a, b))) continue;

                    edges.Add(new UvEdge { A = a, B = b });
                }
            }

            _edges = edges.ToArray();
        }

        private void Gather(int point)
        {
            _gathered.Clear();
            AddCorners(point);
        }

        // With weld on, everything standing on this exact spot comes along. That is what
        // keeps an island in one piece when it is dragged across a sewn seam.
        private void AddCorners(int point)
        {
            if (!_weld)
            {
                _gathered.AddRange(_pointCorners[point]);
                return;
            }

            foreach (int other in Spots()[SpotKey(PointUv(point))])
                _gathered.AddRange(_pointCorners[other]);
        }

        private Dictionary<Vector2Int, List<int>> Spots()
        {
            if (_spots != null) return _spots;

            _spots = new Dictionary<Vector2Int, List<int>>();

            for (int point = 0; point < _pointVertex.Length; point++)
            {
                Vector2Int key = SpotKey(PointUv(point));

                if (!_spots.TryGetValue(key, out List<int> sharing))
                {
                    sharing = new List<int>();
                    _spots.Add(key, sharing);
                }

                sharing.Add(point);
            }

            return _spots;
        }

        private void Apply(UvSelectMode mode)
        {
            if (mode == UvSelectMode.SET)
                _selectedCorners.Clear();

            foreach (int corner in _gathered)
            {
                if (mode == UvSelectMode.REMOVE)
                    _selectedCorners.Remove(corner);
                else
                    _selectedCorners.Add(corner);
            }

            RefreshSelected();
        }

        private void RefreshSelected()
        {
            for (int point = 0; point < _pointSelected.Length; point++)
                _pointSelected[point] = false;

            foreach (int corner in _selectedCorners)
                if (corner >= 0 && corner < _cornerPoint.Length)
                    _pointSelected[_cornerPoint[corner]] = true;
        }

        private bool SameFaces(IReadOnlyList<int> selectedFaces)
        {
            int count = selectedFaces?.Count ?? 0;
            if (count != _faceIndices.Length) return false;

            for (int face = 0; face < count; face++)
                if (selectedFaces[face] != _faceIndices[face])
                    return false;

            return true;
        }

        private static Vector2Int SpotKey(Vector2 uv)
            => new Vector2Int(Mathf.RoundToInt(uv.x * COINCIDENT_PRECISION), Mathf.RoundToInt(uv.y * COINCIDENT_PRECISION));

        private static void Union(int[] parent, int a, int b)
        {
            int rootA = Find(parent, a);
            int rootB = Find(parent, b);

            if (rootA == rootB) return;

            parent[rootB] = rootA;
        }

        private static int Find(int[] parent, int point)
        {
            while (parent[point] != point)
            {
                parent[point] = parent[parent[point]];
                point = parent[point];
            }

            return point;
        }

        public struct UvEdge
        {

            public int A;
            public int B;
        }
    }
}
