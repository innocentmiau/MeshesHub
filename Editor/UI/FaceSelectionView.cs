using System;
using MeshesHub.Meshes;
using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    public enum SelectionAction
    {
        NONE, ALL, CLEAR, INVERT, GROW, SIMILAR, SUBMESH
    }

    [Serializable]
    public class SelectionToolSettings
    {

        public bool selecting = true;
        public float angle = 20f;
        public int subMesh = 0;
    }

    // The selection section. Returns what was asked for and leaves the window to carry
    // it out, so nothing here has to know about the working mesh.
    public static class FaceSelectionView
    {

        private const float BUTTON_HEIGHT = 20f;

        public static SelectionAction Draw(FaceSelection selection, MeshFaces faces, SelectionToolSettings settings)
        {
            settings.selecting = EditorGUILayout.ToggleLeft(
                new GUIContent("Select Faces", "Click a face in the view to select it. Shift adds, Ctrl removes. "
                    + "Dragging still turns the mesh."),
                settings.selecting);

            // Said whether or not picking is on, since the selection is still there and
            // Removal still acts on it. Only the buttons that change it are put away.
            EditorGUILayout.LabelField(Summary(selection, faces), EditorStyles.miniLabel);

            if (!settings.selecting)
            {
                EditorGUILayout.LabelField("Turn this on to pick faces in the view.", EditorStyles.miniLabel);
                return SelectionAction.NONE;
            }

            SelectionAction action = SelectionAction.NONE;

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("All", EditorStyles.miniButton, GUILayout.Height(BUTTON_HEIGHT)))
                    action = SelectionAction.ALL;

                HubUi.Gap();

                if (GUILayout.Button("None", EditorStyles.miniButton, GUILayout.Height(BUTTON_HEIGHT)))
                    action = SelectionAction.CLEAR;

                HubUi.Gap();

                if (GUILayout.Button("Invert", EditorStyles.miniButton, GUILayout.Height(BUTTON_HEIGHT)))
                    action = SelectionAction.INVERT;
            }

            settings.angle = EditorGUILayout.Slider(
                new GUIContent("Angle", "How far two faces may differ and still count as the same surface."),
                settings.angle, 0f, 180f);

            using (new EditorGUI.DisabledScope(selection.IsEmpty))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (HubUi.Button(HubUi.Content("Grow Flat",
                            "Spread out from what is selected across faces within the angle. One click on a "
                            + "flat side then takes the whole side.",
                            Icons.First("Grid.PaintTool", "d_Grid.PaintTool")),
                            HubUi.GENTLE, EditorStyles.miniButton, BUTTON_HEIGHT))
                        action = SelectionAction.GROW;

                    HubUi.Gap();

                    if (HubUi.Button(HubUi.Content("Same Facing",
                            "Every face pointing the same way anywhere on the mesh, touching or not.",
                            Icons.First("Grid.FillTool", "d_Grid.FillTool")),
                            HubUi.GENTLE, EditorStyles.miniButton, BUTTON_HEIGHT))
                        action = SelectionAction.SIMILAR;
                }
            }

            if (faces != null && faces.SubMeshCount > 1)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    settings.subMesh = EditorGUILayout.IntSlider("Submesh", settings.subMesh, 0, faces.SubMeshCount - 1);

                    using (new HubUi.Tinted(HubUi.GENTLE))
                    {
                        if (GUILayout.Button(HubUi.Content("Select",
                                "Take every face using this material. This is the one for a model whose sides "
                                + "already come split by material.", Icons.OfType(typeof(Material))),
                                EditorStyles.miniButton, GUILayout.Width(72f)))
                            action = SelectionAction.SUBMESH;
                    }
                }
            }

            return action;
        }

        private static string Summary(FaceSelection selection, MeshFaces faces)
        {
            if (faces == null) return "No mesh.";

            if (selection.IsEmpty)
                return $"Nothing selected, of {faces.FaceCount} faces. Operations run on the whole mesh.";

            return $"{selection.Count} of {faces.FaceCount} faces selected.";
        }
    }
}
