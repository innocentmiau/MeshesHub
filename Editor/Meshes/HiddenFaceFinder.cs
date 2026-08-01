using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeshesHub.Meshes
{
    // Which faces nothing outside the mesh can ever see. A face is visible the moment one
    // ray leaves it without running back into the mesh, so a face out in the open is done
    // with after its first ray and only the enclosed ones pay for the whole sweep. That
    // lopsidedness is what makes this affordable on the meshes it is meant for, which are
    // mostly outer surface with a pocket of buried geometry inside.
    //
    // Nothing here deletes anything. What it hands back is a list of faces, which the
    // window puts up as a selection so it can be looked at before it goes.
    public static class HiddenFaceFinder
    {

        // Rays start this far off the face along its normal, as a share of the mesh, so a
        // ray leaving a surface does not immediately find the surface it left.
        private const float LIFT_SHARE = .0001f;

        // A corner sample is pulled back towards the middle rather than sitting on the
        // corner itself, where it would be standing on the faces alongside as much as on
        // this one.
        private const float CORNER_PULL = .8f;

        private const int PROGRESS_EVERY = 128;

        // Null when it was cancelled. scope may be null for the whole mesh. keepGoing is
        // told how far along the search is and answers whether to carry on.
        public static List<int> Find(MeshFaces faces, RemovalSettings settings, IReadOnlyList<int> scope,
            Func<float, bool> keepGoing)
        {
            List<int> hidden = new List<int>();
            if (faces.FaceCount == 0) return hidden;

            TriangleGrid grid = new TriangleGrid(faces);
            Vector3[] directions = Hemisphere(settings.Rays);
            Vector3[] points = new Vector3[settings.sampleCorners ? 4 : 1];
            float lift = grid.Size.magnitude * LIFT_SHARE;

            int count = scope?.Count ?? faces.FaceCount;

            for (int at = 0; at < count; at++)
            {
                if (at % PROGRESS_EVERY == 0 && !(keepGoing?.Invoke((float)at / count) ?? true)) return null;

                int face = scope?[at] ?? at;

                if (IsHidden(faces, grid, directions, points, face, lift, settings))
                    hidden.Add(face);
            }

            return hidden;
        }

        private static bool IsHidden(MeshFaces faces, TriangleGrid grid, Vector3[] directions, Vector3[] points,
            int face, float lift, RemovalSettings settings)
        {
            Vector3 normal = faces.Normal(face);

            // A triangle with no area faces nowhere, and calling it hidden would delete it
            // out from under Clean Up, which is the thing that ought to be dealing with it.
            if (normal.sqrMagnitude < .5f) return false;

            Quaternion toFace = Quaternion.FromToRotation(Vector3.forward, normal);
            FillSamplePoints(faces, face, points);

            // Directions outermost, sample points within them. The first direction is the
            // one straight out of the face, which is the ray that gets out for anything
            // standing in the open, so the common answer costs one ray rather than one per
            // sample point.
            foreach (Vector3 direction in directions)
            {
                Vector3 aimed = toFace * direction;

                foreach (Vector3 point in points)
                {
                    if (!grid.Blocked(point + normal * lift, aimed, face)) return false;

                    if (!settings.doubleSided) continue;

                    // The same spread of directions turned around covers the far side, and
                    // the ray is lifted off the back rather than the front to match.
                    if (!grid.Blocked(point - normal * lift, -aimed, face)) return false;
                }
            }

            return true;
        }

        private static void FillSamplePoints(MeshFaces faces, int face, Vector3[] points)
        {
            Vector3 centroid = faces.Centroid(face);
            points[0] = centroid;

            for (int corner = 1; corner < points.Length; corner++)
                points[corner] = Vector3.Lerp(centroid, faces.Positions[faces.Corner(face, corner - 1)], CORNER_PULL);
        }

        // Spread evenly over the half sphere a face can be seen from, by the golden angle,
        // which lands them apart without the bunching at the poles that stepping through
        // angles gives. Built once and turned onto each face as it comes up.
        private static Vector3[] Hemisphere(int count)
        {
            Vector3[] directions = new Vector3[count];
            float goldenAngle = Mathf.PI * (3f - Mathf.Sqrt(5f));

            for (int at = 0; at < count; at++)
            {
                // Runs from straight out of the face down to level with it, so the first
                // one tried is the one most likely to get out.
                float up = 1f - (at + .5f) / count;
                float radius = Mathf.Sqrt(Mathf.Max(0f, 1f - up * up));
                float around = goldenAngle * at;

                directions[at] = new Vector3(Mathf.Cos(around) * radius, Mathf.Sin(around) * radius, up);
            }

            return directions;
        }
    }
}
