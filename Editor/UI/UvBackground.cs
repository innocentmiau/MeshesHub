using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    // What goes behind the UVs. Judging a layout against the texture that is actually
    // going on the mesh is the whole point, so the material for the faces being edited
    // is the default, and a checker only stands in when there is nothing better.
    public static class UvBackground
    {

        private const string GRID_PATH = "Packages/com.andreleandrodev.mesheshub/Editor/Textures/UvGrid.png";
        private const int GENERATED_SIZE = 256;
        private const int GENERATED_CELLS = 8;

        private static readonly Color LIGHT_CELL = new Color(.62f, .62f, .64f, 1f);
        private static readonly Color DARK_CELL = new Color(.38f, .38f, .41f, 1f);

        private static Texture2D _generated;
        private static Texture2D _grid;

        // The label says which of the three is on screen, because "that is not my
        // texture" is otherwise a puzzle rather than a glance.
        public static Texture Resolve(Texture custom, Material[] previewMaterials, int subMesh, out string source)
        {
            if (custom)
            {
                source = custom.name;
                return custom;
            }

            Texture worn = FromMaterial(previewMaterials, subMesh);
            if (worn)
            {
                source = $"{previewMaterials[subMesh].name} ({worn.name})";
                return worn;
            }

            // Held on to once found, since this is asked twice a repaint. Still looked
            // for while it is missing, so dropping the file in takes effect at once.
            if (!_grid)
                _grid = AssetDatabase.LoadAssetAtPath<Texture2D>(GRID_PATH);

            if (_grid)
            {
                source = "UV grid";
                return _grid;
            }

            source = "UV grid, generated";
            return Generated();
        }

        private static Texture FromMaterial(Material[] previewMaterials, int subMesh)
        {
            if (previewMaterials == null || subMesh < 0 || subMesh >= previewMaterials.Length) return null;

            Material material = previewMaterials[subMesh];
            if (!material) return null;

            if (material.mainTexture) return material.mainTexture;

            // URP's Lit calls its albedo _BaseMap. Everything built on the old surface
            // shaders calls it _MainTex, which mainTexture only finds when the shader
            // marks it as the main one.
            if (material.HasProperty("_BaseMap") && material.GetTexture("_BaseMap")) return material.GetTexture("_BaseMap");

            if (material.HasProperty("_MainTex")) return material.GetTexture("_MainTex");

            return null;
        }

        // Drawn in code so the panel still says something useful in a package that was
        // pulled without the texture, or before one has been put there.
        private static Texture2D Generated()
        {
            if (_generated) return _generated;

            _generated = new Texture2D(GENERATED_SIZE, GENERATED_SIZE, TextureFormat.RGBA32, false);
            _generated.hideFlags = HideFlags.HideAndDontSave;
            _generated.wrapMode = TextureWrapMode.Clamp;
            _generated.filterMode = FilterMode.Bilinear;

            int cell = GENERATED_SIZE / GENERATED_CELLS;
            Color[] pixels = new Color[GENERATED_SIZE * GENERATED_SIZE];

            for (int y = 0; y < GENERATED_SIZE; y++)
            {
                for (int x = 0; x < GENERATED_SIZE; x++)
                {
                    bool light = (x / cell + y / cell) % 2 == 0;
                    pixels[y * GENERATED_SIZE + x] = light ? LIGHT_CELL : DARK_CELL;
                }
            }

            _generated.SetPixels(pixels);
            _generated.Apply();

            return _generated;
        }
    }
}
