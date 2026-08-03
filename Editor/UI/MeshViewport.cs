using System;
using System.Collections.Generic;
using MeshesHub.Meshes;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace MeshesHub.UI
{
    // The 3D view in the middle of the window. Unity's own MeshPreview handles its input
    // privately and never gives up its camera, so nothing built on it can turn a mouse
    // position into a ray. Owning the camera is what makes both clicking a face and
    // putting real materials on the mesh possible.
    public class MeshViewport : IDisposable
    {

        private const float FIELD_OF_VIEW = 30f;
        private const float DISTANCE_FACTOR = 3.2f;
        private const float ORBIT_SPEED = .4f;
        private const float PAN_SPEED = .0025f;
        private const float ZOOM_SPEED = .03f;
        private const float MIN_ZOOM = .05f;
        private const float MAX_ZOOM = 10f;
        private const float CLICK_SLOP = 4f;

        // How much of the half height of the view the move handle takes up, whatever it is
        // sitting on and however far away that is.
        private const float GIZMO_SIZE = .42f;

        // A framed face fills a bit less than the view, so what is around it is still
        // there to place it against. Framed exactly, there is nothing to judge it by.
        private const float FOCUS_MARGIN = 1.35f;

        private static readonly Color BACKGROUND = new Color(.16f, .16f, .17f, 1f);
        private static readonly Color SELECTED_COLOR = new Color(1f, .6f, .15f, .5f);

        // A tint alone says nothing over a material that happens to be the same colour
        // as the tint, so the border of the selection is drawn as well. A line reads
        // against anything, which a wash does not.
        private static readonly Color OUTLINE_COLOR = new Color(1f, .97f, .85f, 1f);
        private static readonly Color HOVER_COLOR = new Color(.35f, .75f, 1f, .38f);

        // Faces wearing a real material are being looked at to judge the material, so
        // the fill steps back and lets the outline carry the selection.
        private const float DRESSED_FILL_ALPHA = .22f;

        private static readonly Color XRAY_COLOR = new Color(.62f, .68f, .78f, 1f);
        private static readonly Color WIRE_COLOR = new Color(.72f, .78f, .88f, .3f);

        // Every edge of the mesh drawn as a line, past this many faces, is more lines than
        // anything can be read through and enough of them to be felt. The see-through
        // surface still carries the shape without them.
        private const int MAX_WIRE_FACES = 120000;

        // Which order the overlays land in has to be decided rather than left to the
        // distance sorting a transparent queue would otherwise do, since these all sit on
        // top of one another by design. Higher is later, so the outline draws over the fill.
        private const int XRAY_QUEUE = 2900;
        private const int WIRE_QUEUE = 3000;
        private const int FILL_QUEUE = 3010;
        private const int HOVER_QUEUE = 3020;
        private const int OUTLINE_QUEUE = 3030;

        private PreviewRenderUtility _utility;
        private Material _shaded;
        private Material _depthPrime;
        private Material _selectedOverlay;
        private Material _outlineOverlay;
        private Material _hoverOverlay;
        private Material _xray;
        private Material _wireOverlay;

        private TransformGizmo _gizmo;

        private Mesh _selectionMesh;
        private Mesh _outlineMesh;
        private Mesh _hoverMesh;
        private Mesh _wireMesh;
        private int _builtSelectionVersion = -1;
        private int _builtHoverFace = -1;

        // The highlights are built out of positions, so they go stale when the mesh is
        // moved under a selection that has not itself changed. The window throws its
        // MeshFaces away whenever the mesh does move, which is what this notices.
        private MeshFaces _highlightBuiltFor;
        private int _highlightBuiltAt = -1;

        // Compared by reference: the window throws its MeshFaces away and builds another
        // whenever the mesh underneath changes, so a different one means different wires.
        private MeshFaces _wireBuiltFor;
        private int _wireBuiltAt = -1;

        private Vector2 _orbit = new Vector2(130f, 18f);
        private float _zoom = 1f;
        private Vector2 _pan;

        // What the camera turns about and looks at. Unset it is the middle of the mesh,
        // which is where a view of a whole mesh belongs; set, it is whatever was framed,
        // so turning the mesh after framing a face keeps that face in the middle instead
        // of swinging it off screen.
        private Vector3 _focus;
        private bool _focused;

        // How big the thing just framed is, taken at the next camera update, where how big
        // the mesh is is known and the two can be turned into a zoom.
        private float _pendingRadius;

        private Vector3 _cameraPosition;
        private Quaternion _cameraRotation = Quaternion.identity;
        private float _aspect = 1f;
        private float _nearClip = .01f;
        private float _farClip = 100f;

        private int _dragButton = -1;
        private Vector2 _dragStart;
        private bool _dragged;

        // Where the mesh being drawn stands, taken at the top of every pass. Picking is
        // handed the faces rather than the mesh and needs somewhere to reject a ray that
        // was never going to hit anything.
        private Bounds _meshBounds;

        public int HoverFace { get; private set; } = -1;

        // While UVs are being edited by hand only one material can be worked on at a
        // time, since the panel next door shows one texture. Faces belonging to any
        // other submesh stop answering the mouse rather than quietly joining a selection
        // that is being laid out against a texture they do not wear.
        public int SubMeshLock { get; set; } = -1;

        // The mesh drawn see-through with its edges picked out, and the selection drawn
        // without a depth test so it shows wherever it is rather than only where nothing
        // stands in front of it. This is the only way to look at what "never visible"
        // found, since by definition those faces are behind something.
        public bool XRay { get; set; }

        // The handles in the middle of the selection: arrows, rings or boxes. Off until the
        // window says otherwise, and the window is what hangs the editing itself off them.
        public TransformGizmo Gizmo => _gizmo ??= new TransformGizmo();

        // A right click in the view that did not turn into a drag. Raised from inside the
        // event that was it, since a menu places itself off the event it is opened in.
        public Action ContextClick;

        // A patch of the view the window has drawn something of its own over. The mouse
        // belongs to whatever is drawn there, so nothing in here takes it: without this a
        // click on a field in the corner would turn the mesh at the same time.
        public Rect InputBlock { get; set; }

        // The whole mesh, from where it is always looked at first.
        public void FrameMesh()
        {
            _zoom = 1f;
            _pan = Vector2.zero;
            _focused = false;
            _pendingRadius = 0f;
        }

        // One point, close enough to fill the view with something that size. The camera
        // turns about it from here on, which is the half of framing that matters once the
        // mesh is being turned around again.
        public void Focus(Vector3 point, float radius)
        {
            _focus = point;
            _focused = true;
            _pan = Vector2.zero;
            _pendingRadius = Mathf.Max(radius, 1e-5f);
        }

        // Returns true when something happened that the window needs to redraw for.
        public bool OnGUI(Rect rect, Mesh mesh, MeshFaces faces, FaceSelection selection,
            Material[] subMeshMaterials, bool selecting)
        {
            if (!mesh || rect.width <= 0f || rect.height <= 0f) return false;

            // Kept for the picking below, which is handed the faces and not the mesh, and
            // which runs on every mouse move the window is sent.
            _meshBounds = mesh.bounds;

            UpdateCamera(rect, _meshBounds);

            // Taken whether or not the handle is showing: a control id that comes and goes
            // takes every id handed out after it with it.
            int gizmoControl = GUIUtility.GetControlID(FocusType.Passive);
            float gizmoScale = GizmoScale(Gizmo.Pivot);

            // Nothing under the overlay is the gizmo's to take. An empty rect contains no
            // point, so it turns down the press without having to know why. A drag already
            // under way is unaffected, since that goes by which control is holding the
            // mouse rather than by where the mouse is.
            Rect reachable = InputBlock.Contains(Event.current.mousePosition) ? Rect.zero : rect;

            // Before the view's own input, so a press that lands on an arrow moves the
            // selection rather than turning the mesh.
            bool changed = Gizmo.OnInput(gizmoControl, reachable, RayFrom(rect, Event.current.mousePosition),
                gizmoScale, _cameraRotation * Vector3.forward);

            changed |= HandleInput(rect, faces, selection, selecting);

            if (Event.current.type == EventType.Repaint)
                Render(rect, mesh, faces, selection, subMeshMaterials, selecting, gizmoScale);

            return changed;
        }

        // What keeps the handle the same size on screen: how much of the view a unit at
        // that distance covers, worked back from the field of view.
        private float GizmoScale(Vector3 pivot)
        {
            float distance = Vector3.Dot(pivot - _cameraPosition, _cameraRotation * Vector3.forward);

            return Mathf.Max(distance, .0001f) * Mathf.Tan(FIELD_OF_VIEW * .5f * Mathf.Deg2Rad) * GIZMO_SIZE;
        }

        public void Dispose()
        {
            _utility?.Cleanup();
            _utility = null;

            _gizmo?.Dispose();
            _gizmo = null;

            DestroyIfPresent(_shaded);
            DestroyIfPresent(_depthPrime);
            DestroyIfPresent(_selectedOverlay);
            DestroyIfPresent(_outlineOverlay);
            DestroyIfPresent(_hoverOverlay);
            DestroyIfPresent(_xray);
            DestroyIfPresent(_wireOverlay);
            DestroyIfPresent(_selectionMesh);
            DestroyIfPresent(_outlineMesh);
            DestroyIfPresent(_hoverMesh);
            DestroyIfPresent(_wireMesh);

            _shaded = null;
            _depthPrime = null;
            _selectedOverlay = null;
            _outlineOverlay = null;
            _hoverOverlay = null;
            _xray = null;
            _wireOverlay = null;
            _selectionMesh = null;
            _outlineMesh = null;
            _hoverMesh = null;
            _wireMesh = null;
            _wireBuiltFor = null;
            _highlightBuiltFor = null;
            _wireBuiltAt = -1;
            _highlightBuiltAt = -1;
        }

        private void UpdateCamera(Rect rect, Bounds bounds)
        {
            float radius = bounds.extents.magnitude;
            if (radius <= 0f) radius = 1f;

            // Held over from a frame, since how far back to stand is the size of the thing
            // framed against the size of the mesh, and only one of those was known then.
            if (_pendingRadius > 0f)
            {
                _zoom = Mathf.Clamp(_pendingRadius * FOCUS_MARGIN / radius, MIN_ZOOM, MAX_ZOOM);
                _pendingRadius = 0f;
            }

            _cameraRotation = Quaternion.Euler(_orbit.y, _orbit.x, 0f);

            Vector3 middle = _focused ? _focus : bounds.center;
            Vector3 target = middle + _cameraRotation * new Vector3(_pan.x * radius, _pan.y * radius, 0f);
            _cameraPosition = target - _cameraRotation * Vector3.forward * (radius * DISTANCE_FACTOR * _zoom);

            _aspect = rect.height <= 0f ? 1f : rect.width / rect.height;
            _nearClip = radius * .01f;
            _farClip = radius * 60f;
        }

        private bool HandleInput(Rect rect, MeshFaces faces, FaceSelection selection, bool selecting)
        {
            int controlId = GUIUtility.GetControlID(FocusType.Passive, rect);
            Event current = Event.current;
            bool changed = false;

            switch (current.GetTypeForControl(controlId))
            {
                case EventType.MouseDown:
                    if (!Reaches(rect, current.mousePosition)) break;

                    GUIUtility.hotControl = controlId;

                    // Clicking in the view puts the keyboard down, so the shortcuts the
                    // window listens for are not still being read by a text field that
                    // was typed into earlier.
                    GUIUtility.keyboardControl = 0;

                    _dragButton = current.button;
                    _dragStart = current.mousePosition;
                    _dragged = false;
                    current.Use();
                    break;

                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != controlId) break;

                    if ((current.mousePosition - _dragStart).sqrMagnitude > CLICK_SLOP * CLICK_SLOP)
                        _dragged = true;

                    // How far a pixel of panning goes is how far away the camera is, and
                    // the zoom is exactly that. It used to divide by it, which made panning
                    // fly off the moment anything was looked at closely, and that is
                    // every time something is framed.
                    if (_dragButton == 2 || current.alt)
                        _pan -= new Vector2(current.delta.x, -current.delta.y) * PAN_SPEED * Mathf.Max(_zoom, MIN_ZOOM);
                    else
                        _orbit += new Vector2(current.delta.x, current.delta.y) * ORBIT_SPEED;

                    current.Use();
                    changed = true;
                    break;

                case EventType.MouseUp:
                    if (GUIUtility.hotControl != controlId) break;

                    GUIUtility.hotControl = 0;

                    // A press that did not turn into a drag is a click. Sharing the left
                    // button between orbiting and picking this way keeps the mesh
                    // turnable while faces are being chosen.
                    if (!_dragged && _dragButton == 0 && selecting)
                        changed = Pick(rect, current, faces, selection);

                    // And the right button the same way: a drag turns the mesh, a click
                    // asks what to do with what is selected.
                    if (!_dragged && _dragButton == 1)
                        ContextClick?.Invoke();

                    _dragButton = -1;
                    current.Use();
                    break;

                case EventType.ScrollWheel:
                    if (!Reaches(rect, current.mousePosition)) break;

                    _zoom = Mathf.Clamp(_zoom * (1f + current.delta.y * ZOOM_SPEED), MIN_ZOOM, MAX_ZOOM);
                    current.Use();
                    changed = true;
                    break;

                case EventType.MouseMove:
                    if (!selecting) break;

                    int wasHovering = HoverFace;
                    HoverFace = Reaches(rect, current.mousePosition)
                        && TryPick(rect, current.mousePosition, faces, out int hovered)
                        && !Blocked(faces, hovered)
                        ? hovered
                        : -1;

                    if (wasHovering != HoverFace)
                        changed = true;

                    break;
            }

            return changed;
        }

        // Inside the view and not under whatever the window has drawn over it.
        private bool Reaches(Rect rect, Vector2 mousePosition)
            => rect.Contains(mousePosition) && !InputBlock.Contains(mousePosition);

        private bool Pick(Rect rect, Event current, MeshFaces faces, FaceSelection selection)
        {
            bool removing = current.control || current.command;

            // Taking a face out of the selection in X-Ray has to be able to reach the ones
            // behind the surface, since those are the ones that mode exists to show. It
            // looks only at selected faces, which is the one thing removing can mean, so
            // the face in front is not taken instead of the buried one being aimed at.
            FaceSelection reachable = XRay && removing ? selection : null;

            if (!TryPick(rect, current.mousePosition, faces, out int face, reachable))
            {
                if (current.shift || removing) return false;

                selection.Clear();
                return true;
            }

            // A click on a face that is locked out is left alone entirely. Clearing the
            // selection there would throw away the work of picking it while the mouse
            // was only a few pixels off the piece being laid out.
            if (Blocked(faces, face)) return false;

            if (removing)
                selection.Remove(face);
            else if (current.shift)
                selection.Toggle(face);
            else
                selection.Set(face);

            return true;
        }

        private bool Blocked(MeshFaces faces, int face) => SubMeshLock >= 0 && faces.SubMeshOf(face) != SubMeshLock;

        private bool TryPick(Rect rect, Vector2 mousePosition, MeshFaces faces, out int picked)
            => TryPick(rect, mousePosition, faces, out picked, null);

        // The nearest face the cursor is over. With onlySelected supplied, the nearest one
        // that is already in that selection, which is how a buried face is reached.
        private bool TryPick(Rect rect, Vector2 mousePosition, MeshFaces faces, out int picked, FaceSelection onlySelected)
        {
            picked = -1;
            if (faces == null) return false;

            Ray ray = RayFrom(rect, mousePosition);

            // The cursor spends most of its time over the background rather than over the
            // mesh, and every one of those moves used to be measured against every triangle
            // in it before arriving at nothing. One box test answers all of them.
            if (!_meshBounds.IntersectRay(ray)) return false;

            Vector3[] positions = faces.Positions;
            float nearest = float.MaxValue;

            for (int face = 0; face < faces.FaceCount; face++)
            {
                if (onlySelected != null && !onlySelected.Contains(face)) continue;

                Vector3 a = positions[faces.Corner(face, 0)];
                Vector3 b = positions[faces.Corner(face, 1)];
                Vector3 c = positions[faces.Corner(face, 2)];

                if (!RayHitsTriangle(ray, a, b, c, out float distance)) continue;
                if (distance >= nearest) continue;

                nearest = distance;
                picked = face;
            }

            return picked >= 0;
        }

        private Ray RayFrom(Rect rect, Vector2 mousePosition)
        {
            Vector2 local = mousePosition - rect.position;
            float x = local.x / rect.width * 2f - 1f;
            float y = 1f - local.y / rect.height * 2f;

            float halfHeight = Mathf.Tan(FIELD_OF_VIEW * .5f * Mathf.Deg2Rad);
            Vector3 direction = _cameraRotation * new Vector3(x * halfHeight * _aspect, y * halfHeight, 1f);

            return new Ray(_cameraPosition, direction.normalized);
        }

        // Moller Trumbore, taking hits from either side so an open mesh can still be
        // picked when it is being looked at from behind.
        private static bool RayHitsTriangle(Ray ray, Vector3 a, Vector3 b, Vector3 c, out float distance)
        {
            distance = 0f;

            Vector3 edge1 = b - a;
            Vector3 edge2 = c - a;
            Vector3 across = Vector3.Cross(ray.direction, edge2);
            float determinant = Vector3.Dot(edge1, across);

            if (Mathf.Abs(determinant) < 1e-8f) return false;

            float inverse = 1f / determinant;
            Vector3 toStart = ray.origin - a;

            float u = Vector3.Dot(toStart, across) * inverse;
            if (u < 0f || u > 1f) return false;

            Vector3 along = Vector3.Cross(toStart, edge1);
            float v = Vector3.Dot(ray.direction, along) * inverse;
            if (v < 0f || u + v > 1f) return false;

            distance = Vector3.Dot(edge2, along) * inverse;
            return distance > 0f;
        }

        private void Render(Rect rect, Mesh mesh, MeshFaces faces, FaceSelection selection,
            Material[] subMeshMaterials, bool selecting, float gizmoScale)
        {
            PreviewRenderUtility utility = Utility();
            utility.BeginPreview(rect, GUIStyle.none);

            Camera camera = utility.camera;
            camera.transform.position = _cameraPosition;
            camera.transform.rotation = _cameraRotation;
            camera.fieldOfView = FIELD_OF_VIEW;
            camera.nearClipPlane = _nearClip;
            camera.farClipPlane = _farClip;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = BACKGROUND;

            if (XRay)
                DrawXRay(utility, mesh, faces);
            else
                DrawSolid(utility, mesh, subMeshMaterials);

            // Drawn whether or not picking is on. Only the hover follows the toggle: what
            // is already selected has to stay on screen, or turning picking off looks
            // exactly like losing the selection.
            DrawHighlights(utility, faces, selection, subMeshMaterials != null && !XRay, selecting);

            // Last, and testing no depth, so the handle can always be reached however far
            // inside the mesh the selection it is sitting on happens to be.
            Gizmo.Draw(utility, gizmoScale, _cameraPosition, _cameraRotation * Vector3.forward);

            camera.Render();
            GUI.DrawTexture(rect, utility.EndPreview(), ScaleMode.StretchToFill, false);
        }

        private void DrawSolid(PreviewRenderUtility utility, Mesh mesh, Material[] subMeshMaterials)
        {
            // Depth first, from a pass that writes nothing but depth. A transparent
            // material writes none of its own, and everything after this relies on
            // knowing what is actually in front.
            for (int subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
                utility.DrawMesh(mesh, Matrix4x4.identity, DepthPrime(), subMesh);

            for (int subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
                utility.DrawMesh(mesh, Matrix4x4.identity, MaterialFor(subMeshMaterials, subMesh), subMesh);
        }

        // No depth is laid down at all here. Nothing in this mode tests against it, and
        // priming it would only cost a pass, so what comes out is every layer of the mesh
        // adding onto the ones behind it.
        private void DrawXRay(PreviewRenderUtility utility, Mesh mesh, MeshFaces faces)
        {
            for (int subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
                utility.DrawMesh(mesh, Matrix4x4.identity, XRayGhost(), subMesh);

            if (faces == null || faces.FaceCount > MAX_WIRE_FACES) return;

            if (_wireBuiltFor != faces || _wireBuiltAt != faces.PositionVersion)
            {
                _wireMesh = BuildWireMesh(faces, _wireMesh);
                _wireBuiltFor = faces;
                _wireBuiltAt = faces.PositionVersion;
            }

            if (_wireMesh && _wireMesh.vertexCount > 0)
                utility.DrawMesh(_wireMesh, Matrix4x4.identity, WireOverlay(), 0);
        }

        private void DrawHighlights(PreviewRenderUtility utility, MeshFaces faces, FaceSelection selection,
            bool wearingMaterials, bool selecting)
        {
            if (faces == null) return;

            // The same faces with the vertices somewhere else counts as much as a different
            // set of faces: everything here is built out of the positions.
            bool moved = _highlightBuiltFor != faces || _highlightBuiltAt != faces.PositionVersion;

            if (_builtSelectionVersion != selection.Version || moved)
            {
                _selectionMesh = BuildFaceMesh(faces, selection.Faces, _selectionMesh);
                _outlineMesh = BuildOutlineMesh(faces, selection.Faces, _outlineMesh);
                _builtSelectionVersion = selection.Version;
            }

            // Nothing is under the cursor as far as this is concerned while picking is off,
            // which also clears a hover left over from before it was turned off.
            int hovered = selecting ? HoverFace : -1;

            if (_builtHoverFace != hovered || moved)
            {
                _hoverMesh = BuildFaceMesh(faces, hovered >= 0 ? new[] { hovered } : Array.Empty<int>(), _hoverMesh);
                _builtHoverFace = hovered;
            }

            _highlightBuiltFor = faces;
            _highlightBuiltAt = faces.PositionVersion;

            // Safe to change these on a shared material here because each one is handed to
            // DrawMesh once a frame, and nothing is read until the camera renders
            // everything that was queued.
            SetDepthTest(SelectedOverlay());
            SetDepthTest(HoverOverlay());
            SetDepthTest(OutlineOverlay());

            if (_selectionMesh && _selectionMesh.vertexCount > 0)
            {
                Color fill = SELECTED_COLOR;
                if (wearingMaterials)
                    fill.a = DRESSED_FILL_ALPHA;

                SelectedOverlay().SetColor("_Color", fill);
                utility.DrawMesh(_selectionMesh, Matrix4x4.identity, SelectedOverlay(), 0);
            }

            if (_hoverMesh && _hoverMesh.vertexCount > 0)
                utility.DrawMesh(_hoverMesh, Matrix4x4.identity, HoverOverlay(), 0);

            if (_outlineMesh && _outlineMesh.vertexCount > 0)
                utility.DrawMesh(_outlineMesh, Matrix4x4.identity, OutlineOverlay(), 0);
        }

        private void SetDepthTest(Material overlay)
            => overlay.SetInt("_ZTest", (int)(XRay ? CompareFunction.Always : CompareFunction.LessEqual));

        // Every edge of the mesh, once each. Welded keys are what stop an edge that two
        // faces share being drawn twice, and stop a seam where the vertices were split
        // showing up as a doubled line.
        private static Mesh BuildWireMesh(MeshFaces faces, Mesh reuse)
        {
            Mesh result = reuse;
            if (!result)
            {
                result = new Mesh();
                result.hideFlags = HideFlags.HideAndDontSave;
            }

            result.Clear();
            if (faces.FaceCount == 0) return result;

            int[] welded = faces.Welded;
            Vector3[] positions = faces.Positions;
            HashSet<long> drawn = new HashSet<long>();
            List<Vector3> points = new List<Vector3>();

            for (int face = 0; face < faces.FaceCount; face++)
            {
                for (int corner = 0; corner < 3; corner++)
                {
                    int a = faces.Corner(face, corner);
                    int b = faces.Corner(face, (corner + 1) % 3);

                    if (!drawn.Add(MeshFaces.EdgeKey(welded[a], welded[b]))) continue;

                    points.Add(positions[a]);
                    points.Add(positions[b]);
                }
            }

            return AsLines(result, points);
        }

        // The border of the selected region: every edge used by exactly one selected
        // face. Edges are matched on welded vertices, so two selected faces meeting
        // across a UV seam still count as joined and no line is drawn between them.
        private static Mesh BuildOutlineMesh(MeshFaces faces, IReadOnlyList<int> chosen, Mesh reuse)
        {
            Mesh result = reuse;
            if (!result)
            {
                result = new Mesh();
                result.hideFlags = HideFlags.HideAndDontSave;
            }

            result.Clear();
            if (chosen.Count == 0) return result;

            int[] welded = faces.Welded;
            Vector3[] positions = faces.Positions;
            Dictionary<long, EdgeSpan> spans = new Dictionary<long, EdgeSpan>();

            foreach (int face in chosen)
            {
                for (int corner = 0; corner < 3; corner++)
                {
                    int a = faces.Corner(face, corner);
                    int b = faces.Corner(face, (corner + 1) % 3);
                    long key = MeshFaces.EdgeKey(welded[a], welded[b]);

                    if (spans.TryGetValue(key, out EdgeSpan span))
                    {
                        span.Uses++;
                        spans[key] = span;
                        continue;
                    }

                    spans.Add(key, new EdgeSpan { A = positions[a], B = positions[b], Uses = 1 });
                }
            }

            List<Vector3> points = new List<Vector3>();
            foreach (EdgeSpan span in spans.Values)
            {
                if (span.Uses != 1) continue;

                points.Add(span.A);
                points.Add(span.B);
            }

            return AsLines(result, points);
        }

        private static Mesh AsLines(Mesh result, List<Vector3> points)
        {
            if (points.Count == 0) return result;

            int[] indices = new int[points.Count];
            for (int i = 0; i < indices.Length; i++)
                indices[i] = i;

            result.indexFormat = points.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            result.SetVertices(points);
            result.SetIndices(indices, MeshTopology.Lines, 0, false);
            result.RecalculateBounds();

            return result;
        }

        private static Mesh BuildFaceMesh(MeshFaces faces, IReadOnlyList<int> chosen, Mesh reuse)
        {
            Mesh result = reuse;
            if (!result)
            {
                result = new Mesh();
                result.hideFlags = HideFlags.HideAndDontSave;
            }

            result.Clear();
            if (chosen.Count == 0) return result;

            Vector3[] positions = new Vector3[chosen.Count * 3];
            int[] triangles = new int[chosen.Count * 3];
            Vector3[] source = faces.Positions;

            for (int i = 0; i < chosen.Count; i++)
            {
                int face = chosen[i];

                for (int corner = 0; corner < 3; corner++)
                {
                    positions[i * 3 + corner] = source[faces.Corner(face, corner)];
                    triangles[i * 3 + corner] = i * 3 + corner;
                }
            }

            result.indexFormat = positions.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            result.vertices = positions;
            result.SetTriangles(triangles, 0, false);
            result.RecalculateBounds();

            return result;
        }

        private Material MaterialFor(Material[] subMeshMaterials, int subMesh)
        {
            bool supplied = subMeshMaterials != null && subMesh < subMeshMaterials.Length && subMeshMaterials[subMesh];
            return supplied ? subMeshMaterials[subMesh] : Shaded();
        }

        private PreviewRenderUtility Utility()
        {
            if (_utility != null) return _utility;

            _utility = new PreviewRenderUtility();
            _utility.ambientColor = new Color(.26f, .26f, .29f, 0f);

            _utility.lights[0].intensity = 1.3f;
            _utility.lights[0].transform.rotation = Quaternion.Euler(32f, 34f, 0f);
            _utility.lights[1].intensity = .8f;
            _utility.lights[1].transform.rotation = Quaternion.Euler(-18f, -142f, 0f);

            return _utility;
        }

        private Material Shaded() => _shaded ??= LoadMaterial("Hidden/MeshesHub/Preview", Color.white);

        private Material DepthPrime() => _depthPrime ??= LoadMaterial("Hidden/MeshesHub/DepthOnly", Color.clear);

        private Material SelectedOverlay()
            => _selectedOverlay ??= LoadMaterial("Hidden/MeshesHub/Overlay", SELECTED_COLOR, FILL_QUEUE);

        private Material OutlineOverlay()
            => _outlineOverlay ??= LoadMaterial("Hidden/MeshesHub/Overlay", OUTLINE_COLOR, OUTLINE_QUEUE);

        private Material HoverOverlay()
            => _hoverOverlay ??= LoadMaterial("Hidden/MeshesHub/Overlay", HOVER_COLOR, HOVER_QUEUE);

        private Material XRayGhost() => _xray ??= LoadMaterial("Hidden/MeshesHub/XRay", XRAY_COLOR, XRAY_QUEUE);

        // The wires are drawn with the overlay shader rather than one of their own, and
        // always without a depth test, since they only ever appear in X-Ray.
        private Material WireOverlay()
        {
            if (_wireOverlay) return _wireOverlay;

            _wireOverlay = LoadMaterial("Hidden/MeshesHub/Overlay", WIRE_COLOR, WIRE_QUEUE);
            _wireOverlay.SetInt("_ZTest", (int)CompareFunction.Always);

            return _wireOverlay;
        }

        // Shared with the move handle, which draws through the same overlay shader.
        internal static Material LoadMaterial(string shaderName, Color color, int renderQueue)
        {
            Material material = LoadMaterial(shaderName, color);
            material.renderQueue = renderQueue;

            return material;
        }

        private static Material LoadMaterial(string shaderName, Color color)
        {
            Shader shader = Shader.Find(shaderName);
            if (!shader)
            {
                Debug.LogWarning($"Meshes Hub could not find the shader \"{shaderName}\". The viewport will draw untinted.");
                shader = Shader.Find("Hidden/Internal-Colored");
            }

            Material material = new Material(shader);
            material.hideFlags = HideFlags.HideAndDontSave;
            material.SetColor("_Color", color);

            return material;
        }

        private struct EdgeSpan
        {

            public Vector3 A;
            public Vector3 B;
            public int Uses;
        }

        private static void DestroyIfPresent(UnityEngine.Object target)
        {
            if (target)
                UnityEngine.Object.DestroyImmediate(target);
        }
    }
}
