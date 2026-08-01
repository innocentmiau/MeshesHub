using MeshesHub.Uv;
using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    public enum UvEditorAction
    {
        NONE, FRAME, SELECT_ALL, SELECT_NONE, INVERT, FLIP_U, FLIP_V, ROTATE_LEFT, ROTATE_RIGHT, FIT, SNAP, UNDO
    }

    // The controls around the UV pane. The strip along the top is the one used while
    // working, the way Blender keeps its selection mode and its pivot in the header of
    // the editor rather than in a panel somewhere else.
    public static class UvEditorView
    {

        public const float HEADER_HEIGHT = 20f;

        private const float ELEMENT_WIDTH = 200f;
        private const float TRANSFORM_WIDTH = 150f;
        private const float WELD_WIDTH = 52f;
        private const float FRAME_WIDTH = 52f;
        private const float BUTTON_HEIGHT = 20f;
        private const float GAP = 4f;

        private static readonly string[] ELEMENT_NAMES = { "Vertex", "Edge", "Face", "Island" };
        private static readonly string[] TRANSFORM_NAMES = { "Move", "Rotate", "Scale" };
        private static readonly GUIContent[] DIVISION_NAMES =
        {
            new GUIContent("2"), new GUIContent("4"), new GUIContent("8"),
            new GUIContent("16"), new GUIContent("32")
        };
        private static readonly int[] DIVISION_VALUES = { 2, 4, 8, 16, 32 };

        public static UvEditorAction DrawHeader(Rect rect, UvEditorSettings settings, string backgroundSource)
        {
            GUI.Box(rect, GUIContent.none, EditorStyles.toolbar);

            Rect at = new Rect(rect.x, rect.y, ELEMENT_WIDTH, rect.height);
            settings.element = (UvElementMode)GUI.Toolbar(at, (int)settings.element, ELEMENT_NAMES, EditorStyles.toolbarButton);

            at.x += at.width + GAP;
            at.width = TRANSFORM_WIDTH;
            settings.transform = (UvTransformMode)GUI.Toolbar(at, (int)settings.transform, TRANSFORM_NAMES, EditorStyles.toolbarButton);

            at.x += at.width + GAP;
            at.width = WELD_WIDTH;
            settings.weld = GUI.Toggle(at, settings.weld,
                new GUIContent("Weld", "Take everything standing on the same spot along. Off, a piece can be "
                    + "pulled away from the seam it was sewn to."),
                EditorStyles.toolbarButton);

            UvEditorAction action = UvEditorAction.NONE;

            Rect frame = new Rect(rect.xMax - FRAME_WIDTH, rect.y, FRAME_WIDTH, rect.height);
            if (GUI.Button(frame, new GUIContent("Frame", "Fit the selection in the pane. F does the same."), EditorStyles.toolbarButton))
                action = UvEditorAction.FRAME;

            float labelStart = at.xMax + GAP;
            float labelWidth = frame.x - labelStart - GAP;

            if (labelWidth > 40f)
            {
                Rect label = new Rect(labelStart, rect.y, labelWidth, rect.height);
                GUI.Label(label, new GUIContent(backgroundSource, "The texture drawn behind the UVs"), EditorStyles.miniLabel);
            }

            return action;
        }

        public static UvEditorAction Draw(UvEditorSettings settings, UvEditSession session, string backgroundSource,
            int subMesh, int subMeshCount, bool canUndo)
        {
            EditorGUILayout.LabelField(Summary(session, subMesh, subMeshCount), EditorStyles.wordWrappedMiniLabel);

            if (!session.HasUvs)
            {
                EditorGUILayout.HelpBox(session.FaceCount == 0
                    ? "Pick faces in the 3D view. Only those show up in UV space, so a layout can be worked on "
                        + "one piece at a time."
                    : "This UV channel is empty on this mesh. Project or unwrap into it first, then come back "
                        + "to move it around.", MessageType.Info);

                return UvEditorAction.NONE;
            }

            settings.background = EditorGUILayout.ObjectField(
                new GUIContent("Texture", "Leave this empty to use the Preview Look material for these faces, "
                    + "and the bundled grid when there is no material either."),
                settings.background, typeof(Texture), false) as Texture;

            EditorGUILayout.LabelField(" ", $"Showing {backgroundSource}", EditorStyles.miniLabel);

            settings.gridDivisions = EditorGUILayout.IntPopup(
                new GUIContent("Grid", "Also what Ctrl while dragging, and the Snap button, round to."),
                settings.gridDivisions, DIVISION_NAMES, DIVISION_VALUES);

            UvEditorAction action = UvEditorAction.NONE;

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("All", EditorStyles.miniButton, GUILayout.Height(BUTTON_HEIGHT)))
                    action = UvEditorAction.SELECT_ALL;

                HubUi.Gap();

                if (GUILayout.Button("None", EditorStyles.miniButton, GUILayout.Height(BUTTON_HEIGHT)))
                    action = UvEditorAction.SELECT_NONE;

                HubUi.Gap();

                if (GUILayout.Button("Invert", EditorStyles.miniButton, GUILayout.Height(BUTTON_HEIGHT)))
                    action = UvEditorAction.INVERT;
            }

            using (new EditorGUI.DisabledScope(!session.HasSelection))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Flip U", "Mirror the selection across its middle."),
                            EditorStyles.miniButton, GUILayout.Height(BUTTON_HEIGHT)))
                        action = UvEditorAction.FLIP_U;

                    HubUi.Gap();

                    if (GUILayout.Button("Flip V", EditorStyles.miniButton, GUILayout.Height(BUTTON_HEIGHT)))
                        action = UvEditorAction.FLIP_V;

                    HubUi.Gap();

                    if (GUILayout.Button(new GUIContent("Turn -90", "Quarter turn anticlockwise."),
                            EditorStyles.miniButton, GUILayout.Height(BUTTON_HEIGHT)))
                        action = UvEditorAction.ROTATE_LEFT;

                    HubUi.Gap();

                    if (GUILayout.Button("Turn 90", EditorStyles.miniButton, GUILayout.Height(BUTTON_HEIGHT)))
                        action = UvEditorAction.ROTATE_RIGHT;
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Fit to 0-1",
                            "Lay the selection out across the whole texture without stretching it."),
                            EditorStyles.miniButton, GUILayout.Height(BUTTON_HEIGHT)))
                        action = UvEditorAction.FIT;

                    HubUi.Gap();

                    if (GUILayout.Button(new GUIContent("Snap", "Round every selected point onto the grid."),
                            EditorStyles.miniButton, GUILayout.Height(BUTTON_HEIGHT)))
                        action = UvEditorAction.SNAP;
                }
            }

            // Outside the scope above, since stepping back is the one thing that has to
            // work when the selection is exactly what wants undoing.
            using (new EditorGUI.DisabledScope(!canUndo))
            {
                if (GUILayout.Button(HubUi.Content("Undo",
                        "Step back through everything done in the window. Ctrl+Z does the same.",
                        Icons.First("Animation.PrevKey", "d_Animation.PrevKey")),
                        EditorStyles.miniButton, GUILayout.Height(BUTTON_HEIGHT)))
                    action = UvEditorAction.UNDO;
            }

            EditorGUILayout.LabelField(
                "Drag the selection to move it. Drag anywhere else to box select. Shift adds, Ctrl removes. "
                + "Middle mouse or Alt pans, the wheel zooms.", EditorStyles.wordWrappedMiniLabel);

            return action;
        }

        private static string Summary(UvEditSession session, int subMesh, int subMeshCount)
        {
            if (session.FaceCount == 0) return "No faces picked.";

            string islands = session.IslandCount == 1 ? "1 island" : $"{session.IslandCount} islands";
            string where = subMeshCount > 1 ? $" of material {subMesh}" : "";

            return $"{session.FaceCount} faces{where}, {islands}.";
        }
    }
}
