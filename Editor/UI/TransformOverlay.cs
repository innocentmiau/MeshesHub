using System;
using MeshesHub.Meshes;
using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    // The corner of the view while the handles are out: which of the three is showing,
    // where the thing being worked on is sitting, and behind Change, the way to put it
    // somewhere exact without going near the handles. While a turn or a stretch is being
    // dragged the numbers give way to how far it has got, since neither of those moves the
    // point the numbers are about.
    //
    // Drawn over the preview with plain rects rather than through the layout, so it can sit
    // in the corner of a picture the layout knows nothing about. The window keeps the mouse
    // off the mesh underneath it by handing Bounds to the viewport before anything is
    // drawn, since the view would otherwise have taken the click to orbit with.
    public class TransformOverlay
    {

        private const float MARGIN = 6f;
        private const float WIDTH = 244f;
        private const float MODE_HEIGHT = 19f;
        private const float READOUT_HEIGHT = 20f;
        private const float ROW_HEIGHT = 18f;
        private const float CAPTION_HEIGHT = 13f;
        private const float PAD = 4f;
        private const float LABEL_WIDTH = 13f;
        private const float SCRUB_WIDTH = 26f;
        private const float CHANGE_WIDTH = 58f;
        private const float MODE_GAP = 4f;

        // What holding shift multiplies a drag by. The unmodified rate comes from the
        // window, which works it out from how big the mesh is.
        private const float FAST = 8f;

        private static readonly Color PANEL = new Color(.17f, .17f, .18f, .93f);
        private static readonly Color EDGE = new Color(0f, 0f, 0f, .55f);
        private static readonly Color STRIP = new Color(1f, 1f, 1f, .1f);
        private static readonly Color STRIP_HOT = new Color(1f, .82f, .35f, .5f);

        private static readonly string[] MODES = { "Move", "Rotate", "Scale" };

        private GUIStyle _readoutStyle;
        private GUIStyle _stripStyle;

        private int _scrubbing = -1;
        private float _scrubbed;
        private bool _toggleWanted;

        // Kept by the window, so the panel is still open after a recompile.
        public bool Open { get; set; }

        // Which of the three is out. Only ever shown here: a press on one of the buttons
        // goes back to the window, which takes it between passes.
        public TransformMode Mode { get; set; }

        // How far one pixel of dragging moves it.
        public float Step { get; set; } = .01f;

        // What ctrl rounds a drag onto, shared with the handles in the view.
        public float Snap { get; set; }

        // What a turn or a stretch has come to, from the gizmo. Shown in place of the
        // numbers while one is being dragged, and null the rest of the time.
        public string DragLabel { get; set; }

        // A mode asked for by the buttons. Handed over rather than set here, since the
        // panels below draw different fields per mode and the layout for the pass in flight
        // was counted for the one it started in.
        public Action<TransformMode> Picked;

        // The same three the handles raise, in the same order and meaning the same things,
        // so a drag on a strip and a drag on an arrow are one kind of edit.
        public Action Began;
        public Action<Vector3> Moved;
        public Action Ended;

        // A number typed in rather than dragged to: one move, by that much, at once.
        public Action<Vector3> Typed;

        // What the view must leave alone, worked out before anything is drawn. Sized for
        // the panel whether or not it is open, so the answer never disagrees with what
        // ends up on screen partway through a pass.
        public Rect Bounds(Rect viewport)
        {
            float height = MODE_HEIGHT + READOUT_HEIGHT + (Open ? PanelHeight() : 0f);

            return new Rect(viewport.x + MARGIN, viewport.y + MARGIN,
                Mathf.Min(WIDTH, Mathf.Max(viewport.width - MARGIN * 2f, 0f)), height);
        }

        public void OnGUI(Rect viewport, Vector3 position, string what)
        {
            Rect bounds = Bounds(viewport);
            Rect modes = new Rect(bounds.x, bounds.y, bounds.width, MODE_HEIGHT);
            Rect readout = new Rect(bounds.x, modes.yMax, bounds.width, READOUT_HEIGHT);

            Box(modes);
            DrawModes(modes);

            Box(readout);
            DrawReadout(readout, position);

            if (Open)
                DrawPanel(new Rect(bounds.x, readout.yMax, bounds.width, PanelHeight()), position, what);

            // Taken at the end of the pass. Opening the panel halfway through one would
            // hand out control ids the rest of the pass was not drawn for.
            if (_toggleWanted)
            {
                Open = !Open;
                _toggleWanted = false;
            }
        }

        private static float PanelHeight() => PAD + ROW_HEIGHT * 3f + PAD + CAPTION_HEIGHT * 2f + PAD;

        // Three buttons, always all three, so the control ids behind them do not move about
        // as the mode changes.
        private void DrawModes(Rect modes)
        {
            // Room between them, the same as the row in the panel has. These three are one
            // control in spirit, but they are also the three that decide what a drag on the
            // mesh does, and reaching for one and landing on the next is worth avoiding.
            float width = (modes.width - PAD * 2f - MODE_GAP * (MODES.Length - 1)) / MODES.Length;

            for (int mode = 0; mode < MODES.Length; mode++)
            {
                Rect button = new Rect(modes.x + PAD + (width + MODE_GAP) * mode, modes.y + 1f,
                    width, modes.height - 2f);

                bool showing = (int)Mode == mode;

                if (GUI.Toggle(button, showing, MODES[mode], EditorStyles.miniButton) && !showing)
                    Picked?.Invoke((TransformMode)mode);
            }
        }

        private void DrawReadout(Rect readout, Vector3 position)
        {
            Rect change = new Rect(readout.xMax - CHANGE_WIDTH - PAD, readout.y + 2f, CHANGE_WIDTH, readout.height - 4f);
            Rect numbers = new Rect(readout.x + PAD, readout.y, change.x - readout.x - PAD * 2f, readout.height);

            GUI.Label(numbers, DragLabel ?? Position(position), ReadoutStyle());

            if (GUI.Button(change, Open ? "Close" : "Change", EditorStyles.miniButton))
                _toggleWanted = true;
        }

        private static string Position(Vector3 position)
            => $"X {Round(position.x)}    Y {Round(position.y)}    Z {Round(position.z)}";

        private void DrawPanel(Rect panel, Vector3 position, string what)
        {
            Box(panel);

            for (int axis = 0; axis < 3; axis++)
            {
                Rect row = new Rect(panel.x + PAD, panel.y + PAD + ROW_HEIGHT * axis,
                    panel.width - PAD * 2f, ROW_HEIGHT);

                DrawRow(row, axis, position);
            }

            Rect caption = new Rect(panel.x + PAD, panel.y + PAD + ROW_HEIGHT * 3f + PAD,
                panel.width - PAD * 2f, CAPTION_HEIGHT);

            GUI.Label(caption, $"The middle of {what}.", EditorStyles.centeredGreyMiniLabel);

            caption.y += CAPTION_HEIGHT;
            GUI.Label(caption, "Drag a strip to slide it. Shift is faster, ctrl snaps.",
                EditorStyles.centeredGreyMiniLabel);
        }

        private void DrawRow(Rect row, int axis, Vector3 position)
        {
            Rect label = new Rect(row.x, row.y, LABEL_WIDTH, row.height);
            Rect strip = new Rect(row.xMax - SCRUB_WIDTH, row.y + 1f, SCRUB_WIDTH, row.height - 2f);
            Rect field = new Rect(label.xMax, row.y + 1f, strip.x - label.xMax - PAD, row.height - 2f);

            GUI.Label(label, AxisName(axis), EditorStyles.miniLabel);

            // Delayed, so a number is taken once it has been typed rather than a digit at a
            // time, which would put a move on the history for every keystroke.
            EditorGUI.BeginChangeCheck();
            float typed = EditorGUI.DelayedFloatField(field, position[axis]);

            if (EditorGUI.EndChangeCheck())
                Typed?.Invoke(Along(axis, typed - position[axis]));

            Scrub(strip, axis);
        }

        // The strip beside the number. Dragging it left and right moves the selection along
        // that axis, and the whole drag is one step on the history, the same as a drag on
        // the arrow for it would be. This one always moves, whichever mode is showing: it
        // is the numbers beside it that it belongs to, not the handles in the view.
        private void Scrub(Rect strip, int axis)
        {
            int controlId = GUIUtility.GetControlID(FocusType.Passive, strip);
            Event current = Event.current;
            bool holding = GUIUtility.hotControl == controlId;

            EditorGUIUtility.AddCursorRect(strip, MouseCursor.SlideArrow);

            switch (current.GetTypeForControl(controlId))
            {
                case EventType.MouseDown:
                    if (current.button != 0 || !strip.Contains(current.mousePosition)) break;

                    GUIUtility.hotControl = controlId;
                    GUIUtility.keyboardControl = 0;
                    _scrubbing = axis;
                    _scrubbed = 0f;

                    current.Use();
                    Began?.Invoke();
                    break;

                case EventType.MouseDrag:
                    if (!holding) break;

                    _scrubbed += current.delta.x * Step * (current.shift ? FAST : 1f);

                    current.Use();
                    Moved?.Invoke(Along(axis, Snapped(_scrubbed, current)));
                    break;

                case EventType.MouseUp:
                    if (!holding) break;

                    GUIUtility.hotControl = 0;
                    _scrubbing = -1;

                    current.Use();
                    Ended?.Invoke();
                    break;

                case EventType.Repaint:
                    EditorGUI.DrawRect(strip, holding || _scrubbing == axis ? STRIP_HOT : STRIP);
                    GUI.Label(strip, "< >", StripStyle());
                    break;
            }
        }

        private float Snapped(float moved, Event current)
        {
            if (Snap <= 0f || !current.control && !current.command) return moved;

            return Mathf.Round(moved / Snap) * Snap;
        }

        private static Vector3 Along(int axis, float amount)
            => axis == 0 ? new Vector3(amount, 0f, 0f)
                : axis == 1 ? new Vector3(0f, amount, 0f)
                : new Vector3(0f, 0f, amount);

        private static string AxisName(int axis) => axis == 0 ? "X" : axis == 1 ? "Y" : "Z";

        // Enough digits to place something by, and not so many that the readout turns into
        // a wall of zeroes.
        private static string Round(float value) => value.ToString("0.###");

        private static void Box(Rect rect)
        {
            if (Event.current.type != EventType.Repaint) return;

            EditorGUI.DrawRect(rect, PANEL);
            DrawEdge(new Rect(rect.x, rect.y, rect.width, 1f));
            DrawEdge(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f));
            DrawEdge(new Rect(rect.x, rect.y, 1f, rect.height));
            DrawEdge(new Rect(rect.xMax - 1f, rect.y, 1f, rect.height));
        }

        private static void DrawEdge(Rect edge) => EditorGUI.DrawRect(edge, EDGE);

        // Built on demand rather than up front, since a style made outside a GUI pass has
        // no skin behind it to take its font from.
        private GUIStyle ReadoutStyle()
        {
            if (_readoutStyle != null) return _readoutStyle;

            _readoutStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                alignment = TextAnchor.MiddleLeft
            };

            _readoutStyle.normal.textColor = new Color(.87f, .89f, .93f, 1f);

            return _readoutStyle;
        }

        private GUIStyle StripStyle()
        {
            if (_stripStyle != null) return _stripStyle;

            _stripStyle = new GUIStyle(EditorStyles.miniLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 9
            };

            _stripStyle.normal.textColor = new Color(.85f, .87f, .9f, .8f);

            return _stripStyle;
        }
    }
}
