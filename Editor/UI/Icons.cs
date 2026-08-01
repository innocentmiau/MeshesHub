using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    // The little pictures on the buttons. All of them are Unity's own, so they match the
    // rest of the editor and there is nothing to ship alongside the package.
    //
    // Looked up through `EditorGUIUtility.FindTexture` rather than `IconContent`, which is
    // the obvious call and the wrong one: `IconContent` goes through `LoadIconRequired`, and
    // a name it cannot find is a `Debug.LogError` in the console rather than a null. Icon
    // names are not API and do come and go between versions, so one going missing has to be
    // a button without a picture on it, not an error every repaint.
    //
    // The dark skin keeps its own copy of each icon under a "d_" name, which `IconContent`
    // would have handled and `FindTexture` does not, so that is done here.
    public static class Icons
    {

        private static readonly Dictionary<string, Texture> BY_NAME = new Dictionary<string, Texture>();
        private static readonly Dictionary<Type, Texture> BY_TYPE = new Dictionary<Type, Texture>();

        // Never throws and never logs. Null when there is no such icon, which everything
        // drawing one has to be ready for anyway.
        public static Texture Named(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;

            // Keyed by skin as well as by name, since the two skins have different icons
            // under the same name and the editor's theme can be changed without anything
            // here being rebuilt.
            bool dark = EditorGUIUtility.isProSkin;
            string key = dark ? $"d:{name}" : $"l:{name}";

            if (BY_NAME.TryGetValue(key, out Texture found) && found) return found;

            Texture icon = dark ? EditorGUIUtility.FindTexture($"d_{name}") : null;
            icon = icon ? icon : EditorGUIUtility.FindTexture(name);

            BY_NAME[key] = icon;

            return icon;
        }

        // The icon Unity puts on that type: on an asset of it in the Project window, and on
        // a component of it at the top of the Inspector. Components work as readily as
        // assets, so `typeof(MeshFilter)` is the green cube and `typeof(Transform)` is the
        // one every Inspector opens with. It is the same lookup `EditorGUIUtility
        // .ObjectContent` uses to put an icon in an object field.
        //
        // No name to get wrong and nothing to keep up with, so this is the one to reach for
        // whenever the thing being pointed at is a kind of object at all.
        public static Texture OfType(Type type)
        {
            if (type == null) return null;

            if (BY_TYPE.TryGetValue(type, out Texture found) && found) return found;

            Texture icon = AssetPreview.GetMiniTypeThumbnail(type);
            BY_TYPE[type] = icon;

            return icon;
        }

        // The first of those that exists, so a name that has gone missing in some version of
        // Unity falls back to one that has not rather than to nothing.
        public static Texture First(params string[] names)
        {
            foreach (string name in names)
            {
                Texture icon = Named(name);
                if (icon) return icon;
            }

            return null;
        }

        // Cleared when the skin changes, since every icon in here is the wrong one after
        // that. Cheap: they are all found again the first time they are drawn.
        public static void Forget()
        {
            BY_NAME.Clear();
            BY_TYPE.Clear();
        }
    }
}
