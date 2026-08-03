using System;
using System.Collections.Generic;
using MeshesHub.Meshes;
using MeshesHub.Output;
using MeshesHub.Uv;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace MeshesHub.UI
{
    // Which side of the window the options take. AUTO follows the shape of the window, so
    // maximising it moves them round beside the mesh without being asked.
    public enum PanelSide
    {
        AUTO, BOTTOM, RIGHT
    }

    // What the options pane is showing. One at a time, and NONE when the open one has been
    // pressed again, which leaves nothing but the row of buttons.
    // Added to at the end, never in the middle. The open one is serialized on the window as
    // the number behind the name, so slotting a new value in among them would have every
    // window that was already open come back showing a different section than it was left on.
    // Which order the buttons come in is VisibleSections, not this.
    public enum Section
    {
        NONE, SELECTION, TRANSFORM, REMOVAL, UV, UV_EDITOR, COMBINE, LOOK, SETTINGS, DECIMATE
    }

    // Dockable workbench window. The mesh being worked on is serialized on the window
    // itself, so docking it, a domain reload or a trip through play mode all leave the
    // session where it was.
    public class MeshesHubWindow : EditorWindow
    {

        // How small either pane is allowed to get before the divider stops following the
        // mouse, and how much further past that it has to be pushed for the options to go
        // away altogether rather than sit at their smallest.
        private const float MIN_VIEW_HEIGHT = 130f;
        private const float MIN_VIEW_WIDTH = 180f;
        private const float MIN_OPTIONS_WIDTH = 250f;
        private const float COLLAPSE_REACH = 45f;
        private const float DIVIDER_THICKNESS = 5f;
        private const float STATS_HEIGHT = 16f;

        // How much wider than tall the window has to be before the options go round to the
        // side of the mesh on their own, and the most of it they may take when they are
        // sizing themselves to what is open.
        private const float WIDE_ENOUGH = 1.25f;
        private const float MOST_OF_THE_WINDOW = .5f;

        private const float GRIP_LENGTH = 28f;

        // The row of section buttons along the bottom of the options, and how narrow the
        // pane has to get before the row wraps onto another line.
        private const float SECTION_BUTTON_HEIGHT = 22f;
        private const float MIN_SECTION_BUTTON_WIDTH = 78f;
        private const float ICON_ROOM = 20f;
        private const float ICON_ONLY_WIDTH = 34f;
        private const float ACCENT_THICKNESS = 2f;
        private const float PANE_PAD = 2f;
        private const float ROW_SPACING = 2f;

        private static readonly Color DIVIDER_COLOUR = new Color(.1f, .1f, .11f, 1f);
        private static readonly Color GRIP_COLOUR = new Color(1f, 1f, 1f, .16f);
        private const float PICK_BUTTON_HEIGHT = 30f;
        private const float PICK_BUTTON_WIDTH = 160f;
        private const float SAVE_BUTTON_HEIGHT = 26f;
        private const float LOOK_TOGGLE_WIDTH = 96f;
        private const float XRAY_TOGGLE_WIDTH = 52f;
        private const float TRANSFORM_TOGGLE_WIDTH = 72f;
        private const float UV_TOGGLE_WIDTH = 76f;
        private const float CHANGE_BUTTON_WIDTH = 62f;
        private const float LAYOUT_BUTTON_WIDTH = 62f;
        private const float CLEAR_BUTTON_WIDTH = 22f;
        private const float REVERT_BUTTON_WIDTH = 60f;
        private const float SPLITTER_WIDTH = 5f;
        private const float MIN_PANE_WIDTH = 120f;
        private const double PROGRESS_DELAY = .35d;
        private const double PROGRESS_INTERVAL = .08d;

        // How long the decimate numbers have to stand still before the preview is built from
        // them, and how big a mesh it will do that for without being asked.
        private const double PREVIEW_SETTLE = .25d;
        private const int PREVIEW_FACE_LIMIT = 60000;

        // Null for a session that came out of a combine, which has no source asset behind
        // it at all. The combine recipe stands in for one: see CombineSettings.
        [SerializeField] private Mesh mesh;

        // Every operation writes a new mesh into here and the source is never touched,
        // so a model that came in with a bought package stays as it was imported no
        // matter how much gets tried out on it. This is what the viewport shows and what
        // Save writes.
        [SerializeField] private Mesh workingMesh;
        [SerializeField] private bool modified;

        [SerializeField] private string outputName = "";
        [SerializeField] private string lastSaveFolder = "";

        // True while the name in the field is one this window put there. A name that was
        // typed is never quietly replaced by the next mesh opened, and a suggested one
        // always is, or a save goes out under the name of the mesh before it.
        [SerializeField] private bool outputNameSuggested = true;

        [SerializeField] private bool previewLook;
        [SerializeField] private bool xray;
        [SerializeField] private Material[] previewMaterials = Array.Empty<Material>();

        // The transform handles in the view. Off by default: they sit in the middle of the
        // mesh and would be in the way of picking faces the rest of the time.
        [SerializeField] private bool transforming;

        // Whether the readout in the corner of the view has its numbers open under it.
        [SerializeField] private bool transformPanelOpen;

        [SerializeField] private FaceSelection selection = new FaceSelection();
        [SerializeField] private SelectionToolSettings selectionSettings = new SelectionToolSettings();
        [SerializeField] private RemovalSettings removalSettings = new RemovalSettings();
        [SerializeField] private DecimateSettings decimateSettings = new DecimateSettings();
        [SerializeField] private TransformSettings transformSettings = new TransformSettings();
        // What goes into the mesh next, and nothing else. It is emptied the moment it has
        // been used and again whenever a mesh is opened, so it never turns into a list of
        // everything a session has been through.
        [SerializeField] private CombineSettings combineSettings = new CombineSettings();

        // What a combined session was made of, taken as a copy when it was made. This is the
        // recipe that stands in for a source asset, and it is deliberately not the list
        // above, which has moved on by then.
        [SerializeField] private CombineSettings sessionRecipe = new CombineSettings();

        // True while the working mesh is one this window put together rather than one it
        // opened. The recipe is what it gets built back from, so the session survives a
        // recompile the same way an opened mesh does.
        [SerializeField] private bool combinedSession;

        // The combine list standing on its own, for putting one together before there is
        // anything open to put it beside.
        [SerializeField] private bool combining;
        [SerializeField] private UvToolSettings uvSettings = new UvToolSettings();
        [SerializeField] private UvEditorSettings uvEditorSettings = new UvEditorSettings();

        // Off, the window is the single view it has always been. On, the view splits and
        // the right half becomes UV space for whatever is selected, which is the only
        // time anyone wants half their mesh view taken away.
        [SerializeField] private bool uvEditing;
        [SerializeField] private float splitFraction = .5f;

        // Where the options sit and how much of the window they take. A share rather than a
        // size, so a window that is resized keeps the balance it was left at, and one per
        // side, since what is right underneath a view is not what is right beside it.
        [SerializeField] private PanelSide panelSide = PanelSide.AUTO;
        [SerializeField] private float bottomFraction = .42f;
        [SerializeField] private float rightFraction = .3f;
        [SerializeField] private bool optionsCollapsed;

        // Under the mesh the options fit themselves to the section that is open. Dragging
        // the divider says otherwise, and holds until another section is opened, since what
        // was the right height for one of them is not the right height for the next.
        [SerializeField] private bool bottomPinned;

        // The one section the options pane is showing, kept on the window so it survives a
        // recompile like everything else about the session.
        [SerializeField] private Section openSection = Section.SELECTION;
        [SerializeField] private Vector2 panelScroll;

        // How tall the picture in the decimate section is. Kept here with the other things
        // about the shape of the window rather than in DecimateSettings, and so deliberately
        // outside what opening a mesh resets: how big you like that pane is about the window
        // and the screen it is on, not about the mesh in front of it.
        [SerializeField] private float decimatePreviewHeight = DecimateView.PREVIEW_HEIGHT;

        // None of these survive a reload, so they are rebuilt on demand.
        private MeshViewport _viewport;
        private TransformOverlay _transformOverlay;
        private UvCanvas _uvCanvas;
        private UvEditSession _uvSession;
        private MeshFaces _faces;
        private readonly EditHistory _history = new EditHistory();
        private readonly List<int> _uvFaces = new List<int>();

        // What the selection looked like when the history last heard about it. Anything
        // that moves it without saying so is picked up at the end of the frame from here.
        private int[] _recordedSelection = Array.Empty<int>();
        private int _recordedVersion = -1;

        // Taken once as a drag begins and put back with the whole distance moved on every
        // event of it, so a drag that wanders about cannot pile up rounding error and one
        // step back covers all of it.
        private Vector3[] _dragOriginal;
        private Vector3[] _dragBuffer;
        private int[] _dragVertices;

        // Where the handle sits, worked out again only when the selection or the mesh
        // under it has moved on.
        private Vector3 _pivot;
        private int _pivotVersion = -1;
        private MeshFaces _pivotFor;

        // A section cannot be opened halfway through the pass that opened it: the layout
        // for that pass counted the controls it had before. Taken on the next one, and so
        // is a mode, which decides which fields that section has.
        private Section? _wantedSection;
        private TransformMode? _wantedMode;

        // Which of the two sections that come and go are showing, read once at the top of
        // the pass. Their toolbar toggles are drawn before the buttons that follow them, so
        // reading them as they stand would change the number of buttons partway through.
        private bool _lookSection;
        private bool _uvEditorSection;
        private readonly List<Section> _visibleSections = new List<Section>();

        // A button's name and picture, built once each rather than every repaint, and
        // thrown away when the icons are turned off or back on.
        private readonly GUIContent[] _sectionContent = new GUIContent[Enum.GetValues(typeof(Section)).Length];
        private bool _iconsShown = true;
        private bool _textShown = true;
        private GUIStyle _iconOnlyStyle;

        // The stats line under the picture, and the faces it was worked out for.
        private string _stats = "";
        private MeshFaces _statsFor;

        // What a decimation would be allowed to touch, and how much of it there is. Worked out
        // again only when the mesh, the selection or the scope toggle changes, since the panel
        // asks on every repaint and this reads every face of the mesh.
        private DecimateScope _scope;
        private MeshFaces _scopeFor;
        private int _scopeSelection = -1;
        private bool _scopeSelected;

        // The picture of what a decimation would give, and what it was built from. None of it
        // survives a reload, which is right: it is a copy of a copy and is worth nothing once
        // the working mesh it was taken off has gone.
        private ResultPreview _previewPane;
        private Mesh _resultPreview;
        private int[] _previewFaceMap;
        private string _previewNote = "";
        private DecimateSettings _previewBuilt;
        private DecimateSettings _previewWanted;
        private int _previewBuiltFor;
        private double _previewSettleAt;

        // Which selection the picture was built from, since with the scope on a different
        // selection is a different result even though not one setting has moved.
        private int _previewBuiltSelection = -1;

        // Whether the decimate section has a viewport in it, read once at the top of the pass
        // for the same reason the Look and UV Editor buttons are: it decides how many
        // controls that section has, and that cannot change halfway through drawing it.
        private bool _previewSection;

        // What each section came to the last time it was drawn, so the pane can be sized to
        // the one that is open. Minus one for a section that has not been drawn since the
        // window was built, which is asking for the most it is allowed rather than nothing.
        private readonly float[] _sectionHeights = NoHeightsYet();

        // Showing or hiding the options is the same kind of change, and a bigger one: the
        // whole pane is controls.
        private bool? _wantedCollapse;
        private int _dividerControl;
        private double _searchStartedAt;
        private double _progressDrawnAt;
        private int _facesBuiltFor;
        private int _meshPickerId;
        private int _combinePickerId;
        private int _prefabPickerId;

        // A picker asked for from somewhere that cannot open one, which means the quick
        // actions menu. Raised on the next pass instead: see TakeWantedPicker.
        private Picker? _wantedPicker;

        // Set when the picker says it was cancelled, since it sends that ahead of the close
        // it always sends, and the close on its own says nothing about which it was.
        private bool _pickCancelled;
        private int _splitterControl;

        [MenuItem("Tools/Meshes Hub")]
        private static void Open() => OpenWindow();

        public static MeshesHubWindow OpenWindow()
        {
            MeshesHubWindow window = GetWindow<MeshesHubWindow>("Meshes Hub");

            // Wider and shorter than it used to be: the toolbar has one more button on it
            // than it did, and the options are no longer a fixed slab at the bottom that
            // the window had to be tall enough to hold.
            window.minSize = new Vector2(470f, 380f);

            return window;
        }

        // The way in from Unity's own right click menus. Everything here runs from a menu
        // item, which is outside any GUI pass, so a dialog is safe and a picker would not be.
        public static void OpenForDecimate(Mesh picked, DecimateInto into)
        {
            MeshesHubWindow window = OpenWindow();

            if (!window.OpenIfWanted(picked)) return;

            // After the open and not before it. Opening a mesh replaces every settings object
            // in the window with a fresh one, so anything set first is thrown away.
            window.decimateSettings.into = into;
            window._wantedSection = Section.DECIMATE;
            window.Repaint();
        }

        public static void OpenMeshFromMenu(Mesh picked)
        {
            MeshesHubWindow window = OpenWindow();

            window.OpenIfWanted(picked);
            window.Repaint();
        }

        // Nothing is opened here, since a combine is a list of things to put together rather
        // than one mesh to work on. With a session already up this reads as adding to it,
        // which is what the combine panel means with a mesh open.
        public static void OpenForCombine(UnityEngine.Object[] picked)
        {
            MeshesHubWindow window = OpenWindow();

            // Emptied first so that a menu item which fires twice over for a multiple
            // selection, which is a thing Unity's GameObject menu does, leaves the list
            // holding what was picked rather than two of everything.
            CombineView.ClearQueue();

            foreach (UnityEngine.Object each in picked)
                CombineView.Queue(each);

            // With nothing open there is no options pane to hold a section, so the combine
            // list is the whole window instead. That is the same screen the empty state's
            // Combine Several button leads to.
            if (!window.HasSession)
                window.combining = true;

            window._wantedSection = Section.COMBINE;
            window.Repaint();
        }

        // True once the mesh asked for is the one in the window. Opening the one that is
        // already open would otherwise ask whether to throw away the session it is about to
        // put straight back.
        private bool OpenIfWanted(Mesh picked)
        {
            if (!picked) return false;
            if (mesh == picked) return true;

            ConfirmOpen(picked);

            return mesh == picked;
        }

        private void OnEnable()
        {
            wantsMouseMove = WantsTheCursor;
        }

        // Whether anything here follows the cursor between clicks. Exactly three things do,
        // and every one of them is behind a toggle: hovering a face needs picking to be on,
        // the handles light up under the cursor only while they are out, and the UV pane
        // hovers only while it is open.
        //
        // This was on all the time, and that is expensive in a way that does not look like
        // it. A window asking for mouse moves is sent one for every pixel the cursor travels,
        // and being sent an event means running the whole of OnGUI: a layout pass over every
        // control in the options pane, the faces, the stats line, the pivot, the lot, all to
        // reach three handlers that turn round and do nothing. It is worst where it is least
        // expected, which is with a menu open over the window: the menu is a window of its
        // own and ours is not even in front, but every flick of the mouse across it was
        // laying this one out again behind it, and the highlight in the menu ends up
        // competing with that for the same loop. It reads as the menu being slow.
        private bool WantsTheCursor => selectionSettings.selecting || transforming || uvEditing;

        private void OnDisable()
        {
            _viewport?.Dispose();
            _viewport = null;

            // Holds a PreviewRenderUtility of its own, and the mesh in front of it is a copy
            // nothing else knows about, so both go here rather than waiting for a close.
            _previewPane?.Dispose();
            _previewPane = null;
            DiscardResultPreview();
            _previewBuilt = null;
            _previewWanted = null;

            // The working copy does not survive a reload either, so the copies behind
            // the history would be meshes nothing can ever be put back onto.
            _history.Clear();
            _recordedVersion = -1;
        }

        private void OnDestroy()
        {
            // Only on a real close. Doing this in OnDisable would throw the work away on
            // every script recompile.
            DiscardWorkingMesh();
        }

        // A session is either a mesh asset that was opened or a combine that was run. Both
        // put a working copy in front of the tools, and past this point nothing else in the
        // window has to know which of the two it is looking at.
        private bool HasSession => mesh || combinedSession;

        private void OnGUI()
        {
            // Read before anything is drawn, so the toolbar toggles that decide which
            // section buttons there are cannot change that count partway through a pass.
            _lookSection = previewLook;
            _uvEditorSection = uvEditing;
            _previewSection = decimateSettings.previewResult;

            // Kept up to date here rather than at every place one of those three toggles can
            // be changed, since they are reachable from the toolbar, the sections, the quick
            // actions menu and three keyboard shortcuts.
            wantsMouseMove = WantsTheCursor;

            TakeWantedMode();
            TakeWantedSection();
            TakeWantedSplit();
            TakeWantedPicker();
            HandleObjectPicker();
            HandleUndoShortcut();

            if (!HasSession)
            {
                if (combining)
                    DrawCombineOnly();
                else
                    DrawEmptyState();

                return;
            }

            // A combined session is built back from its recipe after a recompile, and that
            // can fail now in a way opening a mesh cannot: one of the meshes it was made
            // from may have been deleted since. There is nothing to show if it does.
            if (!Working())
            {
                combinedSession = false;
                ShowNotification(new GUIContent("The meshes that were combined are gone"));
                DrawEmptyState();
                return;
            }

            // Laid out from the window's own rect rather than by letting GUILayout hand out
            // the space. A pane drawn with GUILayout has to be given its rect during the
            // layout pass, and the rect a layout pass hands back is a placeholder, so a pane
            // measured that way is laid out one pixel wide and everything in it is squeezed
            // out of existence. The window rect reads the same in every pass.
            float bar = BarHeight();
            float footer = FooterHeight();

            Rect barRect = new Rect(0f, 0f, position.width, bar);
            Rect footerRect = Sane(new Rect(0f, position.height - footer, position.width, footer));
            Rect bodyRect = Sane(new Rect(0f, bar, position.width, footerRect.y - bar));

            using (new GUILayout.AreaScope(barRect))
                DrawMeshBar();

            DrawBody(bodyRect);

            using (new GUILayout.AreaScope(footerRect))
                DrawFooter();

            // After the view, since the UV pane takes F and R for itself while the cursor is
            // over it and these must not be read first and swallow them.
            HandleFocusShortcut();
            HandleModeShortcut();

            SyncSelectionHistory();
        }

        // Taken here rather than left to Unity, which would otherwise undo whatever was
        // last done to the scene while someone is looking at a mesh. Not while a text
        // field has the keyboard, since ctrl+Z belongs to whatever is being typed.
        private void HandleUndoShortcut()
        {
            Event current = Event.current;

            if (current.type != EventType.KeyDown || current.keyCode != KeyCode.Z) return;
            if (!current.control && !current.command || current.shift) return;
            if (GUIUtility.keyboardControl != 0) return;
            if (!HasSession) return;

            // Taken even with nothing to step back through. Letting it past would send
            // it to Unity, and undo whatever was last done to the scene by someone who
            // was only asking this window to forget something.
            current.Use();

            if (!_history.CanUndo) return;

            // The layout for this pass was worked out against the state about to be
            // thrown away, so the step is taken on the next tick instead of halfway
            // through drawing the window it changes.
            EditorApplication.delayCall += UndoLast;
        }

        // F, the same as everywhere else that has a 3D view in it. Turning the mesh moves
        // what is being looked at off the middle sooner or later, and after that there is
        // no way back to it by hand. With nothing selected this is the way back to the
        // whole mesh as it was first shown.
        private void HandleFocusShortcut()
        {
            Event current = Event.current;

            if (current.type != EventType.KeyDown || current.keyCode != KeyCode.F) return;
            if (current.control || current.command || current.alt || current.shift) return;

            // Not while a field has the keyboard, or an f typed into the name at the
            // bottom of the window would move the camera instead of appearing.
            if (GUIUtility.keyboardControl != 0) return;
            if (!HasSession) return;

            current.Use();
            FocusSelection();
            Repaint();
        }

        // W, E and R, the same three as the scene view. Each one puts the handles out as
        // well, since asking for a mode is asking for them. Read after the panes for the
        // same reason F is: the UV pane has an R of its own while the cursor is over it.
        private void HandleModeShortcut()
        {
            Event current = Event.current;

            if (current.type != EventType.KeyDown) return;
            if (current.control || current.command || current.alt || current.shift) return;

            // Not while a field has the keyboard, or a w typed into the name at the bottom
            // of the window would switch tools instead of appearing.
            if (GUIUtility.keyboardControl != 0) return;
            if (!HasSession) return;
            if (!ModeFor(current.keyCode, out TransformMode mode)) return;

            current.Use();
            WantMode(mode);
            transforming = true;
            Repaint();
        }

        private static bool ModeFor(KeyCode key, out TransformMode mode)
        {
            mode = TransformMode.MOVE;

            switch (key)
            {
                case KeyCode.W:
                    return true;

                case KeyCode.E:
                    mode = TransformMode.ROTATE;
                    return true;

                case KeyCode.R:
                    mode = TransformMode.SCALE;
                    return true;
            }

            return false;
        }

        private void FocusSelection()
        {
            if (selection.IsEmpty)
            {
                Viewport().FrameMesh();
                return;
            }

            Bounds around = SelectionBounds(Faces());

            // A flat face has no thickness and a single point has no size at all, so what
            // is framed is never allowed to be smaller than a sliver of the mesh, or the
            // camera would end up inside it.
            float smallest = Working().bounds.extents.magnitude * .02f;

            Viewport().Focus(around.center, Mathf.Max(around.extents.magnitude, smallest, 1e-4f));
        }

        private void UndoLast()
        {
            if (!this || !HasSession) return;
            if (!_history.TryTakeLast(out EditHistory.Step step)) return;

            if (step.Mesh)
            {
                if (workingMesh)
                    DestroyImmediate(workingMesh);

                // The copy in the step is handed over rather than copied again, so
                // stepping back does not build another mesh every time.
                workingMesh = step.Mesh;
                _faces = null;
            }

            selection.Restore(step.SelectionOrEmpty);

            // Against the mesh that is actually there, which is not always the one the step
            // was recorded on. A step that carries no mesh only puts the selection back, so
            // one recorded before something took faces out is holding numbers that ran off
            // the end of the mesh they land on, and nothing else in the pass checks: Faces
            // prunes only when it rebuilds, and with no mesh restored it has no reason to.
            // Everything reading a face number then reads off the end of an array, which is
            // a repaint that throws, which is a window that draws nothing at all.
            selection.Prune(Faces().FaceCount);

            modified = step.Modified;

            // After the prune, or the record would be of a selection that was cut down a
            // moment ago and the watcher would take the difference for a fresh change.
            RememberSelection();

            Repaint();
        }

        // Selection changes come from a click in the view as much as from a button, so
        // they are noticed here rather than recorded at every place one can happen.
        private void SyncSelectionHistory()
        {
            if (selection.Version == _recordedVersion) return;

            if (_recordedVersion >= 0)
                _history.RecordSelection("selection", _recordedSelection, modified);

            RememberSelection();
        }

        private void Record(string label, bool withMesh)
        {
            if (withMesh)
                _history.RecordMesh(label, workingMesh, CurrentSelection(), modified);
            else
                _history.RecordSelection(label, CurrentSelection(), modified);

            RememberSelection();
        }

        private void RememberSelection()
        {
            _recordedSelection = CurrentSelection();
            _recordedVersion = selection.Version;
        }

        private int[] CurrentSelection()
        {
            int[] copy = new int[selection.Count];

            for (int face = 0; face < copy.Length; face++)
                copy[face] = selection.Faces[face];

            return copy;
        }

        private void DrawEmptyState()
        {
            GUILayout.FlexibleSpace();

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();

                using (new EditorGUILayout.VerticalScope())
                {
                    if (GUILayout.Button("Select a mesh", GUILayout.Height(PICK_BUTTON_HEIGHT), GUILayout.Width(PICK_BUTTON_WIDTH)))
                        ShowMeshPicker();

                    EditorGUILayout.LabelField("or drop one below", EditorStyles.centeredGreyMiniLabel, GUILayout.Width(PICK_BUTTON_WIDTH));

                    // Taken between passes like every other way in, so the rest of this one
                    // is not left drawing an empty window that has a mesh in it.
                    Mesh dropped = EditorGUILayout.ObjectField(null, typeof(Mesh), false, GUILayout.Width(PICK_BUTTON_WIDTH)) as Mesh;
                    if (dropped)
                        EditorApplication.delayCall += () => ConfirmOpen(dropped);

                    EditorGUILayout.Space(6f);

                    if (GUILayout.Button(new GUIContent("Combine several",
                            "Put a mesh together out of several before working on it"),
                            GUILayout.Width(PICK_BUTTON_WIDTH)))
                        combining = true;
                }

                GUILayout.FlexibleSpace();
            }

            GUILayout.FlexibleSpace();
        }

        // The combine list with nothing open behind it. Same section as the one in the
        // panels, given the whole window because at this point it is the whole window.
        private void DrawCombineOnly()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Back", EditorStyles.toolbarButton, GUILayout.Width(CHANGE_BUTTON_WIDTH)))
                    combining = false;

                GUILayout.Label("Combine", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
            }

            panelScroll = EditorGUILayout.BeginScrollView(panelScroll);
            ApplyCombineAction(CombineView.Draw(combineSettings, false));
            EditorGUILayout.EndScrollView();
        }

        private void DrawMeshBar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                // A combined mesh has nothing to ping, so the button says where it came
                // from instead of pretending there is a file behind it.
                if (GUILayout.Button(new GUIContent(SourceName(), SourceTooltip()), EditorStyles.toolbarButton) && mesh)
                    EditorGUIUtility.PingObject(mesh);

                GUILayout.FlexibleSpace();

                bool wasLook = previewLook;
                previewLook = GUILayout.Toggle(previewLook,
                    new GUIContent("Preview Look", "Show the mesh wearing real materials instead of plain shading"),
                    EditorStyles.toolbarButton, GUILayout.Width(LOOK_TOGGLE_WIDTH));

                // The section a toggle brings with it comes up on its own, the way its
                // panel used to appear the moment the toggle went on.
                if (previewLook && !wasLook)
                    _wantedSection = Section.LOOK;

                bool wasTransforming = transforming;
                transforming = GUILayout.Toggle(transforming,
                    new GUIContent("Transform", "Put the handles in the middle of the selection and drag them to "
                        + "move, turn or scale those vertices. With nothing selected the whole mesh goes, which is "
                        + "how a piece that has just been added is put where it belongs. Which of the three is out "
                        + "is picked in the corner of the view, or with W, E and R. Ctrl while dragging snaps."),
                    EditorStyles.toolbarButton, GUILayout.Width(TRANSFORM_TOGGLE_WIDTH));

                if (transforming && !wasTransforming)
                    _wantedSection = Section.TRANSFORM;

                xray = GUILayout.Toggle(xray,
                    new GUIContent("X-Ray", "See through the mesh, edges picked out, with the selection showing "
                        + "wherever it is even when something is in front of it. This is how to look at what "
                        + "Never Visible found, since those faces are behind something by definition. "
                        + "Ctrl+click reaches a selected face behind the surface to take it back out."),
                    EditorStyles.toolbarButton, GUILayout.Width(XRAY_TOGGLE_WIDTH));

                bool wasUvEditing = uvEditing;
                uvEditing = GUILayout.Toggle(uvEditing,
                    new GUIContent("Edit UVs", "Split the view and lay out the UVs of the selected faces by hand"),
                    EditorStyles.toolbarButton, GUILayout.Width(UV_TOGGLE_WIDTH));

                if (uvEditing && !wasUvEditing)
                    _wantedSection = Section.UV_EDITOR;

                if (GUILayout.Button(new GUIContent("Layout", "Where the options sit: under the mesh, beside it, or "
                        + "following the shape of the window, which puts them beside it once the window is wide "
                        + "enough. The divider between the two can be dragged either way, dragging it into its own "
                        + "edge puts the options away, and a double click brings them back. Right clicking the "
                        + "divider opens this menu as well."),
                        EditorStyles.toolbarDropDown, GUILayout.Width(LAYOUT_BUTTON_WIDTH)))
                    ShowLayoutMenu(GUILayoutUtility.GetLastRect());

                if (GUILayout.Button("Change", EditorStyles.toolbarButton, GUILayout.Width(CHANGE_BUTTON_WIDTH)))
                    ShowMeshPicker();

                // Off the next tick. Closing here takes the session away halfway through
                // the pass that is drawing it, and everything below this line is drawn
                // expecting a mesh to still be there.
                if (GUILayout.Button(new GUIContent("x", "Close this mesh"), EditorStyles.toolbarButton, GUILayout.Width(CLEAR_BUTTON_WIDTH)))
                    EditorApplication.delayCall += CloseMesh;
            }
        }

        // The window under the toolbar is two panes and a divider between them: the view on
        // one side, every option on the other, sized by dragging like any other pane in the
        // editor. Which side the options take follows the shape of the window unless it has
        // been pinned, since a window as wide as a screen has room beside the mesh and a
        // tall one does not.
        private void DrawBody(Rect body)
        {
            bool onRight = OptionsOnRight();

            Split(body, onRight, out Rect view, out Rect divider, out Rect options);

            DrawViewport(view);
            DrawDivider(divider, body, onRight);
            DrawPanels(options);
        }

        // The two bars the window is built around, measured off the styles they are drawn
        // with rather than written down, so they follow whatever skin the editor is wearing.
        private static float BarHeight() => Mathf.Max(EditorStyles.toolbar.fixedHeight, 18f);

        private static float FooterHeight()
        {
            RectOffset padding = EditorStyles.helpBox.padding;
            RectOffset margin = EditorStyles.helpBox.margin;

            return EditorGUIUtility.singleLineHeight * 2f + SAVE_BUTTON_HEIGHT + ROW_SPACING * 3f
                + padding.vertical + margin.vertical;
        }

        // Where the two panes and the divider fall. Every rect comes back at least a pixel
        // across: a layout pass hands back a placeholder body rect, and a pane that measures
        // as empty in that pass and not in the next one hands out a different set of control
        // ids in each.
        private void Split(Rect body, bool onRight, out Rect view, out Rect divider, out Rect options)
        {
            float size = OptionsSize(onRight ? body.width : body.height, body.width, onRight);

            if (onRight)
            {
                float edge = body.xMax - size;
                view = Sane(new Rect(body.x, body.y, edge - DIVIDER_THICKNESS - body.x, body.height));
                divider = new Rect(edge - DIVIDER_THICKNESS, body.y, DIVIDER_THICKNESS, body.height);

                // Kept inside the body even when there is nothing to it, since the sliver
                // it is standing in still belongs to this window and not to the bar below.
                options = Sane(new Rect(Mathf.Min(edge, body.xMax - 1f), body.y, size, body.height));

                return;
            }

            float top = body.yMax - size;
            view = Sane(new Rect(body.x, body.y, body.width, top - DIVIDER_THICKNESS - body.y));
            divider = new Rect(body.x, top - DIVIDER_THICKNESS, body.width, DIVIDER_THICKNESS);
            options = Sane(new Rect(body.x, Mathf.Min(top, body.yMax - 1f), body.width, size));
        }

        // The strip between the panes. Dragging it sizes them, dragging it into the edge
        // puts the options away, and a double click brings them back.
        private void DrawDivider(Rect divider, Rect body, bool onRight)
        {
            EditorGUI.DrawRect(divider, DIVIDER_COLOUR);
            EditorGUIUtility.AddCursorRect(divider, onRight ? MouseCursor.ResizeHorizontal : MouseCursor.ResizeVertical);

            // A short lighter bar down the middle, so the strip reads as something to take
            // hold of rather than as a border. Once the options have been put away this is
            // all that is left of them on screen, which is when it matters most.
            if (Event.current.type == EventType.Repaint)
            {
                Rect grip = onRight
                    ? new Rect(divider.x + 1f, divider.center.y - GRIP_LENGTH * .5f, divider.width - 2f, GRIP_LENGTH)
                    : new Rect(divider.center.x - GRIP_LENGTH * .5f, divider.y + 1f, GRIP_LENGTH, divider.height - 2f);

                EditorGUI.DrawRect(grip, GRIP_COLOUR);
            }

            _dividerControl = GUIUtility.GetControlID(FocusType.Passive, divider);
            Event current = Event.current;

            switch (current.GetTypeForControl(_dividerControl))
            {
                case EventType.MouseDown:
                    if (!divider.Contains(current.mousePosition)) break;

                    if (current.button == 1)
                    {
                        ShowLayoutMenu(Rect.zero);
                        current.Use();
                        break;
                    }

                    if (current.button != 0) break;

                    // Taken on the next pass like every other way of showing or hiding the
                    // options, since the pane it hides is full of controls.
                    if (current.clickCount == 2)
                        _wantedCollapse = !optionsCollapsed;

                    GUIUtility.hotControl = _dividerControl;
                    current.Use();
                    break;

                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != _dividerControl) break;

                    DragDivider(current.mousePosition, body, onRight);
                    current.Use();
                    Repaint();
                    break;

                case EventType.MouseUp:
                    if (GUIUtility.hotControl != _dividerControl) break;

                    GUIUtility.hotControl = 0;
                    current.Use();
                    break;
            }
        }

        // Where the divider was dropped, as a share of the body. Dragged far enough into
        // its own edge the options go away altogether, and dragged back out of it they
        // come back, so the one gesture does both.
        private void DragDivider(Vector2 mouse, Rect body, bool onRight)
        {
            float along = Mathf.Max(onRight ? body.width : body.height, 1f);
            float from = onRight ? body.xMax - mouse.x : body.yMax - mouse.y;
            float least = LeastOptions(onRight, body.width);

            // Under the mesh the smallest the options get is their own row of buttons, which
            // is small enough that "a good way past the smallest" would be off the window
            // altogether. Half of it stands in for that.
            if (from < Mathf.Max(least - COLLAPSE_REACH, least * .5f))
            {
                _wantedCollapse = true;
                return;
            }

            _wantedCollapse = false;

            float fraction = Mathf.Clamp01(Mathf.Max(from, least) / along);

            if (onRight)
            {
                rightFraction = fraction;
                return;
            }

            bottomFraction = fraction;

            // Dragged to a height by hand, so it stops following the section that is open
            // until another one is picked. Otherwise the drag would be undone by the next
            // repaint and read as the divider not moving at all.
            bottomPinned = true;
        }

        // Opened from the toolbar, where it drops under the button, and from a right click
        // on the divider, where it belongs at the cursor. Either way it has to be opened
        // from inside the event that asked for it: the menu places itself off
        // `Event.current`, so putting it off until the next tick opens it nowhere.
        private void ShowLayoutMenu(Rect under)
        {
            GenericMenu menu = new GenericMenu();

            AddSide(menu, "Follow the window", PanelSide.AUTO);
            AddSide(menu, "Options at the bottom", PanelSide.BOTTOM);
            AddSide(menu, "Options on the right", PanelSide.RIGHT);
            menu.AddSeparator("");

            // Only under the mesh, and only while the fitting is on at all: beside the mesh
            // the options are as tall as the window whatever is in them, and with fitting
            // off there is nothing to hand back to.
            if (!OptionsOnRight() && HubSettings.ResizePanel)
            {
                menu.AddItem(new GUIContent("Fit to the open section"), !bottomPinned,
                    () => Want(() => bottomPinned = false));
            }

            menu.AddItem(new GUIContent(optionsCollapsed ? "Show the options" : "Hide the options"), optionsCollapsed,
                () => Want(() => _wantedCollapse = !optionsCollapsed));

            if (under == Rect.zero)
            {
                menu.ShowAsContext();
                return;
            }

            menu.DropDown(under);
        }

        private void AddSide(GenericMenu menu, string label, PanelSide side)
            => menu.AddItem(new GUIContent(label), panelSide == side, () => Want(() => panelSide = side));

        // A menu answers back long after the pass that opened it, and the window may be
        // gone by then.
        private void Want(Action change)
        {
            if (!this) return;

            change();
            Repaint();
        }

        // Taken at the top of a layout pass, since the options pane is full of controls and
        // taking it away halfway through one leaves the rest of the pass handing out ids
        // the layout never allowed for.
        private void TakeWantedSplit()
        {
            if (!_wantedCollapse.HasValue || Event.current.type != EventType.Layout) return;

            optionsCollapsed = _wantedCollapse.Value;
            _wantedCollapse = null;
        }

        // Beside the view on a window wider than it is tall, under it otherwise, unless it
        // has been pinned to one or the other. Worked out from the window's own rect, which
        // reads the same in every pass, and never from a rect a layout handed back.
        private bool OptionsOnRight()
        {
            if (panelSide == PanelSide.BOTTOM) return false;
            if (panelSide == PanelSide.RIGHT) return true;

            return position.width > position.height * WIDE_ENOUGH
                && position.width > MIN_VIEW_WIDTH + MIN_OPTIONS_WIDTH + DIVIDER_THICKNESS;
        }

        // How much of the window the options take, along whichever edge they are on.
        //
        // With no section open they are their own row of buttons and nothing else, so
        // closing one hands the room straight back to the mesh instead of leaving an empty
        // pane sitting there. Beside the mesh that comes out as a strip one button wide.
        //
        // Under the mesh, with a section open, they fit themselves to it: the buttons plus
        // whatever that section came to last time it was drawn, and never past half the
        // window, so the mesh always has the larger half of what is on screen.
        //
        // On a window too small for both panes the view wins and the options take what is
        // left, which is why their own smallest size is clamped to the room rather than
        // trusted.
        private float OptionsSize(float along, float across, bool onRight)
        {
            float room = Mathf.Max(along - (onRight ? MIN_VIEW_WIDTH : MIN_VIEW_HEIGHT) - DIVIDER_THICKNESS, 0f);

            if (optionsCollapsed) return 0f;

            // Everything inside the pane is measured in its own units, which are this much
            // larger than a point when the options are being drawn bigger. The pane itself
            // is a piece of the window and has to come back in points.
            float scale = HubSettings.OptionsScale;
            float bar = ButtonsAlone(onRight, across / scale) * scale;

            // With the fitting turned off the options are simply wherever the divider was
            // left, whichever section is open and whether or not one is. Nothing moves under
            // the mouse when a button is pressed, which is the point of turning it off.
            if (!HubSettings.ResizePanel)
            {
                return Mathf.Clamp(along * (onRight ? rightFraction : bottomFraction),
                    Mathf.Min(LeastOptions(onRight, across), room), room);
            }

            if (openSection == Section.NONE) return Mathf.Min(bar, room);

            // Beside the mesh the options are as tall as the window whatever is in them, so
            // there is nothing to fit and the share the divider was left at is what they get.
            if (onRight || bottomPinned)
            {
                return Mathf.Clamp(along * (onRight ? rightFraction : bottomFraction),
                    Mathf.Min(LeastOptions(onRight, across), room), room);
            }

            // Under the mesh they are as tall as the open section, and never more than half
            // the window, so the mesh is always the larger half of what is on screen however
            // long a section runs. Anything past that scrolls.
            //
            // Where that leaves the buttons depends on which edge they are on: a row above or
            // below the section adds its own height, a column beside it needs the pane to be
            // no shorter than the column is.
            // Half the window, unless the buttons themselves need more than that, which a
            // column of them on a short window does. Buttons that cannot be reached are
            // worse than a mesh view that is not quite the larger half.
            float most = Mathf.Min(Mathf.Max(along * MOST_OF_THE_WINDOW, bar), room);
            float section = (SectionHeight() + PANE_PAD * 2f) * scale;
            float wanted = SectionHeight() < 0f
                ? most
                : BarIsVertical ? Mathf.Max(bar, section) : bar + section;

            return Mathf.Clamp(wanted, Mathf.Min(bar, most), most);
        }

        // What the buttons need on their own, along whichever way the pane is being split:
        // a row is as tall as the lines it wraps onto, a column as tall as all of them, and
        // either of them beside the mesh is as wide as one button.
        private float ButtonsAlone(bool onRight, float across)
        {
            if (onRight) return ButtonWidth() + PANE_PAD * 2f;

            if (BarIsVertical) return VisibleSections().Count * SECTION_BUTTON_HEIGHT + PANE_PAD * 2f;

            return ButtonRowHeight(across);
        }

        // The smallest the options are allowed to be while a section is open, which is the
        // room their own buttons take: everything past that belongs to the section, and the
        // section is what decides it.
        private float LeastOptions(bool onRight, float across)
        {
            float scale = HubSettings.OptionsScale;

            if (onRight) return Mathf.Max(MIN_OPTIONS_WIDTH, ButtonWidth() + PANE_PAD * 2f) * scale;

            return ButtonsAlone(false, across / scale) * scale;
        }

        // How wide the mesh side of the window is about to be, worked out from what is kept
        // rather than from what was measured, so anything deciding on it gets the same
        // answer in the layout pass as in the one that draws.
        private float ViewWidth()
        {
            if (!OptionsOnRight()) return position.width;

            return Mathf.Max(position.width - OptionsSize(position.width, position.width, true) - DIVIDER_THICKNESS,
                MIN_VIEW_WIDTH);
        }

        // What the mesh is made of, under the picture. Kept rather than asked for every
        // repaint: `MeshPreview.GetInfoString` builds a string out of the mesh each time,
        // and none of what it says changes until the faces themselves do. Whether F would
        // frame the mesh or the selection does change, so that half is put on afterwards.
        private string StatsLine()
        {
            MeshFaces faces = Faces();

            if (_statsFor != faces)
            {
                _stats = MeshPreview.GetInfoString(Working());
                _statsFor = faces;
            }

            return $"{_stats}    -    F frames {(selection.IsEmpty ? "the mesh" : "the selection")}";
        }

        // Never smaller than a pixel either way. An empty rect and a rect with something in
        // it are two different numbers of controls.
        private static Rect Sane(Rect rect)
            => new Rect(rect.x, rect.y, Mathf.Max(rect.width, 1f), Mathf.Max(rect.height, 1f));

        private void DrawViewport(Rect region)
        {
            // The stats line sits under the picture rather than under the whole window, so
            // it stays with the view when the options move round to the side of it.
            Rect stats = new Rect(region.x, region.yMax - STATS_HEIGHT, region.width, STATS_HEIGHT);
            Rect viewportRect = Sane(new Rect(region.x, region.y, region.width, region.height - STATS_HEIGHT));

            Material[] worn = previewLook ? previewMaterials : null;

            // Whether the view is split has to be decided on something that reads the
            // same in every event. The rect a layout hands back is a placeholder until
            // the repaint, and a branch that flips between the two passes takes the
            // control ids with it. The width the mesh will get is worked out from the
            // window and the split the options are holding, both of which are kept rather
            // than measured, so this answer does not move about within a pass either.
            bool split = uvEditing && ViewWidth() > MIN_PANE_WIDTH * 2f + SPLITTER_WIDTH;

            Rect meshRect = viewportRect;
            Rect splitter = viewportRect;
            Rect uvRect = viewportRect;

            if (split)
            {
                float meshWidth = Mathf.Clamp(viewportRect.width * splitFraction,
                    MIN_PANE_WIDTH, Mathf.Max(MIN_PANE_WIDTH, viewportRect.width - MIN_PANE_WIDTH - SPLITTER_WIDTH));

                meshRect = new Rect(viewportRect.x, viewportRect.y, meshWidth, viewportRect.height);
                splitter = new Rect(meshRect.xMax, viewportRect.y, SPLITTER_WIDTH, viewportRect.height);
                uvRect = new Rect(splitter.xMax, viewportRect.y, viewportRect.xMax - splitter.xMax, viewportRect.height);
            }

            TransformGizmo gizmo = Viewport().Gizmo;
            gizmo.Enabled = transforming;
            gizmo.Mode = transformSettings.mode;
            gizmo.Snap = transformSettings.SnapFor(transformSettings.mode);

            // The pivot belongs to the gizmo while a move drag is on, since it is the thing
            // dragging it. The rest of the time it follows whatever would move.
            if (!gizmo.Dragging)
                gizmo.Pivot = TransformPivot();

            TransformOverlay readout = Overlay();
            readout.Open = transformPanelOpen;
            readout.Mode = transformSettings.mode;
            readout.DragLabel = gizmo.DragLabel;

            // The strips beside the numbers always move, whichever handles are out, so they
            // keep the move snap rather than the one the mode is measured in.
            readout.Snap = transformSettings.snap;
            readout.Step = ScrubStep();

            // Handed over before the view sees a single event, since the view is asked
            // first and would take the click the readout was meant to have.
            Viewport().InputBlock = transforming ? readout.Bounds(meshRect) : Rect.zero;

            // Nothing picked yet means nothing to be consistent with, so the lock only
            // comes on once a first face has said which material is being worked on.
            bool locked = split && Faces().SubMeshCount > 1 && !selection.IsEmpty;
            Viewport().SubMeshLock = locked ? ActiveSubMesh() : -1;
            Viewport().XRay = xray;

            if (Viewport().OnGUI(meshRect, Working(), Faces(), selection, worn, selectionSettings.selecting))
                Repaint();

            // After the view, so it sits over the picture rather than under it.
            if (transforming)
            {
                readout.OnGUI(meshRect, gizmo.Pivot, selection.IsEmpty
                    ? "the whole mesh"
                    : selection.Count == 1 ? "the selected face" : $"the {selection.Count} selected faces");
            }

            transformPanelOpen = readout.Open;

            if (split)
            {
                DrawSplitter(splitter, viewportRect);
                DrawUvPane(uvRect);
            }

            GUI.Label(stats, StatsLine(), EditorStyles.centeredGreyMiniLabel);
        }

        private void DrawUvPane(Rect rect)
        {
            UvEditSession session = UvSession();
            Texture background = UvBackground.Resolve(uvEditorSettings.background, previewMaterials, ActiveSubMesh(), out string source);

            Rect header = new Rect(rect.x, rect.y, rect.width, UvEditorView.HEADER_HEIGHT);
            Rect canvas = new Rect(rect.x, header.yMax, rect.width, rect.height - header.height);

            ApplyUvEditorAction(UvEditorView.DrawHeader(header, uvEditorSettings, source));

            if (UvCanvasView().OnGUI(canvas, session, uvEditorSettings, background))
                Repaint();
        }

        private void DrawSplitter(Rect splitter, Rect viewportRect)
        {
            EditorGUI.DrawRect(splitter, new Color(.1f, .1f, .11f, 1f));
            EditorGUIUtility.AddCursorRect(splitter, MouseCursor.ResizeHorizontal);

            _splitterControl = GUIUtility.GetControlID(FocusType.Passive, splitter);
            Event current = Event.current;

            switch (current.GetTypeForControl(_splitterControl))
            {
                case EventType.MouseDown:
                    if (!splitter.Contains(current.mousePosition)) break;

                    GUIUtility.hotControl = _splitterControl;
                    current.Use();
                    break;

                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != _splitterControl) break;

                    splitFraction = Mathf.Clamp01((current.mousePosition.x - viewportRect.x) / viewportRect.width);
                    current.Use();
                    Repaint();
                    break;

                case EventType.MouseUp:
                    if (GUIUtility.hotControl != _splitterControl) break;

                    GUIUtility.hotControl = 0;
                    current.Use();
                    break;
            }
        }

        // The options pane: a row of buttons along the bottom, one of them open at a time,
        // and whatever it opens filling the space above them. Only one section is ever
        // drawn, so the pane is never a column of headings to scroll past, and what is in
        // each of them is kept while the others are used.
        // Drawn bigger than the rest of the editor when asked for, which nothing in IMGUI
        // offers on its own: a field's height comes from `EditorGUIUtility.singleLineHeight`
        // and that is a constant 18. Scaling the whole pass is the only way to it, and it
        // does the mouse as well as the drawing, so everything in here goes on working.
        //
        // Only the options, never the view: the mesh is a picture rendered at the size of
        // the rect it is going into, so scaling that would render it small and blow it up.
        //
        // (The editor's own size, which this is on top of, is Preferences > UI Scaling. That
        // one has always applied here, since every measurement in this window is in points
        // and Unity turns points into pixels with it.)
        private void DrawPanels(Rect pane)
        {
            float scale = HubSettings.OptionsScale;

            if (Mathf.Approximately(scale, 1f))
            {
                DrawPaneContents(pane);
                return;
            }

            Matrix4x4 was = GUI.matrix;

            // About the pane's own corner, so the pane stays where it was put and only grows
            // inwards. Everything inside is then in units this much larger than a point,
            // which is what the size below undoes.
            GUIUtility.ScaleAroundPivot(Vector2.one * scale, pane.position);

            DrawPaneContents(new Rect(pane.x, pane.y, pane.width / scale, pane.height / scale));

            GUI.matrix = was;
        }

        private void DrawPaneContents(Rect pane)
        {
            SplitOffBar(pane, out Rect buttons, out Rect content);

            using (new GUILayout.AreaScope(Sane(content)))
                DrawOpenSection();

            DrawSectionButtons(buttons);
        }

        // Which edge of the pane the buttons run along, and what is left for the section
        // once they have had it.
        private void SplitOffBar(Rect pane, out Rect buttons, out Rect content)
        {
            float thickness = BarThickness(pane);

            switch (HubSettings.Bar)
            {
                case ButtonBar.TOP:
                    buttons = new Rect(pane.x, pane.y, pane.width, thickness);
                    content = new Rect(pane.x, buttons.yMax, pane.width, pane.height - thickness);
                    return;

                case ButtonBar.LEFT:
                    buttons = new Rect(pane.x, pane.y, thickness, pane.height);
                    content = new Rect(buttons.xMax, pane.y, pane.width - thickness, pane.height);
                    return;

                case ButtonBar.RIGHT:
                    buttons = new Rect(pane.xMax - thickness, pane.y, thickness, pane.height);
                    content = new Rect(pane.x, pane.y, pane.width - thickness, pane.height);
                    return;

                default:
                    buttons = new Rect(pane.x, pane.yMax - thickness, pane.width, thickness);
                    content = new Rect(pane.x, pane.y, pane.width, pane.height - thickness);
                    return;
            }
        }

        private static bool BarIsVertical
            => HubSettings.Bar == ButtonBar.LEFT || HubSettings.Bar == ButtonBar.RIGHT;

        // How much of the pane the buttons take across their short way: their width in a
        // column, and however many lines they wrap onto in a row.
        private float BarThickness(Rect pane)
            => BarIsVertical ? ButtonWidth() + PANE_PAD * 2f : ButtonRowHeight(pane.width);

        // A button with its name on it has to be wide enough for the longest of them; one
        // wearing only its picture needs no more than the picture.
        private static float ButtonWidth()
            => HubSettings.ButtonText
                ? MIN_SECTION_BUTTON_WIDTH + (HubSettings.Icons ? ICON_ROOM : 0f)
                : ICON_ONLY_WIDTH;

        private void DrawOpenSection()
        {
            if (openSection == Section.NONE) return;

            panelScroll = EditorGUILayout.BeginScrollView(panelScroll);

            // Measured as it is drawn, and used to size the pane on the next pass. There is
            // no way to ask what a section will come to before drawing it, and a scroll view
            // lays its contents out at their own height whatever the window it is being
            // looked at through, so the answer is right even while the pane is too small to
            // show it.
            Rect measured = EditorGUILayout.BeginVertical();

            // The same picture the button below is wearing, so the heading and the button
            // that opened it read as the one thing.
            HubUi.Header(SectionTitle(openSection), SectionIcon(openSection));

            switch (openSection)
            {
                case Section.SELECTION:
                    ApplySelectionAction(FaceSelectionView.Draw(selection, Faces(), selectionSettings));
                    break;

                case Section.TRANSFORM:
                    DrawTransformSection();
                    break;

                case Section.REMOVAL:
                    DrawRemovalSection();
                    break;

                case Section.DECIMATE:
                    DrawDecimateSection();
                    break;

                case Section.UV:
                    DrawUvSection();
                    break;

                case Section.UV_EDITOR:
                    DrawUvEditorSection();
                    break;

                case Section.COMBINE:
                    ApplyCombineAction(CombineView.Draw(combineSettings, true));
                    break;

                case Section.LOOK:
                    PreviewLookView.Draw(Working(), ref previewMaterials);
                    break;

                case Section.SETTINGS:
                    DrawSettingsSection();
                    break;
            }

            EditorGUILayout.EndVertical();

            if (Event.current.type == EventType.Repaint)
                Measured(openSection, measured.height);

            EditorGUILayout.EndScrollView();
        }

        // What the open section came to, kept per section so going back to one is the right
        // size straight away rather than a frame later. A change asks for one more pass,
        // which is the pass that draws it at the size just worked out.
        private void Measured(Section section, float height)
        {
            if (Mathf.Abs(_sectionHeights[(int)section] - height) < .5f) return;

            _sectionHeights[(int)section] = height;
            Repaint();
        }

        // Negative until the section has been drawn once, which the pane reads as "give it
        // the most it can have". Opening a section at its largest and having it settle to
        // what it needs looks like a panel opening; opening it at nothing and having it grow
        // out of the edge of the window looks like a bug.
        private float SectionHeight()
            => openSection == Section.NONE ? 0f : _sectionHeights[(int)openSection];

        private static float[] NoHeightsYet()
        {
            float[] heights = new float[Enum.GetValues(typeof(Section)).Length];

            for (int section = 0; section < heights.Length; section++)
                heights[section] = -1f;

            return heights;
        }

        // Drawn as plain rects rather than through the layout, so the row can sit on the
        // bottom edge of a pane the layout knows nothing about, and so it wraps onto as
        // many lines as the pane is narrow enough to need.
        private void DrawSectionButtons(Rect bar)
        {
            List<Section> showing = VisibleSections();
            bool vertical = BarIsVertical;
            int perRow = vertical ? 1 : PerRow(bar.width);
            float width = vertical ? bar.width - PANE_PAD * 2f : (bar.width - PANE_PAD * 2f) / perRow;

            for (int index = 0; index < showing.Count; index++)
            {
                int column = index % perRow;
                int line = index / perRow;

                Rect button = new Rect(bar.x + PANE_PAD + width * column,
                    bar.y + PANE_PAD + SECTION_BUTTON_HEIGHT * line, width, SECTION_BUTTON_HEIGHT);

                Section section = showing[index];
                bool open = openSection == section;

                // In a column they stand apart, since nothing joins vertically and a stack
                // of ends would read as a stack of separate controls anyway.
                GUIStyle style = !HubSettings.ButtonText
                    ? IconOnlyStyle()
                    : vertical ? EditorStyles.miniButton : Segment(column, perRow, showing.Count - line * perRow);

                // Taken between passes like everything else that changes which controls the
                // window draws, and this one changes all of them at once.
                if (GUI.Toggle(button, open, SectionContent(section), style) != open)
                    _wantedSection = open ? Section.NONE : section;

                DrawAccent(button, section, open, vertical);
            }
        }

        // Every section that has anything to say about the mesh as it stands. The two that
        // come and go follow their own toolbar toggle, read at the top of the pass so a
        // press on one of those toggles does not change the number of buttons halfway
        // through the pass that is drawing them.
        private List<Section> VisibleSections()
        {
            _visibleSections.Clear();
            _visibleSections.Add(Section.SELECTION);
            _visibleSections.Add(Section.TRANSFORM);
            _visibleSections.Add(Section.REMOVAL);
            _visibleSections.Add(Section.DECIMATE);
            _visibleSections.Add(Section.UV);

            if (_uvEditorSection)
                _visibleSections.Add(Section.UV_EDITOR);

            _visibleSections.Add(Section.COMBINE);

            if (_lookSection)
                _visibleSections.Add(Section.LOOK);

            _visibleSections.Add(Section.SETTINGS);

            return _visibleSections;
        }

        private float ButtonRowHeight(float width)
        {
            int perRow = PerRow(width);
            int lines = Mathf.CeilToInt(VisibleSections().Count / (float)perRow);

            return lines * SECTION_BUTTON_HEIGHT + PANE_PAD * 2f;
        }

        // A picture beside the name needs room for itself, or the longest of the names is
        // clipped as soon as one appears next to it. With the names off it is the picture
        // alone, and a great many more of them fit on a line.
        private static int PerRow(float width)
            => Mathf.Max(Mathf.FloorToInt((width - PANE_PAD * 2f) / ButtonWidth()), 1);

        // A button wearing only its picture. The mini button style is built around text: its
        // padding exists to keep letters off the edges, and it is not the same on every side,
        // so a picture laid out inside it comes out where the text would have started rather
        // than in the middle of the button. A copy with the padding taken off, told outright
        // that there is only an image to place, centres it both ways.
        //
        // Built on demand rather than up front, since a style made outside a GUI pass has no
        // skin behind it to copy.
        private GUIStyle IconOnlyStyle()
        {
            if (_iconOnlyStyle != null) return _iconOnlyStyle;

            _iconOnlyStyle = new GUIStyle(EditorStyles.miniButton)
            {
                padding = new RectOffset(0, 0, 0, 0),
                imagePosition = ImagePosition.ImageOnly,
                alignment = TextAnchor.MiddleCenter
            };

            return _iconOnlyStyle;
        }

        // The buttons on one line read as one control rather than as separate buttons, so
        // the ends of each line are rounded and everything between them is not. Deliberately
        // unlike the rows inside a section, which are spaced apart: these only open a menu,
        // and none of them touches the mesh, so landing on the wrong one costs a click.
        private static GUIStyle Segment(int column, int perRow, int left)
        {
            int onThisLine = Mathf.Min(perRow, left);

            if (onThisLine == 1) return EditorStyles.miniButton;

            return column == 0 ? EditorStyles.miniButtonLeft
                : column == onThisLine - 1 ? EditorStyles.miniButtonRight
                : EditorStyles.miniButtonMid;
        }

        // A line of colour along the bottom of the button, drawn over it rather than under
        // it, since the button has a background of its own and tinting that through
        // GUI.backgroundColor comes out washed against the dark skin's grey. A line reads at
        // a glance and leaves the button looking like a button.
        //
        // Dimmer when the section is closed, so the open one is still the one that stands
        // out and the colours are a way of finding a button rather than another highlight
        // competing with it.
        private static void DrawAccent(Rect button, Section section, bool open, bool vertical)
        {
            if (!HubSettings.Colours || Event.current.type != EventType.Repaint) return;

            Color colour = SectionColour(section);
            if (colour.a <= 0f) return;

            colour.a = open ? 1f : .45f;

            // Along the bottom of a button in a row, and down the near side of one in a
            // column: either way it runs along the edge the eye travels down.
            Rect accent = vertical
                ? new Rect(button.x + 1f, button.y + 2f, ACCENT_THICKNESS, Mathf.Max(button.height - 4f, 0f))
                : new Rect(button.x + 2f, button.yMax - ACCENT_THICKNESS - 1f, Mathf.Max(button.width - 4f, 0f), ACCENT_THICKNESS);

            EditorGUI.DrawRect(accent, colour);
        }

        // Placeholders until they are chosen: what matters here is that each is its own, so
        // a button can be found by its colour without reading it. An alpha of zero is a
        // section with no colour at all.
        private static Color SectionColour(Section section)
            => section switch
            {
                Section.SELECTION => new Color(.35f, .62f, .92f),
                Section.TRANSFORM => new Color(.95f, .70f, .25f),
                Section.REMOVAL => new Color(.90f, .35f, .35f),
                Section.DECIMATE => new Color(.95f, .55f, .30f),
                Section.UV => new Color(.30f, .78f, .70f),
                Section.UV_EDITOR => new Color(.45f, .85f, .55f),
                Section.COMBINE => new Color(.60f, .55f, .95f),
                Section.LOOK => new Color(.88f, .50f, .80f),
                Section.SETTINGS => new Color(.62f, .64f, .68f),
                _ => Color.clear
            };

        // The button's face: its name, and its picture to the left of it when those are
        // wanted. Kept as one GUIContent per section rather than made every repaint, since
        // the row is redrawn constantly and none of this changes.
        private GUIContent SectionContent(Section section)
        {
            bool icons = HubSettings.Icons;
            bool text = HubSettings.ButtonText;

            if (_iconsShown != icons || _textShown != text)
            {
                Array.Clear(_sectionContent, 0, _sectionContent.Length);
                _iconsShown = icons;
                _textShown = text;
            }

            // With the name off the button, the name is what hovering it says instead. That
            // is Unity's own tooltip, which is how every bar of picture-only buttons in the
            // editor tells you what its buttons are.
            //
            // Unless there turns out to be no picture, on some version of Unity where that
            // icon has gone: a button with neither a name nor a picture on it is a blank one.
            Texture icon = icons ? SectionIcon(section) : null;

            _sectionContent[(int)section] ??= text || !icon
                ? new GUIContent(SectionLabel(section), icon)
                : new GUIContent(icon, SectionLabel(section));

            return _sectionContent[(int)section];
        }

        // Unity's own icons throughout, so the window looks like the rest of the editor and
        // there is nothing to ship with the package. A name that has gone missing in some
        // version comes back null and the button is just its name, which is what it was
        // before any of these were here.
        private static Texture SectionIcon(Section section)
            => section switch
            {
                Section.SELECTION => Icons.First("Grid.BoxTool", "d_Grid.BoxTool", "EditCollider", "Selectable Icon"),

                // The component icon rather than the move tool: it is the one that sits at
                // the top of every Inspector, so it is the one an eye already knows.
                Section.TRANSFORM => Icons.OfType(typeof(Transform)) ?? Icons.Named("MoveTool"),
                Section.REMOVAL => Icons.First("TreeEditor.Trash", "Toolbar Minus"),

                // The LOD Group's own icon, which is the one thing in the editor that already
                // means "the same shape with less in it". Asked for by type rather than by
                // name, the same way Transform is above: the name was guessed at and did not
                // exist, which is a blank button rather than an error, and a blank button in
                // a row of pictures is the one that looks broken.
                Section.DECIMATE => Icons.OfType(typeof(LODGroup)) ?? Icons.First("PreMatCube", "MeshFilter Icon"),
                Section.UV => Icons.OfType(typeof(Texture2D)),
                Section.UV_EDITOR => Icons.First("RectTool", "Grid.Default", "EditCollider"),

                // The green cube off a Mesh Filter, which is what "a mesh" looks like
                // everywhere else in the editor, rather than the mesh asset's own icon.
                Section.COMBINE => Icons.OfType(typeof(MeshFilter)) ?? Icons.First("CreateAddNew", "Toolbar Plus"),
                Section.LOOK => Icons.OfType(typeof(Material)),
                Section.SETTINGS => Icons.First("Settings", "_Popup", "SettingsIcon"),
                _ => null
            };

        private static string SectionLabel(Section section)
            => section switch
            {
                Section.SELECTION => "Select",
                Section.TRANSFORM => "Transform",
                Section.REMOVAL => "Remove",
                Section.DECIMATE => "Decimate",
                Section.UV => "UV",
                Section.UV_EDITOR => "UV Editor",
                Section.COMBINE => "Combine",
                Section.SETTINGS => "Settings",
                _ => "Look"
            };

        private string SectionTitle(Section section)
            => section switch
            {
                Section.SELECTION => "Selection",
                Section.TRANSFORM => "Transform",
                Section.REMOVAL => "Removal",
                Section.DECIMATE => "Decimate",
                Section.UV => "UV",
                Section.UV_EDITOR => $"UV Editor (UV{uvSettings.channel})",
                Section.COMBINE => HasSession ? "Add to the open mesh" : "Combine",
                Section.SETTINGS => "Settings",
                _ => "Preview Look"
            };

        // Which section is open changes every control in the pane, so it lands between
        // passes. The same goes for a section asking to be brought up from somewhere else,
        // which is what happens when a transform mode is picked in the corner of the view.
        private void TakeWantedSection()
        {
            if (Event.current.type != EventType.Layout) return;

            if (_wantedSection.HasValue)
            {
                openSection = _wantedSection.Value;
                _wantedSection = null;

                // A section opened is a section from the top, not one carrying the last
                // one's scroll position down with it, and at the height it needs rather
                // than at whatever the last one was dragged to.
                panelScroll = Vector2.zero;
                bottomPinned = false;
            }

            // A section whose toolbar toggle has just gone off has no button left to press,
            // so it cannot be the one showing either.
            if (openSection == Section.LOOK && !_lookSection
                || openSection == Section.UV_EDITOR && !_uvEditorSection)
                openSection = Section.NONE;
        }

        // How the window looks rather than what it is doing, so none of it lives on the
        // window or goes near the history: it is kept per person in EditorPrefs and is the
        // same in every project they open.
        private void DrawSettingsSection()
        {
            EditorGUI.BeginChangeCheck();

            HubSettings.Icons = EditorGUILayout.Toggle(
                new GUIContent("Icons", "A picture beside the name on each of the buttons below. Unity's own, so "
                    + "they match the rest of the editor."),
                HubSettings.Icons);

            HubSettings.Colours = EditorGUILayout.Toggle(
                new GUIContent("Button Colours", "Colour on the section buttons, for finding one by its colour "
                    + "rather than by reading it."),
                HubSettings.Colours);

            EditorGUILayout.Space(2f);

            HubSettings.ResizePanel = EditorGUILayout.Toggle(
                new GUIContent("Resize Panel Size", "On, opening a section sizes the options to fit it, and "
                    + "closing one hands the room straight back to the mesh. Off, they stay wherever the divider "
                    + "was left, so nothing moves under the mouse when a section button is pressed."),
                HubSettings.ResizePanel);

            EditorGUILayout.Space(2f);

            HubSettings.Bar = (ButtonBar)EditorGUILayout.EnumPopup(
                new GUIContent("Buttons On", "Which edge of the options the section buttons run along. On either "
                    + "side they stand in a column, since a button with a name on it is wider than it is tall."),
                HubSettings.Bar);

            using (new EditorGUI.DisabledScope(!HubSettings.Icons))
            {
                HubSettings.ButtonText = EditorGUILayout.Toggle(
                    new GUIContent("Button Names", "Off, the buttons are their pictures alone and hovering one "
                        + "says what it is. Needs the icons, or there would be nothing on them at all."),
                    HubSettings.ButtonText);
            }

            EditorGUILayout.Space(2f);

            HubSettings.OptionsScale = EditorGUILayout.Slider(
                new GUIContent("Options Size", "How much bigger these options are drawn than the rest of the "
                    + "editor. The mesh view is left alone: it is a rendered picture, and drawing it bigger than "
                    + "it was rendered would only blur it."),
                HubSettings.OptionsScale, HubSettings.SMALLEST_SCALE, HubSettings.LARGEST_SCALE);

            if (EditorGUI.EndChangeCheck())
                Repaint();

            EditorGUILayout.LabelField(
                "To make the whole editor bigger, including this window, use Unity's own "
                + "Preferences > UI Scaling. This window has always followed it.",
                EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawTransformSection()
        {
            TransformAction action = TransformView.Draw(transformSettings, transforming, selection.Count,
                out TransformMode wanted);

            WantMode(wanted);

            if (action == TransformAction.TOGGLE)
                transforming = !transforming;
            else if (action == TransformAction.APPLY)
                ApplyTypedAmount();
        }

        // The mode a button asked for, taken at the top of a layout pass so the handles, the
        // corner of the view and the panel all draw the same one all the way through it.
        private void TakeWantedMode()
        {
            if (!_wantedMode.HasValue || Event.current.type != EventType.Layout) return;

            transformSettings.mode = _wantedMode.Value;
            _wantedMode = null;
        }

        // A mode picked in the panel or in the corner of the view, held over rather than
        // taken here. Switching it changes which fields the panel draws, and the layout for
        // the pass that is running was counted for the mode it started in.
        private void WantMode(TransformMode wanted)
        {
            if (wanted == transformSettings.mode) return;

            _wantedMode = wanted;
            _wantedSection = Section.TRANSFORM;

            // Picking a mode is asking for the handles, which is the whole reason to pick
            // one, and having to turn them on afterwards would read as the button failing.
            transforming = true;
        }

        // The typed amount from the panel, applied once. A turn and a stretch happen about
        // the middle of the selection, which is where the handles sit, so what the mouse
        // does and what a number does are the same edit measured two ways.
        private void ApplyTypedAmount()
        {
            switch (transformSettings.mode)
            {
                case TransformMode.ROTATE:
                    ApplyOnce(About(Matrix4x4.Rotate(Quaternion.Euler(transformSettings.rotation))), "rotate");
                    break;

                case TransformMode.SCALE:
                    ApplyOnce(About(Matrix4x4.Scale(transformSettings.scale)), "scale");
                    break;

                default:
                    ApplyOnce(Matrix4x4.Translate(transformSettings.offset), "move");
                    break;
            }
        }

        // Wrapped around the pivot, so a turn or a stretch leaves the selection where it is
        // instead of swinging it about the origin the mesh was authored around.
        private Matrix4x4 About(Matrix4x4 change)
        {
            Vector3 pivot = TransformPivot();

            return Matrix4x4.Translate(pivot) * change * Matrix4x4.Translate(-pivot);
        }

        private void DrawRemovalSection()
        {
            RemovalAction action = RemovalView.Draw(removalSettings, selection.Count);

            // Every one of these ends in a progress bar, a dialog or a notification, and
            // the first two pump their own events. Run from inside the layout they re-enter
            // the window with groups still open, so they wait for the tick.
            if (action != RemovalAction.NONE)
                EditorApplication.delayCall += () => ApplyRemoval(action);
        }

        // The counts come off the faces the window already holds rather than being worked out
        // here, since this runs every repaint and reading a mesh apart to count its points is
        // not free on the sort of model this section exists for.
        private void DrawDecimateSection()
        {
            RefreshResultPreview();

            bool turned = false;

            DecimateAction action = DecimateView.Draw(decimateSettings, Scope(), Faces().FaceCount,
                _previewSection, PreviewPane(), _resultPreview, _previewNote,
                ref decimatePreviewHeight, ref turned);

            // The preview pane cannot ask for a repaint itself, so a drag inside it would
            // turn the mesh once and then stop.
            if (turned)
                Repaint();

            // Ends in a progress bar and possibly a dialog, and either way it changes which
            // mesh the rest of the window is drawing, so it waits for the tick.
            if (action == DecimateAction.DECIMATE)
                EditorApplication.delayCall += RunDecimate;
        }

        private ResultPreview PreviewPane() => _previewPane ??= new ResultPreview();

        // Kept up to date on the layout pass only, and only once the numbers have stopped
        // moving. Dragging the Keep slider changes it on every mouse event it gets, and a
        // decimation per event is a decimation the whole of which is thrown away before it
        // is looked at. Waiting for them to settle turns a drag across the slider into one
        // rebuild at the end of it.
        private void RefreshResultPreview()
        {
            if (Event.current.type != EventType.Layout) return;

            // Turned off, so the copy it was showing goes. It is a whole mesh held for the
            // sake of a picture nobody is looking at any more.
            if (!_previewSection)
            {
                if (!_resultPreview) return;

                DiscardResultPreview();
                _previewBuilt = null;

                return;
            }

            Mesh source = Working();
            if (!source) return;

            // Still moving, so start the clock again and come back.
            if (!decimateSettings.SameResultAs(_previewWanted))
            {
                _previewWanted = decimateSettings.Snapshot();
                _previewSettleAt = EditorApplication.timeSinceStartup;
                Repaint();
                return;
            }

            if (_previewBuiltFor == source.GetInstanceID() && decimateSettings.SameResultAs(_previewBuilt)
                && _previewBuiltSelection == ScopedSelectionVersion())
                return;

            // Repainting on purpose, and the only place in this window that asks for one
            // without something having happened. It is what keeps the clock running while
            // the settings settle, and it stops the moment they have.
            if (EditorApplication.timeSinceStartup - _previewSettleAt < PREVIEW_SETTLE)
            {
                Repaint();
                return;
            }

            BuildResultPreview(source);
        }

        private void BuildResultPreview(Mesh source)
        {
            // Recorded before anything else, so a mesh too big to preview, or one the
            // decimator hands nothing back for, is not asked again on the very next pass.
            _previewBuilt = decimateSettings.Snapshot();
            _previewBuiltFor = source.GetInstanceID();
            _previewBuiltSelection = ScopedSelectionVersion();

            DiscardResultPreview();

            DecimateScope scope = Scope();

            if (scope == null) return;

            // Counted over the scope rather than the mesh, so a small patch picked on a huge
            // model previews instantly instead of being turned down for the size of something
            // it is not going to touch.
            int faceCount = scope.Faces;

            // The one thing this pane must not do is make the window it is in feel slow.
            // A hundred thousand faces takes seconds to collapse, and doing that behind a
            // slider would read as the window having locked up.
            if (faceCount > PREVIEW_FACE_LIMIT)
            {
                _previewNote = $"Too big to preview as you go ({faceCount} triangles). "
                    + "Decimate is not limited, only the picture of it is.";
                return;
            }

            if (!scope.AnyCollapsible)
            {
                _previewNote = "Nothing in the selection can be collapsed.";
                return;
            }

            if (!decimateSettings.Reaches(faceCount, scope.Points))
            {
                _previewNote = "The target is already what the mesh is.";
                return;
            }

            try
            {
                // The map is kept with it, so handing the picture over as the real result
                // carries the selection through exactly as decimating again would. Without
                // that, whether the selection survived would depend on whether the preview
                // happened to be ready, which is no way for a tool to behave.
                _resultPreview = MeshDecimator.Decimate(source, decimateSettings, DecimateSelection(),
                    out _previewFaceMap);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }

            if (!_resultPreview)
            {
                _previewNote = "Nothing came back from the collapse.";
                return;
            }

            _resultPreview.hideFlags = HideFlags.HideAndDontSave;
            _previewNote = $"{_resultPreview.triangles.Length / 3} triangles, {_resultPreview.vertexCount} vertices";
        }

        // The mesh the preview is showing, when it was built from this same source under these
        // same settings, handed over for good. Null whenever there is any doubt, and the
        // caller decimates properly instead.
        private Mesh TakeResultPreview(Mesh source, out int[] faceMap)
        {
            faceMap = null;

            if (!_resultPreview) return null;
            if (_previewBuiltFor != source.GetInstanceID()) return null;
            if (_previewBuiltSelection != ScopedSelectionVersion()) return null;
            if (!decimateSettings.SameResultAs(_previewBuilt)) return null;

            Mesh taken = _resultPreview;
            faceMap = _previewFaceMap;

            // Let go without destroying it, which DiscardResultPreview would do. The next
            // pass finds no preview and builds one against whatever the working mesh is by
            // then, which is this mesh.
            _resultPreview = null;
            _previewFaceMap = null;
            _previewBuilt = null;
            _previewNote = "";

            return taken;
        }

        private void DiscardResultPreview()
        {
            if (_resultPreview)
                DestroyImmediate(_resultPreview);

            _resultPreview = null;
            _previewFaceMap = null;
            _previewNote = "";
        }

        // Which faces a decimation may touch and how many points inside them are free to move.
        // Rebuilt when the mesh changes, and while the scope is on, whenever the selection
        // does. That is once per click rather than once per repaint, which it has to be: it
        // reads every face of the mesh.
        private DecimateScope Scope()
        {
            MeshFaces faces = Faces();
            bool scoped = decimateSettings.selectedOnly;

            if (_scope != null && _scopeFor == faces && _scopeSelected == scoped
                && (!scoped || _scopeSelection == selection.Version))
                return _scope;

            _scope = MeshDecimator.Scope(Working(), scoped ? selection.Lookup : null);
            _scopeFor = faces;
            _scopeSelected = scoped;
            _scopeSelection = selection.Version;

            return _scope;
        }

        private HashSet<int> DecimateSelection()
            => decimateSettings.selectedOnly ? selection.Lookup : null;

        // Minus one while the scope is off, so a selection changing under a whole mesh
        // decimation is not a reason to build the picture again: it changes nothing about it.
        private int ScopedSelectionVersion() => decimateSettings.selectedOnly ? selection.Version : -1;

        // The selection put through an old-to-new face map. Faces that did not survive drop
        // out of it, which is most of them on a heavy reduction and none of them on the
        // untouched half of a scoped one. With no map there is nothing to carry it through,
        // which is the case when the picture was taken over rather than built here.
        private void CarrySelection(int[] faceMap)
        {
            if (faceMap == null || faceMap.Length == 0)
            {
                selection.Clear();
                return;
            }

            List<int> carried = new List<int>(selection.Count);

            foreach (int face in selection.Faces)
            {
                if (face < 0 || face >= faceMap.Length) continue;
                if (faceMap[face] >= 0)
                    carried.Add(faceMap[face]);
            }

            selection.Restore(carried);
        }

        private void RunDecimate()
        {
            if (!this || !HasSession) return;

            Mesh source = Working();
            if (!source) return;

            // The preview has usually just built this exact mesh out of this exact source, and
            // collapsing a hundred thousand faces twice over to arrive at the same answer is
            // seconds spent for nothing. Taken rather than copied: the preview lets go of it
            // entirely, since the window is about to own it as the working mesh.
            Mesh result = TakeResultPreview(source, out int[] faceMap);

            try
            {
                if (!result)
                {
                    EditorUtility.DisplayProgressBar("Decimating", "Collapsing edges", .5f);
                    result = MeshDecimator.Decimate(source, decimateSettings, DecimateSelection(), out faceMap);
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            if (!result)
            {
                EditorUtility.DisplayDialog("Could not decimate",
                    "Nothing came back from the collapse. That usually means a mesh with no faces left in it, "
                    + "or one made entirely of triangles with no area.", "OK");
                return;
            }

            // A decimation is an edit like any other whichever way it is run: the source
            // asset is never written to, Undo steps back over it and Revert throws it away.
            // What the two differ in is what comes out at the end, so the new mesh gets a
            // name of its own rather than the one the file it came from is already using.
            Record(decimateSettings.ToNewSession ? "decimated copy" : "decimate", true);

            if (decimateSettings.ToNewSession)
                SuggestOutputName(NewMeshName());

            // Faces are renumbered by this, so the selection is carried through the map rather
            // than left holding numbers that now mean other faces. Working on a part means
            // picking it, simplifying it, looking at it and simplifying it again, and that is
            // unusable if the selection dies on the first press. Without a map, which is the
            // case when the picture was taken rather than built here, there is nothing to
            // carry it through and it goes.
            //
            // RememberSelection is not optional and is the same order every other operation
            // that changes the face count uses. Changing the selection without it leaves the
            // end of frame watcher seeing a change nobody accounted for, and it records a
            // step of its own holding the selection from before the decimation. Stepping back
            // then lands on that one first, which puts old face numbers onto the new mesh, and
            // since a step with no mesh in it does not rebuild the faces there is nothing to
            // prune them: the next repaint reads off the end of the array.
            CarrySelection(faceMap);
            RememberSelection();
            _uvSession = null;

            ReplaceWorkingMesh(result);
        }

        private string NewMeshName()
            => decimateSettings.weldOutput ? $"{SourceName()}_Collider" : $"{SourceName()}_Decimated";

        private void DrawUvEditorSection()
        {
            int subMesh = ActiveSubMesh();
            UvBackground.Resolve(uvEditorSettings.background, previewMaterials, subMesh, out string source);

            ApplyUvEditorAction(UvEditorView.Draw(uvEditorSettings, UvSession(), source, subMesh,
                Faces().SubMeshCount, _history.CanUndo));

            if (Faces().SubMeshCount > 1)
            {
                EditorGUILayout.LabelField(
                    $"Only faces using material {subMesh} can be picked while this is open, so a layout is "
                    + "never mixed across two textures.", EditorStyles.wordWrappedMiniLabel);
            }
        }

        private void DrawUvSection()
        {
            if (UvToolView.Draw(uvSettings, selection.Count))
                EditorApplication.delayCall += ApplyUvTool;
        }

        private void DrawFooter()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(modified ? "Edited, not saved yet" : "Unchanged", EditorStyles.miniLabel);

                    using (new EditorGUI.DisabledScope(!modified))
                    using (new HubUi.Tinted(HubUi.DESTRUCTIVE))
                    {
                        if (GUILayout.Button(HubUi.Content("Revert",
                                "Throw the edits away and go back to the mesh as it was loaded",
                                Icons.First("Refresh", "d_Refresh")),
                                EditorStyles.miniButton, GUILayout.Width(REVERT_BUTTON_WIDTH)))
                        {
                            Record("revert", true);
                            DiscardWorkingMesh();
                            Repaint();
                        }
                    }

                    using (new EditorGUI.DisabledScope(!_history.CanUndo))
                    {
                        if (GUILayout.Button(HubUi.Content("Undo", UndoTooltip(),
                                Icons.First("Animation.PrevKey", "d_Animation.PrevKey")),
                                EditorStyles.miniButton, GUILayout.Width(REVERT_BUTTON_WIDTH)))
                            EditorApplication.delayCall += UndoLast;
                    }
                }

                EditorGUI.BeginChangeCheck();
                outputName = EditorGUILayout.TextField("Save as", outputName);

                if (EditorGUI.EndChangeCheck())
                    outputNameSuggested = false;

                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(outputName)))
                {
                    // Saving puts up modal dialogs, and a modal pumps its own event loop.
                    // Run from inside OnGUI it re-enters this window mid layout and the
                    // groups opened above never get closed, which is the EndLayoutGroup
                    // error. Off the next editor tick there is no layout to unbalance.
                    if (HubUi.Button(HubUi.Content("Save", Icons.First("SaveActive", "d_SaveActive", "SaveAs")),
                            HubUi.PRIMARY, SAVE_BUTTON_HEIGHT))
                        EditorApplication.delayCall += SaveCurrentMesh;
                }
            }
        }

        private string UndoTooltip()
            => _history.CanUndo
                ? $"Step back through what has been done in here. Next: {_history.NextLabel}. Ctrl+Z does the same."
                : "Nothing to step back through yet";

        // The gizmo is the viewport's, but what a drag on it means is the window's, so the
        // three ends of it are tied on here rather than passed down every frame.
        private MeshViewport Viewport()
        {
            if (_viewport != null) return _viewport;

            _viewport = new MeshViewport();
            _viewport.Gizmo.Began = BeginDrag;
            _viewport.Gizmo.Changed = ApplyChange;
            _viewport.Gizmo.Ended = EndDrag;
            _viewport.ContextClick = ShowFaceMenu;

            return _viewport;
        }

        // Right clicking the view is the short way to whatever is used most, so it leads with
        // the things that are wanted constantly and keeps the material list, which used to be
        // all it had, below them. Opened from inside the click, since a menu places itself
        // off the event that opened it, and its items run later, which is exactly when a
        // change to the mesh belongs.
        //
        // Nothing in here needs a selection to be worth showing any more. It used to say
        // "select some faces first" and stop, which meant the one menu in the window was
        // unreachable exactly when picking faces was the thing being looked for.
        private void ShowFaceMenu()
        {
            GenericMenu menu = new GenericMenu();

            AddSelectionActions(menu);
            menu.AddSeparator("");

            menu.AddItem(new GUIContent("Unwrap UVs (Automatic)"), false, () => Want(UnwrapAutomatically));

            AddDecimateActions(menu);

            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Combine A New Mesh..."), false, () => Want(WantCombinePicker));

            AddMaterialActions(menu);

            menu.ShowAsContext();
        }

        private void AddSelectionActions(GenericMenu menu)
        {
            bool picking = selectionSettings.selecting;

            // One item for both halves of it, ticked while it is on. Turning it off drops the
            // selection with it, since a selection nothing can be added to or taken out of is
            // only something to trip over later.
            menu.AddItem(new GUIContent("Select Faces"), picking, () => Want(ToggleSelecting));

            if (picking)
            {
                menu.AddItem(new GUIContent("Select All"), false,
                    () => Want(() => ApplySelectionAction(SelectionAction.ALL)));

                menu.AddItem(new GUIContent("Select None"), false,
                    () => Want(() => ApplySelectionAction(SelectionAction.CLEAR)));

                menu.AddItem(new GUIContent("Invert Selection"), false,
                    () => Want(() => ApplySelectionAction(SelectionAction.INVERT)));

                // Nothing to spread out from with an empty selection, and an item that would
                // do nothing is better greyed than left to be pressed.
                if (selection.IsEmpty)
                    menu.AddDisabledItem(new GUIContent("Select Connected"));
                else
                    menu.AddItem(new GUIContent("Select Connected"), false,
                        () => Want(() => ApplySelectionAction(SelectionAction.CONNECTED)));

                return;
            }

            menu.AddDisabledItem(new GUIContent("Select All"));
            menu.AddDisabledItem(new GUIContent("Select None"));
            menu.AddDisabledItem(new GUIContent("Invert Selection"));
            menu.AddDisabledItem(new GUIContent("Select Connected"));
        }

        // Both of these open the section rather than running anything. A decimation has a
        // target on it that has to be looked at before it means the right thing, and the one
        // number that matters is different for a collider than for anything else.
        private void AddDecimateActions(GenericMenu menu)
        {
            menu.AddSeparator("");

            menu.AddItem(new GUIContent("Decimate Mesh..."), false,
                () => Want(() => OpenDecimate(DecimateInto.CURRENT)));

            menu.AddItem(new GUIContent("Create Decimated Mesh..."), false,
                () => Want(() => OpenDecimate(DecimateInto.NEW_SESSION)));
        }

        private void AddMaterialActions(GenericMenu menu)
        {
            menu.AddSeparator("");

            if (selection.IsEmpty)
            {
                menu.AddDisabledItem(new GUIContent("Change material"));
                return;
            }

            int subMeshCount = Faces().SubMeshCount;
            int wearing = MaterialOfSelection();

            for (int subMesh = 0; subMesh < subMeshCount; subMesh++)
            {
                int slot = subMesh;

                menu.AddItem(new GUIContent($"Change material/{MaterialName(subMesh, subMeshCount)}"),
                    wearing == subMesh, () => Want(() => AssignMaterial(slot)));
            }

            // One past the end is a slot that does not exist yet, which the assignment makes
            // on the way. The material itself is picked in the Look section afterwards; this
            // is the mesh saying it wants a slot, not the project gaining a .mat file.
            menu.AddSeparator("Change material/");
            menu.AddItem(new GUIContent("Change material/New material"), false,
                () => Want(() => AssignMaterial(subMeshCount)));
        }

        private void ToggleSelecting()
        {
            selectionSettings.selecting = !selectionSettings.selecting;

            // Turning it off brings nothing up. The section is opened as a way of showing
            // what was just switched on, and putting it in the way on the way back out is
            // the opposite of what asking for it off means.
            if (selectionSettings.selecting)
            {
                _wantedSection = Section.SELECTION;
                return;
            }

            selection.Clear();
        }

        private void OpenDecimate(DecimateInto into)
        {
            decimateSettings.into = into;
            _wantedSection = Section.DECIMATE;
        }

        // The tool is set to the automatic unwrap on the way past, since that is the one this
        // asked for, and the section comes up so the channel and the margins it used are
        // there to change rather than having to be guessed at from the result.
        private void UnwrapAutomatically()
        {
            uvSettings.mode = UvToolMode.AUTOMATIC;
            _wantedSection = Section.UV;

            EditorApplication.delayCall += ApplyUvTool;
        }

        private void WantCombinePicker()
        {
            _wantedPicker = Picker.COMBINE;
            _wantedSection = Section.COMBINE;
        }

        // The materials follow their slots. Moving faces about can leave a slot with nothing
        // in it, and one that goes takes the numbers of everything after it down with it, so
        // the material picked for each one has to move the same way or the mesh comes out
        // wearing the wrong things.
        private void CarryMaterials(Refiling moved)
        {
            Material[] carried = new Material[moved.SubMeshCount];

            for (int slot = 0; slot < moved.SubMeshes.Length && slot < previewMaterials.Length; slot++)
            {
                int landed = moved.SubMeshes[slot];

                if (landed >= 0)
                    carried[landed] = previewMaterials[slot];
            }

            previewMaterials = carried;
        }

        // Which material the selection is wearing, or minus one when it is spread across
        // more than one of them and there is no single answer to tick.
        private int MaterialOfSelection()
        {
            MeshFaces faces = Faces();
            int wearing = faces.SubMeshOf(selection.Faces[0]);

            foreach (int face in selection.Faces)
                if (faces.SubMeshOf(face) != wearing)
                    return -1;

            return wearing;
        }

        private string MaterialName(int subMesh, int subMeshCount)
        {
            string slot = subMeshCount == 1 ? "Material" : $"Material {subMesh}";
            Material worn = subMesh < previewMaterials.Length ? previewMaterials[subMesh] : null;

            return worn ? $"{slot}  ({worn.name})" : slot;
        }

        // Puts the selected faces in that slot. A face is numbered by the submesh it sits
        // in, so this renumbers them, and the selection is put back through the map so it
        // still means the faces it meant before.
        private void AssignMaterial(int subMesh)
        {
            if (!this || !HasSession) return;

            Mesh working = Working();
            if (!working) return;

            HashSet<int> moving = new HashSet<int>(selection.Faces);
            if (moving.Count == 0) return;

            Record("material", true);
            modified = true;

            bool isNew = subMesh >= working.subMeshCount;
            Refiling moved = MeshSurgery.AssignSubMesh(working, Faces(), moving, subMesh);
            _faces = null;

            CarryMaterials(moved);

            List<int> kept = new List<int>(moving.Count);
            foreach (int face in moving)
                kept.Add(moved.Faces[face]);

            kept.Sort();
            selection.Restore(kept);
            RememberSelection();

            // A new slot is empty, and an empty slot shades plain, so on its own the answer
            // to "new material" is that nothing happens. Preview Look is what shows the
            // slots and its section is where a material goes into one, so both come up.
            if (isNew)
            {
                previewLook = true;
                _wantedSection = Section.LOOK;
            }

            int landed = moved.SubMeshes[subMesh];
            ShowNotification(new GUIContent(
                $"{moving.Count} faces now use {MaterialName(landed, moved.SubMeshCount)}"));

            Repaint();
        }

        private UvCanvas UvCanvasView() => _uvCanvas ??= new UvCanvas { BeginEdit = BeginUvEdit };

        // Dragging a strip in the readout and dragging an arrow in the view are the same
        // edit made two ways, so they run down the same three. The strips only ever move,
        // so what they raise is turned into a move on the way past.
        private TransformOverlay Overlay()
            => _transformOverlay ??= new TransformOverlay
            {
                Began = BeginDrag,
                Moved = moved => ApplyChange(Matrix4x4.Translate(moved)),
                Ended = EndDrag,
                Typed = moved => ApplyOnce(Matrix4x4.Translate(moved), "move"),
                Picked = WantMode
            };

        // Rebuilt whenever the mesh, the faces or the channel underneath it move on. The
        // session keeps its own selection through that, since it is counted off the face
        // list rather than off vertices that a rebuild renumbers.
        private UvEditSession UvSession()
        {
            _uvSession ??= new UvEditSession();
            IReadOnlyList<int> faces = UvFaces();

            if (!_uvSession.Matches(Working(), faces, uvSettings.channel, uvEditorSettings.weld))
                _uvSession.Rebuild(Working(), Faces(), faces, uvSettings.channel, uvEditorSettings.weld);

            return _uvSession;
        }

        // One material at a time. A selection made before the pane was opened can hold
        // faces from several of them, and laying those out together against one texture
        // would be laying out against the wrong texture for all but one.
        private IReadOnlyList<int> UvFaces()
        {
            if (Faces().SubMeshCount <= 1) return selection.Faces;

            int subMesh = ActiveSubMesh();
            _uvFaces.Clear();

            foreach (int face in selection.Faces)
                if (Faces().SubMeshOf(face) == subMesh)
                    _uvFaces.Add(face);

            return _uvFaces;
        }

        // The material the UV pane is laying out against, and the only one the 3D view
        // will hand out faces from while it is open.
        private int ActiveSubMesh()
        {
            if (selection.IsEmpty) return Mathf.Clamp(selectionSettings.subMesh, 0, Mathf.Max(0, Faces().SubMeshCount - 1));

            return Faces().SubMeshOf(selection.Faces[0]);
        }

        // Runs once before a drag or an operation changes anything. Unity hangs a UV off
        // a vertex rather than off a face corner, so a vertex shared with a face that is
        // not selected has to be split first or the edit reaches further than the pane
        // shows. With weld off the faces being moved are split off the rest as well,
        // which is what lets a piece be torn out of the island it was sewn into.
        private void BeginUvEdit()
        {
            if (!this || !HasSession) return;

            // Once per drag and once per button, before anything moves, so one step back
            // is one whole move rather than one mouse event of it.
            Record("UV edit", true);
            modified = true;

            HashSet<int> scope = new HashSet<int>(UvFaces());
            bool ripping = !uvEditorSettings.weld
                && (uvEditorSettings.element == UvElementMode.FACE || uvEditorSettings.element == UvElementMode.ISLAND);

            if (ripping)
            {
                HashSet<int> dragged = UvSession().MovingFaces();
                if (dragged.Count > 0)
                    scope = dragged;
            }

            if (!UvIsolation.Needed(Faces(), scope, Working().vertexCount)) return;

            ReplaceWorkingMesh(UvIsolation.Isolate(Working(), Faces(), scope));
            UvSession();
        }

        private void ApplyUvEditorAction(UvEditorAction action)
        {
            if (action == UvEditorAction.NONE) return;

            UvEditSession session = UvSession();

            switch (action)
            {
                case UvEditorAction.FRAME:
                    UvCanvasView().FrameSelection(session);
                    break;

                case UvEditorAction.SELECT_ALL:
                    session.SelectAll();
                    break;

                case UvEditorAction.SELECT_NONE:
                    session.ClearSelection();
                    break;

                case UvEditorAction.INVERT:
                    session.InvertSelection();
                    break;

                case UvEditorAction.UNDO:
                    EditorApplication.delayCall += UndoLast;
                    break;

                default:
                    ApplyUvEditorEdit(action, session);
                    break;
            }

            Repaint();
        }

        private void ApplyUvEditorEdit(UvEditorAction action, UvEditSession session)
        {
            if (!session.HasSelection) return;

            BeginUvEdit();
            session = UvSession();

            switch (action)
            {
                case UvEditorAction.FLIP_U:
                    session.Scale(new Vector2(-1f, 1f));
                    break;

                case UvEditorAction.FLIP_V:
                    session.Scale(new Vector2(1f, -1f));
                    break;

                case UvEditorAction.ROTATE_LEFT:
                    session.Rotate(90f);
                    break;

                case UvEditorAction.ROTATE_RIGHT:
                    session.Rotate(-90f);
                    break;

                case UvEditorAction.FIT:
                    session.Fit();
                    break;

                case UvEditorAction.SNAP:
                    session.Snap(uvEditorSettings.gridDivisions);
                    break;
            }

            session.FinishEdit();
        }

        // A working copy is made the first time it is asked for. It is also remade when a
        // domain reload took the old one with it, which costs the edits but never leaves
        // the window pointing at nothing. A combined session is put back together from its
        // recipe instead of copied from an asset, so Revert on one goes back to the mesh as
        // it came out of the combine.
        //
        // Null only when a combined session cannot be rebuilt at all, which OnGUI turns
        // back into the empty state.
        private Mesh Working()
        {
            if (workingMesh) return workingMesh;

            // Nothing is open at all. Asking anyway is a moment between a session ending
            // and the window drawing itself again, and the honest answer is nothing:
            // instantiating the mesh that is not there throws instead.
            if (!HasSession) return null;

            Mesh fresh = combinedSession ? MeshCombiner.Combine(sessionRecipe, out _) : Instantiate(mesh);
            
            if (!fresh) return null;

            fresh.name = SourceName();
            fresh.hideFlags = HideFlags.HideAndDontSave;
            workingMesh = fresh;
            modified = false;

            return workingMesh;
        }

        private string SourceTooltip()
            => mesh
                ? AssetDatabase.GetAssetPath(mesh)
                : $"Combined from {sessionRecipe.MeshCount} meshes. Nothing on disk until it is saved.";

        private string SourceName()
        {
            if (mesh) return mesh.name;

            return string.IsNullOrWhiteSpace(outputName) ? "Combined" : outputName.Trim();
        }

        private MeshFaces Faces()
        {
            Mesh working = Working();
            int builtFor = working.GetInstanceID();

            if (_faces != null && _facesBuiltFor == builtFor) return _faces;

            _faces = new MeshFaces(working);
            _facesBuiltFor = builtFor;
            selection.Prune(_faces.FaceCount);

            return _faces;
        }

        private void ReplaceWorkingMesh(Mesh replacement)
        {
            if (!replacement) return;

            if (workingMesh)
                DestroyImmediate(workingMesh);

            replacement.name = SourceName();
            replacement.hideFlags = HideFlags.HideAndDontSave;
            workingMesh = replacement;
            modified = true;
            _faces = null;

            Repaint();
        }

        private void DiscardWorkingMesh()
        {
            if (workingMesh)
                DestroyImmediate(workingMesh);

            workingMesh = null;
            modified = false;
            _faces = null;
        }

        // A drag begins. One step on the history for the whole of it, and a copy of the
        // positions as they were, which is what every event of the drag is measured from.
        private void BeginDrag()
        {
            if (!this || !HasSession) return;

            Record(Label(transformSettings.mode), true);
            modified = true;

            _dragVertices = MovingVertices();
            _dragOriginal = Working().vertices;
            _dragBuffer = (Vector3[])_dragOriginal.Clone();
        }

        // Handed the whole change since the drag began, already about the pivot, so a move,
        // a turn and a stretch all arrive here as the same thing. Only the vertices that
        // are being carried are ever written and the rest of the buffer stays as it was.
        private void ApplyChange(Matrix4x4 change)
        {
            if (!this || !HasSession) return;
            if (_dragOriginal == null || _dragBuffer == null || _dragVertices == null) return;

            Mesh working = Working();
            if (!working || working.vertexCount != _dragBuffer.Length) return;

            foreach (int vertex in _dragVertices)
                _dragBuffer[vertex] = change.MultiplyPoint3x4(_dragOriginal[vertex]);

            working.vertices = _dragBuffer;
            working.RecalculateBounds();

            // The faces hold their own copy of the positions and everything drawn over the
            // mesh is built out of those, so they have to hear about this. Only the positions
            // have moved though, so they are handed the new ones rather than thrown away and
            // read again: reading them again is every triangle of every submesh plus a pass
            // over every vertex to work out the welding, and this runs on every mouse event
            // of the drag.
            if (_faces == null || !_faces.Reposition(_dragBuffer))
                _faces = null;

            Repaint();
        }

        private void EndDrag()
        {
            if (this && HasSession && transformSettings.recalculateNormals && _dragVertices != null)
                Reshade(Working());

            _dragOriginal = null;
            _dragBuffer = null;
            _dragVertices = null;
            _faces = null;

            if (this)
                Repaint();
        }

        // The typed way in, for an edit that has to land on an exact amount rather than
        // wherever the mouse let go. The same matrix a drag would have ended on.
        private void ApplyOnce(Matrix4x4 change, string label)
        {
            if (!HasSession || change.isIdentity) return;

            Mesh working = Working();
            if (!working) return;

            Record(label, true);
            modified = true;

            Vector3[] positions = working.vertices;

            foreach (int vertex in MovingVertices())
                positions[vertex] = change.MultiplyPoint3x4(positions[vertex]);

            working.vertices = positions;
            working.RecalculateBounds();

            if (transformSettings.recalculateNormals)
                Reshade(working);

            _faces = null;
            Repaint();
        }

        private static string Label(TransformMode mode)
            => mode == TransformMode.ROTATE ? "rotate" : mode == TransformMode.SCALE ? "scale" : "move";

        // Every vertex the move has to carry: the ones the selected faces are built from,
        // plus any other vertex standing on the same point. An imported mesh splits a
        // corner into one vertex per face that meets there, and moving only the copies the
        // selection happens to name would open the mesh up along every one of those seams.
        private int[] MovingVertices()
        {
            MeshFaces faces = Faces();
            int vertexCount = Working().vertexCount;

            if (selection.IsEmpty)
            {
                int[] everything = new int[vertexCount];

                for (int vertex = 0; vertex < everything.Length; vertex++)
                    everything[vertex] = vertex;

                return everything;
            }

            int[] welded = faces.Welded;
            HashSet<int> points = new HashSet<int>();

            foreach (int face in selection.Faces)
                for (int corner = 0; corner < 3; corner++)
                    points.Add(welded[faces.Corner(face, corner)]);

            List<int> carried = new List<int>();

            for (int vertex = 0; vertex < vertexCount && vertex < welded.Length; vertex++)
                if (points.Contains(welded[vertex]))
                    carried.Add(vertex);

            return carried.ToArray();
        }

        // A face left stretched by a move keeps the normal it had and shades as though it
        // never moved. Tangents come off the normals, so they follow when there are any.
        private static void Reshade(Mesh working)
        {
            if (!working) return;

            working.RecalculateNormals();

            if (working.HasVertexAttribute(VertexAttribute.Tangent))
                working.RecalculateTangents();
        }

        // How far one pixel of dragging a strip in the readout moves things. Worked off the
        // size of the mesh, so it takes about the same drag to cross a doorknob as it does
        // to cross a building.
        private float ScrubStep()
        {
            Mesh working = Working();
            float size = working ? working.bounds.size.magnitude : 1f;

            return Mathf.Max(size, .001f) * .0025f;
        }

        // The middle of whatever would move, which is where the handle sits.
        private Vector3 TransformPivot()
        {
            MeshFaces faces = Faces();

            if (_pivotVersion == selection.Version && _pivotFor == faces) return _pivot;

            _pivot = selection.IsEmpty ? Working().bounds.center : SelectionBounds(faces).center;
            _pivotVersion = selection.Version;
            _pivotFor = faces;

            return _pivot;
        }

        // What the selection takes up. Its middle is where the handle sits and what the
        // readout says, and its size is how close the camera comes when it is framed.
        private Bounds SelectionBounds(MeshFaces faces)
        {
            Vector3[] positions = faces.Positions;
            Vector3 lowest = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 highest = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            foreach (int face in selection.Faces)
            {
                for (int corner = 0; corner < 3; corner++)
                {
                    Vector3 point = positions[faces.Corner(face, corner)];
                    lowest = Vector3.Min(lowest, point);
                    highest = Vector3.Max(highest, point);
                }
            }

            Bounds around = new Bounds();
            around.SetMinMax(lowest, highest);

            return around;
        }

        private void ApplySelectionAction(SelectionAction action)
        {
            if (action == SelectionAction.NONE) return;

            MeshFaces faces = Faces();

            switch (action)
            {
                case SelectionAction.ALL:
                    selection.SelectAll(faces.FaceCount);
                    break;

                case SelectionAction.CLEAR:
                    selection.Clear();
                    break;

                case SelectionAction.INVERT:
                    selection.Invert(faces.FaceCount);
                    break;

                case SelectionAction.GROW:
                    selection.GrowCoplanar(faces, selectionSettings.angle);
                    break;

                case SelectionAction.SIMILAR:
                    selection.SelectSimilarFacing(faces, selectionSettings.angle);
                    break;

                case SelectionAction.CONNECTED:
                    selection.GrowConnected(faces);
                    break;

                case SelectionAction.SUBMESH:
                    selection.SelectSubMesh(faces, selectionSettings.subMesh);
                    break;
            }

            Repaint();
        }

        private void ApplyUvTool()
        {
            if (!this || !HasSession) return;

            Mesh source = Working();
            bool restricted = uvSettings.selectionOnly && selection.Count > 0 && uvSettings.mode != UvToolMode.LIGHTMAP;
            HashSet<int> scope = restricted ? selection.Lookup : null;

            Mesh result = null;

            try
            {
                result = uvSettings.mode switch
                {
                    UvToolMode.AUTOMATIC => UvUnwrapper.Automatic(source, uvSettings, scope),
                    UvToolMode.LIGHTMAP => UvUnwrapper.Lightmap(source, uvSettings),
                    _ => UvProjector.Project(source, uvSettings, scope)
                };
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }

            if (result)
                Record(uvSettings.mode == UvToolMode.LIGHTMAP ? "lightmap UVs" : "UV layout", true);

            if (!result)
            {
                EditorUtility.DisplayDialog("Could not lay out UVs",
                    "Unity would not unwrap this mesh. That usually means degenerate triangles, "
                    + "or a selection with no faces in it.", "OK");
                return;
            }

            ReplaceWorkingMesh(result);
        }

        private void ApplyRemoval(RemovalAction action)
        {
            if (!this || !HasSession) return;

            switch (action)
            {
                case RemovalAction.DELETE_SELECTED:
                    DeleteFaces(new HashSet<int>(selection.Faces), "delete faces");
                    break;

                case RemovalAction.KEEP_SELECTED:
                    DeleteFaces(Unselected(), "keep selected faces");
                    break;

                case RemovalAction.SELECT_HIDDEN:
                    SelectHiddenFaces();
                    break;

                case RemovalAction.DELETE_HIDDEN:
                    DeleteHiddenFaces();
                    break;

                case RemovalAction.CLEAN_UP:
                    CleanUpMesh();
                    break;
            }
        }

        private HashSet<int> Unselected()
        {
            HashSet<int> unselected = new HashSet<int>();

            for (int face = 0; face < Faces().FaceCount; face++)
                if (!selection.Contains(face))
                    unselected.Add(face);

            return unselected;
        }

        // The faces are gone and every face after them has moved up a number, so the
        // selection cannot still mean what it did and is dropped rather than left pointing
        // at whatever moved into its place.
        private void DeleteFaces(HashSet<int> facesToRemove, string label)
        {
            if (facesToRemove.Count == 0) return;

            if (facesToRemove.Count >= Faces().FaceCount)
            {
                EditorUtility.DisplayDialog("Nothing would be left",
                    "That would take every last face out of the mesh. Leave at least one.", "OK");
                return;
            }

            Mesh result = MeshSurgery.RemoveFaces(Working(), facesToRemove, out RemovalReport report);
            if (!result) return;

            Record(label, true);

            selection.Clear();
            RememberSelection();
            ReplaceWorkingMesh(result);

            ShowNotification(Removed(report));
        }

        private void SelectHiddenFaces()
        {
            List<int> hidden = FindHiddenFaces();
            if (hidden == null) return;

            if (hidden.Count == 0)
            {
                ShowNotification(new GUIContent("Nothing is hidden"));
                return;
            }

            selection.Restore(hidden);
            ShowNotification(new GUIContent($"{hidden.Count} faces never visible"));
            Repaint();
        }

        private void DeleteHiddenFaces()
        {
            List<int> hidden = FindHiddenFaces();
            if (hidden == null) return;

            if (hidden.Count == 0)
            {
                ShowNotification(new GUIContent("Nothing is hidden"));
                return;
            }

            DeleteFaces(new HashSet<int>(hidden), "delete hidden faces");
        }

        // Null when it was cancelled or it threw. The progress bar has to come down
        // whatever happens, or the editor is left with one across it and no way back.
        private List<int> FindHiddenFaces()
        {
            IReadOnlyList<int> scope = removalSettings.selectionOnly && selection.Count > 0 ? selection.Faces : null;

            _searchStartedAt = EditorApplication.timeSinceStartup;
            _progressDrawnAt = 0d;

            try
            {
                return HiddenFaceFinder.Find(Faces(), removalSettings, scope, ReportHiddenProgress);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                return null;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        // No bar at all for a search that is over in a moment, since one that flashes up
        // and goes is worse than none, and no faster than the eye once it is up: putting
        // it on screen costs more than the stretch of work it is reporting on. Nothing can
        // be cancelled until it appears, which is the point at which anyone would want to.
        private bool ReportHiddenProgress(float progress)
        {
            double now = EditorApplication.timeSinceStartup;

            if (now - _searchStartedAt < PROGRESS_DELAY) return true;
            if (now - _progressDrawnAt < PROGRESS_INTERVAL) return true;

            _progressDrawnAt = now;

            return !EditorUtility.DisplayCancelableProgressBar("Looking for hidden faces",
                "Firing rays off every face to see which ones get out", progress);
        }

        private void CleanUpMesh()
        {
            Mesh result = MeshSurgery.CleanUp(Working(), out RemovalReport report);

            if (!result)
            {
                ShowNotification(new GUIContent("Nothing to clean up"));
                return;
            }

            Record("clean up", true);

            selection.Clear();
            RememberSelection();
            ReplaceWorkingMesh(result);

            ShowNotification(Removed(report));
        }

        private static GUIContent Removed(RemovalReport report)
            => new GUIContent(report.Faces == 0
                ? $"Removed {report.Vertices} loose vertices"
                : $"Removed {report.Faces} faces, {report.Vertices} vertices");

        private void ApplyCombineAction(CombineAction action)
        {
            if (action == CombineAction.NONE) return;

            if (action == CombineAction.CLEAR)
            {
                combineSettings.entries.Clear();
                Repaint();
                return;
            }

            // A drop or a pick was taken on this pass, so the list is a row longer than
            // what is on screen until it is drawn again.
            if (action == CombineAction.CHANGED)
            {
                Repaint();
                return;
            }

            if (action == CombineAction.PICK)
            {
                ShowCombinePicker();
                return;
            }

            if (action == CombineAction.PICK_PREFAB)
            {
                ShowPrefabPicker();
                return;
            }

            // Combining can end in a dialog, and a dialog inside OnGUI leaves the layout
            // groups it opened above it unclosed.
            EditorApplication.delayCall += RunCombine;
        }

        private void RunCombine()
        {
            if (!this) return;

            // With a mesh open the list is what goes into that mesh. Starting a fresh
            // combine means closing this one first, which is the x in the toolbar.
            if (HasSession)
            {
                AddToSession();
                return;
            }

            Mesh result = MeshCombiner.Combine(combineSettings, out string problem);

            if (!result)
            {
                EditorUtility.DisplayDialog("Could not combine", problem, "OK");
                return;
            }

            LoadCombined(result);
        }

        // An edit like any other: it goes on the history, Revert takes it back, and the list
        // empties out afterwards, since what has gone in is in the mesh now and the panel is
        // only ever asking what goes in next.
        private void AddToSession()
        {
            Mesh open = Working();

            // A tick has passed since the click, and a combined session whose sources have
            // been deleted since has nothing to add to.
            if (!open) return;

            // The panel warns about blend shapes on the meshes going in. The one they are
            // going into is this window's own and only it can see them.
            if (open.blendShapeCount > 0 && !EditorUtility.DisplayDialog("Blend shapes do not survive this",
                    $"\"{SourceName()}\" has {open.blendShapeCount} blend shapes, and a mesh that has been "
                    + "combined has none. Revert puts them back.", "Add anyway", "Cancel"))
                return;

            Mesh result = MeshCombiner.AddTo(open, combineSettings, out string problem);

            if (!result)
            {
                EditorUtility.DisplayDialog("Could not add to this mesh", problem, "OK");
                return;
            }

            int added = combineSettings.MeshCount;
            int wasFaceCount = Faces().FaceCount;

            // What arrives wears what is already on the mesh. A submesh is a material slot
            // and a draw call, so a piece added to a prop should not bring one of its own
            // unless it is asked to: the window would show a slot per piece, and the export
            // would too. Right click the faces to give them one of their own afterwards.
            Refiling moved = combineSettings.keepAddedMaterials
                ? Refiling.Nothing
                : MeshSurgery.MergeSubMeshesFrom(result, new MeshFaces(result), open.subMeshCount, 0);

            Record("add meshes", true);
            combineSettings.entries.Clear();
            ReplaceWorkingMesh(result);

            if (moved.Happened)
                CarryMaterials(moved);

            // What went in comes out after everything that was already there, so it can be
            // handed straight to the selection. The handles now carry the piece that has
            // just arrived and nothing else, which is the whole point of adding it
            // here rather than combining it into something new.
            SelectFacesFrom(wasFaceCount, moved);

            ShowNotification(new GUIContent(added == 1 ? "Added 1 mesh, and selected it" : $"Added {added} meshes, and selected them"));
        }

        // What went in comes out after everything that was already there. Moving it into the
        // material that was already there renumbers the faces though, since a face is
        // numbered by the submesh it sits in, so the numbers go through the map that came
        // back from the move before they mean anything.
        private void SelectFacesFrom(int firstFace, Refiling moved)
        {
            List<int> faces = new List<int>();
            int wasFaceCount = moved.Happened ? moved.Faces.Length : Faces().FaceCount;

            for (int face = firstFace; face < wasFaceCount; face++)
                faces.Add(moved.Happened ? moved.Faces[face] : face);

            if (faces.Count == 0) return;

            selection.Restore(faces);
            RememberSelection();
        }

        // Everything LoadMesh does, for a mesh that has no asset behind it. The list that
        // built it is copied off as the recipe and then emptied, so from here on the panel
        // is asking what goes into this mesh rather than showing what it was made of.
        private void LoadCombined(Mesh result)
        {
            mesh = null;
            DiscardWorkingMesh();
            selection.Clear();
            _uvSession = null;
            _history.Clear();
            RememberSelection();

            sessionRecipe = combineSettings.Snapshot();
            ResetPanelsForNewMesh();

            combinedSession = true;
            combining = false;

            SuggestOutputName("Combined");

            result.name = SourceName();
            result.hideFlags = HideFlags.HideAndDontSave;
            workingMesh = result;

            // Nothing has been done to it yet. It is unsaved rather than edited, and the
            // footer says as much until something is.
            modified = false;
            _faces = null;

            _viewport?.FrameMesh();
            ShowNotification(new GUIContent($"Combined {sessionRecipe.MeshCount} meshes"));
            Repaint();
        }

        private void ShowMeshPicker()
        {
            _pickCancelled = false;
            _meshPickerId = GUIUtility.GetControlID(FocusType.Passive) + 100;
            EditorGUIUtility.ShowObjectPicker<Mesh>(mesh, false, "", _meshPickerId);

            EndPassAfterPicker();
        }

        // Nothing selected to start with, so closing it without choosing hands back
        // nothing and the list is left as it was.
        private void ShowCombinePicker()
        {
            _pickCancelled = false;
            _combinePickerId = GUIUtility.GetControlID(FocusType.Passive) + 200;
            EditorGUIUtility.ShowObjectPicker<Mesh>(null, false, "", _combinePickerId);

            EndPassAfterPicker();
        }

        // The picker is a window, and putting one up halfway through a layout leaves the
        // rest of that layout being drawn for a pass that is no longer happening: the
        // groups opened above it never close, which is the EndLayoutGroup in the console.
        // Unity's own object fields end the pass here too, and that is the whole of the
        // fix. It cannot be deferred instead: the picker remembers the view that was
        // drawing when it opened and sends its answer back there, so off a tick, with no
        // view drawing, nothing would ever come back.
        // Which picker the quick actions asked for. The menu itself cannot open one: a menu
        // item runs with no view drawing, and ObjectSelector remembers the view that was
        // current when it was opened so it knows where to send the answer, so a picker raised
        // from there sends ObjectSelectorClosed nowhere and picking silently does nothing.
        private enum Picker
        {
            MESH, COMBINE
        }

        // Never on a layout pass. Getting out of one of those leaves the window with no
        // layout worked out for the repaint that comes after it in the same frame, and every
        // control in it then asks for a position in a group that has none. On any other pass
        // the layout already stands and abandoning the pass costs a frame of drawing, which
        // is a frame in which a picker window is going up over it anyway.
        private void TakeWantedPicker()
        {
            if (!_wantedPicker.HasValue || Event.current.type == EventType.Layout) return;

            Picker wanted = _wantedPicker.Value;
            _wantedPicker = null;

            if (wanted == Picker.MESH)
                ShowMeshPicker();
            else
                ShowCombinePicker();
        }

        // Prefabs only, never the scene: what is in the scene is reached through the
        // Hierarchy selection instead, since a picker takes one thing and the reason to go
        // to the scene at all is taking several that stand in a particular arrangement.
        private void ShowPrefabPicker()
        {
            _pickCancelled = false;
            _prefabPickerId = GUIUtility.GetControlID(FocusType.Passive) + 300;
            EditorGUIUtility.ShowObjectPicker<GameObject>(null, false, "", _prefabPickerId);

            EndPassAfterPicker();
        }

        private static void EndPassAfterPicker() => GUIUtility.ExitGUI();

        // Both pickers are the same picker as far as Unity is concerned, so which one was
        // opened has to be told apart by the id it was opened with. Without that, adding a
        // mesh to the combine list would also swap the mesh being worked on.
        private void HandleObjectPicker()
        {
            if (Event.current.type != EventType.ExecuteCommand) return;

            // Escape cancels the picker, and a cancelled picker hands back nothing at all.
            // Taken as a pick, that nothing would close whatever is open, which is a long
            // way from what getting out of a picker is meant to do.
            if (Event.current.commandName == "ObjectSelectorCanceled")
            {
                _pickCancelled = true;
                Event.current.Use();
                return;
            }

            if (Event.current.commandName != "ObjectSelectorClosed") return;

            int picker = EditorGUIUtility.GetObjectPickerControlID();
            bool cancelled = _pickCancelled;
            _pickCancelled = false;

            if (picker == _meshPickerId)
            {
                if (!cancelled)
                    OfferPickedMesh(EditorGUIUtility.GetObjectPickerObject() as Mesh);

                Event.current.Use();
                return;
            }

            // A prefab goes through the same queue, and everything with a mesh on it under
            // that prefab comes in placed where the prefab has it.
            if (picker == _prefabPickerId)
            {
                if (!cancelled)
                    CombineView.Queue(EditorGUIUtility.GetObjectPickerObject() as GameObject);

                Event.current.Use();
                Repaint();
                return;
            }

            if (picker != _combinePickerId) return;

            // A mesh that was not meant costs a click on the x beside its row here, so this
            // one is taken as it comes.
            if (!cancelled)
                CombineView.Queue(EditorGUIUtility.GetObjectPickerObject() as Mesh);

            Event.current.Use();
            Repaint();
        }

        // Shutting the picker's window sends exactly what choosing a mesh in it sends, with
        // whatever was last clicked in the list, so there is no telling a pick from a way
        // out of one. Opening throws a session away, so it is asked about here rather than
        // done on the strength of an event that means both things.
        private void OfferPickedMesh(Mesh picked)
        {
            if (!picked || picked == mesh) return;

            // Off the next tick either way. A dialog inside OnGUI pumps its own events and
            // re-enters the window with the layout groups above it still open, and opening
            // a mesh from here, which runs at the top of a pass, would leave the rest of
            // that pass drawing a session the layout was never worked out for.
            EditorApplication.delayCall += () => ConfirmOpen(picked);
        }

        private void ConfirmOpen(Mesh picked)
        {
            if (!this || !picked) return;

            // Nothing open, nothing to lose, so nothing worth asking about.
            if (!HasSession)
            {
                LoadMesh(picked);
                return;
            }

            string cost = modified
                ? " The edits on it have not been saved and go with it."
                : "";

            if (!EditorUtility.DisplayDialog($"Open \"{picked.name}\"?",
                    $"This takes \"{SourceName()}\" out of the window.{cost}", "Open", "Cancel"))
                return;

            LoadMesh(picked);
        }

        private void CloseMesh()
        {
            if (!this) return;

            LoadMesh(null);
        }

        private void LoadMesh(Mesh loaded)
        {
            mesh = loaded;
            DiscardWorkingMesh();
            selection.Clear();
            _uvSession = null;

            // Opening a mesh ends a combined session, and closing one ends it too: with
            // this left standing the window would try to build the combine back and open
            // itself again on the next repaint.
            combinedSession = false;
            combining = false;
            sessionRecipe = new CombineSettings();

            ResetPanelsForNewMesh();

            // The steps hold copies of a mesh that is not the one being opened, so they
            // go with it.
            _history.Clear();
            RememberSelection();

            if (!mesh)
            {
                SuggestOutputName("");
                Repaint();
                return;
            }

            _viewport?.FrameMesh();
            SuggestOutputName(mesh.name);

            Repaint();
        }

        // Opening a mesh is a clean sheet: every section goes back to what it says on a mesh
        // nothing has been done to yet. What was set for the mesh before is never a
        // description of this one, and a number left over from it is worse than a default,
        // because there is nothing on screen to say it came from somewhere else.
        //
        // This is the one place it happens. Combining, and adding to what is open, both
        // leave the sections exactly as they were: those carry on working the same session,
        // and the list that was just used empties itself.
        private void ResetPanelsForNewMesh()
        {
            previewMaterials = Array.Empty<Material>();
            CombineView.ClearQueue();

            selectionSettings = new SelectionToolSettings();
            transformSettings = new TransformSettings();
            removalSettings = new RemovalSettings();
            decimateSettings = new DecimateSettings();
            uvSettings = new UvToolSettings();
            uvEditorSettings = new UvEditorSettings();
            combineSettings = new CombineSettings();
        }

        // Only ever puts a name in the field when the one there is this window's own, so a
        // name typed for the save about to happen is never quietly discarded, and a name
        // left over from the mesh before always is.
        private void SuggestOutputName(string suggestion)
        {
            if (!outputNameSuggested && !string.IsNullOrWhiteSpace(outputName)) return;

            outputName = suggestion;
            outputNameSuggested = true;
        }

        private void SaveCurrentMesh()
        {
            // A tick can pass between the click and this running, so the window or the
            // mesh may be gone by now.
            if (!this || !HasSession) return;

            string assetName = outputName.Trim();
            if (string.IsNullOrEmpty(assetName)) return;

            int choice = EditorUtility.DisplayDialogComplex("Save mesh",
                $"How should \"{assetName}\" be saved?\n\n" +
                "A mesh asset is the quick one. An FBX gets a model importer behind it, " +
                "which is what gives you the normals mode, the smoothing angle and mesh LODs.",
                "Mesh asset (.asset)", "Cancel", "FBX (.fbx)");

            if (choice == 1) return;

            MeshOutputFormat format = choice == 2 ? MeshOutputFormat.FBX : MeshOutputFormat.MESH_ASSET;
            if (format == MeshOutputFormat.FBX && !MeshOutput.FbxExporterInstalled)
            {
                OfferFbxExporterInstall();
                return;
            }

            string folder = MeshOutput.PickProjectFolder(lastSaveFolder);
            if (string.IsNullOrEmpty(folder)) return;

            lastSaveFolder = folder;

            string savedPath = MeshOutput.Save(Working(), assetName, folder, format, previewMaterials);
            if (string.IsNullOrEmpty(savedPath)) return;

            UnityEngine.Object saved = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(savedPath);
            Selection.activeObject = saved;
            EditorGUIUtility.PingObject(saved);
        }

        private static void OfferFbxExporterInstall()
        {
            bool install = EditorUtility.DisplayDialog("FBX Exporter not installed",
                "Saving as FBX needs Unity's FBX Exporter package (com.unity.formats.fbx).\n\n" +
                "Install it now? Unity will recompile once it lands.", "Install", "Cancel");

            if (!install) return;

            UnityEditor.PackageManager.Client.Add("com.unity.formats.fbx");
        }
    }
}
