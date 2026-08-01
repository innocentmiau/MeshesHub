using MeshesHub.Uv;
using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    // The UV section of the window. Returns true on the frame Apply was pressed.
    public static class UvToolView
    {

        private const float APPLY_BUTTON_HEIGHT = 24f;

        private static readonly string[] CHANNEL_NAMES = { "UV0", "UV1", "UV2", "UV3", "UV4", "UV5", "UV6", "UV7" };
        private static readonly int[] CHANNEL_VALUES = { 0, 1, 2, 3, 4, 5, 6, 7 };

        public static bool Draw(UvToolSettings settings, int selectedFaceCount)
        {
            settings.mode = (UvToolMode)EditorGUILayout.EnumPopup("Mode", settings.mode);
            EditorGUILayout.LabelField(ModeHint(settings.mode), EditorStyles.wordWrappedMiniLabel);

            DrawScope(settings, selectedFaceCount);

            if (settings.UsesAxis)
                settings.axis = (UvAxis)EditorGUILayout.EnumPopup("Axis", settings.axis);

            if (settings.mode == UvToolMode.LIGHTMAP)
                EditorGUILayout.LabelField("Channel", "UV1, always");
            else
                settings.channel = EditorGUILayout.IntPopup("Channel", settings.channel, CHANNEL_NAMES, CHANNEL_VALUES);

            if (settings.IsProjection)
                DrawProjectionOptions(settings);
            else
                DrawUnwrapOptions(settings);

            EditorGUILayout.Space(2f);
            return HubUi.Button(HubUi.Content(ApplyLabel(settings.mode), null, Icons.OfType(typeof(Texture2D))),
                HubUi.PRIMARY, APPLY_BUTTON_HEIGHT);
        }

        // Laying out only the selected faces fits them to themselves, so one wall of a
        // building fills its texture rather than taking the sliver of the layout its
        // share of the whole building would come to. That is the squashing this fixes.
        private static void DrawScope(UvToolSettings settings, int selectedFaceCount)
        {
            if (selectedFaceCount <= 0) return;

            if (settings.mode == UvToolMode.LIGHTMAP)
            {
                EditorGUILayout.LabelField("Apply To", "The whole mesh, always");
                return;
            }

            int choice = EditorGUILayout.Popup("Apply To", settings.selectionOnly ? 0 : 1,
                new[] { $"Selected faces ({selectedFaceCount})", "Whole mesh" });

            settings.selectionOnly = choice == 0;
        }

        private static void DrawProjectionOptions(UvToolSettings settings)
        {
            settings.tiling = EditorGUILayout.Vector2Field(
                new GUIContent("Tiling", "How many times the texture repeats across the mesh. 1 lays it out once."),
                settings.tiling);

            settings.offset = EditorGUILayout.Vector2Field("Offset", settings.offset);

            settings.rotation = EditorGUILayout.FloatField(
                new GUIContent("Rotation", "Degrees, turned about the middle of the layout."),
                settings.rotation);
        }

        private static void DrawUnwrapOptions(UvToolSettings settings)
        {
            if (settings.mode == UvToolMode.AUTOMATIC)
            {
                settings.weld = EditorGUILayout.Toggle(
                    new GUIContent("Weld", "Pull the loose triangles back together where the unwrap left them "
                        + "on the same spot. Off, the mesh comes out at three vertices a triangle."),
                    settings.weld);
            }

            settings.hardAngle = EditorGUILayout.Slider(
                new GUIContent("Hard Angle", "Angle between faces above which the unwrap cuts a seam."),
                settings.hardAngle, 0f, 180f);

            settings.angleError = EditorGUILayout.Slider(
                new GUIContent("Angle Error", "Allowed angle distortion, as a percentage."),
                settings.angleError, 1f, 75f);

            settings.areaError = EditorGUILayout.Slider(
                new GUIContent("Area Error", "Allowed area distortion, as a percentage."),
                settings.areaError, 1f, 75f);

            settings.packMargin = EditorGUILayout.Slider(
                new GUIContent("Pack Margin", "Padding between islands, in pixels of a 1024 map."),
                settings.packMargin, 1f, 64f);
        }

        private static string ApplyLabel(UvToolMode mode)
        {
            switch (mode)
            {
                case UvToolMode.AUTOMATIC: return "Unwrap";
                case UvToolMode.LIGHTMAP: return "Generate Lightmap UVs";
                default: return "Project UVs";
            }
        }

        private static string ModeHint(UvToolMode mode)
        {
            switch (mode)
            {
                case UvToolMode.BOX:
                    return "Each face goes on whichever side of a cube it points at. The one to reach for "
                        + "on a model that arrived with no UVs at all.";

                case UvToolMode.PLANAR:
                    return "Everything projected down one axis. Flat pieces only, since anything facing "
                        + "away from the axis comes out smeared.";

                case UvToolMode.CYLINDRICAL:
                    return "Wrapped around the axis. Suits pipes, columns and bottles.";

                case UvToolMode.SPHERICAL:
                    return "Wrapped around a ball, pinched at the two poles.";

                case UvToolMode.AUTOMATIC:
                    return "Cuts the mesh into islands and packs them, the way the model importer does it. "
                        + "Slower, and the layout is not something you choose, but nothing is smeared.";

                default:
                    return "Builds the second UV set Unity lightmaps with, leaving UV0 alone.";
            }
        }
    }
}
