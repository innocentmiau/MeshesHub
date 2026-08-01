using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace MeshesHub.Output
{
    public enum MeshOutputFormat
    {
        MESH_ASSET, FBX
    }

    // Writes a mesh into the project as a new file. The source is never touched:
    // a mesh that came in with a bought model stays exactly as it was imported,
    // which is what makes the rest of the tool safe to experiment with.
    public static class MeshOutput
    {

        public delegate void FbxExportHandler(GameObject source, string absolutePath);

        // Filled in by the MeshesHub FBX bridge assembly, which only exists when Unity's
        // FBX Exporter package is installed. Going through a delegate is what keeps that
        // exporter an optional dependency: this assembly never names it, so it compiles
        // the same whether or not the package is there.
        private static FbxExportHandler _fbxExporter;

        public static bool FbxExporterInstalled => _fbxExporter != null;

        public static void RegisterFbxExporter(FbxExportHandler handler) => _fbxExporter = handler;

        // An .asset mesh has no importer behind it, so it gets no normals mode, no
        // smoothing angle and no mesh LOD generation. FBX is the format to reach for
        // when any of those matter, and the cheap one to reach for when they do not.
        public static string ExtensionOf(MeshOutputFormat format) => format == MeshOutputFormat.FBX ? ".fbx" : ".asset";

        // Returns a path like "Assets/Models", or null when the pick was cancelled or
        // landed outside the project, since nothing under AssetDatabase can be written
        // anywhere else.
        public static string PickProjectFolder(string startFolder)
        {
            string assetsRoot = Path.GetFullPath(Application.dataPath);
            string start = string.IsNullOrEmpty(startFolder) ? assetsRoot : Path.GetFullPath(startFolder);
            string picked = EditorUtility.OpenFolderPanel("Save mesh to", start, "");

            if (string.IsNullOrEmpty(picked)) return null;

            string full = Path.GetFullPath(picked);
            if (!full.StartsWith(assetsRoot))
            {
                EditorUtility.DisplayDialog("Outside the project",
                    "Pick a folder inside this project's Assets folder.", "OK");
                return null;
            }

            string relative = full.Substring(assetsRoot.Length).Replace('\\', '/').TrimStart('/');
            return string.IsNullOrEmpty(relative) ? "Assets" : $"Assets/{relative}";
        }

        // Returns the project relative path of what was written, or null when the save
        // was cancelled or the format is unavailable.
        // The materials are the ones the preview was wearing, one per submesh. An FBX
        // carries them, so what comes back into the project has the same slots the window
        // was showing. A mesh asset cannot: materials belong to a renderer and a .asset
        // mesh has none, so that path keeps the submeshes and drops the materials, and
        // whatever the mesh is put on gets the slots.
        public static string Save(Mesh mesh, string assetName, string folderPath, MeshOutputFormat format,
            Material[] materials = null)
        {
            if (!mesh || string.IsNullOrEmpty(assetName) || string.IsNullOrEmpty(folderPath)) return null;

            string assetPath = $"{folderPath}/{assetName}{ExtensionOf(format)}";

            if (File.Exists(assetPath) && !EditorUtility.DisplayDialog("Overwrite file?",
                    $"{assetPath} already exists.", "Overwrite", "Cancel"))
                return null;

            return format == MeshOutputFormat.FBX
                ? SaveFbx(mesh, assetName, assetPath, materials)
                : SaveMeshAsset(mesh, assetName, assetPath);
        }

        private static string SaveMeshAsset(Mesh mesh, string assetName, string assetPath)
        {
            Mesh copy = Object.Instantiate(mesh);
            copy.name = assetName;

            AssetDatabase.CreateAsset(copy, assetPath);
            AssetDatabase.SaveAssets();
            return assetPath;
        }

        private static string SaveFbx(Mesh mesh, string assetName, string assetPath, Material[] materials)
        {
            if (!FbxExporterInstalled) return null;

            // The exporter writes GameObjects and refuses .asset files, so the mesh
            // rides out on a throwaway object. HideAndDontSave keeps it out of the
            // scene the user is working in and out of the scene's dirty state.
            GameObject holder = new GameObject(assetName);
            holder.hideFlags = HideFlags.HideAndDontSave;

            // Materials this export made rather than was given: stand ins for empty slots, and
            // copies of theirs that could not go out as they were. All thrown away with the
            // holder once the file is written.
            List<Material> temporary = new List<Material>();

            try
            {
                holder.AddComponent<MeshFilter>().sharedMesh = mesh;

                // The material slots are how the exporter knows the mesh has more than one
                // of anything. A renderer left with none of them writes a single material
                // over the whole thing, which is why an export used to come back as one
                // material however many the window had been showing.
                holder.AddComponent<MeshRenderer>().sharedMaterials = SlotsFor(mesh, assetName, materials, temporary);

                _fbxExporter(holder, Path.GetFullPath(assetPath));
            }
            finally
            {
                Object.DestroyImmediate(holder);

                foreach (Material made in temporary)
                    Object.DestroyImmediate(made);
            }

            // The exporter writes the file straight to disk with the FBX SDK, so the asset
            // database has never heard of it: there is no meta for it and nothing yet to
            // reimport. Refresh is what finds a file that has appeared and brings it in.
            // Asking to reimport it instead, which is what this used to do, is asking the
            // importer to redo an asset it does not know, and it says so:
            // "assets/<name>.fbx.meta does not exist in SourceAssetDB". Refresh picks up an
            // overwritten file as readily as a new one, so nothing is lost by not forcing it.
            AssetDatabase.Refresh();

            return assetPath;
        }

        // One material per submesh, whatever the preview had in it.
        //
        // The count is what the exporter reads the split off: at one material it writes the
        // whole mesh as that one material and every submesh is lost, and only past one does
        // it write a material per polygon. So a slot left empty in the window still has to
        // be something here, and it has to be its own something, since two slots holding
        // the same material would come out as one material on the node with polygons
        // pointing at a second that is not there.
        //
        // Named after the file rather than "Material 0", which every other export would
        // also be called: the model importer looks materials up by name, and two files in
        // one project each offering a "Material 0" is how they end up depending on each
        // other. They are thrown away as soon as the file is written.
        private static Material[] SlotsFor(Mesh mesh, string assetName, Material[] materials, List<Material> temporary)
        {
            Material[] slots = new Material[Mathf.Max(mesh.subMeshCount, 1)];

            for (int slot = 0; slot < slots.Length; slot++)
            {
                if (materials != null && slot < materials.Length && materials[slot])
                {
                    slots[slot] = Exportable(materials[slot], temporary);
                    continue;
                }

                Material standIn = StandIn(slots.Length == 1 ? assetName : $"{assetName}_{slot}");
                if (!standIn) continue;

                slots[slot] = standIn;
                temporary.Add(standIn);
            }

            return slots;
        }

        // Their material, unless it is holding a texture with no file behind it, which is
        // what a texture out of Unity's own resources is. The exporter writes the path of
        // every texture it finds, and nothing downstream can resolve one that points into
        // the built in resources. Their material is not ours to change, so a copy goes out
        // in its place with only those cleared, everything else exactly as it was down to
        // the name, and is thrown away with the rest.
        private static Material Exportable(Material material, List<Material> temporary)
        {
            if (!HoldsUnresolvableTexture(material)) return material;

            Material copy = new Material(material)
            {
                name = material.name,
                hideFlags = HideFlags.HideAndDontSave
            };

            Shader shader = material.shader;

            for (int property = 0; property < shader.GetPropertyCount(); property++)
            {
                if (shader.GetPropertyType(property) != ShaderPropertyType.Texture) continue;

                int id = shader.GetPropertyNameId(property);
                if (!Unresolvable(material.GetTexture(id))) continue;

                copy.SetTexture(id, null);
            }

            temporary.Add(copy);

            return copy;
        }

        private static bool HoldsUnresolvableTexture(Material material)
        {
            Shader shader = material.shader;
            if (!shader) return false;

            for (int property = 0; property < shader.GetPropertyCount(); property++)
            {
                if (shader.GetPropertyType(property) != ShaderPropertyType.Texture) continue;

                if (Unresolvable(material.GetTexture(shader.GetPropertyNameId(property)))) return true;
            }

            return false;
        }

        // A texture the exporter would write a path for that leads nowhere. One with no paAth
        // at all it skips by itself, so only a path outside the project counts, which is
        // where Unity keeps its own.
        private static bool Unresolvable(Texture texture)
        {
            if (!texture) return false;

            string path = AssetDatabase.GetAssetPath(texture);
            if (string.IsNullOrEmpty(path)) return false;

            return !path.StartsWith("Assets/") && !path.StartsWith("Packages/");
        }
        
        // A material to stand in for an empty slot. It exists only to be written into the
        // file and thrown away, so the less shader there is behind it the better: a colour
        // is all the exporter needs from it. Null on a project where none of these is to be
        // found, where the slot is left empty and the exporter falls back to whatever it
        // does with one.
        //
        // **It must carry no textures at all**, and it does not get that for free. A shader
        // declares defaults for its texture properties, Standard declaring
        // `_MainTex ("Albedo", 2D) = "white" {}`, and a material built in code takes those
        // defaults: it is not holding nothing there, it is holding Unity's built in white
        // texture, whose asset path is Resources/unity_builtin_extra. The exporter writes
        // the path of every texture it finds into the file, and nothing downstream can
        // resolve a reference into the built in resources: the export ends in
        // "CreateReferenceToAssetMainObject - asset at path Resources/unity_builtin_extra is
        // not imported", an invalid GUID dependency, a failed assertion, an import loop, and
        // a file that lands in the project unopenable.
        private static Material StandIn(string name)
        {
            Shader shader = Shader.Find("Unlit/Color")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("HDRP/Lit");

            if (!shader) return null;

            Material standIn = new Material(shader) { name = name, hideFlags = HideFlags.HideAndDontSave };
            ClearTextures(standIn, shader);

            return standIn;
        }

        // Every texture property the shader has, asked of the shader itself rather than
        // named here. Naming them was the first attempt and it left one behind: the four the
        // exporter reads are cleared through `HasProperty`, and `HasProperty("_MainTex")` is
        // false on a shader that calls its albedo something else, while the exporter's
        // `GetTexture("_MainTex")` still finds it, because that one follows Unity's alias
        // from `_MainTex` to whatever the shader marks `[MainTexture]`. So the guard said
        // there was nothing to clear and the export found a texture anyway.
        private static void ClearTextures(Material material, Shader shader)
        {
            for (int property = 0; property < shader.GetPropertyCount(); property++)
            {
                if (shader.GetPropertyType(property) != ShaderPropertyType.Texture) continue;

                material.SetTexture(shader.GetPropertyNameId(property), null);
            }
        }
    }
}
