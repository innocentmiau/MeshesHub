using UnityEngine;

namespace MeshesHub.Meshes
{
    // The error quadric of Garland and Heckbert: the sum of the squared distances from a
    // point to a set of planes, kept as the symmetric 4x4 matrix that sum multiplies out to.
    // Ten numbers stand in for however many planes went into it, and that is the whole
    // reason the method is affordable: merging two vertices is adding their quadrics, and
    // asking what a merge would cost is one multiply against the sum.
    //
    // Held in double rather than float. The terms are squares of coordinates summed over
    // every face a vertex touches, so a model authored a few hundred units from its origin
    // runs out of float precision long before it runs out of double, and what comes back is
    // noise that collapses the wrong edges first.
    public struct Quadric
    {

        // Below this the 3x3 has no single answer and the caller falls back to the ends of
        // the edge. Kept loose on purpose: a nearly flat neighbourhood solves to a point
        // miles away, which is the classic spike through the middle of a decimated mesh.
        private const double SINGULAR = 1e-10;

        private double _a11;
        private double _a12;
        private double _a13;
        private double _a14;
        private double _a22;
        private double _a23;
        private double _a24;
        private double _a33;
        private double _a34;
        private double _a44;

        // A plane as its own outer product, which is the squared distance to it written as
        // a matrix. Weight is how much the plane counts for, and every caller passes twice
        // the area of the face it came off, so a large face holds its shape harder than a
        // sliver does.
        public static Quadric FromPlane(double a, double b, double c, double d, double weight)
        {
            return new Quadric
            {
                _a11 = a * a * weight,
                _a12 = a * b * weight,
                _a13 = a * c * weight,
                _a14 = a * d * weight,
                _a22 = b * b * weight,
                _a23 = b * c * weight,
                _a24 = b * d * weight,
                _a33 = c * c * weight,
                _a34 = c * d * weight,
                _a44 = d * d * weight
            };
        }

        public static Quadric operator +(Quadric first, Quadric second)
        {
            return new Quadric
            {
                _a11 = first._a11 + second._a11,
                _a12 = first._a12 + second._a12,
                _a13 = first._a13 + second._a13,
                _a14 = first._a14 + second._a14,
                _a22 = first._a22 + second._a22,
                _a23 = first._a23 + second._a23,
                _a24 = first._a24 + second._a24,
                _a33 = first._a33 + second._a33,
                _a34 = first._a34 + second._a34,
                _a44 = first._a44 + second._a44
            };
        }

        // What putting the vertex here would cost. Never negative in exact arithmetic, but
        // rounding can take it a hair below zero on a point sitting exactly on its planes,
        // and a negative cost sorts ahead of everything and empties the mesh from one spot.
        public double Error(Vector3 point)
        {
            double x = point.x;
            double y = point.y;
            double z = point.z;

            double error = _a11 * x * x + 2d * _a12 * x * y + 2d * _a13 * x * z + 2d * _a14 * x
                + _a22 * y * y + 2d * _a23 * y * z + 2d * _a24 * y
                + _a33 * z * z + 2d * _a34 * z
                + _a44;

            return error < 0d ? 0d : error;
        }

        // Where the error is least, which is where its gradient vanishes: a 3x3 solve
        // against the top left of the matrix. Fails on a neighbourhood flat enough or
        // symmetric enough that no single point is best, which is common and expected.
        public bool TryBestPoint(out Vector3 point)
        {
            double c11 = _a22 * _a33 - _a23 * _a23;
            double c12 = _a13 * _a23 - _a12 * _a33;
            double c13 = _a12 * _a23 - _a13 * _a22;

            double determinant = _a11 * c11 + _a12 * c12 + _a13 * c13;

            if (determinant > -SINGULAR && determinant < SINGULAR)
            {
                point = Vector3.zero;
                return false;
            }

            double c22 = _a11 * _a33 - _a13 * _a13;
            double c23 = _a13 * _a12 - _a11 * _a23;
            double c33 = _a11 * _a22 - _a12 * _a12;

            point = new Vector3(
                (float)(-(c11 * _a14 + c12 * _a24 + c13 * _a34) / determinant),
                (float)(-(c12 * _a14 + c22 * _a24 + c23 * _a34) / determinant),
                (float)(-(c13 * _a14 + c23 * _a24 + c33 * _a34) / determinant));

            return true;
        }
    }
}
