using System;
using UnityEngine;

namespace MeshesHub.Meshes
{
    // Which handle is in the view, and what a typed amount in the panel means.
    public enum TransformMode
    {
        MOVE, ROTATE, SCALE
    }

    [Serializable]
    public class TransformSettings
    {

        public TransformMode mode = TransformMode.MOVE;

        // How far a drag jumps at a time while ctrl is held. Nothing rounds at zero, and
        // each of the three needs its own, since a quarter of a unit, fifteen degrees and a
        // tenth of a size are the same idea in three different measures.
        public float snap = .25f;
        public float angleSnap = 15f;
        public float scaleSnap = .1f;

        // Moving vertices leaves the faces around the moved ones stretched, and a stretched
        // face keeps the normal it had, which shades as though it never moved. On by
        // default because that is what it should look like; worth turning off on a model
        // whose normals were authored rather than worked out from its geometry, since
        // recalculating throws those away.
        public bool recalculateNormals = true;

        // The typed way in, for putting a piece exactly where it belongs rather than by
        // eye. One per mode: an offset in units, a turn in degrees, and a factor where one
        // is the size it already is.
        public Vector3 offset = Vector3.zero;
        public Vector3 rotation = Vector3.zero;
        public Vector3 scale = Vector3.one;

        // Typed scaling drives all three axes off the first one, which is what is wanted
        // nearly every time. Off, each axis is its own.
        public bool uniformScale = true;

        public float SnapFor(TransformMode forMode)
            => forMode == TransformMode.MOVE ? snap
                : forMode == TransformMode.ROTATE ? angleSnap
                : scaleSnap;
    }
}
