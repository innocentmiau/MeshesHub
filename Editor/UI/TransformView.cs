using MeshesHub.Meshes;
using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    public enum TransformAction
    {
        NONE, TOGGLE, APPLY
    }

    // The transform section. The handles in the view do the work; this says which of them
    // is out, what they will carry, and offers the typed way in for anything that has to
    // land on an exact amount rather than wherever the mouse let go.
    public static class TransformView
    {

        private const float BUTTON_HEIGHT = 22f;

        private static readonly string[] MODES = { "Move", "Rotate", "Scale" };

        // The mode is handed back rather than written into the settings, because switching
        // it changes which fields are drawn below and the layout for this pass was counted
        // for the mode it started in. The window takes it on the next one.
        public static TransformAction Draw(TransformSettings settings, bool showing, int selectedCount,
            out TransformMode wantedMode)
        {
            TransformAction action = TransformAction.NONE;

            wantedMode = (TransformMode)HubUi.Row((int)settings.mode, MODES, BUTTON_HEIGHT);

            EditorGUILayout.LabelField(Explanation(settings.mode, selectedCount), EditorStyles.wordWrappedMiniLabel);

            if (GUILayout.Button(HubUi.Content(showing ? "Hide the handles" : "Show the handles",
                    "The same as Transform in the toolbar, or W, E and R",
                    Icons.First(showing ? "scenevis_visible" : "scenevis_hidden", "ViewToolOrbit")),
                    GUILayout.Height(BUTTON_HEIGHT)))
                action = TransformAction.TOGGLE;

            DrawSnap(settings);

            settings.recalculateNormals = EditorGUILayout.Toggle(
                new GUIContent("Recalculate Normals", "A face left stretched by an edit keeps the normal it had "
                    + "and shades as though it never moved. On, normals are worked out again once the edit is "
                    + "over. Turn it off on a model whose normals were authored rather than worked out from "
                    + "its shape, since this throws those away."),
                settings.recalculateNormals);

            EditorGUILayout.Space(2f);

            if (DrawAmount(settings))
                action = TransformAction.APPLY;

            return action;
        }

        private static void DrawSnap(TransformSettings settings)
        {
            GUIContent label = new GUIContent("Snap",
                "How far a drag jumps at a time while ctrl is held down. Zero turns that off.");

            switch (settings.mode)
            {
                case TransformMode.ROTATE:
                    settings.angleSnap = EditorGUILayout.FloatField(label, settings.angleSnap);
                    break;

                case TransformMode.SCALE:
                    settings.scaleSnap = EditorGUILayout.FloatField(label, settings.scaleSnap);
                    break;

                default:
                    settings.snap = EditorGUILayout.FloatField(label, settings.snap);
                    break;
            }
        }

        // The typed amount and the button that applies it once. True when it was pressed.
        private static bool DrawAmount(TransformSettings settings)
            => settings.mode switch
            {
                TransformMode.ROTATE => DrawRotation(settings),
                TransformMode.SCALE => DrawScale(settings),
                _ => DrawOffset(settings)
            };

        private static bool DrawOffset(TransformSettings settings)
        {
            settings.offset = EditorGUILayout.Vector3Field(
                new GUIContent("Move By", "Move by an exact amount instead of by eye. This is the one to use "
                    + "for putting a piece that has just been added where it belongs."),
                settings.offset);

            return Apply("Move by that amount, once", settings.offset == Vector3.zero);
        }

        private static bool DrawRotation(TransformSettings settings)
        {
            settings.rotation = EditorGUILayout.Vector3Field(
                new GUIContent("Rotate By", "Degrees about each axis, about the middle of the selection. "
                    + "Filling in more than one takes them in Unity's own order, so one axis at a time is the "
                    + "way to be sure of what you get."),
                settings.rotation);

            return Apply("Turn by that much, once", settings.rotation == Vector3.zero);
        }

        private static bool DrawScale(TransformSettings settings)
        {
            settings.uniformScale = EditorGUILayout.Toggle(
                new GUIContent("Uniform", "One number for all three axes. Off, each axis takes its own, which is "
                    + "how something gets stretched rather than resized."),
                settings.uniformScale);

            GUIContent label = new GUIContent("Scale By", "A factor, not a size: one leaves it as it is, two is "
                + "twice as big, half is half. It happens about the middle of the selection. Anything at or "
                + "below zero is turned down, since flattening the vertices onto a point cannot be undone by "
                + "scaling them again.");

            // Three fields whether or not they are tied together, since a field that comes
            // and goes takes every control id handed out after it with it. Uniform means
            // whichever of the three was typed into drives the other two.
            Vector3 typed = EditorGUILayout.Vector3Field(label, settings.scale);

            if (settings.uniformScale && typed != settings.scale)
                typed = Vector3.one * Driver(typed, settings.scale);

            settings.scale = typed;

            bool nothingToDo = settings.scale == Vector3.one
                || settings.scale.x <= 0f || settings.scale.y <= 0f || settings.scale.z <= 0f;

            return Apply("Scale by that much, once", nothingToDo);
        }

        private static bool Apply(string tooltip, bool nothingToDo)
        {
            using (new EditorGUI.DisabledScope(nothingToDo))
            {
                return HubUi.Button(HubUi.Content("Apply", tooltip, Icons.OfType(typeof(Transform))),
                    HubUi.PRIMARY, BUTTON_HEIGHT);
            }
        }

        // Which of the three numbers was typed into, so uniform scaling can follow it. The
        // one that no longer matches what was there before.
        private static float Driver(Vector3 typed, Vector3 before)
        {
            if (typed.x != before.x) return typed.x;
            if (typed.y != before.y) return typed.y;

            return typed.z;
        }

        private static string Explanation(TransformMode mode, int selectedCount)
        {
            if (selectedCount == 0)
                return $"Nothing is selected, so the whole mesh {WholeMesh(mode)}.";

            return $"{selectedCount} faces {Faces(mode)}. Vertices they share with the rest of the mesh go with "
                + "them, so the faces around them stretch rather than tearing away."
                + (mode == TransformMode.MOVE ? "" : " Everything happens about the middle of the selection.");
        }

        private static string WholeMesh(TransformMode mode)
            => mode == TransformMode.ROTATE ? "turns" : mode == TransformMode.SCALE ? "is scaled" : "moves";

        private static string Faces(TransformMode mode)
            => mode == TransformMode.ROTATE ? "turn" : mode == TransformMode.SCALE ? "are scaled" : "move";
    }
}
