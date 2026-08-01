using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeshesHub.Uv
{
    // Collects a UV for every triangle corner and turns that into a vertex list. Two
    // corners that came from the same original vertex share a vertex only when the UV
    // they were handed matches.
    //
    // That one rule covers everything the UV tools need: it splits a cube corner across
    // the faces it lands on, splits a cylinder down its seam, welds an automatic unwrap
    // back together, and stops faces left out of a selection from being dragged along by
    // the ones that were not. Distinct source vertices are never merged, so a hard edge
    // stays a hard edge.
    public class UvVertexClaimer
    {

        private const float PRECISION = 100000f;

        private readonly Dictionary<Key, int> _claimed = new Dictionary<Key, int>();

        public List<int> SourceIndices { get; } = new List<int>();
        public List<Vector2> Uvs { get; } = new List<Vector2>();

        public int Claim(int sourceVertex, Vector2 uv)
        {
            Key key = new Key(sourceVertex, uv);
            if (_claimed.TryGetValue(key, out int existing)) return existing;

            int created = SourceIndices.Count;
            _claimed.Add(key, created);
            SourceIndices.Add(sourceVertex);
            Uvs.Add(uv);

            return created;
        }

        private readonly struct Key : IEquatable<Key>
        {

            private readonly int _sourceVertex;
            private readonly int _u;
            private readonly int _v;

            public Key(int sourceVertex, Vector2 uv)
            {
                _sourceVertex = sourceVertex;
                _u = Mathf.RoundToInt(uv.x * PRECISION);
                _v = Mathf.RoundToInt(uv.y * PRECISION);
            }

            public bool Equals(Key other) => _sourceVertex == other._sourceVertex && _u == other._u && _v == other._v;

            public override bool Equals(object obj) => obj is Key other && Equals(other);

            public override int GetHashCode() => unchecked((_sourceVertex * 397 ^ _u) * 397 ^ _v);
        }
    }
}
