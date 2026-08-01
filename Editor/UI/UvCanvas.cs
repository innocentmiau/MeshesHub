using System;
using System.Collections.Generic;
using MeshesHub.Uv;
using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    // UV space, drawn flat. The 0 to 1 square is the texture, the tiles around it are
    // the same texture repeating, and what is drawn on top is only the faces picked in
    // the 3D view next door.
    //
    // Everything is drawn inside a GUI group so a layout that runs off the edge is
    // clipped rather than painted across the rest of the window, which also means every
    // coordinate in here is local to the pane.
    public class UvCanvas
    {

        private const float MIN_SCALE = 24f;
        private const float MAX_SCALE = 40000f;
        private const float ZOOM_SPEED = .05f;
        private const float FRAME_MARGIN = .82f;
        private const float PICK_RADIUS = 10f;
        private const float DOT_RADIUS = 2f;
        private const float CLICK_SLOP = 4f;
        private const float MIN_GRID_SPACING = 6f;
        private const float PIVOT_ARM = 6f;

        private static readonly Vector3 PARKED = new Vector3(-10000f, -10000f, 0f);
        private const int MAX_TILES = 9;
        private const int MAX_FILLED_FACES = 2000;

        private static readonly Color BACKGROUND = new Color(.13f, .13f, .14f, 1f);
        private static readonly Color OUTSIDE_TILE = new Color(1f, 1f, 1f, .25f);
        private static readonly Color GRID_LINE = new Color(1f, 1f, 1f, .07f);
        private static readonly Color UNIT_BORDER = new Color(1f, 1f, 1f, .5f);
        private static readonly Color WIRE = new Color(.6f, .82f, 1f, .55f);
        private static readonly Color SELECTED = new Color(1f, .6f, .15f, 1f);
        private static readonly Color SELECTED_FILL = new Color(1f, .6f, .15f, .22f);
        private static readonly Color HOVER = new Color(.35f, .75f, 1f, .8f);
        private static readonly Color PIVOT_MARK = new Color(1f, .97f, .85f, .9f);
        private static readonly Color BAND_FILL = new Color(.35f, .75f, 1f, .12f);
        private static readonly Color BAND_LINE = new Color(.35f, .75f, 1f, .7f);

        private float _scale = 200f;
        private Vector2 _pan;
        private Vector2 _origin;
        private float _width = 1f;
        private float _height = 1f;
        private bool _framed;

        private int _dragButton = -1;
        private bool _dragged;
        private bool _panning;
        private bool _transforming;
        private bool _banding;
        private bool _editing;
        private Vector2 _dragStart;
        private Vector2 _lastMouse;
        private UvHit _pressed = UvHit.NONE;
        private UvHit _hover = UvHit.NONE;

        private Vector3[] _wireLines = Array.Empty<Vector3>();
        private Vector3[] _hotLines = Array.Empty<Vector3>();
        private Vector3[] _dots = Array.Empty<Vector3>();
        private Vector3[] _hotDots = Array.Empty<Vector3>();
        private Vector3[] _gridLines = Array.Empty<Vector3>();
        private readonly Vector3[] _pivotLines = new Vector3[4];
        private readonly Vector3[] _polygon = new Vector3[3];
        private readonly List<Vector2> _clipA = new List<Vector2>();
        private readonly List<Vector2> _clipB = new List<Vector2>();

        // Called before the first change of a drag. The window splits vertices there if
        // it has to, so nothing in here has to know that a mesh was rebuilt underneath.
        public Action BeginEdit { get; set; }

        public void FrameUnitSquare()
        {
            FrameArea(new Rect(0f, 0f, 1f, 1f));
            _framed = true;
        }

        public void FrameSelection(UvEditSession session)
        {
            Rect bounds = session.HasSelection ? session.SelectionBounds() : session.Bounds();

            if (bounds.width <= 0f && bounds.height <= 0f)
                bounds = new Rect(bounds.x - .5f, bounds.y - .5f, 1f, 1f);

            FrameArea(bounds);
            _framed = true;
        }

        // Returns true when something happened that the window needs to redraw for.
        public bool OnGUI(Rect rect, UvEditSession session, UvEditorSettings settings, Texture background)
        {
            // A layout pass hands out a placeholder rect, so the pane only learns its
            // size from the passes that know it. Input still runs either way, since
            // dropping out early would hand out control ids in one pass and not the
            // other, which is what IMGUI will not have.
            bool sized = rect.width > 1f && rect.height > 1f;

            if (sized)
            {
                _width = rect.width;
                _height = rect.height;
                _origin = rect.position;

                if (!_framed)
                    FrameUnitSquare();
            }

            bool changed = HandleInput(rect, session, settings);

            if (sized && Event.current.type == EventType.Repaint)
                Draw(rect, session, settings, background);

            return changed;
        }

        private Vector2 ToLocal(Vector2 uv)
            => new Vector2(_pan.x + uv.x * _scale, _height - (_pan.y + uv.y * _scale));

        private Vector2 ToUv(Vector2 local)
            => new Vector2((local.x - _pan.x) / _scale, (_height - local.y - _pan.y) / _scale);

        private void FrameArea(Rect area)
        {
            float width = Mathf.Max(area.width, .05f);
            float height = Mathf.Max(area.height, .05f);

            _scale = Mathf.Clamp(Mathf.Min(_width / width, _height / height) * FRAME_MARGIN, MIN_SCALE, MAX_SCALE);
            _pan = new Vector2(_width * .5f - area.center.x * _scale, _height * .5f - area.center.y * _scale);
        }

        private bool HandleInput(Rect rect, UvEditSession session, UvEditorSettings settings)
        {
            int controlId = GUIUtility.GetControlID(FocusType.Passive, rect);
            Event current = Event.current;
            Vector2 local = current.mousePosition - rect.position;
            bool inside = rect.Contains(current.mousePosition);
            bool changed = false;

            // Keys are read straight off the event rather than through the control,
            // since this pane never takes keyboard focus. Only while nothing else has
            // it either, or typing a name into the field at the bottom of the window
            // would be read in here as shortcuts.
            if (current.type == EventType.KeyDown && inside && GUIUtility.keyboardControl == 0)
                return HandleKey(session, settings, current);

            switch (current.GetTypeForControl(controlId))
            {
                case EventType.MouseDown:
                    if (!inside) break;

                    GUIUtility.hotControl = controlId;

                    // Same as the 3D view: a click here means the keyboard belongs to
                    // the window again, not to whatever was last typed into.
                    GUIUtility.keyboardControl = 0;

                    _dragButton = current.button;
                    _dragStart = local;
                    _lastMouse = local;
                    _dragged = false;
                    _editing = false;
                    _panning = current.button != 0 || current.alt;
                    _transforming = false;
                    _banding = false;
                    _pressed = UvHit.NONE;

                    if (!_panning && session.HasUvs)
                    {
                        _pressed = Pick(session, settings, local);
                        _transforming = _pressed.SelectedIn(session, settings.element);
                        _banding = !_transforming;
                    }

                    current.Use();
                    break;

                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != controlId) break;

                    if ((local - _dragStart).sqrMagnitude > CLICK_SLOP * CLICK_SLOP)
                        _dragged = true;

                    if (_panning)
                        _pan += new Vector2(current.delta.x, -current.delta.y);
                    else if (_transforming && _dragged)
                        Transform(session, settings, local, current);

                    _lastMouse = local;
                    current.Use();
                    changed = true;
                    break;

                case EventType.MouseUp:
                    if (GUIUtility.hotControl != controlId) break;

                    GUIUtility.hotControl = 0;

                    if (_transforming && _editing)
                        session.FinishEdit();
                    else if (_banding && _dragged)
                        session.SelectInRect(BandUv(local), settings.element, ModeFrom(current));
                    else if (!_dragged && _dragButton == 0)
                        ClickSelect(session, settings, current);

                    _panning = false;
                    _transforming = false;
                    _banding = false;
                    _editing = false;
                    _dragButton = -1;
                    current.Use();
                    changed = true;
                    break;

                case EventType.ScrollWheel:
                    if (!inside) break;

                    Vector2 under = ToUv(local);
                    _scale = Mathf.Clamp(_scale * (1f - current.delta.y * ZOOM_SPEED), MIN_SCALE, MAX_SCALE);
                    _pan = new Vector2(local.x - under.x * _scale, _height - local.y - under.y * _scale);

                    current.Use();
                    changed = true;
                    break;

                case EventType.MouseMove:
                    if (!inside || !session.HasUvs)
                    {
                        changed = !_hover.Equals(UvHit.NONE);
                        _hover = UvHit.NONE;
                        break;
                    }

                    UvHit found = Pick(session, settings, local);
                    changed = !found.Equals(_hover);
                    _hover = found;
                    break;
            }

            return changed;
        }

        private bool HandleKey(UvEditSession session, UvEditorSettings settings, Event current)
        {
            switch (current.keyCode)
            {
                case KeyCode.F:
                    FrameSelection(session);
                    break;

                case KeyCode.A:
                    if (current.alt)
                        session.ClearSelection();
                    else
                        session.SelectAll();

                    break;

                case KeyCode.G:
                    settings.transform = UvTransformMode.MOVE;
                    break;

                case KeyCode.R:
                    settings.transform = UvTransformMode.ROTATE;
                    break;

                case KeyCode.S:
                    settings.transform = UvTransformMode.SCALE;
                    break;

                default:
                    return false;
            }

            current.Use();
            return true;
        }

        private void Transform(UvEditSession session, UvEditorSettings settings, Vector2 local, Event current)
        {
            if (!session.HasSelection) return;

            // The window records a step back on the way through here, once for the whole
            // drag rather than once for every mouse event of it.
            if (!_editing)
            {
                BeginEdit?.Invoke();
                _editing = true;
            }

            Vector2 pivot = ToLocal(session.Pivot());

            switch (settings.transform)
            {
                case UvTransformMode.ROTATE:
                    Vector2 from = _lastMouse - pivot;
                    Vector2 to = local - pivot;
                    if (from.sqrMagnitude < 1f || to.sqrMagnitude < 1f) return;

                    // The pane has y running down and UV space has it running up, so the
                    // turn the mouse describes on screen is the opposite of the one the
                    // UVs have to make.
                    session.Rotate(-Vector2.SignedAngle(from, to));
                    break;

                case UvTransformMode.SCALE:
                    float before = (_lastMouse - pivot).magnitude;
                    float now = (local - pivot).magnitude;
                    if (before < 1f || now < 1f) return;

                    float factor = now / before;
                    session.Scale(new Vector2(factor, factor));
                    break;

                default:
                    Vector2 delta = local - _lastMouse;
                    session.Move(new Vector2(delta.x / _scale, -delta.y / _scale));

                    if (current.control || current.command)
                        session.Snap(settings.gridDivisions);

                    break;
            }
        }

        private void ClickSelect(UvEditSession session, UvEditorSettings settings, Event current)
        {
            UvSelectMode mode = ModeFrom(current);

            if (!_pressed.Any)
            {
                if (mode == UvSelectMode.SET)
                    session.ClearSelection();

                return;
            }

            switch (settings.element)
            {
                case UvElementMode.VERTEX:
                    session.SelectPoint(_pressed.Point, mode);
                    break;

                case UvElementMode.EDGE:
                    session.SelectEdge(_pressed.Edge, mode);
                    break;

                case UvElementMode.FACE:
                    session.SelectFace(_pressed.Face, mode);
                    break;

                default:
                    session.SelectIsland(session.FacePoint(_pressed.Face, 0), mode);
                    break;
            }
        }

        private static UvSelectMode ModeFrom(Event current)
        {
            if (current.control || current.command) return UvSelectMode.REMOVE;
            if (current.shift) return UvSelectMode.ADD;

            return UvSelectMode.SET;
        }

        private Rect BandUv(Vector2 local)
        {
            Vector2 a = ToUv(_dragStart);
            Vector2 b = ToUv(local);

            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        private UvHit Pick(UvEditSession session, UvEditorSettings settings, Vector2 local)
        {
            switch (settings.element)
            {
                case UvElementMode.VERTEX:
                    return new UvHit { Point = NearestPoint(session, local), Edge = -1, Face = -1 };

                case UvElementMode.EDGE:
                    return new UvHit { Point = -1, Edge = NearestEdge(session, local), Face = -1 };

                default:
                    return new UvHit { Point = -1, Edge = -1, Face = FaceUnder(session, ToUv(local)) };
            }
        }

        private int NearestPoint(UvEditSession session, Vector2 local)
        {
            int nearest = -1;
            float best = PICK_RADIUS * PICK_RADIUS;

            for (int point = 0; point < session.PointCount; point++)
            {
                float distance = (ToLocal(session.PointUv(point)) - local).sqrMagnitude;
                if (distance > best) continue;

                best = distance;
                nearest = point;
            }

            return nearest;
        }

        private int NearestEdge(UvEditSession session, Vector2 local)
        {
            int nearest = -1;
            float best = PICK_RADIUS;

            for (int edge = 0; edge < session.EdgeCount; edge++)
            {
                UvEditSession.UvEdge span = session.Edge(edge);
                float distance = DistanceToSegment(local, ToLocal(session.PointUv(span.A)), ToLocal(session.PointUv(span.B)));

                if (distance > best) continue;

                best = distance;
                nearest = edge;
            }

            return nearest;
        }

        // The nearest face rather than the first one hit, so overlapping islands pick the
        // one whose middle is closest to the cursor instead of whichever came first in
        // the index buffer.
        private int FaceUnder(UvEditSession session, Vector2 uv)
        {
            int nearest = -1;
            float best = float.MaxValue;

            for (int face = 0; face < session.FaceCount; face++)
            {
                Vector2 a = session.PointUv(session.FacePoint(face, 0));
                Vector2 b = session.PointUv(session.FacePoint(face, 1));
                Vector2 c = session.PointUv(session.FacePoint(face, 2));

                if (!InTriangle(uv, a, b, c)) continue;

                float distance = (uv - (a + b + c) / 3f).sqrMagnitude;
                if (distance >= best) continue;

                best = distance;
                nearest = face;
            }

            return nearest;
        }

        private static bool InTriangle(Vector2 point, Vector2 a, Vector2 b, Vector2 c)
        {
            float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
            if (Mathf.Abs(area) < 1e-12f) return false;

            float u = ((b.x - point.x) * (c.y - point.y) - (c.x - point.x) * (b.y - point.y)) / area;
            float v = ((c.x - point.x) * (a.y - point.y) - (a.x - point.x) * (c.y - point.y)) / area;

            return u >= 0f && v >= 0f && u + v <= 1f;
        }

        private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 span = b - a;
            float length = span.sqrMagnitude;

            if (length < 1e-6f) return (point - a).magnitude;

            float along = Mathf.Clamp01(Vector2.Dot(point - a, span) / length);
            return (point - (a + span * along)).magnitude;
        }

        // Only the texture goes inside a group, where GUI drawing is clipped for it. The
        // lines are drawn afterwards in window coordinates and cut against the pane by
        // hand, rather than trusting a group to hold Handles in as well.
        private void Draw(Rect rect, UvEditSession session, UvEditorSettings settings, Texture background)
        {
            EditorGUI.DrawRect(rect, BACKGROUND);

            GUI.BeginGroup(rect);
            DrawTiles(background);
            GUI.EndGroup();

            DrawGrid(settings.gridDivisions);

            if (session.HasUvs)
            {
                DrawFaces(session, settings);
                DrawEdges(session);
                DrawPoints(session, settings);
                DrawPivot(session);
            }

            DrawBand();
        }

        // The texture repeats outside the 0 to 1 square the way it will on the mesh,
        // dimmed so it stays obvious which tile is the one being laid out on.
        private void DrawTiles(Texture background)
        {
            if (!background) return;

            Vector2 low = ToUv(new Vector2(0f, _height));
            Vector2 high = ToUv(new Vector2(_width, 0f));

            int fromU = Mathf.FloorToInt(low.x);
            int toU = Mathf.FloorToInt(high.x);
            int fromV = Mathf.FloorToInt(low.y);
            int toV = Mathf.FloorToInt(high.y);

            // Zoomed far enough out that the repeats are a smear anyway, so only the
            // square that matters is drawn.
            if (toU - fromU >= MAX_TILES || toV - fromV >= MAX_TILES)
            {
                fromU = 0;
                toU = 0;
                fromV = 0;
                toV = 0;
            }

            Color was = GUI.color;

            for (int u = fromU; u <= toU; u++)
            {
                for (int v = fromV; v <= toV; v++)
                {
                    Vector2 corner = ToLocal(new Vector2(u, v + 1));
                    GUI.color = u == 0 && v == 0 ? Color.white : OUTSIDE_TILE;
                    GUI.DrawTexture(new Rect(corner.x, corner.y, _scale, _scale), background);
                }
            }

            GUI.color = was;
        }

        private void DrawGrid(int divisions)
        {
            int lines = divisions > 1 ? (divisions - 1) * 2 : 0;
            float spacing = divisions > 0 ? _scale / divisions : _scale;

            EnsureSize(ref _gridLines, (lines + 4) * 2);
            int at = 0;

            for (int step = 1; step < divisions && spacing >= MIN_GRID_SPACING; step++)
            {
                float fraction = (float)step / divisions;

                Write(_gridLines, ref at, ToLocal(new Vector2(fraction, 0f)), ToLocal(new Vector2(fraction, 1f)));
                Write(_gridLines, ref at, ToLocal(new Vector2(0f, fraction)), ToLocal(new Vector2(1f, fraction)));
            }

            FillRest(_gridLines, at);

            Handles.color = GRID_LINE;
            Handles.DrawLines(_gridLines);

            // The border of the texture itself, as four lines rather than a rectangle,
            // because a rectangle cut to fit the pane would draw its sides in the wrong
            // place the moment the square runs off the edge.
            int border = 0;
            Vector2 bottomLeft = ToLocal(Vector2.zero);
            Vector2 topRight = ToLocal(Vector2.one);
            Vector2 bottomRight = new Vector2(topRight.x, bottomLeft.y);
            Vector2 topLeft = new Vector2(bottomLeft.x, topRight.y);

            Write(_gridLines, ref border, bottomLeft, bottomRight);
            Write(_gridLines, ref border, bottomRight, topRight);
            Write(_gridLines, ref border, topRight, topLeft);
            Write(_gridLines, ref border, topLeft, bottomLeft);
            FillRest(_gridLines, border);

            Handles.color = UNIT_BORDER;
            Handles.DrawLines(_gridLines);
        }

        // Fills are worth having up to a point, past which they are a wall of orange and
        // cost a draw call each. The outline of the selection carries it after that.
        private void DrawFaces(UvEditSession session, UvEditorSettings settings)
        {
            if (settings.element == UvElementMode.VERTEX || settings.element == UvElementMode.EDGE) return;
            if (session.FaceCount > MAX_FILLED_FACES) return;

            for (int face = 0; face < session.FaceCount; face++)
            {
                bool hovered = _hover.Face == face;
                if (!session.FaceSelected(face) && !hovered) continue;

                Vector2 a = ToLocal(session.PointUv(session.FacePoint(face, 0)));
                Vector2 b = ToLocal(session.PointUv(session.FacePoint(face, 1)));
                Vector2 c = ToLocal(session.PointUv(session.FacePoint(face, 2)));

                if (!OnScreen(a, b) && !OnScreen(b, c) && !OnScreen(c, a)) continue;

                Handles.color = hovered ? HOVER : SELECTED_FILL;
                FillTriangle(a, b, c);
            }
        }

        // Inside the pane a triangle goes out as it is. One hanging over the edge is cut
        // against the four sides first, since a fill is the one thing here that would
        // otherwise paint straight over the rest of the window.
        private void FillTriangle(Vector2 a, Vector2 b, Vector2 c)
        {
            if (InPane(a) && InPane(b) && InPane(c))
            {
                _polygon[0] = InWindow(a);
                _polygon[1] = InWindow(b);
                _polygon[2] = InWindow(c);
                Handles.DrawAAConvexPolygon(_polygon);
                return;
            }

            _clipA.Clear();
            _clipA.Add(a);
            _clipA.Add(b);
            _clipA.Add(c);

            ClipAgainst(_clipA, _clipB, 0, 0f, false);
            ClipAgainst(_clipB, _clipA, 0, _width, true);
            ClipAgainst(_clipA, _clipB, 1, 0f, false);
            ClipAgainst(_clipB, _clipA, 1, _height, true);

            if (_clipA.Count < 3) return;

            Vector3[] shape = new Vector3[_clipA.Count];
            for (int corner = 0; corner < _clipA.Count; corner++)
                shape[corner] = InWindow(_clipA[corner]);

            Handles.DrawAAConvexPolygon(shape);
        }

        private static void ClipAgainst(List<Vector2> source, List<Vector2> result, int axis, float limit, bool keepBelow)
        {
            result.Clear();
            if (source.Count == 0) return;

            for (int i = 0; i < source.Count; i++)
            {
                Vector2 current = source[i];
                Vector2 next = source[(i + 1) % source.Count];

                bool currentIn = OnKeptSide(current, axis, limit, keepBelow);
                bool nextIn = OnKeptSide(next, axis, limit, keepBelow);

                if (currentIn)
                    result.Add(current);

                if (currentIn == nextIn) continue;

                float from = axis == 0 ? current.x : current.y;
                float to = axis == 0 ? next.x : next.y;

                if (Mathf.Approximately(from, to)) continue;

                result.Add(Vector2.LerpUnclamped(current, next, (limit - from) / (to - from)));
            }
        }

        private static bool OnKeptSide(Vector2 point, int axis, float limit, bool keepBelow)
        {
            float value = axis == 0 ? point.x : point.y;
            return keepBelow ? value <= limit : value >= limit;
        }

        private bool InPane(Vector2 point)
            => point.x >= 0f && point.x <= _width && point.y >= 0f && point.y <= _height;

        private Vector3 InWindow(Vector2 point) => new Vector3(point.x + _origin.x, point.y + _origin.y);

        private void DrawEdges(UvEditSession session)
        {
            // Both buffers are given room for every edge rather than counted first. The
            // ones that do not fit on screen are left out and the tail is written as
            // lines of no length, which costs a little memory and saves a second pass
            // over the whole layout every repaint.
            EnsureSize(ref _hotLines, session.EdgeCount * 2);
            EnsureSize(ref _wireLines, session.EdgeCount * 2);

            int wireAt = 0;
            int hotAt = 0;

            for (int edge = 0; edge < session.EdgeCount; edge++)
            {
                UvEditSession.UvEdge span = session.Edge(edge);
                Vector2 a = ToLocal(session.PointUv(span.A));
                Vector2 b = ToLocal(session.PointUv(span.B));

                if (!OnScreen(a, b)) continue;

                if (session.EdgeSelected(edge))
                    Write(_hotLines, ref hotAt, a, b);
                else
                    Write(_wireLines, ref wireAt, a, b);
            }

            FillRest(_wireLines, wireAt);
            FillRest(_hotLines, hotAt);

            Handles.color = WIRE;
            Handles.DrawLines(_wireLines);

            Handles.color = SELECTED;
            Handles.DrawLines(_hotLines);
        }

        // Dots are three short lines stacked rather than a rectangle each, so however
        // many points are on screen they still go out in two calls.
        private void DrawPoints(UvEditSession session, UvEditorSettings settings)
        {
            if (settings.element == UvElementMode.FACE || settings.element == UvElementMode.ISLAND) return;

            EnsureSize(ref _hotDots, session.PointCount * 6);
            EnsureSize(ref _dots, session.PointCount * 6);

            int plainAt = 0;
            int hotAt = 0;

            for (int point = 0; point < session.PointCount; point++)
            {
                Vector2 at = ToLocal(session.PointUv(point));

                if (!OnScreen(at, at)) continue;

                if (session.PointSelected(point))
                    WriteDot(_hotDots, ref hotAt, at);
                else
                    WriteDot(_dots, ref plainAt, at);
            }

            FillRest(_dots, plainAt);
            FillRest(_hotDots, hotAt);

            Handles.color = WIRE;
            Handles.DrawLines(_dots);

            Handles.color = SELECTED;
            Handles.DrawLines(_hotDots);
        }

        private void DrawPivot(UvEditSession session)
        {
            if (!session.HasSelection) return;

            Vector2 pivot = ToLocal(session.Pivot());
            int at = 0;

            Write(_pivotLines, ref at,
                new Vector2(pivot.x - PIVOT_ARM, pivot.y), new Vector2(pivot.x + PIVOT_ARM, pivot.y));
            Write(_pivotLines, ref at,
                new Vector2(pivot.x, pivot.y - PIVOT_ARM), new Vector2(pivot.x, pivot.y + PIVOT_ARM));
            FillRest(_pivotLines, at);

            Handles.color = PIVOT_MARK;
            Handles.DrawLines(_pivotLines);
        }

        private void DrawBand()
        {
            if (!_banding || !_dragged) return;

            Rect band = Rect.MinMaxRect(
                Mathf.Clamp(Mathf.Min(_dragStart.x, _lastMouse.x), 0f, _width),
                Mathf.Clamp(Mathf.Min(_dragStart.y, _lastMouse.y), 0f, _height),
                Mathf.Clamp(Mathf.Max(_dragStart.x, _lastMouse.x), 0f, _width),
                Mathf.Clamp(Mathf.Max(_dragStart.y, _lastMouse.y), 0f, _height));

            band.position += _origin;

            Handles.DrawSolidRectangleWithOutline(band, BAND_FILL, BAND_LINE);
        }

        // Whether any part of the span could land in the pane at all, so a layout zoomed
        // right into one corner of itself does not walk through everything behind it.
        private bool OnScreen(Vector2 a, Vector2 b)
        {
            float margin = DOT_RADIUS + 1f;

            if (Mathf.Max(a.x, b.x) < -margin || Mathf.Min(a.x, b.x) > _width + margin) return false;
            if (Mathf.Max(a.y, b.y) < -margin || Mathf.Min(a.y, b.y) > _height + margin) return false;

            return true;
        }

        private void WriteDot(Vector3[] buffer, ref int at, Vector2 point)
        {
            for (float offset = -DOT_RADIUS; offset <= DOT_RADIUS; offset += DOT_RADIUS)
            {
                Write(buffer, ref at,
                    new Vector2(point.x - DOT_RADIUS, point.y + offset),
                    new Vector2(point.x + DOT_RADIUS, point.y + offset));
            }
        }

        // Cuts the span down to the part that falls in the pane and moves it into window
        // coordinates. A span with nothing left of it is not written at all.
        private void Write(Vector3[] buffer, ref int at, Vector2 a, Vector2 b)
        {
            if (!ClipToPane(ref a, ref b)) return;

            buffer[at++] = InWindow(a);
            buffer[at++] = InWindow(b);
        }

        private bool ClipToPane(ref Vector2 a, ref Vector2 b)
        {
            float t0 = 0f;
            float t1 = 1f;
            float dx = b.x - a.x;
            float dy = b.y - a.y;

            if (!ClipEdge(-dx, a.x, ref t0, ref t1)) return false;
            if (!ClipEdge(dx, _width - a.x, ref t0, ref t1)) return false;
            if (!ClipEdge(-dy, a.y, ref t0, ref t1)) return false;
            if (!ClipEdge(dy, _height - a.y, ref t0, ref t1)) return false;

            Vector2 start = a;
            Vector2 span = new Vector2(dx, dy);

            a = start + span * t0;
            b = start + span * t1;

            return true;
        }

        private static bool ClipEdge(float towards, float room, ref float t0, ref float t1)
        {
            if (Mathf.Approximately(towards, 0f)) return room >= 0f;

            float crossing = room / towards;

            if (towards < 0f)
            {
                if (crossing > t1) return false;
                if (crossing > t0) t0 = crossing;

                return true;
            }

            if (crossing < t0) return false;
            if (crossing < t1) t1 = crossing;

            return true;
        }

        // The buffers are kept between frames, so whatever is left over from a bigger
        // selection is parked well off the window instead of being drawn again.
        private static void FillRest(Vector3[] buffer, int at)
        {
            for (int i = at; i < buffer.Length; i++)
                buffer[i] = PARKED;
        }

        private static void EnsureSize(ref Vector3[] buffer, int needed)
        {
            if (buffer.Length >= needed && buffer.Length <= needed * 2) return;

            buffer = new Vector3[Mathf.Max(needed, 2)];
        }

        private struct UvHit : IEquatable<UvHit>
        {

            public static readonly UvHit NONE = new UvHit { Point = -1, Edge = -1, Face = -1 };

            public int Point;
            public int Edge;
            public int Face;

            public bool Any => Point >= 0 || Edge >= 0 || Face >= 0;

            public bool SelectedIn(UvEditSession session, UvElementMode element)
            {
                switch (element)
                {
                    case UvElementMode.VERTEX:
                        return Point >= 0 && session.PointSelected(Point);

                    case UvElementMode.EDGE:
                        return Edge >= 0 && session.EdgeSelected(Edge);

                    case UvElementMode.FACE:
                        return Face >= 0 && session.FaceSelected(Face);

                    default:
                        return Face >= 0 && session.PointSelected(session.FacePoint(Face, 0));
                }
            }

            public bool Equals(UvHit other) => Point == other.Point && Edge == other.Edge && Face == other.Face;

            public override bool Equals(object obj) => obj is UvHit other && Equals(other);

            public override int GetHashCode() => (Point * 397 ^ Edge) * 397 ^ Face;
        }
    }
}
