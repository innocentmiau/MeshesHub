using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    // The pictures and the colours inside the sections, in one place so that every one of
    // them answers to the same two settings and nothing has to remember to ask.
    //
    // Colour goes on through GUI.backgroundColor, which multiplies the button's own
    // background rather than replacing it. Against the dark skin's grey that comes out as a
    // wash rather than a block, which is what is wanted here: enough to say "this one
    // deletes something" while it still looks like every other button in the editor. The
    // section buttons along the bottom take the other approach, a drawn line, because there
    // the colour has to be told apart at a glance rather than warn about anything.
    public static class HubUi
    {

        // Something that takes geometry away and cannot be got back except by stepping back.
        public static readonly Color DESTRUCTIVE = new Color(1f, .5f, .45f);

        // Something that goes and does the work the section is for.
        public static readonly Color PRIMARY = new Color(.55f, .78f, 1f);

        // Something that only looks, or only picks.
        public static readonly Color GENTLE = new Color(.7f, .95f, .8f);

        // The safe half of something that is not: it changes nothing itself, but what it
        // finds is about to be deleted. Worth telling apart from the ones that only pick.
        public static readonly Color CAUTION = new Color(1f, .86f, .4f);

        // Room between buttons that sit side by side inside a section. Most of those do
        // something to the mesh, so a slip of the mouse landing on the one next door is an
        // edit that has to be noticed and undone. The gap means it lands on nothing.
        //
        // It goes on the rows that only pick a mode as well, Move / Rotate / Scale above all,
        // since which of those is out is what every drag on the mesh then means.
        //
        // The section buttons along the bottom of the pane are deliberately not like this:
        // they only open a menu, and reading as one control is worth more there.
        public const float BUTTON_GAP = 5f;

        public static void Gap() => GUILayout.Space(BUTTON_GAP);

        // One of several, with room between them. Hands back which is now chosen, which is
        // the one that was pressed or the one that already was.
        public static int Row(int selected, string[] labels, float height)
        {
            int chosen = selected;

            using (new EditorGUILayout.HorizontalScope())
            {
                for (int at = 0; at < labels.Length; at++)
                {
                    if (at > 0) Gap();

                    if (GUILayout.Toggle(selected == at, labels[at], EditorStyles.miniButton,
                            GUILayout.Height(height)) && selected != at)
                        chosen = at;
                }
            }

            return chosen;
        }

        public static GUIContent Content(string text, string tooltip, Texture icon)
            => new GUIContent(text, HubSettings.Icons ? icon : null, tooltip);

        public static GUIContent Content(string text, Texture icon)
            => new GUIContent(text, HubSettings.Icons ? icon : null);

        // A heading with its picture beside it, the same way the section it belongs to is
        // named on its button.
        public static void Header(string text, Texture icon)
            => EditorGUILayout.LabelField(Content(text, icon), EditorStyles.boldLabel);

        public static bool Button(GUIContent content, Color tint, float height)
        {
            using (new Tinted(tint))
            {
                return GUILayout.Button(content, GUILayout.Height(height));
            }
        }

        public static bool Button(GUIContent content, Color tint, GUIStyle style, float height)
        {
            using (new Tinted(tint))
            {
                return GUILayout.Button(content, style, GUILayout.Height(height));
            }
        }

        // Puts the colour back whatever happens in between, since GUI.backgroundColor is
        // global and one left set would tint the rest of the window.
        public readonly struct Tinted : System.IDisposable
        {

            private readonly Color _was;

            public Tinted(Color tint)
            {
                _was = GUI.backgroundColor;

                if (HubSettings.Colours)
                    GUI.backgroundColor = tint;
            }

            public void Dispose() => GUI.backgroundColor = _was;
        }
    }
}
