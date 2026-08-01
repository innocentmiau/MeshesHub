using System;
using System.Collections.Generic;
using MeshesHub.Meshes;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace MeshesHub.UI
{
    // The transform handles: Unity's arrows, rings and boxes, built here rather than
    // borrowed.
    //
    // `Handles.PositionHandle` can be pointed at any camera with `Handles.SetCamera`, and
    // the drawing and the dragging would both come out right. The hit testing would not.
    // `HandleUtility.WorldToGUIPoint`, which is what decides whether the cursor is on an
    // arrow, flips the y using the camera's own height and never adds the offset of the
    // rect that camera is drawn in, so it only lines up when the camera fills the window
    // from the bottom left corner. This viewport sits under a toolbar and above the
    // panels, which is exactly the case that comes out wrong: the arrows would draw in one
    // place and answer the mouse in another, by however tall the panels happen to be.
    //
    // Drawn as meshes through the same PreviewRenderUtility the mesh goes through, they
    // cannot drift, because it is the same camera in the same pass. The mouse is turned
    // into a ray by the same code that picks faces, which is already known to line up.
    //
    // All three modes hand back the same thing: the whole change since the drag began, as
    // one matrix, already about the pivot. A move is a translation and the other two are
    // the same sandwich with something else in the middle, so the window applies any of
    // them to the positions it took a copy of in exactly one way.
    public class TransformGizmo : IDisposable
    {

        // A unit long arrow up +Y, so an axis is a rotation of it and the scale that keeps
        // it the same size on screen is a multiply.
        private const float SHAFT_LENGTH = .76f;
        private const float SHAFT_RADIUS = .011f;
        private const float HEAD_RADIUS = .05f;
        private const int HEAD_SEGMENTS = 14;

        // The square that moves in two directions at once, out at the far corner between
        // its two axes so it never sits under the arrows.
        private const float PLANE_NEAR = .24f;
        private const float PLANE_FAR = .5f;
        private const float PLANE_ALPHA = .32f;

        private const float CENTRE_RADIUS = .07f;

        // The scale arm: the same shaft with a box on the end instead of a head, which is
        // the one glance that says this drag will stretch rather than shift.
        private const float ARM_LENGTH = .82f;
        private const float ARM_BOX = .055f;

        // The rings, built at radius one and scaled to these. The one about the way the
        // camera is looking sits outside the other three so it can always be reached.
        private const float RING_RADIUS = .82f;
        private const float SCREEN_RING_RADIUS = 1.02f;
        private const float RING_THICKNESS = .013f;
        private const int RING_SEGMENTS = 64;

        // How near the cursor has to come before a handle counts, as a fraction of the
        // gizmo, which is itself a fixed size on screen. So these are screen distances
        // without ever having to work in screen space.
        private const float AXIS_PICK_RADIUS = .08f;
        private const float RING_PICK_RADIUS = .06f;

        // How far the cursor drags to double the size on the uniform handle. That one has
        // no direction of its own to measure along, so it goes by the screen: right and up
        // makes it bigger, the way every other program has it.
        private const float UNIFORM_PIXELS = 180f;

        // Nothing may be scaled to nothing. A factor of zero flattens the vertices onto the
        // pivot and no factor afterwards brings them back, so a drag stops short of it.
        private const float SMALLEST_FACTOR = .001f;

        private const int PLANE_HANDLE = 3;
        private const int CENTRE_HANDLE = 6;
        private const int SCREEN_HANDLE = 7;

        // Nothing here tests depth, so what covers what is decided outright rather than
        // left to the distance sorting a transparent queue does. The planes go under the
        // arrows, and every arrow has a queue of its own so two of them crossing at the
        // origin do not swap over as the mesh is turned.
        private const int PLANE_QUEUE = 3100;
        private const int AXIS_QUEUE = 3110;
        private const int CENTRE_QUEUE = 3120;
        private const int SCREEN_QUEUE = 3124;

        private readonly Material[] _axisMaterials = new Material[3];
        private readonly Material[] _planeMaterials = new Material[3];
        private Material _centreMaterial;
        private Material _screenMaterial;

        private Mesh _arrowMesh;
        private Mesh _planeMesh;
        private Mesh _centreMesh;
        private Mesh _armMesh;
        private Mesh _ringMesh;

        private bool _dragging;
        private int _active = -1;
        private int _hovered = -1;

        // The mode the drag started in. A drag is one kind of edit from the press to the
        // release, even if something switches the mode underneath it.
        private TransformMode _dragMode;
        private Vector3 _startPivot;

        // Move: where on the arrow or the square the drag took hold.
        private Vector3 _grabPoint;

        // Rotate: the axis being turned about, which way round the ring the drag took hold,
        // and how far round it has been since. The turn is kept as a running total because
        // the angle between two directions cannot count past half a turn on its own.
        private Vector3 _turnAxis;
        private Vector3 _grabDirection;
        private float _lastTurn;
        private float _turned;
        private float _shownAngle;

        // Scale: how far along the axis the drag took hold, where the mouse was when it
        // did, and what the whole drag has come to.
        private float _grabAlong;
        private Vector2 _grabMouse;
        private Vector3 _factors = Vector3.one;

        // Off, nothing is drawn and nothing answers the mouse, so the view is exactly what
        // it was before there was a handle at all.
        public bool Enabled { get; set; }

        // Which handles are out: arrows, rings or boxes. Never changed under a drag.
        public TransformMode Mode { get; set; } = TransformMode.MOVE;

        // Where the handles sit, which the window keeps on the middle of whatever would
        // move. While a move drag is on it belongs to the gizmo instead. A turn and a
        // stretch happen about the pivot, so neither of those two moves it.
        public Vector3 Pivot { get; set; }

        // What a drag jumps by at a time while ctrl is held, in whatever the mode measures
        // in. Zero turns that off.
        public float Snap { get; set; } = .25f;

        public bool Dragging => _dragging;

        // What the drag has come to so far, for the readout in the corner of the view. A
        // move already shows in the numbers up there, so only the other two get one. Null
        // the rest of the time, which the readout reads as "show the position".
        public string DragLabel
        {
            get
            {
                if (!_dragging) return null;

                if (_dragMode == TransformMode.ROTATE)
                    return $"{_shownAngle:0.#} degrees about {HandleName(_active)}";

                if (_dragMode == TransformMode.SCALE)
                {
                    return _active == CENTRE_HANDLE
                        ? $"x{_factors.x:0.###} all round"
                        : $"x{_factors[_active]:0.###} along {HandleName(_active)}";
                }

                return null;
            }
        }

        // Runs once as a drag starts, so the window can put a step on its history and take
        // a copy of the positions before anything moves.
        public Action Began;

        // The whole change since the drag began, not the step since the last event, and
        // already about the pivot. Applied to the copy taken at the start it cannot drift,
        // and one undo step covers the whole drag.
        public Action<Matrix4x4> Changed;

        public Action Ended;

        // Called before the viewport's own input, so a press that lands on a handle works
        // the selection instead of turning the mesh. True when something needs redrawing.
        public bool OnInput(int controlId, Rect rect, Ray mouseRay, float scale, Vector3 cameraForward)
        {
            if (!Enabled) return Stop(controlId);

            Event current = Event.current;

            switch (current.GetTypeForControl(controlId))
            {
                case EventType.MouseDown:
                    if (current.button != 0 || current.alt) break;
                    if (!rect.Contains(current.mousePosition)) break;

                    int hit = Pick(mouseRay, scale, cameraForward);
                    if (hit < 0) break;

                    _dragging = true;
                    _active = hit;
                    _dragMode = Mode;
                    _startPivot = Pivot;
                    Grab(hit, mouseRay, cameraForward, scale);

                    GUIUtility.hotControl = controlId;

                    // A drag in the view puts the keyboard down, the same as one that
                    // turns the mesh, so the shortcuts are not still being read by a
                    // field that was typed into earlier.
                    GUIUtility.keyboardControl = 0;

                    current.Use();
                    Began?.Invoke();
                    return true;

                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != controlId) break;

                    Matrix4x4 change = Change(mouseRay, cameraForward, current);

                    current.Use();
                    Changed?.Invoke(change);
                    return true;

                case EventType.MouseUp:
                    if (GUIUtility.hotControl != controlId) break;

                    current.Use();
                    return Stop(controlId);

                case EventType.MouseMove:
                    int over = rect.Contains(current.mousePosition)
                        ? Pick(mouseRay, scale, cameraForward)
                        : -1;
                    if (over == _hovered) break;

                    _hovered = over;
                    return true;
            }

            return false;
        }

        public void Draw(PreviewRenderUtility utility, float scale, Vector3 cameraPosition, Vector3 cameraForward)
        {
            if (!Enabled) return;

            switch (Showing())
            {
                case TransformMode.ROTATE:
                    DrawRings(utility, scale, cameraForward);
                    break;

                case TransformMode.SCALE:
                    DrawArms(utility, scale);
                    break;

                default:
                    DrawArrows(utility, scale, cameraPosition);
                    break;
            }
        }

        public void Dispose()
        {
            for (int axis = 0; axis < 3; axis++)
            {
                DestroyIfPresent(_axisMaterials[axis]);
                DestroyIfPresent(_planeMaterials[axis]);
                _axisMaterials[axis] = null;
                _planeMaterials[axis] = null;
            }

            DestroyIfPresent(_centreMaterial);
            DestroyIfPresent(_screenMaterial);
            DestroyIfPresent(_arrowMesh);
            DestroyIfPresent(_planeMesh);
            DestroyIfPresent(_centreMesh);
            DestroyIfPresent(_armMesh);
            DestroyIfPresent(_ringMesh);

            _centreMaterial = null;
            _screenMaterial = null;
            _arrowMesh = null;
            _planeMesh = null;
            _centreMesh = null;
            _armMesh = null;
            _ringMesh = null;
        }

        // What is on screen: the mode a drag started in until it lets go, so the handles
        // never change under the hand that is holding one.
        private TransformMode Showing() => _dragging ? _dragMode : Mode;

        private void DrawArrows(PreviewRenderUtility utility, float scale, Vector3 cameraPosition)
        {
            Vector3 quadrant = Quadrant(cameraPosition);

            for (int axis = 0; axis < 3; axis++)
            {
                Material plane = PlaneMaterial(axis);
                plane.SetColor("_Color", PlaneColour(axis));
                utility.DrawMesh(PlaneMesh(), PlaneMatrix(axis, scale, quadrant), plane, 0);
            }

            for (int axis = 0; axis < 3; axis++)
            {
                Material arrow = AxisMaterial(axis);
                arrow.SetColor("_Color", Solid(HandleColour(axis, AxisColour(axis))));
                utility.DrawMesh(ArrowMesh(), AlongAxis(axis, scale), arrow, 0);
            }

            DrawCentre(utility, scale);
        }

        private void DrawArms(PreviewRenderUtility utility, float scale)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                Material arm = AxisMaterial(axis);
                arm.SetColor("_Color", Solid(HandleColour(axis, AxisColour(axis))));
                utility.DrawMesh(ArmMesh(), AlongAxis(axis, scale), arm, 0);
            }

            DrawCentre(utility, scale);
        }

        // Whole rings rather than the near half of each. Nothing in this pass tests depth,
        // so a half ring would have to be worked out against the camera every frame and
        // would still leave the far half looking like it is there and answering nothing. A
        // whole one is a circle from either side, and picking it is one crossing of its own
        // plane whichever way it is being looked at.
        private void DrawRings(PreviewRenderUtility utility, float scale, Vector3 cameraForward)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                Material ring = AxisMaterial(axis);
                ring.SetColor("_Color", Solid(HandleColour(axis, AxisColour(axis))));
                utility.DrawMesh(RingMesh(), RingMatrix(Axis(axis), scale * RING_RADIUS), ring, 0);
            }

            Material screen = ScreenMaterial();
            screen.SetColor("_Color", Solid(HandleColour(SCREEN_HANDLE, Handles.centerColor)));
            utility.DrawMesh(RingMesh(), RingMatrix(cameraForward, scale * SCREEN_RING_RADIUS), screen, 0);
        }

        private void DrawCentre(PreviewRenderUtility utility, float scale)
        {
            Material centre = CentreMaterial();
            centre.SetColor("_Color", Solid(HandleColour(CENTRE_HANDLE, Handles.centerColor)));
            utility.DrawMesh(CentreMesh(), Matrix4x4.TRS(Pivot, Quaternion.identity, Vector3.one * scale), centre, 0);
        }

        // Lets go of a drag however it ended, including the handle being turned off with
        // the mouse still down, which would otherwise leave the window holding the mouse.
        private bool Stop(int controlId)
        {
            bool wasSomething = _dragging || _hovered >= 0;

            if (GUIUtility.hotControl == controlId)
                GUIUtility.hotControl = 0;

            _hovered = -1;

            if (_dragging)
            {
                _dragging = false;
                _active = -1;
                _factors = Vector3.one;
                _turned = 0f;
                _shownAngle = 0f;
                Ended?.Invoke();
            }

            return wasSomething;
        }

        private int Pick(Ray ray, float scale, Vector3 cameraForward)
            => Showing() switch
            {
                TransformMode.ROTATE => PickRing(ray, scale, cameraForward),
                TransformMode.SCALE => PickArm(ray, scale),
                _ => PickArrow(ray, scale, Quadrant(ray.origin))
            };

        // The square and the centre first. Both sit where the arrows begin, and the
        // smaller thing under the cursor is always the one that was meant.
        private int PickArrow(Ray ray, float scale, Vector3 quadrant)
        {
            if (HitsCentre(ray, scale)) return CENTRE_HANDLE;

            for (int axis = 0; axis < 3; axis++)
                if (HitsPlane(ray, axis, scale, quadrant))
                    return PLANE_HANDLE + axis;

            return NearestAxis(ray, scale);
        }

        // The box in the middle first, for the same reason: it is the smaller thing and it
        // sits where all three arms begin.
        private int PickArm(Ray ray, float scale)
        {
            if (HitsCentre(ray, scale)) return CENTRE_HANDLE;

            return NearestAxis(ray, scale);
        }

        // Whichever ring the cursor is nearest, the one about the view included. That one
        // is outside the other three, so a press meant for it lands nowhere near them.
        private int PickRing(Ray ray, float scale, Vector3 cameraForward)
        {
            int nearest = -1;
            float shortest = scale * RING_PICK_RADIUS;

            for (int axis = 0; axis < 3; axis++)
            {
                if (!HandleMath.RingDistance(ray, Pivot, Axis(axis), scale * RING_RADIUS, out float distance)) continue;
                if (distance > shortest) continue;

                shortest = distance;
                nearest = axis;
            }

            if (HandleMath.RingDistance(ray, Pivot, cameraForward, scale * SCREEN_RING_RADIUS, out float onScreen)
                && onScreen <= shortest)
                nearest = SCREEN_HANDLE;

            return nearest;
        }

        private int NearestAxis(Ray ray, float scale)
        {
            int nearest = -1;
            float shortest = float.MaxValue;

            for (int axis = 0; axis < 3; axis++)
            {
                if (!HitsAxis(ray, axis, scale, out float distance)) continue;
                if (distance >= shortest) continue;

                shortest = distance;
                nearest = axis;
            }

            return nearest;
        }

        private bool HitsCentre(Ray ray, float scale)
            => HandleMath.NearPoint(ray, Pivot, scale * CENTRE_RADIUS);

        private bool HitsPlane(Ray ray, int axis, float scale, Vector3 quadrant)
        {
            int acrossAxis = (axis + 1) % 3;
            int upAxis = (axis + 2) % 3;

            if (!HandleMath.PlaneHit(ray, Pivot, Axis(axis), Axis(acrossAxis), Axis(upAxis), out Vector2 local))
                return false;

            // Measured in gizmos rather than in world units, and turned round with the
            // square when the square went to the near corner.
            float across = local.x / scale * quadrant[acrossAxis];
            float up = local.y / scale * quadrant[upAxis];

            return across >= PLANE_NEAR && across <= PLANE_FAR && up >= PLANE_NEAR && up <= PLANE_FAR;
        }

        // The squares sit on the corner nearest the camera, the same as Unity's do, so
        // they are never round the back of the thing being moved.
        private Vector3 Quadrant(Vector3 cameraPosition)
        {
            Vector3 toCamera = cameraPosition - Pivot;

            return new Vector3(
                toCamera.x < 0f ? -1f : 1f,
                toCamera.y < 0f ? -1f : 1f,
                toCamera.z < 0f ? -1f : 1f);
        }

        private bool HitsAxis(Ray ray, int axis, float scale, out float distance)
        {
            if (!HandleMath.AxisDistance(ray, Pivot, Axis(axis), scale, out distance)) return false;

            return distance <= scale * AXIS_PICK_RADIUS;
        }

        // What the drag takes hold of, which is what the change is measured against for the
        // rest of it. Taken against the pivot the drag started from, so the answer does not
        // chase the handle as it moves.
        private void Grab(int handle, Ray ray, Vector3 cameraForward, float scale)
        {
            _grabMouse = Event.current.mousePosition;
            _factors = Vector3.one;
            _turned = 0f;
            _lastTurn = 0f;
            _shownAngle = 0f;

            switch (_dragMode)
            {
                case TransformMode.ROTATE:
                    _turnAxis = handle == SCREEN_HANDLE ? cameraForward : Axis(handle);
                    _grabDirection = HandleMath.OnRing(ray, _startPivot, _turnAxis);
                    break;

                case TransformMode.SCALE:
                    _grabAlong = handle == CENTRE_HANDLE
                        ? 0f
                        : HandleMath.DistanceAlong(ray, _startPivot, Axis(handle), scale);
                    break;

                default:
                    _grabPoint = PointOn(handle, ray, cameraForward, _startPivot);
                    break;
            }
        }

        private Matrix4x4 Change(Ray ray, Vector3 cameraForward, Event current)
            => _dragMode switch
            {
                TransformMode.ROTATE => Turn(ray, current),
                TransformMode.SCALE => Stretch(ray, current),
                _ => Shift(ray, cameraForward, current)
            };

        private Matrix4x4 Shift(Ray ray, Vector3 cameraForward, Event current)
        {
            Vector3 moved = PointOn(_active, ray, cameraForward, _startPivot) - _grabPoint;

            if (Snapping(current))
            {
                moved = new Vector3(
                    Mathf.Round(moved.x / Snap) * Snap,
                    Mathf.Round(moved.y / Snap) * Snap,
                    Mathf.Round(moved.z / Snap) * Snap);
            }

            // The arrows follow the vertices they are dragging, since they are the thing
            // being held.
            Pivot = _startPivot + moved;

            return Matrix4x4.Translate(moved);
        }

        // How far round the ring the drag has been, kept as a running total. The angle
        // between where it took hold and where it is now can never say more than half a
        // turn, so every event adds the step since the last one and the total goes past it.
        private Matrix4x4 Turn(Ray ray, Event current)
        {
            Vector3 now = HandleMath.OnRing(ray, _startPivot, _turnAxis);

            // Nothing when the ring has gone edge on under the cursor. Holding what it had
            // is right: the alternative is a jump to somewhere the mouse never was.
            if (now != Vector3.zero)
            {
                float turn = HandleMath.TurnBetween(_grabDirection, now, _turnAxis);
                _turned = HandleMath.AddTurn(_turned, _lastTurn, turn);
                _lastTurn = turn;
            }

            // The snap is taken off the running total rather than added to it, or a drag
            // held at ctrl would collect a rounding every event and creep.
            _shownAngle = Snapping(current) ? Mathf.Round(_turned / Snap) * Snap : _turned;

            return About(Matrix4x4.Rotate(Quaternion.AngleAxis(_shownAngle, _turnAxis)));
        }

        // A factor rather than a distance: how far along the axis the drag has got over
        // where it took hold. Grabbing the box and pulling out to twice as far from the
        // pivot is twice the size, which is what the hand expects.
        private Matrix4x4 Stretch(Ray ray, Event current)
        {
            float factor = _active == CENTRE_HANDLE ? UniformFactor(current) : AxisFactor(ray);

            if (Snapping(current))
                factor = Mathf.Round(factor / Snap) * Snap;

            factor = Mathf.Max(factor, SMALLEST_FACTOR);

            _factors = _active == CENTRE_HANDLE ? Vector3.one * factor : OnlyOn(_active, factor);

            return About(Matrix4x4.Scale(_factors));
        }

        private float AxisFactor(Ray ray)
        {
            if (Mathf.Abs(_grabAlong) < 1e-4f) return 1f;

            return HandleMath.DistanceAlong(ray, _startPivot, Axis(_active), _grabAlong) / _grabAlong;
        }

        // The box in the middle has no direction of its own, so the screen stands in for
        // one: right and up is bigger, left and down is smaller.
        private float UniformFactor(Event current)
        {
            Vector2 moved = current.mousePosition - _grabMouse;

            return 1f + (moved.x - moved.y) / UNIFORM_PIXELS;
        }

        // Everything a turn or a stretch does happens about the pivot, which is the middle
        // of what is selected rather than the origin the mesh was authored around.
        private Matrix4x4 About(Matrix4x4 change)
            => Matrix4x4.Translate(_startPivot) * change * Matrix4x4.Translate(-_startPivot);

        private bool Snapping(Event current) => Snap > 0f && (current.control || current.command);

        // Where the cursor is on whatever is being dragged: a point on the arrow's line,
        // or a point on the square's plane.
        private Vector3 PointOn(int handle, Ray ray, Vector3 cameraForward, Vector3 from)
        {
            if (handle < PLANE_HANDLE) return HandleMath.OnAxis(ray, from, Axis(handle));

            Vector3 normal = handle == CENTRE_HANDLE ? cameraForward : Axis(handle - PLANE_HANDLE);

            return HandleMath.OnPlane(ray, from, normal);
        }

        // A factor on one axis and left alone on the other two, which is what one is for a
        // size.
        private static Vector3 OnlyOn(int axis, float amount)
            => new Vector3(
                axis == 0 ? amount : 1f,
                axis == 1 ? amount : 1f,
                axis == 2 ? amount : 1f);

        private static Vector3 Axis(int axis)
            => axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;

        private static Color AxisColour(int axis)
            => axis == 0 ? Handles.xAxisColor : axis == 1 ? Handles.yAxisColor : Handles.zAxisColor;

        private static string HandleName(int handle)
            => handle == 0 ? "X" : handle == 1 ? "Y" : handle == 2 ? "Z" : "the view";

        // Unity's own two: the one under the cursor lights up, and the one being dragged
        // takes over from it.
        private Color HandleColour(int handle, Color resting)
        {
            if (_dragging) return _active == handle ? Handles.selectedColor : resting;

            return _hovered == handle ? Handles.preselectionColor : resting;
        }

        // The handles are solid whatever alpha the editor's own colours carry, since half
        // of one showing the mesh through it reads as a mesh with a stripe on it.
        private static Color Solid(Color colour)
        {
            colour.a = 1f;

            return colour;
        }

        // The square is named after the axis it turns about, so it wears that axis's
        // colour, washed out enough to see the mesh through it.
        private Color PlaneColour(int axis)
        {
            Color colour = HandleColour(PLANE_HANDLE + axis, AxisColour(axis));
            colour.a = PLANE_ALPHA;

            return colour;
        }

        // Both the arrow and the arm are built up +Y a unit long, so an axis is a rotation
        // of either of them.
        private Matrix4x4 AlongAxis(int axis, float scale)
            => Matrix4x4.TRS(Pivot, Quaternion.FromToRotation(Vector3.up, Axis(axis)), Vector3.one * scale);

        // The ring is built about +Y at radius one, so an axis is a rotation and a size is
        // a multiply. Its thickness goes with it, which is what keeps the two radii looking
        // like the same ring drawn twice.
        private Matrix4x4 RingMatrix(Vector3 axis, float radius)
            => Matrix4x4.TRS(Pivot, Quaternion.FromToRotation(Vector3.up, axis), Vector3.one * radius);

        // The quad is built in its own x and y, which the rotation lands on the two axes
        // the square moves along. A negative scale flips it onto the near corner, and
        // culling is off in this pass, so which way round it ends up does not matter.
        private Matrix4x4 PlaneMatrix(int axis, float scale, Vector3 quadrant)
            => Matrix4x4.TRS(Pivot,
                Quaternion.LookRotation(Axis(axis), Axis((axis + 2) % 3)),
                new Vector3(scale * quadrant[(axis + 1) % 3], scale * quadrant[(axis + 2) % 3], scale));

        private Mesh ArrowMesh() => _arrowMesh ??= BuildArrow();

        private Mesh PlaneMesh() => _planeMesh ??= BuildPlane();

        private Mesh CentreMesh() => _centreMesh ??= BuildBox(CENTRE_RADIUS);

        private Mesh ArmMesh() => _armMesh ??= BuildArm();

        private Mesh RingMesh() => _ringMesh ??= BuildRing();

        // A square shaft and a cone on the end of it, one unit long up +Y. Every pass this
        // is drawn in has culling off, so which way the triangles wind does not matter.
        private static Mesh BuildArrow()
        {
            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();

            AddBox(vertices, triangles, new Vector3(0f, SHAFT_LENGTH * .5f, 0f),
                new Vector3(SHAFT_RADIUS, SHAFT_LENGTH * .5f, SHAFT_RADIUS));

            int apex = vertices.Count;
            vertices.Add(new Vector3(0f, 1f, 0f));

            int centre = vertices.Count;
            vertices.Add(new Vector3(0f, SHAFT_LENGTH, 0f));

            int firstRing = vertices.Count;

            for (int segment = 0; segment < HEAD_SEGMENTS; segment++)
            {
                float angle = segment / (float)HEAD_SEGMENTS * Mathf.PI * 2f;
                vertices.Add(new Vector3(Mathf.Cos(angle) * HEAD_RADIUS, SHAFT_LENGTH, Mathf.Sin(angle) * HEAD_RADIUS));
            }

            for (int segment = 0; segment < HEAD_SEGMENTS; segment++)
            {
                int here = firstRing + segment;
                int next = firstRing + (segment + 1) % HEAD_SEGMENTS;

                triangles.Add(here);
                triangles.Add(next);
                triangles.Add(apex);

                triangles.Add(next);
                triangles.Add(here);
                triangles.Add(centre);
            }

            return AsMesh(vertices, triangles);
        }

        // The same shaft with a box on the end instead of a head, and the box ends where
        // the arrow's point would have, so switching mode does not change how far out the
        // handles reach or how far a drag has to travel.
        private static Mesh BuildArm()
        {
            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();

            AddBox(vertices, triangles, new Vector3(0f, ARM_LENGTH * .5f, 0f),
                new Vector3(SHAFT_RADIUS, ARM_LENGTH * .5f, SHAFT_RADIUS));

            AddBox(vertices, triangles, new Vector3(0f, 1f - ARM_BOX, 0f), Vector3.one * ARM_BOX);

            return AsMesh(vertices, triangles);
        }

        // A ring about +Y at radius one, built as a square sided tube rather than a flat
        // band. A band lying in the ring's own plane disappears the moment that plane goes
        // edge on to the camera, which is exactly when the ring most needs to be visible
        // enough to aim at.
        private static Mesh BuildRing()
        {
            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();

            for (int segment = 0; segment < RING_SEGMENTS; segment++)
            {
                float angle = segment / (float)RING_SEGMENTS * Mathf.PI * 2f;
                Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));

                vertices.Add(outward * (1f + RING_THICKNESS) + Vector3.up * RING_THICKNESS);
                vertices.Add(outward * (1f - RING_THICKNESS) + Vector3.up * RING_THICKNESS);
                vertices.Add(outward * (1f - RING_THICKNESS) - Vector3.up * RING_THICKNESS);
                vertices.Add(outward * (1f + RING_THICKNESS) - Vector3.up * RING_THICKNESS);
            }

            for (int segment = 0; segment < RING_SEGMENTS; segment++)
            {
                int here = segment * 4;
                int next = (segment + 1) % RING_SEGMENTS * 4;

                for (int side = 0; side < 4; side++)
                {
                    int alongside = (side + 1) % 4;

                    triangles.Add(here + side);
                    triangles.Add(next + side);
                    triangles.Add(next + alongside);

                    triangles.Add(here + side);
                    triangles.Add(next + alongside);
                    triangles.Add(here + alongside);
                }
            }

            return AsMesh(vertices, triangles);
        }

        private static Mesh BuildPlane()
        {
            List<Vector3> vertices = new List<Vector3>
            {
                new Vector3(PLANE_NEAR, PLANE_NEAR, 0f),
                new Vector3(PLANE_FAR, PLANE_NEAR, 0f),
                new Vector3(PLANE_FAR, PLANE_FAR, 0f),
                new Vector3(PLANE_NEAR, PLANE_FAR, 0f)
            };

            List<int> triangles = new List<int> { 0, 1, 2, 0, 2, 3 };

            return AsMesh(vertices, triangles);
        }

        private static Mesh BuildBox(float halfSize)
        {
            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();

            AddBox(vertices, triangles, Vector3.zero, Vector3.one * halfSize);

            return AsMesh(vertices, triangles);
        }

        private static void AddBox(List<Vector3> vertices, List<int> triangles, Vector3 centre, Vector3 extents)
        {
            int first = vertices.Count;

            for (int corner = 0; corner < 8; corner++)
            {
                vertices.Add(centre + new Vector3(
                    (corner & 1) == 0 ? -extents.x : extents.x,
                    (corner & 2) == 0 ? -extents.y : extents.y,
                    (corner & 4) == 0 ? -extents.z : extents.z));
            }

            int[] quads =
            {
                0, 1, 3, 2,
                4, 5, 7, 6,
                0, 1, 5, 4,
                2, 3, 7, 6,
                0, 2, 6, 4,
                1, 3, 7, 5
            };

            for (int quad = 0; quad < quads.Length; quad += 4)
            {
                triangles.Add(first + quads[quad]);
                triangles.Add(first + quads[quad + 1]);
                triangles.Add(first + quads[quad + 2]);

                triangles.Add(first + quads[quad]);
                triangles.Add(first + quads[quad + 2]);
                triangles.Add(first + quads[quad + 3]);
            }
        }

        private static Mesh AsMesh(List<Vector3> vertices, List<int> triangles)
        {
            Mesh mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };

            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0, true);

            return mesh;
        }

        private Material AxisMaterial(int axis)
            => _axisMaterials[axis] ??= Overlay(AXIS_QUEUE + axis);

        private Material PlaneMaterial(int axis)
            => _planeMaterials[axis] ??= Overlay(PLANE_QUEUE + axis);

        private Material CentreMaterial() => _centreMaterial ??= Overlay(CENTRE_QUEUE);

        private Material ScreenMaterial() => _screenMaterial ??= Overlay(SCREEN_QUEUE);

        // Never hidden by the mesh, the same as every other program's handles: the whole
        // point of them is that they can be reached.
        private static Material Overlay(int renderQueue)
        {
            Material material = MeshViewport.LoadMaterial("Hidden/MeshesHub/Overlay", Color.white, renderQueue);
            material.SetInt("_ZTest", (int)CompareFunction.Always);

            return material;
        }

        private static void DestroyIfPresent(UnityEngine.Object target)
        {
            if (target)
                UnityEngine.Object.DestroyImmediate(target);
        }
    }
}
