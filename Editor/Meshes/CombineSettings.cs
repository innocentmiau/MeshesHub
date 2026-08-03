using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeshesHub.Meshes
{
    public enum CombinePivot
    {
        KEEP, BOUNDS_CENTRE, BOUNDS_BASE
    }

    // One mesh going into a combine. A mesh asset carries no transform of its own, so the
    // placement lives here, and is only used when the combine is told to place things.
    [Serializable]
    public class CombineEntry
    {

        public Mesh mesh;
        public Vector3 position = Vector3.zero;
        public Vector3 rotation = Vector3.zero;
        public Vector3 scale = Vector3.one;

        // What it was taken off, when it came out of a prefab or off something in the scene.
        // A dozen pieces of one building all say "Mesh" in an object field, and which is
        // which is the only thing that makes the list readable.
        public string sourceName = "";

        // A transform nested under a rotated parent with a non uniform scale on it comes out
        // sheared, and no position, rotation and scale can say that. The three below are then
        // the closest thing to it rather than the thing itself, which is worth admitting to
        // rather than quietly placing the piece somewhere it was not.
        public bool sheared;

        public Matrix4x4 Placement => Matrix4x4.TRS(position, Quaternion.Euler(rotation), scale);

        public bool Mirrored => scale.x * scale.y * scale.z < 0f;

        // Taken apart into the three the panel can show and edit. Shear is what is lost, and
        // it is measured by building the three back up and seeing how far off they land.
        public void PlaceAt(Matrix4x4 placement)
        {
            position = placement.GetPosition();
            rotation = placement.rotation.eulerAngles;
            scale = placement.lossyScale;

            sheared = !Alike(Matrix4x4.TRS(position, Quaternion.Euler(rotation), scale), placement);
        }

        private static bool Alike(Matrix4x4 first, Matrix4x4 second)
        {
            for (int at = 0; at < 16; at++)
                if (Mathf.Abs(first[at] - second[at]) > .001f)
                    return false;

            return true;
        }
    }

    // What is going into a combine. The window keeps two of these: the one the panel draws,
    // which is only ever what goes in next and is emptied as soon as it has been used, and
    // a snapshot of the one a combined session was made from. A combined mesh has no source
    // asset behind it, so that snapshot is the only record of where it came from, and it is
    // what the session is built back from after a recompile has taken the working copy.
    [Serializable]
    public class CombineSettings
    {

        public List<CombineEntry> entries = new List<CombineEntry>();

        // Off, every mesh goes in exactly as it was authored, which is what is wanted for
        // a model that arrived split into walls, roof and details sharing one origin. On,
        // each one can be put where it belongs, for pieces authored apart from each other.
        public bool place = false;

        // Off, each submesh going in comes out as a submesh of its own, so nothing loses
        // the material it was meant to wear. On, the lot is flattened into one.
        public bool mergeSubMeshes = false;

        // Adding to a mesh that is already open, rather than making a new one. Off, what
        // arrives takes the first material of the mesh it is joining, which is what putting
        // a shape onto a prop nearly always means: one material, one draw call, and an
        // export that has as many slots as the window was showing. On, each piece keeps the
        // materials it was authored with and brings a slot per submesh with it.
        public bool keepAddedMaterials = false;

        public CombinePivot pivot = CombinePivot.KEEP;

        public int MeshCount
        {
            get
            {
                int count = 0;

                foreach (CombineEntry entry in entries)
                    if (entry.mesh)
                        count++;

                return count;
            }
        }

        public int SubMeshCount => mergeSubMeshes && MeshCount > 0 ? 1 : OwnSubMeshCount;

        // What the list brings with it whatever the flatten toggle says, which is what
        // matters when it is going into a mesh that is already open, since adding to one
        // never flattens it.
        public int OwnSubMeshCount
        {
            get
            {
                int count = 0;

                foreach (CombineEntry entry in entries)
                    if (entry.mesh)
                        count += entry.mesh.subMeshCount;

                return count;
            }
        }

        public bool AnyMirrored
        {
            get
            {
                if (!place) return false;

                foreach (CombineEntry entry in entries)
                    if (entry.mesh && entry.Mirrored)
                        return true;

                return false;
            }
        }

        public bool AnySheared
        {
            get
            {
                if (!place) return false;

                foreach (CombineEntry entry in entries)
                    if (entry.mesh && entry.sheared)
                        return true;

                return false;
            }
        }

        // Anything that was dropped in or picked, in one go. A batch has to be taken together
        // rather than one at a time: three things dragged out of the Hierarchy are three
        // roots, and putting each one where its own origin says would stack all three on top
        // of one another, which is exactly the arrangement the scene was being used to avoid.
        // So the first object with a transform is the one everything is measured against, and
        // whatever the rest were to it in the scene they still are in the mesh.
        public bool AddAll(IReadOnlyList<UnityEngine.Object> dropped)
        {
            Matrix4x4 reference = Matrix4x4.identity;
            bool placed = false;

            foreach (UnityEngine.Object each in dropped)
            {
                if (!(each is GameObject root)) continue;

                reference = root.transform.worldToLocalMatrix;
                placed = true;
                break;
            }

            bool added = false;

            foreach (UnityEngine.Object each in dropped)
                added |= AddFrom(each, reference, placed);

            // Nothing carries a placement unless it was asked to, so a list of plain mesh
            // assets behaves exactly as it did before any of this.
            if (added && placed)
                place = true;

            return added;
        }

        public bool AddFrom(UnityEngine.Object dropped) => AddFrom(dropped, Matrix4x4.identity, false);

        // Takes a mesh, or anything with meshes under it, in which case every one of them
        // comes in. That is the case this exists for: a bought model that arrived as a dozen
        // pieces, a prefab put together out of parts, or a building stood up in the scene out
        // of walls and a roof, each dropped in once rather than picked apart by hand.
        private bool AddFrom(UnityEngine.Object dropped, Matrix4x4 reference, bool placed)
        {
            if (dropped is Mesh mesh) return Add(mesh);
            if (!(dropped is GameObject model)) return false;

            bool added = false;

            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
                added |= Add(filter.sharedMesh, filter.transform, model.name, reference, placed);

            foreach (SkinnedMeshRenderer skinned in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                added |= Add(skinned.sharedMesh, skinned.transform, model.name, reference, placed);

            return added;
        }

        private bool Add(Mesh mesh, Transform sitting, string cameFrom, Matrix4x4 reference, bool placed)
        {
            if (!mesh) return false;

            CombineEntry entry = new CombineEntry { mesh = mesh, sourceName = cameFrom };

            if (placed)
                entry.PlaceAt(reference * sitting.localToWorldMatrix);

            entries.Add(entry);
            return true;
        }

        // The same mesh twice is allowed on purpose, since two of something placed apart is
        // a perfectly ordinary thing to want.
        public bool Add(Mesh mesh)
        {
            if (!mesh) return false;

            entries.Add(new CombineEntry { mesh = mesh });
            return true;
        }

        // A copy the list itself can no longer reach into, for holding on to what a combine
        // was made of once the list has been emptied for whatever goes in next.
        public CombineSettings Snapshot()
        {
            CombineSettings copy = new CombineSettings
            {
                place = place,
                mergeSubMeshes = mergeSubMeshes,
                pivot = pivot
            };

            foreach (CombineEntry entry in entries)
            {
                copy.entries.Add(new CombineEntry
                {
                    mesh = entry.mesh,
                    position = entry.position,
                    rotation = entry.rotation,
                    scale = entry.scale,
                    sourceName = entry.sourceName,
                    sheared = entry.sheared
                });
            }

            return copy;
        }
    }
}
