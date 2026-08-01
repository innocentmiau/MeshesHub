using MeshesHub.Meshes;
using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    public enum RemovalAction
    {
        NONE, DELETE_SELECTED, KEEP_SELECTED, SELECT_HIDDEN, DELETE_HIDDEN, CLEAN_UP
    }

    // The removal section. Like the other panels it only reports what was asked for and
    // leaves the window to carry it out, so nothing here has to know about the working
    // mesh or the history.
    public static class RemovalView
    {

        private const float BUTTON_HEIGHT = 20f;
        private const float SELECTION_LABEL_WIDTH = 130f;

        public static RemovalAction Draw(RemovalSettings settings, int selectedFaceCount)
        {
            RemovalAction action = DrawByHand(selectedFaceCount);

            EditorGUILayout.Space(6f);
            action = Whichever(action, DrawNeverVisible(settings, selectedFaceCount));

            EditorGUILayout.Space(6f);
            return Whichever(action, DrawCleanUp());
        }

        private static RemovalAction Whichever(RemovalAction first, RemovalAction second)
            => second == RemovalAction.NONE ? first : second;

        // The same picture on everything that takes geometry away, so the three of them read
        // as the same kind of thing however far apart in the section they are.
        private static Texture Trash() => Icons.First("TreeEditor.Trash", "d_TreeEditor.Trash", "Toolbar Minus");

        private static RemovalAction DrawByHand(int selectedFaceCount)
        {
            RemovalAction action = RemovalAction.NONE;

            using (new EditorGUI.DisabledScope(selectedFaceCount <= 0))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (HubUi.Button(HubUi.Content($"Delete Selected ({selectedFaceCount})",
                            "Take the selected faces out, and with them every vertex no other face is using.",
                            Trash()), HubUi.DESTRUCTIVE, EditorStyles.miniButton, BUTTON_HEIGHT))
                        action = RemovalAction.DELETE_SELECTED;

                    HubUi.Gap();

                    if (HubUi.Button(HubUi.Content("Keep Only Selected",
                            "Throw away everything that is not selected. The way to cut one piece out of a "
                            + "model and keep it.", Icons.First("FilterByType", "d_FilterByType")),
                            HubUi.DESTRUCTIVE, EditorStyles.miniButton, BUTTON_HEIGHT))
                        action = RemovalAction.KEEP_SELECTED;
                }
            }

            if (selectedFaceCount <= 0)
                EditorGUILayout.LabelField("Pick faces in the view to delete them.", EditorStyles.miniLabel);

            return action;
        }

        private static RemovalAction DrawNeverVisible(RemovalSettings settings, int selectedFaceCount)
        {
            HubUi.Header("Never Visible", Icons.First("scenevis_hidden", "animationvisibilitytoggleoff", "ViewToolOrbit"));
            EditorGUILayout.LabelField(
                "Fires rays off every face and keeps the ones that never get out. That is the geometry "
                + "buried inside a model, which nothing can see and every frame still pays for.",
                EditorStyles.wordWrappedMiniLabel);

            settings.quality = (HiddenQuality)EditorGUILayout.EnumPopup(
                new GUIContent("Quality", "How many directions each face is looked for from. Higher is slower "
                    + "and less likely to call a face hidden when it is only nearly hidden."),
                settings.quality);

            settings.sampleCorners = EditorGUILayout.Toggle(
                new GUIContent("Test Corners", "Aim from near the corners as well as the middle, so a face "
                    + "half covered by another one is not taken for a buried one."),
                settings.sampleCorners);

            settings.doubleSided = EditorGUILayout.Toggle(
                new GUIContent("Double Sided", "Look from behind the faces as well. Turn this on for foliage "
                    + "cards and anything else wearing a material that draws both sides."),
                settings.doubleSided);

            if (selectedFaceCount > 0)
            {
                int choice = EditorGUILayout.Popup(
                    new GUIContent("Look At", "Which faces get asked about. The rest of the mesh blocks the "
                        + "rays either way."),
                    settings.selectionOnly ? 0 : 1,
                    new[] { $"Selected faces ({selectedFaceCount})", "Whole mesh" });

                settings.selectionOnly = choice == 0;
            }

            RemovalAction action = RemovalAction.NONE;

            using (new EditorGUILayout.HorizontalScope())
            {
                if (HubUi.Button(HubUi.Content("Select Hidden",
                        "Put the hidden faces up as the selection so they can be looked at before anything "
                        + "is deleted. This is the one to reach for first.",
                        Icons.First("scenevis_visible", "animationvisibilitytoggleon")),
                        HubUi.CAUTION, EditorStyles.miniButton, BUTTON_HEIGHT))
                    action = RemovalAction.SELECT_HIDDEN;

                HubUi.Gap();

                if (HubUi.Button(HubUi.Content("Delete Hidden",
                        "Find them and take them straight out. Ctrl+Z puts them back.", Trash()),
                        HubUi.DESTRUCTIVE, EditorStyles.miniButton, BUTTON_HEIGHT))
                    action = RemovalAction.DELETE_HIDDEN;
            }

            return action;
        }

        private static RemovalAction DrawCleanUp()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(new GUIContent("Tidy Up",
                        "Triangles with no area to them, and vertices no triangle is using. Both ride along "
                        + "in the file without ever being drawn."),
                    GUILayout.Width(SELECTION_LABEL_WIDTH));

                if (HubUi.Button(HubUi.Content("Clean Up",
                        "Drop the degenerate triangles and the vertices nothing points at.",
                        Icons.First("Grid.EraserTool", "d_Grid.EraserTool", "Refresh")),
                        HubUi.PRIMARY, EditorStyles.miniButton, BUTTON_HEIGHT))
                    return RemovalAction.CLEAN_UP;
            }

            return RemovalAction.NONE;
        }
    }
}
