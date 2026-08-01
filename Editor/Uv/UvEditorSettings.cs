using System;
using UnityEngine;

namespace MeshesHub.Uv
{
    // What a click in UV space picks up. The same four Blender offers, since anyone who
    // has laid out UVs before will reach for them in that order.
    public enum UvElementMode
    {
        VERTEX, EDGE, FACE, ISLAND
    }

    // What dragging a selection does.
    public enum UvTransformMode
    {
        MOVE, ROTATE, SCALE
    }

    public enum UvSelectMode
    {
        SET, ADD, REMOVE
    }

    [Serializable]
    public class UvEditorSettings
    {

        public UvElementMode element = UvElementMode.ISLAND;
        public UvTransformMode transform = UvTransformMode.MOVE;

        // Blender's sticky selection, on by default. Two UVs standing on the same spot
        // belong to different vertices, so without this a drag opens a hole along every
        // seam the moment an island is moved.
        public bool weld = true;

        public int gridDivisions = 8;

        // Left empty the panel shows the Preview Look material for the faces being
        // edited, and the bundled grid when there is no material either.
        public Texture background;
    }
}
