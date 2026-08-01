using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    // Which edge of the options the section buttons run along. On either side they stand in
    // a column, since a button with a name on it is wider than it is tall and a row of them
    // down a narrow edge would have room for one at a time.
    public enum ButtonBar
    {
        BOTTOM, TOP, LEFT, RIGHT
    }

    // How the window looks, as opposed to what it is doing to a mesh. Kept in EditorPrefs
    // rather than on the window: these are how one person likes their editor, so they belong
    // to that person and follow them from project to project, and they have no business
    // being lost when a window is closed or thrown away with a session.
    public static class HubSettings
    {

        private const string ICONS_KEY = "MeshesHub.Icons";
        private const string COLOURS_KEY = "MeshesHub.Colours";
        private const string SCALE_KEY = "MeshesHub.OptionsScale";
        private const string BAR_KEY = "MeshesHub.ButtonBar";
        private const string BUTTON_TEXT_KEY = "MeshesHub.ButtonText";
        private const string RESIZE_KEY = "MeshesHub.ResizePanel";

        public const float SMALLEST_SCALE = 1f;
        public const float LARGEST_SCALE = 2f;

        private static bool _read;
        private static bool _icons = true;
        private static bool _colours = true;
        private static float _scale = 1f;
        private static ButtonBar _bar = ButtonBar.BOTTOM;
        private static bool _buttonText = true;
        private static bool _resizePanel = true;

        // On, opening a section sizes the options to fit it and closing one hands the room
        // back, which is what makes a short section take a sliver of the window and a long
        // one take up to half. Off, the options stay wherever the divider was left, whichever
        // section is open and whether or not one is, so nothing under the mouse moves when a
        // button is pressed.
        public static bool ResizePanel
        {
            get
            {
                Read();

                return _resizePanel;
            }
            set
            {
                Read();
                if (_resizePanel == value) return;

                _resizePanel = value;
                EditorPrefs.SetBool(RESIZE_KEY, value);
            }
        }

        public static ButtonBar Bar
        {
            get
            {
                Read();

                return _bar;
            }
            set
            {
                Read();
                if (_bar == value) return;

                _bar = value;
                EditorPrefs.SetInt(BAR_KEY, (int)value);
            }
        }

        // The names on the buttons. Off, they are their pictures alone and the name is what
        // the tooltip says, which is how every icon-only bar in the editor works. Icons
        // being off wins over this, or the buttons would have nothing on them at all.
        public static bool ButtonText
        {
            get
            {
                Read();

                return _buttonText || !_icons;
            }
            set
            {
                Read();
                if (_buttonText == value) return;

                _buttonText = value;
                EditorPrefs.SetBool(BUTTON_TEXT_KEY, value);
            }
        }

        // On by default, both of them: someone who does not want them can say so once, and
        // someone who has never thought about it gets the version that is easier to read.
        public static bool Icons
        {
            get
            {
                Read();

                return _icons;
            }
            set
            {
                Read();
                if (_icons == value) return;

                _icons = value;
                EditorPrefs.SetBool(ICONS_KEY, value);
            }
        }

        public static bool Colours
        {
            get
            {
                Read();

                return _colours;
            }
            set
            {
                Read();
                if (_colours == value) return;

                _colours = value;
                EditorPrefs.SetBool(COLOURS_KEY, value);
            }
        }

        // How much bigger the options are drawn than the rest of the editor. One is the
        // editor's own size, which is what Preferences > UI Scaling sets for everything at
        // once and what this window has always followed. This is on top of that, and only
        // over the options, since the mesh is a rendered picture and blowing that up would
        // only make it blurry.
        public static float OptionsScale
        {
            get
            {
                Read();

                return _scale;
            }
            set
            {
                Read();

                float wanted = Mathf.Clamp(value, SMALLEST_SCALE, LARGEST_SCALE);
                if (Mathf.Approximately(_scale, wanted)) return;

                _scale = wanted;
                EditorPrefs.SetFloat(SCALE_KEY, wanted);
            }
        }

        private static void Read()
        {
            if (_read) return;

            _read = true;
            _icons = EditorPrefs.GetBool(ICONS_KEY, true);
            _colours = EditorPrefs.GetBool(COLOURS_KEY, true);
            _scale = Mathf.Clamp(EditorPrefs.GetFloat(SCALE_KEY, 1f), SMALLEST_SCALE, LARGEST_SCALE);
            _bar = (ButtonBar)EditorPrefs.GetInt(BAR_KEY, (int)ButtonBar.BOTTOM);
            _buttonText = EditorPrefs.GetBool(BUTTON_TEXT_KEY, true);
            _resizePanel = EditorPrefs.GetBool(RESIZE_KEY, true);
        }
    }
}
