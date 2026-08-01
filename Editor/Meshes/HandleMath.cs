using UnityEngine;

namespace MeshesHub.Meshes
{
    // The geometry behind the transform handles, kept apart from the handles themselves so
    // it can be run and checked outside Unity. Everything here is a ray and some vectors,
    // and every one of these is the difference between a handle that drags the way it looks
    // and one that does not. A sign error in a turn is invisible until it is dragged.
    public static class HandleMath
    {

        // Where along the arrow the cursor is: the point on the line through "from" along
        // "direction" that passes nearest the ray. Hands back "from" when the line is being
        // looked straight down, since there is no nearest point worth the name and nothing
        // useful to drag in a direction that is not on screen.
        //
        // Both lines written as P + tD, the two derivatives set to zero and solved. With
        // both directions unit length the denominator falls out as 1 - (D dot E) squared,
        // which is zero exactly when they are parallel.
        public static Vector3 OnAxis(Ray ray, Vector3 from, Vector3 direction)
        {
            if (!AxisParameter(ray, from, direction, out float onAxis)) return from;

            return from + direction * onAxis;
        }

        // How far along the axis the cursor is, as a distance from "from" rather than as a
        // point. This is what a stretch is measured with, since a factor is one of these
        // over another. Hands back the fallback when the axis is being looked straight
        // down, which reads as the drag standing still rather than as a jump.
        public static float DistanceAlong(Ray ray, Vector3 from, Vector3 direction, float fallback)
        {
            if (!AxisParameter(ray, from, direction, out float onAxis)) return fallback;

            return onAxis;
        }

        // Where the ray meets the plane through "from" with that normal. Hands back "from"
        // when the plane is edge on, where the answer would be a point somewhere off in the
        // distance, and when the plane is behind the camera.
        public static Vector3 OnPlane(Ray ray, Vector3 from, Vector3 normal)
        {
            if (!PlaneDistance(ray, from, normal, out float distance)) return from;

            return ray.origin + ray.direction * distance;
        }

        // How near the ray passes to the arrow, with the point on the arrow held inside its
        // own length. False when the arrow is edge on to the ray or falls behind it.
        public static bool AxisDistance(Ray ray, Vector3 from, Vector3 direction, float length, out float distance)
        {
            distance = float.MaxValue;

            if (!AxisParameter(ray, from, direction, out float onAxis)) return false;

            onAxis = Mathf.Clamp(onAxis, 0f, length);

            Vector3 between = from - ray.origin;
            float onRay = Vector3.Dot(ray.direction, between) + onAxis * Vector3.Dot(direction, ray.direction);
            if (onRay <= 0f) return false;

            distance = Vector3.Distance(from + direction * onAxis, ray.origin + ray.direction * onRay);

            return true;
        }

        // Where the ray meets the plane, measured along the two axes that lie in it, so a
        // square drawn in those axes can be tested against the answer directly.
        public static bool PlaneHit(Ray ray, Vector3 from, Vector3 normal, Vector3 across, Vector3 up, out Vector2 local)
        {
            local = Vector2.zero;

            if (!PlaneDistance(ray, from, normal, out float distance)) return false;

            Vector3 point = ray.origin + ray.direction * distance - from;
            local = new Vector2(Vector3.Dot(point, across), Vector3.Dot(point, up));

            return true;
        }

        // How far the ray passes from the ring itself, taken where it crosses the ring's
        // own plane. A ring is a circle, so this is the distance out to that crossing with
        // the radius taken off it. False when the ring is edge on, where there is no
        // crossing to measure and the ring is a line on screen anyway.
        public static bool RingDistance(Ray ray, Vector3 centre, Vector3 axis, float radius, out float distance)
        {
            distance = float.MaxValue;

            if (!PlaneDistance(ray, centre, axis, out float along)) return false;

            Vector3 point = ray.origin + ray.direction * along;
            distance = Mathf.Abs(Vector3.Distance(point, centre) - radius);

            return true;
        }

        // Which way round the ring the cursor is: the direction from the centre out to
        // where the ray crosses the ring's plane, flattened into that plane and made unit
        // length. Zero when there is no crossing, which a drag reads as "hold what you had"
        // rather than as a turn back to where it started.
        public static Vector3 OnRing(Ray ray, Vector3 centre, Vector3 axis)
        {
            if (!PlaneDistance(ray, centre, axis, out float along)) return Vector3.zero;

            Vector3 outward = ray.origin + ray.direction * along - centre;
            outward -= axis * Vector3.Dot(outward, axis);

            if (outward.sqrMagnitude < 1e-10f) return Vector3.zero;

            return outward.normalized;
        }

        // The turn from one direction to the other about the axis, in degrees, positive the
        // way a right handed turn about that axis goes. Between -180 and 180, since a turn
        // measured off two directions cannot know how many times round it has already been.
        // Keeping count of that belongs to the drag, which sees every step of the way.
        public static float TurnBetween(Vector3 from, Vector3 to, Vector3 axis)
        {
            if (from == Vector3.zero || to == Vector3.zero) return 0f;

            float across = Vector3.Dot(Vector3.Cross(from, to), axis);
            float along = Vector3.Dot(from, to);

            return Mathf.Atan2(across, along) * Mathf.Rad2Deg;
        }

        // How far round a turn has gone in total once the latest reading is folded in. A
        // drag goes past half a turn often enough, and the angle between two directions can
        // never say so on its own, so what is added each time is the step since the reading
        // before, wrapped into the nearest half turn. A drag twice round comes to 720
        // rather than to nothing, and one dragged the long way about does not flip sign as
        // it crosses the back of the ring.
        public static float AddTurn(float total, float previous, float now)
            => total + Mathf.DeltaAngle(previous, now);

        // Whether the ray passes within that distance of the point, and in front of the
        // camera rather than behind it.
        public static bool NearPoint(Ray ray, Vector3 point, float radius)
        {
            float along = Vector3.Dot(point - ray.origin, ray.direction);
            if (along <= 0f) return false;

            return Vector3.Distance(ray.origin + ray.direction * along, point) <= radius;
        }

        private static bool AxisParameter(Ray ray, Vector3 from, Vector3 direction, out float onAxis)
        {
            onAxis = 0f;

            float facing = Vector3.Dot(direction, ray.direction);
            float spread = 1f - facing * facing;
            if (spread < 1e-6f) return false;

            Vector3 between = from - ray.origin;
            onAxis = (facing * Vector3.Dot(ray.direction, between) - Vector3.Dot(direction, between)) / spread;

            return true;
        }

        private static bool PlaneDistance(Ray ray, Vector3 from, Vector3 normal, out float distance)
        {
            distance = 0f;

            float facing = Vector3.Dot(ray.direction, normal);
            if (Mathf.Abs(facing) < 1e-4f) return false;

            distance = Vector3.Dot(from - ray.origin, normal) / facing;

            return distance > 0f;
        }
    }
}
