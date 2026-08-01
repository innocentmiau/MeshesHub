using System;
using System.Collections.Generic;
using UnityEngine;

namespace MeshesHub.Meshes
{
    // One step back for everything the window does. Unity's own undo is no use here:
    // the working copy is a HideAndDontSave mesh that no serialised object owns, and
    // hanging the window off the global stack would put mesh edits in the same queue as
    // whatever was last done to the scene.
    //
    // A step that changed the mesh carries a copy of what the mesh was. A step that only
    // moved the selection carries no mesh at all, so clicking around costs nothing.
    public class EditHistory
    {

        private const int DEPTH = 32;

        // Copies of a dense mesh are megabytes each, so far fewer of those are kept than
        // steps. Going past this drops the oldest step that holds one, which is the one
        // furthest back anybody is likely to reach for.
        private const int MESH_DEPTH = 12;

        private readonly List<Step> _steps = new List<Step>();

        public bool CanUndo => _steps.Count > 0;

        public string NextLabel => _steps.Count == 0 ? "" : _steps[_steps.Count - 1].Label;

        public void RecordSelection(string label, int[] selectedFaces, bool modified)
            => Push(new Step { Label = label, Selection = selectedFaces, Modified = modified });

        public void RecordMesh(string label, Mesh working, int[] selectedFaces, bool modified)
        {
            Mesh copy = null;

            if (working)
            {
                copy = UnityEngine.Object.Instantiate(working);
                copy.name = working.name;
                copy.hideFlags = HideFlags.HideAndDontSave;
            }

            Push(new Step { Label = label, Mesh = copy, Selection = selectedFaces, Modified = modified });
        }

        // The mesh in the step handed back is given away, not destroyed, since the window
        // takes it as its working copy.
        public bool TryTakeLast(out Step step)
        {
            step = default;
            if (_steps.Count == 0) return false;

            step = _steps[_steps.Count - 1];
            _steps.RemoveAt(_steps.Count - 1);

            return true;
        }

        public void Clear()
        {
            foreach (Step step in _steps)
                Destroy(step);

            _steps.Clear();
        }

        private void Push(Step step)
        {
            _steps.Add(step);

            while (MeshSteps() > MESH_DEPTH)
                DropOldest(true);

            while (_steps.Count > DEPTH)
                DropOldest(false);
        }

        private int MeshSteps()
        {
            int held = 0;

            foreach (Step step in _steps)
                if (step.Mesh)
                    held++;

            return held;
        }

        private void DropOldest(bool holdingAMesh)
        {
            for (int at = 0; at < _steps.Count; at++)
            {
                if (holdingAMesh && !_steps[at].Mesh) continue;

                Destroy(_steps[at]);
                _steps.RemoveAt(at);

                return;
            }
        }

        private static void Destroy(Step step)
        {
            if (step.Mesh)
                UnityEngine.Object.DestroyImmediate(step.Mesh);
        }

        public struct Step
        {

            public string Label;
            public Mesh Mesh;
            public int[] Selection;
            public bool Modified;

            public int[] SelectionOrEmpty => Selection ?? Array.Empty<int>();
        }
    }
}
