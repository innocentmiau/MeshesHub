using MeshesHub.Meshes;
using UnityEditor;
using UnityEngine;

namespace MeshesHub.UI
{
    // The package on Unity's own right click menus, so the things that get reached for most
    // are one click from a mesh in the Project or something standing in the scene, rather
    // than opening the window and finding the mesh again from inside it.
    //
    // None of these do the work. Every one of them opens the window with the mesh in it and
    // the right section up, because a decimation has a target on it and a combine has a list,
    // and both want looking at before they mean the right thing.
    public static class MeshesHubMenus
    {

        private const string ASSETS = "Assets/Meshes Hub/";
        private const string SCENE = "GameObject/Meshes Hub/";

        // Late enough not to land among the things Unity puts at the top of the GameObject
        // menu, which are all about making objects rather than reading them.
        private const int SCENE_PRIORITY = 30;

        [MenuItem(ASSETS + "Open Mesh", false)]
        private static void OpenAsset() => MeshesHubWindow.OpenMeshFromMenu(PickedMesh());

        [MenuItem(ASSETS + "Open Mesh", true)]
        private static bool CanOpenAsset() => PickedMesh();

        [MenuItem(ASSETS + "Decimate Mesh...", false)]
        private static void DecimateAsset()
            => MeshesHubWindow.OpenForDecimate(PickedMesh(), DecimateInto.CURRENT);

        [MenuItem(ASSETS + "Decimate Mesh...", true)]
        private static bool CanDecimateAsset() => PickedMesh();

        [MenuItem(ASSETS + "Create Decimated Mesh...", false)]
        private static void DecimateAssetToNew()
            => MeshesHubWindow.OpenForDecimate(PickedMesh(), DecimateInto.NEW_SESSION);

        [MenuItem(ASSETS + "Create Decimated Mesh...", true)]
        private static bool CanDecimateAssetToNew() => PickedMesh();

        [MenuItem(ASSETS + "Combine...", false)]
        private static void CombineAssets() => MeshesHubWindow.OpenForCombine(Selection.objects);

        [MenuItem(ASSETS + "Combine...", true)]
        private static bool CanCombineAssets() => AnythingWithAMesh();

        [MenuItem(SCENE + "Combine Selected...", false, SCENE_PRIORITY)]
        private static void CombineSelected() => MeshesHubWindow.OpenForCombine(Selection.objects);

        [MenuItem(SCENE + "Combine Selected...", true, SCENE_PRIORITY)]
        private static bool CanCombineSelected() => AnythingWithAMesh();

        [MenuItem(SCENE + "Decimate Mesh...", false, SCENE_PRIORITY)]
        private static void DecimateInScene()
            => MeshesHubWindow.OpenForDecimate(PickedMesh(), DecimateInto.CURRENT);

        [MenuItem(SCENE + "Decimate Mesh...", true, SCENE_PRIORITY)]
        private static bool CanDecimateInScene() => PickedMesh();

        [MenuItem(SCENE + "Create Decimated Mesh...", false, SCENE_PRIORITY)]
        private static void DecimateInSceneToNew()
            => MeshesHubWindow.OpenForDecimate(PickedMesh(), DecimateInto.NEW_SESSION);

        [MenuItem(SCENE + "Create Decimated Mesh...", true, SCENE_PRIORITY)]
        private static bool CanDecimateInSceneToNew() => PickedMesh();

        // A mesh asset, or the first mesh under whatever was picked. Right clicking an FBX in
        // the Project selects the model, not the meshes tucked inside it, and expecting
        // someone to open the file and find the sub asset first is the round trip this
        // package exists to remove.
        private static Mesh PickedMesh()
        {
            if (Selection.activeObject is Mesh picked) return picked;
            if (!(Selection.activeObject is GameObject model)) return null;

            MeshFilter filter = model.GetComponentInChildren<MeshFilter>(true);
            if (filter && filter.sharedMesh) return filter.sharedMesh;

            SkinnedMeshRenderer skinned = model.GetComponentInChildren<SkinnedMeshRenderer>(true);

            return skinned ? skinned.sharedMesh : null;
        }

        private static bool AnythingWithAMesh()
        {
            foreach (Object picked in Selection.objects)
            {
                if (picked is Mesh) return true;
                if (!(picked is GameObject model)) continue;

                if (model.GetComponentInChildren<MeshFilter>(true)) return true;
                if (model.GetComponentInChildren<SkinnedMeshRenderer>(true)) return true;
            }

            return false;
        }
    }
}
