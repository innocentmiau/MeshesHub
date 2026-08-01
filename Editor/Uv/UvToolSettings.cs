using System;
using UnityEngine;

namespace MeshesHub.Uv
{
    public enum UvToolMode
    {
        BOX, PLANAR, CYLINDRICAL, SPHERICAL, AUTOMATIC, LIGHTMAP
    }

    public enum UvAxis
    {
        X, Y, Z
    }

    [Serializable]
    public class UvToolSettings
    {

        public UvToolMode mode = UvToolMode.BOX;
        public UvAxis axis = UvAxis.Y;
        public int channel = 0;

        // Applied after the projection has been fitted into 0 to 1, so the defaults lay
        // the whole mesh out once across the texture and anything above 1 tiles it.
        public Vector2 tiling = Vector2.one;
        public Vector2 offset = Vector2.zero;
        public float rotation = 0f;

        // Only consulted when faces are actually selected. Lightmap UVs ignore it, since
        // a lightmap set covering part of a mesh would leave the rest unlit.
        public bool selectionOnly = true;

        public bool weld = true;

        // Unwrapping.UnwrapParam defaults, kept as plain fields because that struct is
        // not something Unity will serialize on a window.
        public float hardAngle = 88f;
        public float angleError = 8f;
        public float areaError = 15f;
        public float packMargin = 4f;

        public bool IsProjection => mode == UvToolMode.BOX || mode == UvToolMode.PLANAR
            || mode == UvToolMode.CYLINDRICAL || mode == UvToolMode.SPHERICAL;

        public bool UsesAxis => mode == UvToolMode.PLANAR || mode == UvToolMode.CYLINDRICAL
            || mode == UvToolMode.SPHERICAL;
    }
}
