using System;
using UnityEngine;

namespace MeshesHub.Meshes
{
    public enum DecimateTarget
    {
        PERCENT, TRIANGLES, VERTICES
    }

    // What the result becomes. The mesh that is open can be decimated in place, as an edit
    // like any other, or the result can take over as the mesh being worked on with the
    // original left untouched behind it. Both stay in the window, and nothing reaches disk
    // until Save, which is the rule the rest of the package works by.
    public enum DecimateInto
    {
        CURRENT, NEW_SESSION
    }

    [Serializable]
    public class DecimateSettings
    {

        // PhysX cooks a convex hull out of at most this many vertices, and Unity hands a
        // MeshCollider straight to it. Going over does not fail, it silently throws away
        // the rest, so a collider mesh wants to arrive already under the line.
        public const int COLLIDER_VERTEX_LIMIT = 255;

        private const int SMALLEST_MESH = 4;

        public DecimateTarget target = DecimateTarget.PERCENT;
        public DecimateInto into = DecimateInto.CURRENT;

        // How much of the mesh to keep, not how much to take off, so the number reads the
        // same way the result looks.
        public float percent = 50f;
        public int triangles = 500;
        public int vertices = COLLIDER_VERTEX_LIMIT;

        // The edge of an open mesh and the line where one material meets the next. Both are
        // held in place by a plane standing up from the surface, so the shape can lose
        // detail in the middle without its outline crawling or its material boundary
        // wandering across the faces.
        public bool keepBorders = true;
        public bool keepSeams = true;

        // One vertex per point, every UV, normal and colour dropped. A collider carries
        // none of that and the split copies at every seam are what put a mesh over the
        // vertex limit while it looked like it was under it.
        public bool weldOutput = false;

        public bool recalculateNormals = true;

        // A picture of the result inside the section. Costs a decimation every time one of
        // the numbers above settles, so it is a choice rather than something always on.
        public bool previewResult = true;

        public bool ToNewSession => into == DecimateInto.NEW_SESSION;

        // Vertex targets are counted in points, which is what a collider is cooked from and
        // what a weld comes out at. A mesh keeping its UVs comes out with more vertices than
        // points, since a seam is one point wearing two sets of them.
        public bool CountsPoints => target == DecimateTarget.VERTICES;

        public int TargetFaces(int faceCount)
        {
            return target switch
            {
                DecimateTarget.PERCENT => Mathf.Max(1, Mathf.RoundToInt(faceCount * Mathf.Clamp(percent, 1f, 100f) / 100f)),
                DecimateTarget.TRIANGLES => Mathf.Max(1, triangles),
                _ => int.MaxValue
            };
        }

        public int TargetPoints(int pointCount)
            => target == DecimateTarget.VERTICES ? Mathf.Max(SMALLEST_MESH, vertices) : int.MaxValue;

        // Nothing to do, which is worth knowing before a mesh is copied and a history step
        // is spent on a decimation that changes nothing.
        public bool Reaches(int faceCount, int pointCount)
            => TargetFaces(faceCount) < faceCount || TargetPoints(pointCount) < pointCount;

        public void ForCollider()
        {
            target = DecimateTarget.VERTICES;
            vertices = COLLIDER_VERTEX_LIMIT;
            weldOutput = true;
            keepSeams = false;
        }

        // Whether two of these would decimate a mesh into the same thing. Deliberately not
        // every field: where the result is sent and whether it is being shown change nothing
        // about the mesh that comes out, and counting them would throw the preview away and
        // build it again for nothing every time one of them was touched.
        public bool SameResultAs(DecimateSettings other)
        {
            if (other == null) return false;
            if (target != other.target) return false;
            if (keepBorders != other.keepBorders) return false;
            if (keepSeams != other.keepSeams) return false;
            if (weldOutput != other.weldOutput) return false;
            if (recalculateNormals != other.recalculateNormals) return false;

            return target switch
            {
                DecimateTarget.PERCENT => Mathf.Approximately(percent, other.percent),
                DecimateTarget.TRIANGLES => triangles == other.triangles,
                _ => vertices == other.vertices
            };
        }

        public DecimateSettings Snapshot()
        {
            return new DecimateSettings
            {
                target = target,
                into = into,
                percent = percent,
                triangles = triangles,
                vertices = vertices,
                keepBorders = keepBorders,
                keepSeams = keepSeams,
                weldOutput = weldOutput,
                recalculateNormals = recalculateNormals,
                previewResult = previewResult
            };
        }
    }
}
