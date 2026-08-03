# Meshes Hub

Meshes Hub is an editor-only tool for turning the meshes a scene already has into
better ones: fewer objects, fewer triangles, and UVs that suit what the mesh is
actually used for.

## Using Meshes Hub

Open the window from **Tools > Meshes Hub**.

### The two panes

Under the toolbar the window is two panes with a divider between them: **the mesh on one
side and every option on the other**. Drag the divider to give either one more room, the
same as any other pane in the editor.

**Where the options sit follows the shape of the window.** Tall and narrow puts them under
the mesh; once the window is wider than it is tall, as it is maximised or docked across a
screen, they move round to the right so the mesh keeps the height. **Layout** in the toolbar
pins them to one side or the other when you would rather they stayed put, and right clicking
the divider opens the same menu.

**Drag the divider into its own edge to put the options away** and give the whole window to
the mesh, which is the way to judge a model at full size. The divider stays where it is;
drag it back out or double click it to bring them back, or use Layout. Each side remembers
its own split, so switching between them does not lose where you had it.

### The options

Along the bottom of the options pane is a **row of buttons, one per section**: Select,
Transform, Remove, Decimate, UV, UV Editor, Combine and Look. **Pressing one opens it above the row,
and only one is ever open**, so the pane is what you asked for rather than a column of
headings to scroll past. Pressing the open one again closes it, and the pane shrinks to just
the row of buttons, handing the room back to the mesh.

**Resize Panel Size** in Settings turns the fitting below off. With it off the options stay
exactly where the divider was left, whichever section is open and whether or not one is, so
nothing moves under the mouse when a section button is pressed.

**Under the mesh, the pane is as tall as the section that is open** and no taller: closing
one gives that height straight back, and a short section never leaves an empty pane behind.
It will not go past **half the window**, so the mesh always has the larger half of what is on
screen; a section longer than that scrolls. Dragging the divider still overrides it when you
want a particular height, and that holds until you open another section. **Fit to the open
section** in the Layout menu hands it back to fitting itself.

**UV Editor** and **Look** only have a button while **Edit UVs** and **Preview Look** are on
in the toolbar, and turning either of those on opens its section for you. So does turning on
**Transform**, or picking a mode with W, E or R.

**Settings** is a section of its own, and unlike the rest it is about the window rather than
the mesh, so it is kept per person and is the same in every project you open. **Icons** and
**Button Colours** are both on and can be turned off. **Buttons On** moves the row of section
buttons to the bottom, the top, or either side, where they stand in a column instead.
**Button Names** takes the names off them, leaving the pictures alone, and hovering one then
says what it is. **Options Size** draws the options larger than the rest of the editor, up to
twice; the mesh view is deliberately left alone, since it is a rendered picture and drawing it
bigger than it was rendered would only blur it.

To make **the whole editor** bigger, this window included, use Unity's own **Preferences >
UI Scaling**. Everything here is measured in points and has always followed it.

**What you set in a section stays set** while you use the others: closing a section and
coming back to it finds it as you left it. **Opening a different mesh resets all of them**,
since a number set for the mesh before is never a description of this one. Combining, and
adding to the mesh that is open, leave them alone: those carry on working the same session.

### Right click for the things you do most

**Right clicking the mesh view** opens the quick actions. **Select Faces** turns face picking
on, and choosing it again turns it off and drops the selection with it. **Select All**,
**Select None**, **Invert Selection** and **Select Connected** sit under it. **Select
Connected** takes the whole piece whatever is selected is standing on: click one face of a
model made of several separate pieces and this picks out that piece and nothing else. It
follows joins however sharply the surface turns, and it goes by position rather than by vertex
index, so a piece split at a UV seam is still one piece while two pieces that merely touch
stay apart. It is in the **Select** section too. **Unwrap UVs (Automatic)** runs the
unwrap straight away and brings the UV section up so the margins and the channel it used are
there to change. **Decimate Mesh** and **Create Decimated Mesh** open the decimate section set
up for one or the other rather than running anything, since a target wants looking at first.
**Combine A New Mesh** opens the mesh picker and drops what you pick into the combine list.
Below all of them is the material list, which is what this menu used to be.

A right drag still turns the mesh. The menu only opens on a click that did not move.

**Right clicking a mesh in the Project, or an object in the Hierarchy**, has a **Meshes Hub**
submenu with **Open Mesh**, **Decimate Mesh**, **Create Decimated Mesh** and **Combine**. Each
opens the window with the mesh already loaded and the right section up. Right clicking an FBX
works as well as right clicking a mesh: the first mesh under it is the one taken, so there is
no need to unfold the model and find the sub asset.

### Making a mesh simpler

The **Decimate** section takes triangles out while keeping the shape. It prices every edge by
how far the surface would move if its two ends were merged, then spends the cheapest first, so
a flat panel is simplified long before a corner is touched.

**Selected Faces Only** simplifies just the faces you picked in the view and leaves everything
else exactly as it is, vertex for vertex, keeping its UVs and everything else on it. Nothing
outside the selection is worked out again, only copied. The ring of points where your selection
meets the rest of the mesh is held in place, so the simplified part still joins on with no
crack. With it on, every number in the section counts your selection rather than the mesh, so
keeping half means half of what you picked; with it off, the whole mesh is simply every face
picked, and it is the same code doing the same thing.

Pick too few faces, or faces scattered apart from one another, and there is nothing that can
be collapsed at all: every point of them is shared with a face outside the selection, and
those are pinned. The panel says so and greys the button rather than looking like it did
nothing. Pick a patch of faces that touch each other.

The selection survives the decimation, so you can pick a part, simplify it, look at it and
simplify it again.

Aim at a **percentage of the triangles**, an exact **triangle count**, or a **vertex budget**.
**Set Up For A Collider** sets the whole thing up in one press for a convex `MeshCollider`:
255 vertices, which is as many as PhysX will cook a convex hull out of before it starts
dropping the rest, material seams let go, and every UV dropped.

**Hold The Outline** and **Hold Material Seams** stop the open edges of the mesh and the lines
between materials being dragged about while the middle of it simplifies. Both are worth
leaving on for anything that will be seen; an outline that crawls inwards is the most visible
thing a decimator can do.

**Drop UVs And Normals** leaves one vertex per position and nothing else on it. This is what
makes a vertex budget mean what it says: with UVs kept, a seam is one position wearing two
sets of them, so the mesh comes out with more vertices than you asked for. It takes the
skinning and the blend shapes with it, which is right for a collider and wrong for anything
you can see.

**Preview Result** puts a small viewport in the section showing what you would get, with the
counts it actually came to underneath. Drag inside it to turn it around. It rebuilds only once
the numbers above it have stopped moving, so dragging a slider from one end to the other costs
one rebuild rather than one per mouse event, and on a mesh over 60,000 triangles it tells you
it is not going to try rather than locking the window up for a few seconds every time you
nudge something. That limit is on the picture only, never on the decimation itself.

**Drag the bar under the preview to make it taller.** With the options round beside the mesh
on a wide window there is usually a screen of room going spare below them, and a bigger
picture is the difference between seeing that a shape has lost something and not. Only the
height is yours to set: the width is whatever the options pane is wide, and the divider
between the two panes already sets that. How tall you leave it is remembered with the rest of
the window's shape, so opening a different mesh does not put it back.

**Result** decides whether the mesh that is open is the one that gets simpler, or whether the
decimated copy takes over under a name of its own, `_Decimated` or `_Collider`, ready to save
alongside the original. Either way it is an edit like any other: **Ctrl+Z** steps back over
it, **Revert** throws it away, and the file you opened is never written to.

### Finding your way back

**F** frames what is selected: the camera goes to the middle of it and comes in close, and
turning the mesh from then on turns about that point instead of swinging it off screen.
With **nothing selected, F goes back to the whole mesh** the way it was first shown, which
is the way out of having turned and panned until nothing makes sense any more.

With the UV pane open, F over that pane still fits the UV selection. Which one you get
depends on which side the cursor is over.

### Moving, turning and scaling

**Transform** in the toolbar puts the handles in the middle of what is selected. Which of
the three is out is picked in the corner of the view, in the panel section, or with **W**,
**E** and **R**. Hold **ctrl** while dragging to jump by the **Snap** step, which is its
own number for each of the three: units, degrees and factors are not the same measure.

- **Move.** Drag an arrow to move along it, a square to move in two directions at once, or
  the middle to move across the view.
- **Rotate.** Drag a ring to turn about that axis, or the pale ring outside them to turn
  about the way you are looking. Rings are drawn all the way round, so the far side of one
  is as good to grab as the near side. A drag past half a turn keeps counting.
- **Scale.** Drag an arm to stretch along that axis alone, or the box in the middle to
  scale evenly, where dragging right and up is bigger. Nothing can be scaled to zero:
  vertices flattened onto a point cannot be scaled apart again.

**Turning and scaling both happen about the middle of what is selected**, which is where
the handles sit, so a selection stays where it is instead of swinging around the origin the
model was authored about.

The corner of the view says where that middle is: **X, Y, Z**, following a move as it
happens, and showing how far a turn or a stretch has got while one is being dragged.
**Change** opens the three numbers under it. Type one in to send it exactly there, or drag
the strip beside a number left and right to slide it while watching the mesh. Shift drags
faster, ctrl snaps, and however far a drag wanders it is one **Ctrl+Z** step. The readout
only appears while the handles are out, so it is not sitting over the mesh the rest of the
time.

With **nothing selected the whole mesh goes**. That is the one to use after adding a mesh
to what is open: the piece that went in is selected for you, so turning the handles on and
dragging puts it where it belongs. **Move By**, **Rotate By** and **Scale By** in the
section do the same by numbers when something has to land on an exact amount. Scale By is
a factor rather than a size, so one leaves the mesh as it is, and **Uniform** ties the
three axes together.

Vertices the selection shares with the rest of the mesh come along, so the faces around
what moved stretch instead of tearing open. **Recalculate Normals** then makes those
stretched faces shade the way they now sit; turn it off on a model whose normals were
authored rather than worked out from its shape.

### Materials

A mesh has a **material slot per submesh**, and that is what the **Look** section lists, what
the preview wears, and what an **FBX export writes**, so what you see in the window is what
comes back into the project. (A **mesh asset** cannot carry materials at all, since materials
belong to a renderer; it keeps the submeshes and whatever you put it on gets the slots.)

**A mesh added to the one that is open takes its first material.** A shape added to a prop is
part of that prop: it should not bring a material slot and a draw call of its own. **Keep
Their Materials** in the Combine section says otherwise for pieces that were authored with
materials worth keeping.

**Right click the view to give the selected faces a material of their own.** Under **Change
material** are the slots the mesh already has, with a tick against the one the selection is
wearing, and **New material**, which makes a slot and puts the faces in it. A new slot starts
empty, so Preview Look comes on and the Look section opens for you to drop a material in.

**A slot nothing is left wearing is dropped**, along with the material picked for it, so the
window never shows a material the mesh is not actually using and the export never writes one.

### Undoing

**Ctrl+Z** steps back through what was done in the window: a UV layout, a move in the UV
pane, a Revert, and the face selection too. The **Undo** button next to Revert does the
same and says what it will take back.

This history is the window's own, not Unity's, so pressing it here never reaches back
into the scene. It goes when the working copy does, which is on a script recompile.

### The UV editor

**Edit UVs** in the toolbar splits the view in two: the mesh on the left, UV space on
the right. Only the faces selected in the 3D view show up over there, so a layout is
worked on one piece at a time.

- Pick by **Vertex**, **Edge**, **Face** or **Island**. Click, shift adds, ctrl
  removes, drag from empty space to box select.
- Drag what is selected to **Move**, **Rotate** or **Scale** it. Hold ctrl while
  moving to round onto the grid. Middle mouse or alt pans the pane, the wheel zooms,
  `F` fits the selection, `A` takes everything, ctrl+Z steps back.
- **Weld** keeps UVs sitting on the same spot together. Turn it off to pull a face or
  an island away from the seam it was sewn to.

The texture behind the UVs is the **Preview Look** material of the faces being edited.
Set one by hand in the **Texture** field to use something else. With neither, the panel
falls back to a grid, loaded from:

```
Packages/com.andreleandrodev.mesheshub/Editor/Textures/UvGrid.png
```

Drop a UV checker there to have it used. Wrap mode **Repeat**, so it tiles across the
squares around the 0 to 1 one the way it will on the mesh. Without that file a plain
checker is generated in code instead.

_Written as the features land._

## License

MIT (c) Andre Leandro
