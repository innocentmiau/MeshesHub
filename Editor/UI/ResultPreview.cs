using System;
using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    // A small picture of what a tool is about to make, drawn inside a section rather than in
    // the middle of the window.
    //
    // Unity's own MeshPreview is used here, and it is deliberately not what the main view is
    // built on. That one needs its camera back so a mouse position can be turned into a ray,
    // which MeshPreview never lets go of, and it is why the view in the middle is hand rolled.
    // None of that is wanted here: nothing is picked in this pane, nothing is selected in it
    // and it wears no materials. It only has to turn, which is the one thing MeshPreview is
    // already good at and is a few hundred lines not written.
    public class ResultPreview : IDisposable
    {

        private static GUIStyle _centred;

        private MeshPreview _preview;
        private Mesh _showing;

        // True when the pane wants the window drawn again, which it cannot ask for itself.
        // MeshPreview never repaints of its own accord, so a drag inside it would turn the
        // mesh once and then sit still until something else happened to cause a repaint.
        public bool Draw(Rect rect, Mesh mesh, string instead)
        {
            if (!mesh)
            {
                Message(rect, instead);
                return false;
            }

            if (_showing != mesh)
            {
                // Handed a different mesh to show, which is not the same as being told to
                // start again. The angle it is being looked at from, the direction of the
                // light and the zoom all live on a settings object MeshPreview builds in its
                // constructor, so disposing one and making another throws all three away and
                // the result snaps back to its default view. That is worst exactly when it
                // matters most: finding an angle that shows the mesh can lose more, then
                // changing a number and having the view jump somewhere else. The mesh itself
                // is a plain field on it, and swapping it resets nothing.
                if (_preview == null)
                    _preview = new MeshPreview(mesh);
                else
                    _preview.mesh = mesh;

                _showing = mesh;
            }

            // Read before OnPreviewGUI rather than after: it takes the drag for itself, so by
            // the time it hands back there is no drag left to notice.
            EventType was = Event.current.type;

            _preview.OnPreviewGUI(rect, GUIStyle.none);

            if (was != EventType.MouseDrag && was != EventType.ScrollWheel) return false;

            return rect.Contains(Event.current.mousePosition);
        }

        private static void Message(Rect rect, string instead)
        {
            GUI.Box(rect, GUIContent.none, EditorStyles.helpBox);

            if (string.IsNullOrEmpty(instead)) return;

            GUI.Label(rect, instead, Centred());
        }

        // Built once. This is drawn every repaint the pane has nothing to show, and a style
        // made per repaint is exactly the sort of quiet waste that adds up in a window that
        // is already redrawing a 3D view. Built on demand rather than up front, since a style
        // made outside a GUI pass has no skin behind it to copy.
        private static GUIStyle Centred()
        {
            return _centred ??= new GUIStyle(EditorStyles.wordWrappedMiniLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(8, 8, 8, 8)
            };
        }

        public void Dispose()
        {
            _preview?.Dispose();
            _preview = null;
            _showing = null;
        }
    }
}
