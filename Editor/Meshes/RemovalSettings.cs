using System;

namespace MeshesHub.Meshes
{
    // How many directions a face is looked for from before it is called hidden. Every ray
    // that gets out proves the face visible and ends the work for it, so the cost of the
    // higher settings only really lands on the faces that turn out to be buried.
    public enum HiddenQuality
    {
        FAST, NORMAL, THOROUGH
    }

    [Serializable]
    public class RemovalSettings
    {

        public HiddenQuality quality = HiddenQuality.NORMAL;

        // Rays are aimed from near the corners as well as from the middle, so a face
        // peeking out from behind another one is not called hidden on the strength of its
        // middle being covered.
        public bool sampleCorners = true;

        // A face is looked for only from the side it faces, since that is the only side
        // anything renders it from. A mesh wearing a double sided material, cards of
        // foliage above all, is seen from behind as well and has to be looked for twice.
        public bool doubleSided = false;

        // Only consulted when faces are selected. The rest of the mesh still blocks the
        // rays either way, it is which faces get asked about that narrows.
        public bool selectionOnly = false;

        public int Rays => quality switch
        {
            HiddenQuality.FAST => 16,
            HiddenQuality.THOROUGH => 128,
            _ => 48
        };
    }
}
