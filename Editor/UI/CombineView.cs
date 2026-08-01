using System.Collections.Generic;
using MeshesHub.Meshes;
using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    public enum CombineAction
    {
        NONE, COMBINE, CLEAR, CHANGED, PICK
    }

    // The combine section: the meshes going in, and the button that takes them. It reads
    // two ways. With nothing open it is the one panel that means anything, since it is what
    // starts a session. With a mesh open it is a way of adding to that mesh, and the list is
    // only ever what goes in next, never a record of what has gone in already.
    public static class CombineView
    {

        private const float DROP_HEIGHT = 46f;
        private const float PICK_BUTTON_HEIGHT = 22f;
        private const float ROW_BUTTON_WIDTH = 20f;
        private const float COMBINE_BUTTON_HEIGHT = 26f;
        private const float NUMBER_WIDTH = 22f;

        // What was dropped, waiting for a layout pass to take it. A drop lands on an event
        // of its own, after the layout for that frame has already counted the rows, so
        // adding a row there and then means drawing a control the layout never allowed for.
        // Held until the next layout, where the count and the drawing agree again.
        private static readonly List<Object> _dropped = new List<Object>();

        public static CombineAction Draw(CombineSettings settings, bool sessionOpen)
        {
            CombineAction action = TakeDropped(settings);

            DrawDropZone(sessionOpen);
            action = Whichever(action, DrawPickButton(sessionOpen));
            DrawList(settings);

            if (settings.MeshCount == 0)
                return action;

            DrawOptions(settings, sessionOpen);
            DrawWarnings(settings, sessionOpen);

            return Whichever(action, DrawButtons(sessionOpen));
        }

        private static CombineAction Whichever(CombineAction first, CombineAction second)
            => second == CombineAction.NONE ? first : second;

        // Meshes picked out of the object picker come back through the same queue as the
        // dropped ones, for the same reason: they arrive on an event of their own.
        public static void Queue(Object picked)
        {
            if (!picked) return;

            _dropped.Add(picked);
        }

        // Anything still waiting for a layout pass was meant for the list that has just
        // been emptied, so it goes with it rather than turning up in the next one.
        public static void ClearQueue() => _dropped.Clear();

        private static CombineAction TakeDropped(CombineSettings settings)
        {
            if (_dropped.Count == 0) return CombineAction.NONE;
            if (Event.current.type != EventType.Layout) return CombineAction.NONE;

            foreach (Object dropped in _dropped)
                settings.AddFrom(dropped);

            _dropped.Clear();
            return CombineAction.CHANGED;
        }

        // A drop target rather than a row of object fields, so a whole model, or a dozen
        // meshes picked out of the project at once, goes in with one drag.
        private static void DrawDropZone(bool sessionOpen)
        {
            Rect area = GUILayoutUtility.GetRect(0f, DROP_HEIGHT, GUILayout.ExpandWidth(true));
            GUI.Box(area, sessionOpen ? "Drop meshes or models here to add them" : "Drop meshes or models here",
                EditorStyles.helpBox);

            Event current = Event.current;
            if (!area.Contains(current.mousePosition)) return;

            if (current.type == EventType.DragUpdated)
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                current.Use();
                return;
            }

            if (current.type != EventType.DragPerform) return;

            DragAndDrop.AcceptDrag();
            _dropped.AddRange(DragAndDrop.objectReferences);
            current.Use();
        }

        // The other way in, for when you know the mesh by name and not by where it lives.
        // Same picker the toolbar opens, listing every mesh in the project and nothing else,
        // including the ones tucked inside imported models.
        private static CombineAction DrawPickButton(bool sessionOpen)
        {
            if (!GUILayout.Button(HubUi.Content(sessionOpen ? "Pick a mesh to add" : "Add a mesh",
                    "Pick from every mesh in the project, without going and finding the file first",
                    Icons.OfType(typeof(Mesh))),
                    GUILayout.Height(PICK_BUTTON_HEIGHT)))
                return CombineAction.NONE;

            return CombineAction.PICK;
        }

        private static void DrawList(CombineSettings settings)
        {
            int removeAt = -1;

            for (int at = 0; at < settings.entries.Count; at++)
            {
                CombineEntry entry = settings.entries[at];

                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"{at + 1}", EditorStyles.miniLabel, GUILayout.Width(NUMBER_WIDTH));
                    entry.mesh = EditorGUILayout.ObjectField(entry.mesh, typeof(Mesh), false) as Mesh;

                    if (GUILayout.Button(new GUIContent("x", "Take this one out of the list"),
                            EditorStyles.miniButton, GUILayout.Width(ROW_BUTTON_WIDTH)))
                        removeAt = at;
                }

                if (!settings.place || !entry.mesh) continue;

                using (new EditorGUI.IndentLevelScope())
                {
                    entry.position = EditorGUILayout.Vector3Field("Position", entry.position);
                    entry.rotation = EditorGUILayout.Vector3Field("Rotation", entry.rotation);
                    entry.scale = EditorGUILayout.Vector3Field("Scale", entry.scale);
                }
            }

            if (removeAt >= 0)
                settings.entries.RemoveAt(removeAt);
        }

        private static void DrawOptions(CombineSettings settings, bool sessionOpen)
        {
            EditorGUILayout.Space(2f);

            settings.place = EditorGUILayout.Toggle(
                new GUIContent("Place Each", "A mesh asset has no transform of its own, so without this they "
                    + "all go in exactly where they were authored. That is what you want for a model that "
                    + "arrived split into pieces sharing one origin, and not what you want for pieces "
                    + "authored apart from each other."),
                settings.place);

            // Neither of the two below is the list's to decide once there is a mesh open.
            // Flattening would take away the submesh split that mesh arrived with, and
            // moving the pivot would shift everything that is already in it. What the
            // arriving pieces wear is a fair question either way, and it is asked in the
            // terms that mode is in: what happens to them, not to what they are joining.
            if (sessionOpen)
            {
                settings.keepAddedMaterials = EditorGUILayout.Toggle(
                    new GUIContent("Keep Their Materials", "Off, what goes in takes the first material of the "
                        + "mesh it is joining, so a shape added to a prop does not bring a material slot and a "
                        + "draw call of its own. On, each piece keeps the materials it was authored with. Either "
                        + "way, faces can be given a material of their own afterwards by right clicking them "
                        + "in the view."),
                    settings.keepAddedMaterials);

                return;
            }

            settings.mergeSubMeshes = EditorGUILayout.Toggle(
                new GUIContent("Flatten Submeshes", "Off, every submesh going in keeps a submesh of its own, "
                    + "so nothing loses the material it was meant to wear. On, the lot becomes one, for a mesh "
                    + "that is going to wear a single material anyway."),
                settings.mergeSubMeshes);

            settings.pivot = (CombinePivot)EditorGUILayout.EnumPopup(
                new GUIContent("Pivot", "Where the origin of the combined mesh sits. Bounds Base puts it under "
                    + "the middle of the mesh, which is what you want for anything that stands on the ground."),
                settings.pivot);
        }

        private static void DrawWarnings(CombineSettings settings, bool sessionOpen)
        {
            int subMeshes = sessionOpen ? settings.OwnSubMeshCount : settings.SubMeshCount;

            EditorGUILayout.LabelField(sessionOpen
                ? $"{settings.MeshCount} meshes going in, {subMeshes} submeshes on top of the ones already there."
                : $"{settings.MeshCount} meshes in, {subMeshes} submeshes out.",
                EditorStyles.wordWrappedMiniLabel);

            if (subMeshes > 1)
            {
                EditorGUILayout.LabelField(
                    "One submesh is still one draw call each. Combining saves the object count and lets the "
                    + "hidden faces between the pieces be taken out, but sharing one material takes an atlas, "
                    + "which this does not do yet.", EditorStyles.wordWrappedMiniLabel);
            }

            if (MeshCombiner.AnyBlendShapes(settings))
                EditorGUILayout.HelpBox("Blend shapes do not survive a combine.", MessageType.Warning);

            if (settings.AnyMirrored)
                EditorGUILayout.HelpBox("A negative scale turns those faces inside out.", MessageType.Warning);

            if (sessionOpen)
            {
                EditorGUILayout.HelpBox("These go into the mesh that is open, as an edit like any other: "
                    + "Undo takes them back out and Revert undoes the lot.", MessageType.Info);
            }
        }

        private static CombineAction DrawButtons(bool sessionOpen)
        {
            CombineAction action = CombineAction.NONE;

            using (new EditorGUILayout.HorizontalScope())
            {
                if (HubUi.Button(HubUi.Content(sessionOpen ? "Add to the open mesh" : "Combine",
                        null, Icons.OfType(typeof(MeshFilter))), HubUi.PRIMARY, COMBINE_BUTTON_HEIGHT))
                    action = CombineAction.COMBINE;

                HubUi.Gap();

                if (GUILayout.Button(HubUi.Content("Clear", "Empty the list", Icons.First("TreeEditor.Trash", "Toolbar Minus")),
                        GUILayout.Height(COMBINE_BUTTON_HEIGHT), GUILayout.Width(60f)))
                    action = CombineAction.CLEAR;
            }

            return action;
        }
    }
}
