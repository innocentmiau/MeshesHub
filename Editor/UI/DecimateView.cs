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
        // The smallest the preview goes, and where it starts. Dragging the bar under it only
        // ever makes it taller: the width is the width of the options pane, which has a
        // divider of its own, so there is nothing here that should be setting it.
        public const float PREVIEW_HEIGHT = 150f;

        private const float PREVIEW_MAX_HEIGHT = 2000f;
        private const float GRAB_BAR_HEIGHT = 7f;
        private const float GRIP_LENGTH = 28f;

        private static readonly Color GRAB_BAR_COLOUR = new Color(.1f, .1f, .11f, 1f);
        private static readonly Color GRIP_COLOUR = new Color(1f, 1f, 1f, .16f);

        // showing is the toggle as it stood at the top of the pass, not as it stands now.
        // Pressing it changes whether there is a viewport in here at all, which is a whole
        // block of controls arriving or leaving, and the layout for the pass in flight was
        // worked out without them. So the toggle writes the setting and the next pass reads
        // it, the same way the toolbar toggles that add a section button do.
        // The same picture the section's own button wears, so the button that does the work
        // and the button that opened the section read as the one thing, the way the trash can
        // is shared by everything in Removal that takes geometry away.
        //
        // Asked for by type, never by name: an icon name is not API and comes and goes
        // between versions, and this one was guessed at by name first and came back null,
        // which puts a button with no picture on it in a row of buttons that all have one.
        private static Texture Simplified()
            => Icons.OfType(typeof(LODGroup)) ?? Icons.First("PreMatCube", "MeshFilter Icon");

        // scope is what a decimation would be allowed to touch: the whole mesh, or the faces
        // that are picked. Every number in here is read off it, so the panel and the run
        // cannot disagree about how much there is to work with.
        public static DecimateAction Draw(DecimateSettings settings, DecimateScope scope, int wholeFaces,
            bool showing, ResultPreview preview, Mesh result, string note, ref float previewHeight,
            ref bool wantsRepaint)
        {
            int faceCount = scope?.Faces ?? 0;
            int pointCount = scope?.Points ?? 0;

            DrawScope(settings);

            EditorGUILayout.Space(4f);
            DrawTarget(settings, faceCount, pointCount);

            EditorGUILayout.Space(4f);
            DrawKeeps(settings);

            EditorGUILayout.Space(4f);
            DrawPreset(settings);

            EditorGUILayout.Space(4f);
            wantsRepaint |= DrawPreview(settings, showing, preview, result, note, ref previewHeight);

            EditorGUILayout.Space(4f);
            DrawWarnings(settings, scope, faceCount, pointCount, wholeFaces);

            return DrawButtons(settings, scope, faceCount, pointCount);
        }

        // First in the section, because it changes what every number below it is counting.
        // Only the numbers change, never how many controls there are, so pressing it partway
        // through a pass is safe: a slider whose range moved is still one slider. How much is
        // picked is said on the counts line further down rather than here, so there is one
        // place that counts and not two, and so this does not have a label that comes and goes
        // with the toggle sitting right above it.
        private static void DrawScope(DecimateSettings settings)
        {
            settings.selectedOnly = EditorGUILayout.Toggle(
                new GUIContent("Selected Faces Only", "Simplify only the faces picked in the view and leave the "
                    + "rest of the mesh exactly as it is, down to the last vertex. The ring where the selection "
                    + "meets the rest is held in place, so the simplified part still joins on with no crack. "
                    + "Off, the whole mesh is the selection."),
                settings.selectedOnly);
        }

        private static bool DrawPreview(DecimateSettings settings, bool showing, ResultPreview preview,
            Mesh result, string note, ref float previewHeight)
        {
            settings.previewResult = EditorGUILayout.Toggle(
                new GUIContent("Preview Result", "A small view of what would come out, kept up to date as the "
                    + "numbers above are changed. It costs a decimation each time they settle, which is why it "
                    + "can be turned off."),
                settings.previewResult);

            if (!showing) return false;

            Rect area = GUILayoutUtility.GetRect(0f, Mathf.Max(previewHeight, PREVIEW_HEIGHT),
                GUILayout.ExpandWidth(true));

            // Drawn on every pass, layout included, even though the rect on that one is the
            // (0,0,1,1) placeholder and there is nothing to see. Skipping it there would hand
            // out a different set of control ids on the layout pass than on the passes that
            // answer the mouse, and the label below would be a layout entry that exists in
            // some passes and not others, which is the one thing this pane must never do.
            bool turned = preview.Draw(area, result, note);

            turned |= DrawGrabBar(ref previewHeight);

            // The reason there is no picture is already written across the empty pane above,
            // so this says nothing rather than saying it twice. An empty row costs a line and
            // keeps the number of controls in here the same either way.
            EditorGUILayout.LabelField(result ? $"Result: {note}" : string.Empty,
                EditorStyles.centeredGreyMiniLabel);

            return turned;
        }

        // A strip under the preview that drags its height about. Height only: the width is
        // whatever the options pane is wide, and that already has a divider of its own, so a
        // second way to set it here would be two controls arguing over the same number.
        //
        // The height is used by the layout pass that comes after the drag rather than this
        // one. A rect handed out by GUILayout was decided on the last layout pass and cannot
        // be talked out of it partway through, so the picture follows the bar by a frame,
        // which at the rate a drag repaints is not something that can be seen.
        private static bool DrawGrabBar(ref float previewHeight)
        {
            Rect bar = GUILayoutUtility.GetRect(0f, GRAB_BAR_HEIGHT, GUILayout.ExpandWidth(true));

            EditorGUI.DrawRect(bar, GRAB_BAR_COLOUR);
            EditorGUIUtility.AddCursorRect(bar, MouseCursor.ResizeVertical);

            // The same short lighter bar the divider between the panes wears, so the two read
            // as the same kind of thing to take hold of.
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(bar.center.x - GRIP_LENGTH * .5f, bar.y + 1f,
                    GRIP_LENGTH, Mathf.Max(bar.height - 2f, 1f)), GRIP_COLOUR);
            }

            // Handed out on every pass whatever the rect came to, since a control id that
            // comes and goes takes every id handed out after it with it.
            int control = GUIUtility.GetControlID(FocusType.Passive, bar);
            Event current = Event.current;

            switch (current.GetTypeForControl(control))
            {
                case EventType.MouseDown:
                    if (current.button != 0 || !bar.Contains(current.mousePosition)) break;

                    GUIUtility.hotControl = control;
                    current.Use();
                    return true;

                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != control) break;

                    // By how far the mouse moved rather than where it is. The bar moves down
                    // as the preview grows, so the two stay under one another however far the
                    // drag goes, and a drag that runs into the floor or the ceiling does not
                    // silently bank up distance to be given back on the way out.
                    previewHeight = Mathf.Clamp(Mathf.Max(previewHeight, PREVIEW_HEIGHT) + current.delta.y,
                        PREVIEW_HEIGHT, PREVIEW_MAX_HEIGHT);

                    current.Use();
                    return true;

                case EventType.MouseUp:
                    if (GUIUtility.hotControl != control) break;

                    GUIUtility.hotControl = 0;
                    current.Use();
                    return true;
            }

            return false;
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

            // Greyed rather than hidden while the scope is on, since a mesh keeps one UV per
            // vertex for the whole of itself and there is no dropping them from some faces
            // and not others. Doing it at all would strip geometry that was deliberately
            // left out of the selection.
            using (new EditorGUI.DisabledScope(settings.selectedOnly))
            {
                settings.weldOutput = EditorGUILayout.Toggle(
                    new GUIContent("Drop UVs And Normals", settings.selectedOnly
                        ? "Not available while only the selected faces are being decimated: UVs belong to the "
                        + "whole mesh at once, so dropping them would take them off the faces you left out too."
                        : "One vertex per position and nothing else on it. A collider carries none of that, and "
                        + "the copies at every seam are what put a mesh over a vertex budget while the count in "
                        + "the panel said it was under."),
                    settings.weldOutput);
            }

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
                        Icons.First("EditCollider", "MeshCollider Icon")),
                        HubUi.GENTLE, EditorStyles.miniButton, BUTTON_HEIGHT))
                    settings.ForCollider();
            }
        }

        // Always the label and always exactly one box, never one box in some states and two in
        // others. Every toggle above this is drawn before it, so pressing one flips the value
        // partway through a pass that has already been laid out, and a box that appears in
        // that pass is a control the layout never allowed for. What changes is what the box
        // says, which costs nothing.
        private static void DrawWarnings(DecimateSettings settings, DecimateScope scope, int faceCount,
            int pointCount, int wholeFaces)
        {
            EditorGUILayout.LabelField(settings.selectedOnly
                ? $"{faceCount} of {wholeFaces} triangles picked, {pointCount} points free to move, "
                    + $"{Wanted(settings, faceCount, pointCount)}."
                : $"{faceCount} triangles and {pointCount} points going in, "
                    + $"{Wanted(settings, faceCount, pointCount)}.",
                EditorStyles.wordWrappedMiniLabel);

            // Before everything else, because when this is the case nothing else in the
            // section can happen and saying anything else first would be burying it.
            if (settings.selectedOnly && scope != null && !scope.AnyCollapsible)
            {
                EditorGUILayout.HelpBox("You have picked too few faces, or faces too far apart, to decimate. "
                    + "Every point of the selection is shared with a face outside it, and those are held in "
                    + "place so the rest of the mesh cannot move. Pick a patch of faces that touch each other.",
                    MessageType.Warning);

                return;
            }

            if (settings.WeldsOutput)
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

            EditorGUILayout.HelpBox(settings.selectedOnly
                ? "Everything outside the selection comes through exactly as it is, vertex for vertex, with "
                + "its UVs and everything else on it untouched. Only the picked faces are worked out again."
                : "The UVs, materials and submeshes all come through. Only the shape is simplified, and the "
                + "mesh that is open is never written to.", MessageType.Info);
        }

        private static string Wanted(DecimateSettings settings, int faceCount, int pointCount)
        {
            if (settings.target == DecimateTarget.VERTICES)
                return $"aiming for {settings.TargetPoints(pointCount)} points or fewer";

            return $"aiming for {settings.TargetFaces(faceCount)} triangles or fewer";
        }

        private static DecimateAction DrawButtons(DecimateSettings settings, DecimateScope scope,
            int faceCount, int pointCount)
        {
            // Where the result goes is chosen next to the button that makes it, since it is
            // the one thing about a decimation that cannot be undone by looking at it.
            settings.into = (DecimateInto)EditorGUILayout.EnumPopup(
                new GUIContent("Result", "Decimate the mesh that is open, as an edit that Undo and Revert "
                    + "both reach, or start a session on the result and leave what is open behind untouched."),
                settings.into);

            // Both have to hold: there has to be something to gain, and there has to be
            // somewhere it could come from. A selection with nothing collapsible in it fails
            // the second whatever the target says.
            bool anything = settings.Reaches(faceCount, pointCount) && (scope?.AnyCollapsible ?? false);

            using (new EditorGUI.DisabledScope(!anything))
            {
                if (HubUi.Button(HubUi.Content(settings.ToNewSession ? "Create Decimated Mesh" : "Decimate Mesh",
                        Simplified()),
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
