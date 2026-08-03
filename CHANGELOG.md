# Changelog

All notable changes to this package are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.0] - 2026-08-03

### Added

- **Meshes Hub window** under **Tools > Meshes Hub**, dockable and holding its mesh
  across docking, domain reloads and play mode.
- **Select a mesh** to start, by object picker or by dropping one in. Meshes inside
  imported models are pickable, so a mesh from a bought package can be opened
  without exporting anything first.
- Interactive **preview**: drag to orbit, scroll to zoom, middle drag to pan, right
  drag to move the light. The display modes include **UV Layout**, which is the
  quickest way to see whether a mesh has usable UVs at all.
- **Save** with a name of your choosing, as either a **mesh asset** or an **FBX**.
  FBX gets a model importer behind it, which is where the normals mode, the
  smoothing angle and mesh LOD generation live. Offers to install Unity's FBX
  Exporter when it is missing.
- The source mesh is never modified: every save writes a new file.
- **UV section**, the answer to a model that arrived with no UVs at all.
  - **Box**, **Planar**, **Cylindrical** and **Spherical** projections, with tiling,
    offset and rotation. Box puts each face on whichever side of a cube it points
    at, so a bought model can take a normal map without a trip through Blender.
  - **Automatic** unwrap, cutting the mesh into islands and packing them, through
    the same xatlas implementation the model importer uses.
  - **Lightmap UVs**, writing UV1 and leaving UV0 alone.
  - Any projection can be written to any of the eight UV channels.
  - Tangents are recalculated whenever UV0 is replaced, since they are derived from
    it and would otherwise leave a normal map reading wrong.
- **Ctrl+Z steps back through everything done in the window**: a UV layout, a hand
  edit in the UV pane, a Revert, and the face selection itself. There is an **Undo**
  button beside Revert as well, saying what it will take back. The window keeps its own
  history rather than joining Unity's, so a step back in here is never a step back
  through what was last done to the scene, and the shortcut is not passed on to Unity
  while the window has the keyboard. A step that changed the mesh holds a copy of what
  it was; a step that only moved the selection holds nothing, so clicking around is
  free. Both are lost on a script recompile, along with the working copy itself.
- **Edits are held on a working copy** shown in the preview, with a **Revert** button
  and an edited/unchanged marker. Save writes the working copy.
- **Face selection.** Click a face in the view to select it, shift to add, ctrl to
  remove; dragging still turns the mesh. **Grow Flat** spreads across faces within an
  angle, so one click takes a whole flat side. **Same Facing** takes every face
  pointing that way anywhere on the mesh. **Submesh** takes everything using one
  material, for models that already come split that way. The selection is drawn as a
  tint plus an outline around its border, so it still reads when the mesh is wearing a
  material the same colour as the tint. Under **Preview Look** the tint steps back and
  the outline carries it, leaving the material visible.
- **Quick actions on right click**, so the things reached for most are one click away
  rather than a trip through the window.
  - **In the view**: **Select Faces** turns picking on and off, and turning it off drops
    the selection with it. **Select All**, **Select None**, **Invert Selection** and
    **Select Connected** below it. **Unwrap UVs (Automatic)** runs the xatlas unwrap there and then and brings the UV
    section up with the settings it used. **Decimate Mesh** and **Create Decimated Mesh**
    open the decimate section set up for one or the other. **Combine A New Mesh** opens the
    mesh picker, and what is picked lands in the combine list for confirmation as usual.
    The material list that used to be all this menu had is still there, below them.
  - The menu no longer refuses to open without a selection, which is what it used to do,
    and which meant it was unreachable exactly when turning face picking on was the thing
    being looked for.
  - **In the Project and the Hierarchy**: **Meshes Hub > Open Mesh**, **Decimate Mesh**,
    **Create Decimated Mesh** and **Combine**, each opening the window with the mesh loaded
    and the right section up. Right clicking an FBX works, since the first mesh under it is
    taken rather than asking for the sub asset to be found first.
- **Select Connected**, in the Select section and on the right click menu. Takes the whole
  piece the selection is standing on, following every join however sharply the surface turns.
  For a mesh made of several separate pieces this is how one of them is picked out from a
  single click, which is what makes the new selection-scoped decimation usable on them.
  Joins are counted by position rather than by vertex index, so a piece split at a UV seam is
  still one piece, and two pieces that only touch without ever being joined stay apart.
- **Decimate section.** Quadric error edge collapse: every edge is priced by how far the
  surface would move if its ends were merged, the cheapest goes first, so flat areas are
  spent before corners are.
  - Target by **percentage of triangles**, an exact **triangle count**, or a **vertex
    budget**.
  - **Selected Faces Only**, off by default. Simplifies just the faces picked in the view
    and leaves the rest of the mesh **exactly as it is, vertex for vertex**, with its UVs,
    colours, skinning and blend shapes untouched: nothing outside the selection is worked
    out again, only copied.
    - The ring of points where the selection meets the rest is held in place, so the
      simplified part still joins on with no crack along the seam. That falls out of the
      one rule the whole thing rests on: a point may only move when every face standing on
      it is inside the selection.
    - Every number in the section counts the selection instead of the mesh, so **keep 50%**
      means half of what you picked. Off, the whole mesh is simply every face picked, and
      the two run through the same code: a scope of everything comes out byte for byte the
      same as no scope at all.
    - Picking a handful of faces, or faces scattered apart from each other, leaves nothing
      that can be collapsed at all, since every point of them is shared with a face outside.
      It says so and disables the button rather than looking like it did nothing.
    - The selection is carried through the decimation rather than thrown away, so a part can
      be picked, simplified, looked at and simplified again.
    - **Drop UVs And Normals** is greyed while this is on: a mesh keeps one UV per vertex for
      the whole of itself, so there is no dropping them from some faces and not others.
  - **Set Up For A Collider** in one press: 255 vertices, which is what PhysX cooks a
    convex hull out of before it starts quietly dropping the rest, material seams let go
    and every UV dropped.
  - **Hold The Outline** and **Hold Material Seams** keep the open edges of the mesh and
    the lines between materials where they are while the middle simplifies. Measured on a
    curved sheet with a flat outline: let go, the edge is dragged .128 units in over a span
    of 2, held it does not register at four decimal places.
  - **Drop UVs And Normals** gives one vertex per position and nothing else on it, which is
    what makes a vertex budget mean what it says. With UVs kept, a seam is one position
    wearing two sets of them, and the mesh comes out with more vertices than the budget
    asked for. Said in the panel rather than found out after an export.
  - **Preview Result** puts a small viewport in the section showing what would come out,
    with the triangle and vertex counts it actually reached under it. It is rebuilt only
    when one of the numbers above it changes, and only once they have stopped changing, so
    dragging a slider across its whole range is one rebuild at the end rather than one per
    mouse event. Drag inside it to turn the result around. Above 60,000 triangles it says
    so instead of rebuilding, since a decimation of that size takes seconds and would read
    as the window having locked up; the decimation itself has no such limit. Turning it
    round with the mouse, the light direction and the zoom all stay where you put them as
    the mesh underneath is rebuilt, so an angle worth studying survives changing a number.
    A bar under it drags its **height** up and down, for when the options are round beside
    the mesh and there is a screen of room going spare. Height only: the width is whatever
    the options pane is wide, and that already has a divider of its own. It is kept with
    the rest of the window's shape rather than with the decimate settings, so opening a
    different mesh does not put it back.
  - **Result** chooses between decimating the mesh that is open and starting on the
    decimated copy under a name of its own, `_Decimated` or `_Collider`. Either way it is
    an edit like any other: Undo steps back over it, Revert throws it away, and the source
    asset is never written to.
  - No face is ever turned inside out and no triangle is ever duplicated on top of another,
    both of which are checked before a collapse is taken rather than cleaned up after.
- **Combine section.** Drop mesh assets into the list, or drop a whole model and every
  mesh hanging off it comes in at once, or use **Add a mesh** to pick from every mesh in
  the project by name rather than going and finding the file. Then **Combine**. Reachable
  before anything is open, from **Combine several** on the empty window, since it is the
  one thing here that makes a mesh rather than working on one.
  - **Add a prefab** takes every mesh inside a prefab, each one placed where the prefab has
    it, so something built out of parts comes out as one mesh shaped like it.
  - **Add the scene selection** takes what is selected in the Hierarchy and keeps every
    piece where it stands in relation to the others: walls and a roof stood up in the scene
    are joined looking exactly as they do there. Dragging them out of the Hierarchy into
    the drop zone does the same. **Nothing in the scene is read other than the transforms,
    and nothing in it is changed.**
  - A whole batch is taken together rather than one at a time, measured against the first
    thing picked. Taken one at a time, three objects would each be placed by their own
    origin and land on top of one another, which is the arrangement the scene was being
    used to avoid.
  - Says so when a piece is nested under a rotated parent with an uneven scale on it, since
    that shears, and no position, rotation and scale can describe a shear.
  - With a mesh already open the button becomes **Add to the open mesh**, and the list is
    what is going into it rather than a recipe for something new. The additions are an edit
    like any other, so **Undo** takes them back out and **Revert** undoes the lot, and the
    faces that were already there keep their numbers, so a selection made before the add
    still means what it did. The list empties out afterwards, ready for the next thing.
  - A mesh asset carries no transform, so by default everything goes in exactly as it was
    authored, which is what a model split into walls, roof and details sharing one origin
    needs. **Place Each** turns on a position, rotation and scale per entry for pieces
    authored apart from each other.
  - **Flatten Submeshes** is off by default, so every submesh going in keeps one of its
    own and nothing loses the material it was meant to wear. **Pivot** can leave the
    origin alone, centre it on the bounds, or put it under the middle for anything that
    stands on the ground.
  - The result opens as an ordinary working mesh, so the faces buried between the pieces
    can be taken out with **Delete Hidden** and one set of UVs laid over the whole thing
    before it is saved as an FBX. That chain is what the package was for.
  - A combined session has no source asset behind it. A copy of the list it was made from
    is kept instead, and the mesh is built back from that after a recompile, so **Revert**
    goes back to the mesh as it came out of the combine.
  - Says up front what it cannot do: blend shapes do not survive a combine, a negative
    scale turns faces inside out, and submeshes are still a draw call each, which an atlas
    would fix and this does not do yet.
- **X-Ray**, a toolbar toggle beside Preview Look. The mesh goes see-through with every
  edge picked out, and the selection is drawn with the depth test off, so it shows where
  it actually is instead of only where nothing stands in front of it. This is the only way
  to look at what **Never Visible** found, since those faces are behind something by
  definition, and it is what tells you whether the tool is about to delete something you
  wanted to keep. **Ctrl+click reaches a selected face behind the surface** to take it back
  out of the selection, which plain picking cannot do because it always takes the nearest.
  Above 120k faces the edges are left out and the see-through surface carries the shape.
- **Removal section.** **Delete Selected** takes the picked faces out, and every vertex
  no surviving face is using goes with them. **Keep Only Selected** does the opposite,
  which is how one piece is cut out of a model and kept. Colours, the other UV sets,
  skinning and blend shapes are carried through the rebuild rather than dropped, and an
  emptied submesh is kept so the material slots still line up.
- **Never Visible**, the automatic half of removal: rays are fired off every face and
  the ones that never get out are the geometry buried inside the model, which nothing
  can see and every frame still pays for. **Select Hidden** puts them up as a selection
  to be looked at first; **Delete Hidden** takes them straight out. **Quality** sets how
  many directions each face is looked for from, **Test Corners** aims from near the
  corners as well as the middle so a half covered face is not mistaken for a buried one,
  and **Double Sided** looks from behind as well, for foliage cards and anything else
  wearing a material that draws both sides. With faces selected, the search can be
  narrowed to those and still let the rest of the mesh block the rays. The search is
  cancellable, and a face out in the open costs one ray, so the time goes on the faces
  that really are enclosed.
- **Clean Up** drops triangles with no area to them and vertices no triangle is using.
  Both ride along in the file without ever being drawn.
- Every removal is one **Ctrl+Z** away from coming back, and none of it touches the
  source asset.
- **UV operations can run on the selection alone**, and fit it to itself. One wall of
  a building then fills its texture instead of taking the sliver of the layout its
  share of the whole building would come to.
- **UV Editor**, the second half of the window. **Edit UVs** in the toolbar splits the
  view: the mesh stays on the left, and UV space opens on the right showing the faces
  picked in it and nothing else, the way Blender's UV editor works with sync selection
  off. Off by default, so the view is a single preview until it is wanted.
  - Pick by **Vertex**, **Edge**, **Face** or **Island**. Click, shift adds, ctrl
    removes, and dragging from empty space is a box select.
  - Drag the selection to **Move**, **Rotate** or **Scale** it about its middle. Ctrl
    while dragging rounds onto the grid.
  - **Flip U**, **Flip V**, quarter turns, **Fit to 0-1** and **Snap**.
  - **Weld** keeps UVs standing on the same spot together, so an island holds itself
    across a sewn seam. Turned off, a face or an island can be torn away from one.
  - The texture behind the UVs is the **Preview Look** material for the faces being
    edited, or one set by hand, or a bundled grid when there is neither. It repeats
    across the tiles around the 0 to 1 square exactly as it will on the mesh.
  - On a mesh with several materials only one can be laid out at a time, and the 3D
    view stops handing out faces from the others while the pane is open.
  - Vertices shared with faces that are not selected are split on the first edit, so a
    drag never reaches a face the pane is not showing. The mesh looks the same and
    keeps its face order.
- **An FBX export no longer writes a file the project cannot open.** A material built in code
  takes its shader's default textures rather than nothing, and Standard's albedo default is
  Unity's own built in white texture, so the stand in material for an empty slot went out
  carrying a reference to `Resources/unity_builtin_extra`. Nothing downstream can resolve a
  reference into the built in resources, and the whole cascade came from that: an unresolved
  reference, an invalid GUID dependency, a failed assertion, an infinite import loop, and a
  file that landed in the project unopenable and had to be deleted from outside Unity, all
  while the exporter reported success. Every texture property is now cleared on a material
  built for export, asked of the shader rather than named, since a name misses the albedo of
  any shader that calls it something else. A material of yours carrying a built in texture
  hits the same wall and is not the tool's to change, so a copy goes out in its place with
  only those cleared.
- **A newly exported FBX is brought into the project with a refresh** rather than a forced
  reimport, which is what asked the importer to redo an asset it had never heard of and got
  "does not exist in SourceAssetDB" back.
- **An FBX export now carries the material slots the window was showing.** The mesh went out
  on a renderer with no materials on it, and a renderer with none of them writes a single
  material over the whole mesh, so a mesh the window showed with four slots came back with
  one. The slots are the preview's, and one left empty goes out as a plain material named
  after it so the submesh it belongs to still arrives with a slot of its own. A mesh asset
  cannot carry materials at all, since materials belong to a renderer, so that path keeps the
  submeshes and whatever the mesh is put on gets the slots.
- **A mesh added to the open one takes its first material** instead of bringing a submesh of
  its own. A shape added to a prop is part of that prop, and a submesh is a material slot and
  a draw call. **Keep Their Materials** in the Combine section says otherwise for pieces
  authored with materials worth keeping. Combining several meshes into a new one is unchanged:
  there the pieces are meshes in their own right and **Flatten Submeshes** already decides it.
- **Right click the view to change the material on the selected faces.** Under **Change
  material** are the slots the mesh already has, ticked against the one the selection is
  wearing, and **New material**, which makes a slot and puts the faces in it, turning on
  Preview Look and opening the Look section so there is somewhere to drop a material. A slot
  nothing is left wearing is dropped and the materials shuffle down with it, so the window
  never shows a material the mesh is not using. Faces are numbered by the submesh they sit
  in, so all of this renumbers them and the selection is carried across.
- **The window is two panes with a divider between them**, the mesh on one side and the
  options on the other, sized by dragging like any other pane in the editor rather than the
  options taking a fixed slab at the bottom.
  - **Which side the options take follows the shape of the window**: under the mesh while it
    is tall, round to the right once it is wider than it is tall, so a maximised window gives
    the mesh the whole height. **Layout** in the toolbar pins them to one side, and right
    clicking the divider opens the same menu.
  - **Dragging the divider into its own edge puts the options away** and gives the window to
    the mesh; dragging it back out, double clicking it, or Layout brings them back. Each side
    keeps its own split, so switching between them does not lose where it was left.
  - The window's smallest size changed with it, to 470 by 380: wider, since the toolbar
    gained a button, and shorter, since there is no longer a fixed slab of options that the
    window had to be tall enough to hold.
- **The options are a row of buttons with one section open above them**, instead of six
  foldouts stacked in a scroll.
  - **Only one section is open at a time**, and pressing the open one again closes it, which
    leaves the pane as just its row of buttons and gives the rest back to the mesh.
  - **Under the mesh the pane is as tall as the section that is open**, measured as it is
    drawn, and never past half the window, so the mesh keeps the larger half of the screen
    and a section longer than that scrolls. Dragging the divider overrides the fit until
    another section is opened, and **Fit to the open section** in the Layout menu gives it
    back.
  - **UV Editor** and **Look** only have a button while their toolbar toggle is on, and
    turning one on opens its section. So does turning on **Transform**, or picking a mode
    with W, E or R.
  - **Icons and colour inside the sections too**: a heading wears the same picture as the
    button that opened it, and the buttons under it are marked by what they do. Anything that
    takes geometry away is red and wears a bin (Delete Selected, Keep Only Selected, Delete
    Hidden, Revert); anything that only looks or picks is green (Grow Flat, Same Facing);
    **Select Hidden is yellow**, since it changes nothing itself but what it finds is about to
    be deleted; anything that goes and does the section's work is blue (Clean Up, Apply,
    Combine, Save). Both follow the same two settings as the buttons along the bottom.
  - **Buttons that sit side by side inside a section stand apart** rather than butting
    together as one control. Most of them do something to the mesh, so a slip of the mouse
    landing on the one next door was an edit to notice and undo; now it lands on nothing. The
    rows that only pick a mode, Move / Rotate / Scale in the section and in the corner of the
    view, are spaced too, since which of those is out is what every drag then means. The
    section buttons along the bottom of the pane deliberately still read as one control: they
    open a menu and none of them touches the mesh.
  - **An icon beside the name on every section button**, and a line of colour along the
    bottom of each, so a section can be found by its picture or its colour rather than by
    reading the row. The icons are Unity's own, so they match the rest of the editor and
    nothing ships with the package; one that goes missing in a future version leaves the
    button as its name rather than an error in the console.
  - **A Settings section**, kept per person rather than per project or per window: **Icons**
    and **Button Colours** can be turned off; **Buttons On** puts the section buttons along
    the bottom, the top, or either side of the options, standing in a column on the sides;
    **Button Names** takes the names off them and leaves the pictures, with the name coming
    back as a tooltip on hover; **Resize Panel Size** turns off the fitting, leaving the
    options wherever the divider was left whichever section is open, so nothing moves under
    the mouse when a button is pressed; and **Options Size** draws the options up to twice
    the size of the rest of the editor. The mesh view is left alone by that, since it
    is a rendered picture and drawing it bigger than it was rendered would only blur it.
    Unity's own **Preferences > UI Scaling** is what makes the whole editor bigger, this
    window included, and always has been: everything here is measured in points.
  - **What is set in a section is kept** while the others are used, and **opening a different
    mesh resets every one of them**, since a number set for the mesh before is never a
    description of this one. Combining, and adding to the open mesh, leave them as they are.
- **Transform**, a toolbar toggle that puts handles in the middle of the selection and
  works those vertices when they are dragged: the same X, Y and Z arrows, the two-axis
  squares and the centre square as the scene view, in the same colours, lighting up under
  the cursor and again while they are held.
  - **Move, Rotate and Scale**, picked in the corner of the view, in the section, or with
    **W**, **E** and **R**.
  - **Rotate** draws a ring per axis and a pale one outside them for turning about the way
    you are looking. The rings are whole circles rather than the near half, so the far side
    of one can be grabbed as readily as the near side, and a drag that goes past half a
    turn keeps counting instead of snapping back the other way.
  - **Scale** draws an arm per axis for stretching along one axis alone, and the box in the
    middle scales evenly, where dragging right and up is bigger. A drag stops short of
    zero, since vertices flattened onto a point cannot be scaled apart again.
  - **A turn and a stretch happen about the middle of the selection**, which is where the
    handles sit, so neither swings the selection around the origin the model was authored
    about.
  - With faces selected it works on those. **With nothing selected it works the whole
    mesh**, which is what a piece that has just been added needs.
  - Vertices the selection shares with the rest of the mesh go with it, so the faces around
    the moved ones stretch rather than tearing open along a seam. An imported mesh splits
    a corner into one vertex per face meeting there, and those are moved together.
  - Hold **ctrl** while dragging to jump by the **Snap** step, which is its own number per
    mode, since units, degrees and factors are not the same measure. The section also takes
    an exact **Move By**, **Rotate By** or **Scale By** amount for anything that has to land
    on a known amount, and the whole drag is one **Ctrl+Z** step. Scale By is a factor
    rather than a size, and **Uniform** ties the three axes together.
  - **A readout in the top left corner of the view** says where what would move is sitting,
    as **X, Y, Z**, and follows a drag as it happens; while a turn or a stretch is being
    dragged it says how far that has got instead, since neither of those moves the point
    the numbers are about. **Change** opens the three numbers
    under it: type one in and it goes exactly there, or drag the strip beside it left and
    right to slide it, which is the quickest way to nudge a piece into place while watching
    it. Shift drags faster, ctrl snaps, and a whole drag is one undo step. The mouse over
    the readout belongs to the readout, so the mesh does not turn under it.
  - **Recalculate Normals** is on by default, since a face left stretched by an edit keeps
    the normal it had and shades as though it never moved. Turn it off on a model whose
    normals were authored rather than worked out from its shape.
  - The handles are drawn into the preview rather than borrowed from `Handles`, because the
    hit testing behind `Handles.PositionHandle` assumes the camera fills the window from
    the bottom left corner, and this viewport sits under a toolbar and above the panels.
    Drawn through the same camera in the same pass, they cannot drift from the mesh.
- **F frames what is selected**, the same as it does everywhere else with a 3D view in it.
  The camera goes to the middle of the selection and comes in close enough to fill the
  view with it, and from then on turning the mesh turns about that point rather than
  swinging it off screen. **With nothing selected it goes back to the whole mesh** as it
  was first shown. Over the UV pane, F still fits the UV selection as before.
- **Panning is no longer hypersensitive up close.** How far a pixel of panning went was
  divided by the zoom where it should have been multiplied, so the closer the camera was to
  something the further a pan threw it. Unchanged at the default framing, and the reason it
  matters now is that F comes right in.
- **Adding to the open mesh now selects what was added**, so the handles pick it up straight
  away: drop a mesh in, add it, drag it where it belongs.
- **Preview Look**: a material slot per submesh, so the mesh can be judged wearing
  what it will actually wear rather than flat grey. The viewport lays its own depth
  down first, so a transparent material does not let the far side of the mesh show
  through the near side.

### Fixed

- **Opening the mesh picker no longer leaves layout groups unclosed.** It puts a window up
  in the middle of a layout, so everything drawn after it in that pass belonged to a pass
  that was no longer happening, which came out as `EndLayoutGroup: BeginLayoutGroup must be
  called first` from the empty window and from the toolbar. The pass now ends where the
  picker opens, which is what Unity's own object fields do.
- **Closing the mesh with the x no longer throws.** It took the session away halfway
  through the pass that was drawing it, and everything below that point in the window went
  on asking for a mesh that had just gone, which came out as `The Object you want to
  instantiate is null` followed by an `EndLayoutGroup` from the unwind. Closing now lands
  between passes, as opening already did.
- **Getting out of the mesh picker no longer opens what was last clicked in it.**
  Closing the picker's window sends Unity exactly what choosing a mesh in it sends,
  with whatever the highlight was sitting on, so **Change** now asks before it swaps
  and the session is left alone unless the answer is yes. Escape in the picker cancels
  outright, where before it handed back nothing and that nothing closed the open mesh.
- **Opening a mesh clears the panels that were describing the one before it**: the
  combine list, the Preview Look material slots, the submesh the UV pane was laid out
  against and the texture picked for its background. The **Save as** name follows the
  mesh as well, unless it was typed by hand, in which case it is left alone as before.

[Unreleased]: https://github.com/innocentmiau/MeshesHub/compare/v1.0.0...HEAD
[1.0.0]: https://github.com/innocentmiau/MeshesHub/releases/tag/v1.0.0
