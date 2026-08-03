using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeshesHub.Meshes
{
    // Which faces of the working mesh the next operation should touch. Kept as a list
    // rather than a set so it rides through a domain reload on the window, with the set
    // built beside it for the lookups that happen once per face while drawing.
    [Serializable]
    public class FaceSelection
    {

        [SerializeField] private List<int> faces = new List<int>();

        private HashSet<int> _lookup;
        private int _version;

        // Bumped on every change so the viewport knows when to rebuild its highlight.
        public int Version => _version;

        public int Count => faces.Count;

        public bool IsEmpty => faces.Count == 0;

        public IReadOnlyList<int> Faces => faces;

        public HashSet<int> Lookup
        {
            get
            {
                _lookup ??= new HashSet<int>(faces);
                return _lookup;
            }
        }

        public bool Contains(int face) => Lookup.Contains(face);

        public void Clear()
        {
            if (faces.Count == 0) return;

            faces.Clear();
            Changed();
        }

        public void Set(int face)
        {
            faces.Clear();
            faces.Add(face);
            Changed();
        }

        public void Add(int face)
        {
            if (Lookup.Contains(face)) return;

            faces.Add(face);
            Changed();
        }

        public void Remove(int face)
        {
            if (!Lookup.Contains(face)) return;

            faces.Remove(face);
            Changed();
        }

        public void Toggle(int face)
        {
            if (Lookup.Contains(face))
                Remove(face);
            else
                Add(face);
        }

        public void SelectAll(int faceCount)
        {
            faces.Clear();
            for (int face = 0; face < faceCount; face++)
                faces.Add(face);

            Changed();
        }

        public void Invert(int faceCount)
        {
            HashSet<int> before = Lookup;
            List<int> inverted = new List<int>(Mathf.Max(0, faceCount - faces.Count));

            for (int face = 0; face < faceCount; face++)
                if (!before.Contains(face))
                    inverted.Add(face);

            faces.Clear();
            faces.AddRange(inverted);
            Changed();
        }

        public void SelectSubMesh(MeshFaces meshFaces, int subMesh)
        {
            faces.Clear();

            for (int face = 0; face < meshFaces.FaceCount; face++)
                if (meshFaces.SubMeshOf(face) == subMesh)
                    faces.Add(face);

            Changed();
        }

        // Walks outward from what is already selected, crossing into a neighbour only
        // while the two faces are within the angle of each other. This is how a flat
        // side of a model gets picked from one click, since a flat side is many
        // triangles and nobody wants to click all of them.
        public void GrowCoplanar(MeshFaces meshFaces, float maxAngle)
        {
            if (faces.Count == 0) return;

            HashSet<int> reached = new HashSet<int>(faces);
            Queue<int> pending = new Queue<int>(faces);
            float minimumDot = Mathf.Cos(maxAngle * Mathf.Deg2Rad);

            while (pending.Count > 0)
            {
                int face = pending.Dequeue();
                Vector3 normal = meshFaces.Normal(face);

                foreach (int neighbour in meshFaces.Neighbours(face))
                {
                    if (reached.Contains(neighbour)) continue;
                    if (Vector3.Dot(normal, meshFaces.Normal(neighbour)) < minimumDot) continue;

                    reached.Add(neighbour);
                    pending.Enqueue(neighbour);
                }
            }

            faces.Clear();
            faces.AddRange(reached);
            Changed();
        }

        // Everything reachable from what is already picked by stepping from face to face
        // across shared edges, however sharply the surface turns on the way. One click on a
        // piece and this takes the whole of that piece.
        //
        // What counts as joined is what MeshFaces counts as joined, which is welded by
        // position and not by vertex index. So two shells modelled apart and combined into
        // one mesh stay apart here even where they touch, unless they actually share corners,
        // and a shell whose own vertices were split at a UV seam is still one piece. That is
        // the distinction that makes this worth having: it is the difference between "this
        // object" and "everything the click could reach".
        public void GrowConnected(MeshFaces meshFaces)
        {
            if (faces.Count == 0) return;

            HashSet<int> reached = new HashSet<int>(faces);
            Queue<int> pending = new Queue<int>(faces);

            while (pending.Count > 0)
            {
                foreach (int neighbour in meshFaces.Neighbours(pending.Dequeue()))
                {
                    if (!reached.Add(neighbour)) continue;

                    pending.Enqueue(neighbour);
                }
            }

            faces.Clear();
            faces.AddRange(reached);
            Changed();
        }

        // Every face pointing roughly the way a selected one does, connected or not.
        // Picks out all the sides of a building, or every upward face on a terrain slab.
        public void SelectSimilarFacing(MeshFaces meshFaces, float maxAngle)
        {
            if (faces.Count == 0) return;

            List<Vector3> wanted = new List<Vector3>();
            foreach (int face in faces)
                wanted.Add(meshFaces.Normal(face));

            float minimumDot = Mathf.Cos(maxAngle * Mathf.Deg2Rad);
            List<int> matched = new List<int>();

            for (int face = 0; face < meshFaces.FaceCount; face++)
            {
                Vector3 normal = meshFaces.Normal(face);

                foreach (Vector3 reference in wanted)
                {
                    if (Vector3.Dot(normal, reference) < minimumDot) continue;

                    matched.Add(face);
                    break;
                }
            }

            faces.Clear();
            faces.AddRange(matched);
            Changed();
        }

        // Put back exactly what was selected before, for a step back through the history.
        public void Restore(IReadOnlyList<int> restored)
        {
            faces.Clear();

            for (int face = 0; face < restored.Count; face++)
                faces.Add(restored[face]);

            Changed();
        }

        // Faces that no longer exist after an operation changed the triangle count have
        // to go, or the next operation would run against indices off the end.
        public void Prune(int faceCount)
        {
            int removed = faces.RemoveAll(face => face < 0 || face >= faceCount);
            if (removed == 0) return;

            Changed();
        }

        private void Changed()
        {
            _lookup = null;
            _version++;
        }
    }
}
