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

        public Matrix4x4 Placement => Matrix4x4.TRS(position, Quaternion.Euler(rotation), scale);

        public bool Mirrored => scale.x * scale.y * scale.z < 0f;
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

        // Takes a mesh, or a model, in which case every mesh hanging off it comes in. That
        // is the case this exists for: a bought model that arrived as a dozen pieces is
        // dropped in once rather than picked apart by hand.
        public bool AddFrom(UnityEngine.Object dropped)
        {
            if (dropped is Mesh mesh) return Add(mesh);
            if (!(dropped is GameObject model)) return false;

            bool added = false;

            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
                added |= Add(filter.sharedMesh);

            foreach (SkinnedMeshRenderer skinned in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                added |= Add(skinned.sharedMesh);

            return added;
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
                    scale = entry.scale
                });
            }

            return copy;
        }
    }
}
