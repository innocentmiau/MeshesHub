using MeshesHub.Meshes;
using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    public enum DecimateAction
    {
        NONE, DECIMATE
    }

    // The decimate section. Like the other panels it only reports what was asked for and
    // leaves the window to carry it out, so nothing in here knows about the working mesh or
    // the history.
    public static class DecimateView
    {

        private const float BUTTON_HEIGHT = 20f;
        private const float RUN_BUTTON_HEIGHT = 26f;
        private const float PRESET_LABEL_WIDTH = 130f;
        private const float PREVIEW_HEIGHT = 150f;

        // showing is the toggle as it stood at the top of the pass, not as it stands now.
        // Pressing it changes whether there is a viewport in here at all, which is a whole
        // block of controls arriving or leaving, and the layout for the pass in flight was
        // worked out without them. So the toggle writes the setting and the next pass reads
        // it, the same way the toolbar toggles that add a section button do.
        public static DecimateAction Draw(DecimateSettings settings, int faceCount, int pointCount,
            bool showing, ResultPreview preview, Mesh result, string note, ref bool wantsRepaint)
        {
            DrawTarget(settings, faceCount, pointCount);

            EditorGUILayout.Space(4f);
            DrawKeeps(settings);

            EditorGUILayout.Space(4f);
            DrawPreset(settings);

            EditorGUILayout.Space(4f);
            wantsRepaint |= DrawPreview(settings, showing, preview, result, note);

            EditorGUILayout.Space(4f);
            DrawWarnings(settings, faceCount, pointCount);

            return DrawButtons(settings, faceCount, pointCount);
        }

        private static bool DrawPreview(DecimateSettings settings, bool showing, ResultPreview preview,
            Mesh result, string note)
        {
            settings.previewResult = EditorGUILayout.Toggle(
                new GUIContent("Preview Result", "A small view of what would come out, kept up to date as the "
                    + "numbers above are changed. It costs a decimation each time they settle, which is why it "
                    + "can be turned off."),
                settings.previewResult);

            if (!showing) return false;

            Rect area = GUILayoutUtility.GetRect(0f, PREVIEW_HEIGHT, GUILayout.ExpandWidth(true));

            // Drawn on every pass, layout included, even though the rect on that one is the
            // (0,0,1,1) placeholder and there is nothing to see. Skipping it there would hand
            // out a different set of control ids on the layout pass than on the passes that
            // answer the mouse, and the label below would be a layout entry that exists in
            // some passes and not others, which is the one thing this pane must never do.
            bool turned = preview.Draw(area, result, note);

            // The reason there is no picture is already written across the empty pane above,
            // so this says nothing rather than saying it twice. An empty row costs a line and
            // keeps the number of controls in here the same either way.
            EditorGUILayout.LabelField(result ? $"Result: {note}" : string.Empty,
                EditorStyles.centeredGreyMiniLabel);

            return turned;
        }

        private static void DrawTarget(DecimateSettings settings, int faceCount, int pointCount)
        {
            settings.target = (DecimateTarget)EditorGUILayout.EnumPopup(
                new GUIContent("Target", "What the number below means. Percent is the share of the triangles "
                    + "to keep, and the other two are a budget to come in under."),
                settings.target);

            // All three branches are a slider with a number beside it, which is the same two
            // control ids whichever one is out. Picking a target flips the value partway
            // through a pass the layout has already counted, so branches that came to
            // different numbers of controls would be drawing ids that pass never allowed for.
            // This is the same reason Scale By is a Vector3Field whether or not Uniform is on.
            switch (settings.target)
            {
                case DecimateTarget.PERCENT:
                    settings.percent = EditorGUILayout.Slider(
                        new GUIContent("Keep", "How much of the mesh to keep, counted in triangles."),
                        settings.percent, 1f, 100f);
                    break;

                case DecimateTarget.TRIANGLES:
                    settings.triangles = EditorGUILayout.IntSlider(
                        new GUIContent("Triangles", "How many triangles to come out with at most."),
                        settings.triangles, 1, Mathf.Max(faceCount, 1));
                    break;

                default:
                    settings.vertices = EditorGUILayout.IntSlider(
                        new GUIContent("Vertices", "How many vertices to come out with at most. This counts "
                            + "positions, so two vertices sitting on the same point are one of these."),
                        settings.vertices, 4, Mathf.Max(pointCount, 4));
                    break;
            }
        }

        private static void DrawKeeps(DecimateSettings settings)
        {
            settings.keepBorders = EditorGUILayout.Toggle(
                new GUIContent("Hold The Outline", "Stops the open edges of the mesh being dragged inwards as "
                    + "the middle of it is simplified. An outline that crawls is the most visible thing a "
                    + "decimator can do, so this is worth leaving on."),
                settings.keepBorders);

            settings.keepSeams = EditorGUILayout.Toggle(
                new GUIContent("Hold Material Seams", "Keeps the line where one material meets the next where "
                    + "it is. Turn it off for a mesh that is about to be one material anyway, which is what a "
                    + "collider is."),
                settings.keepSeams);

            settings.weldOutput = EditorGUILayout.Toggle(
                new GUIContent("Drop UVs And Normals", "One vertex per position and nothing else on it. A "
                    + "collider carries none of that, and the copies at every seam are what put a mesh over a "
                    + "vertex budget while the count in the panel said it was under."),
                settings.weldOutput);

            settings.recalculateNormals = EditorGUILayout.Toggle(
                new GUIContent("Recalculate Normals", "Collapsing moves the surface, so the normals it "
                    + "arrived with no longer describe it."),
                settings.recalculateNormals);
        }

        private static void DrawPreset(DecimateSettings settings)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(new GUIContent("Convex Collider",
                        "Sets everything up for a collider mesh in one press: a budget of "
                        + $"{DecimateSettings.COLLIDER_VERTEX_LIMIT} vertices, seams let go and every UV "
                        + "dropped."),
                    GUILayout.Width(PRESET_LABEL_WIDTH));

                if (HubUi.Button(HubUi.Content("Set Up For A Collider", null,
                        Icons.First("EditCollider", "d_EditCollider", "MeshCollider Icon")),
                        HubUi.GENTLE, EditorStyles.miniButton, BUTTON_HEIGHT))
                    settings.ForCollider();
            }
        }

        // Always the label and always exactly one box, never one box in some states and two in
        // others. Every toggle above this is drawn before it, so pressing one flips the value
        // partway through a pass that has already been laid out, and a box that appears in
        // that pass is a control the layout never allowed for. What changes is what the box
        // says, which costs nothing.
        private static void DrawWarnings(DecimateSettings settings, int faceCount, int pointCount)
        {
            EditorGUILayout.LabelField(
                $"{faceCount} triangles and {pointCount} points going in, "
                + $"{Wanted(settings, faceCount, pointCount)}.",
                EditorStyles.wordWrappedMiniLabel);

            if (settings.weldOutput)
            {
                EditorGUILayout.HelpBox("Every UV, colour and normal is dropped, and the skinning and blend "
                    + "shapes go with them. That is what a collider wants and not what a visible mesh does.",
                    MessageType.Warning);

                return;
            }

            if (settings.CountsPoints)
            {
                EditorGUILayout.HelpBox("A vertex budget counts positions. With the UVs kept, a seam is one "
                    + "position wearing two sets of them, so the mesh comes out with more vertices than the "
                    + "budget asked for. Drop UVs And Normals is what makes the two the same number.",
                    MessageType.Info);

                return;
            }

            EditorGUILayout.HelpBox("The UVs, materials and submeshes all come through. Only the shape is "
                + "simplified, and the mesh that is open is never written to.", MessageType.Info);
        }

        private static string Wanted(DecimateSettings settings, int faceCount, int pointCount)
        {
            if (settings.target == DecimateTarget.VERTICES)
                return $"aiming for {settings.TargetPoints(pointCount)} points or fewer";

            return $"aiming for {settings.TargetFaces(faceCount)} triangles or fewer";
        }

        private static DecimateAction DrawButtons(DecimateSettings settings, int faceCount, int pointCount)
        {
            // Where the result goes is chosen next to the button that makes it, since it is
            // the one thing about a decimation that cannot be undone by looking at it.
            settings.into = (DecimateInto)EditorGUILayout.EnumPopup(
                new GUIContent("Result", "Decimate the mesh that is open, as an edit that Undo and Revert "
                    + "both reach, or start a session on the result and leave what is open behind untouched."),
                settings.into);

            bool anything = settings.Reaches(faceCount, pointCount);

            using (new EditorGUI.DisabledScope(!anything))
            {
                if (HubUi.Button(HubUi.Content(settings.ToNewSession ? "Create Decimated Mesh" : "Decimate Mesh",
                        Icons.First("Mesh Icon", "d_Mesh Icon", "MeshFilter Icon")),
                        settings.ToNewSession ? HubUi.PRIMARY : HubUi.DESTRUCTIVE, RUN_BUTTON_HEIGHT))
                    return DecimateAction.DECIMATE;
            }

            // Drawn either way, for the same reason the box above is: dragging the slider
            // changes the answer partway through a pass that has already been laid out.
            EditorGUILayout.LabelField(anything
                ? "Ctrl+Z steps back over this, and Revert throws away everything since the mesh was opened."
                : "The target is already what the mesh is. Ask for less to decimate it.",
                EditorStyles.wordWrappedMiniLabel);

            return DecimateAction.NONE;
        }
    }
}
