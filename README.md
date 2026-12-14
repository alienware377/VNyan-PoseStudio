# VNyan Pose Studio

![Pose Studio](docs/pose-studio.png)

[![Latest Release](https://img.shields.io/github/v/release/alienware377/VNyan-PoseStudio?label=download&color=brightgreen)](https://github.com/alienware377/VNyan-PoseStudio/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

**A free VNyan plugin for building toggles, poses and looping dances for your VRM VTuber avatar, right inside VNyan. No Unity, no keyframe editor skills needed.**

- Toggle poses, outfits and expressions with a click or a hotkey.
- Looping animations from a wave or a keyframe timeline, with 2-bone IK so feet stay planted.
- Import MMD `.vmd`, BVH and VRMA animations, and share pose sets with friends.
- Comes with a **Hip Sway Dance** that fits itself to your avatar.

> **PhysBones and Jiggle Physics have moved.** They used to ship in this repo together with Pose
> Studio. From v2.5.0 they have their own home:
> **[VNyan-PhysBones-JigglePhysics](https://github.com/alienware377/VNyan-PhysBones-JigglePhysics)**.
> This repo is now just Pose Studio. Already have all three installed? Nothing changes for you:
> each installer only updates its own plugins.

> **New in v2.12.0:** **Favourites**: press the star on a pose to put it in a row of big one-click
> buttons at the top of the window, with an optional small floating Favourites window. There are
> also **Back up** and **Restore** buttons for your saved settings. (v2.11.0 added **Props**, a
> window that opens where you left it and easier to read dropdowns; v2.10.0 added one-click
> updates from the green **Update** badge.)

---

## Install: one click

> The prebuilt files in `dist/` load on VNyan's Unity 2022.3 runtime. You don't need Unity or a compiler.

1. Download the latest release zip (or clone this repository) and unzip it anywhere.
2. Fully close VNyan (check the system tray), then double-click **`install.bat`**.
3. The installer **looks for VNyan by itself** (a VNyan that's open, the log VNyan keeps from
   the last time it ran, your Steam libraries, and the itch app) and asks you to confirm what it
   found. If it can't find VNyan, or you say no, it asks you to **open your VNyan folder**: the
   one with `VNyan.exe` inside. VNyan has no installer of its own, so it can live anywhere, and the
   installer never assumes a location for you.
4. Admin rights are requested **only if your VNyan folder is write-protected**. A VNyan you
   unzipped yourself never sees a UAC prompt.
5. Updating from v1.x? The installer retires the old `JayoPoseStudio` files automatically so both
   versions can't load at once. Your settings carry over.
6. Launch VNyan and open the **Plugins** window. You should see **Pose Studio**.

> Installing from a script? `powershell -ExecutionPolicy Bypass -File install.ps1 -Target "D:\Apps\VNyan" -Yes`
> installs without prompting. It still asks Windows for admin rights if that folder is
> write-protected, and stops if VNyan is open. `-ListFound` just prints the VNyan folders the
> search finds.

### If the Plugins panel is empty after installing

Two causes account for almost every case, in order of likelihood:

1. **"Allow Third Party Plugins" is turned off.**
   In VNyan go to **Settings > Misc > Allow Third Party Plugins** and make sure it's **enabled**.
   When it's off VNyan loads no plugins at all and logs nothing, so the panel is silently empty.

2. **You have more than one VNyan and launched the other one.**
   The plugin went into one folder but a different VNyan.exe is running. VNyan's log
   (`%APPDATA%\..\LocalLow\Suvidriel\VNyan\Player.log`) names the copy that launched in its first
   lines. Install into that copy and restart.

If neither applies, run **`TROUBLESHOOT.bat`**. It writes a `VNyan_Diagnostics_Report.txt` with
file placement, Windows download-block status, Unity runtime versus bundle version, and the VNyan
path in use. If it comes back clean and the panel is still empty, it's almost certainly cause 1.

---

## Pose Studio

Build **toggles** and **looping animations** from bone, mesh and blendshape offsets, entirely
inside VNyan. Every entry is a named **item** (a set of transform offsets and blendshape targets).
The two types differ only in how they're driven:

- **Toggle:** holds the pose on or off, easing in and out over *Fade Time*.
- **Animation:** loops the pose with a wave (`sine`, `triangle` or `pulse`) at *Anim Speed*
  cycles per second, or plays a **keyframe timeline** for multi-step motions (up to 240
  keyframes, each with its own full pose).

### Window walkthrough

Click a section heading to fold it open or shut; Pose Studio remembers which ones you left open.
Every option has a small blue **?**: press it for a short explanation, press it again to close it.
The global **On** switch for all of Pose Studio sits in the title bar, next to the X.

The window is about three quarters of your screen tall at most. When the list does not fit, it scrolls:
use the slim bar at the right edge or the mouse wheel anywhere over the window. Drag the small grip at the
bottom edge to make the window taller or shorter; Pose Studio remembers the height. The side lists, the bone
and shape lists and the small Favourites window follow the same rule.

The window opens where you last left it (or at a free spot the first time) and stays on screen.
Dropdown lists use larger, easier to read rows.

The **Item** box opens your list of poses, sorted into folders. Click a pose to edit it, or
right-click it to turn it on or off without opening it. See [Folders and sets](#folders-and-sets).

1. **+ Toggle / + Animation** create a new item. **Remove** deletes the selected one.
2. **Name** renames the selected item.
3. **Hotkey:** an optional key combo (e.g. `F8`, `Ctrl+Shift+E`) that works even when VNyan isn't the window in front.
4. **Activate** turns it on or off live. **Animate on a loop** switches between the two types.
5. **Wave / Anim Speed / Fade Time:** waveform, speed, and ease in/out time. **When off, play**,
   **Play once**, **Turn on with...** and **Important meshes...** link items together, see
   [Linking items](#linking-items).
6. **Keyframe timeline:** tick *Use keyframe timeline* to swap the wave for your own sequence of
   poses. Add and remove keyframes; each has its own bone, mesh and blendshape offsets and a
   transition time. A skinned mesh carried by one bone of its own (a sword, a prop) is moved and
   sized through that bone; one that shares bones with other meshes is left alone and the log
   says so. **Loop from** picks the key the loop goes back to, so the keys before it play
   once as a lead-in.
7. **Blendshape trigger:** tick *Drive strength from a blendshape* and pick a source shape (e.g.
   face-tracked `MouthOpen`). The source's 0 to 100% drives the item's strength. **Curve** shapes
   the response (1 = linear, above 1 eases in, below 1 eases out). **Strength %** scales the result.
8. **Add Bone / Add Mesh** open the model tree; pick any bone or mesh object, tick Position /
   Rotation / Scale and dial the X/Y/Z sliders. **Remove** drops it.
9. **Hide Mesh** opens the mesh list with a tick box per mesh; ticked meshes are **hidden while
   the item is on** and come back when it turns off. Great for swapping clothes or accessories.
   **Show / Hide Mesh by Key...** flips a mesh at an exact keyframe, for example a sword that
   swaps from its sheath to the hand.
10. **Add Blendshape** opens the same browser in shape mode, including your avatar's **VRM
    expressions** (Joy, A, Blink and so on). Set **Blend Wt** anywhere from **-1000% to +1000%**,
    so you can exaggerate a shape or run it backwards. **Remove** drops it. **+ Material Look...**
    adds a look (a change of colours, textures or shader) recorded in
    [Material Studio](https://github.com/alienware377/VNyan-Material-Studio). It needs a Material
    Studio newer than v1.1.1.
11. **Fit to this model** (keyframe animations): **Arms Out**, **Arms Up**, **Arms Fwd**,
    **Feet Apart**, **Feet Fwd** and **Hips Up** move where the animation puts the hands, feet and
    hips, so a dance made on another body fits yours without editing keyframes. Saved per animation.
12. **IK goals:** 2-bone IK goals (legs, arms) that pin hands or feet in place after the pose is
    applied. See [IK](#inverse-kinematics-ik) below.
13. **Import Animation...** loads an animation from another tool and turns it into a keyframe
    item (see [below](#importing-animations)).
14. **Export Poses... / Import Poses...** share toggles and animations (see [below](#sharing-poses-export-and-import)).
15. **Open Timeline Editor** opens a timeline for the selected keyframe item: draggable keys, a
    playhead you can scrub, zoom and pan, retiming by dragging, easing per segment, lanes per group
    (bones, meshes, blendshapes), capture-into-key with masking, and key copy/paste.
16. **Idle animation (auto-play when tracking is lost):** tick this on one item and it plays by
    itself once your head has been still for the **Idle Wait (s)** time (15 s by default, 5 to
    120 s), then blends out the moment you move again.
17. **Reload / Save / Close**, and **Restore unsaved** (see below).

### Folders and sets

- **Groups** are folders for a long list. A pose can sit in several folders, and folders never
  change how a pose plays. Exported poses take their folders along.
- **Only one at a time** makes sets of poses, such as outfits or hair styles, where turning one on
  turns the others in its set off. **Suggest sets (outfits)...** proposes sets from poses that hide
  mostly the same meshes; nothing changes until you pick one.
  With **Switching one off brings back the one it replaced** ticked (the default), turning off
  the pose that is on puts back the one it switched off, so an outfit never ends up with every
  garment showing. Untick it for sets where having none on is fine.

### Linking items

- **When off, play:** another item that starts when this one is turned off, for example putting a
  sword away. The body keeps the last pose until the other one has faded in.
- **Blend into it over the last key's time:** normally the next item fades in over its own Fade
  Time while this one fades out. With this ticked, the handover takes this item's last keyframe
  time and ease instead, and the next item stands on its first keyframe until it is fully in, so
  the last pose glides into the next item's first pose just like two keyframes. Then it plays on.
- **Play once, then switch off** (animations): plays from the first key to the last and stops.
- **Turn on with...:** this item is on by itself while all the items you tick are on, and fades along
  with them. Its own Activate box stays as you set it.
- **Important meshes...** (animations): marks meshes the animation needs to be seen. When it turns
  on, toggles that hide one of them are turned off. Turn such a toggle on again by hand and it
  stays on. Toggles that are on only through *Turn on with* or that follow a blendshape are left
  alone, and the status line names them.

### One animation at a time, Stop all

By default several animations can play together (a dance and a tail wag, say). **One animation
at a time** (the button under Export / Import Poses) changes that: turning an animation on, by
its box, hotkey, the list menu or a node graph, takes over from the animations that were on. They
hold their pose and give way exactly as the new one comes in, so the body never drops back to its
rest pose in between. Toggles are never switched off, and an animation that is taken over does
not start its *When off, play* item.

**Stop all animations** fades out every animation that is on, each over its own Fade Time.
Toggles stay as they are.

### Favourites

Put the poses you switch on and off all the time one click away. Press the **star** on a pose
to add it: the **Add to favourites** row under the Name box, or the star at the end of a row in
the pose list. Up to 12 favourites show as big buttons in a row at the top of the window (three
to a row, wrapping onto more rows). A button turns its pose on or off with the pose's own fade,
exactly like its hotkey, and lights up green while the pose is on (a darker green when it is on
through *Turn on with*). A pose that follows a blendshape is greyed out, since its switch does
nothing.

**Favourites window: On** (the button under Stop all animations) opens a small floating window with
just those buttons, so you can keep it on screen with the main window closed. Drag it where you
like; its place is remembered. The window's X turns it off again.

The list is saved with **Save** as `settings.favourites` in `posestudio.json`, a plain list of pose
names, and `settings.favMini` is the Favourites window switch. Files without them load as no
favourites. Renaming a pose keeps its star, and removing a pose takes it out of the list.

### Node graphs (channel point redeems and more)

A VNyan node graph can switch items with a **Call Trigger** node:

| Trigger name | What it does |
|---|---|
| `PoseStudio:Play:<item name>` | Turns the item on. If it is a *Play once* animation that is still running, it plays again right after, once per extra Play (up to 10 waiting) |
| `PoseStudio:On:<item name>` | Turns the item on, leaves it alone if it already is |
| `PoseStudio:Off:<item name>` | Turns the item off (`Stop` works too) |
| `PoseStudio:Toggle:<item name>` | Flips it, like its hotkey |
| `PoseStudio:StopAll` | Fades out every animation that is on (toggles stay). Handy right before a graph plays a VNyan animation |
| `PoseStudio:OneAnimation:On` | Sets *One animation at a time* (also `:Off` and `:Toggle`) |

The item name can also go in the node's first text field, with the trigger named just
`PoseStudio:Play` (and so on). Names are matched exactly first, then ignoring upper and lower
case. A trigger works like the hotkey, so *Only one at a time* sets and important meshes apply.
For a redeem that plays a move once per redeem, tick **Play once** on the animation and call
`PoseStudio:Play:<item name>` from the redeem's graph.

### Updating

When a newer release is out, a green **Update vX** badge shows next to the window's close button.
Click it and choose **Install update**: Pose Studio downloads the zip from the release, checks it,
and a small helper copies the new files in when you close VNyan (Windows asks for permission once if
VNyan is in Program Files). The badge then reads *Restart VNyan to finish*. **What's new** opens the
release page, and running `install.bat` from the zip still works as before. The update replaces the
plugin's DLL and `.vnobj`; the `builtin` folder is only changed by `install.bat`.

### Restore unsaved

Pose Studio keeps a spare copy of changes you haven't saved yet: a minute after you stop editing,
when you close its windows, before Reload, and when VNyan closes. It's written in the background,
so VNyan keeps running smoothly while it happens. It goes to a separate file,
`posestudio.unsaved.json`, and never touches your real settings. If VNyan closed before you
pressed Save, a **Restore unsaved** button shows up between Reload and Save the next time; it also
undoes an accidental Reload. The copy it offers is set aside, so clicking around first can't
replace it. Press **Save** afterwards to keep what you restored.

### Back up and Restore

The small **Back up** and **Restore** buttons on the bottom row copy `posestudio.json` into
`PluginBackups\PoseStudio` (the newest 20 are kept). Back up copies the saved file, so press Save
first if you want your latest edits in it. Restore lists the newest 10; the chosen one is put in
place the next time VNyan starts.

### The bundled Hip Sway Dance

A 25 second dance ships with Pose Studio and appears in your list switched off until you try it.
It measures your avatar when it binds and scales itself to your body, and the **Fit to this
model** sliders fine-tune it. It's offered once: if you delete or rename it, it stays that way.

### Importing animations

**Import Animation...** loads a motion file, maps its bones onto your avatar's humanoid rig, and
creates a keyframe animation item (MMD and BVH resampled to 30 fps, VRMA and FBX at the file's own
frame rate up to 60 fps). Supported:

- **MMD `.vmd`:** Japanese bone names (センター, 上半身, 左腕, fingers, legs and so on) map to VRM
  humanoid bones through a built-in table, and **morphs map to blendshapes** by name. Because MMD's
  axes vary, importing a `.vmd` opens a live **adjustment dialog**: the animation plays on your
  avatar while you try orientation **presets (A to E)**, **Mirror L/R**, **Face 180°** and
  **Lay flat (±90°)** until it looks right, then **Keep this** or **Cancel**.
- **BVH:** Mixamo, Rokoko and Blender joints (handles `mixamorig:` prefixes and common aliases).
- **VRMA / `.glb` / `.gltf`:** reads the VRM animation humanoid map and the file's own rest pose,
  so files exported from Blender (whose bones point every which way) play the right way round.
  **Expressions come along too:** preset ones (happy, aa, blink...) play your avatar's VRM clips
  (Joy, A, Blink...), custom ones play the clip or blendshape with the same name. Expressions
  your avatar lacks are still added and named in the status line, so you can point them elsewhere.
- **FBX (binary or ASCII, FBX 2011 and newer):** every take in the file becomes its own item.
  Nodes are evaluated the way Blender and the FBX SDK do it (rotation order, pre/post rotation,
  pivots, scale, any unit or axis setting), the rest pose comes from the bind pose or the skin, and
  animated face blendshapes come along when your avatar has shapes of the same name. Body bones are
  found by your avatar's own bone names (an FBX of the same model), by name in any common style
  (Mixamo, Blender/Rigify, Unreal, VRoid, 3ds Max, Source, DAZ, MMD) and, when the names say
  nothing at all ("Bone.012"), by the skeleton's shape. Other animated bones (jaw, brows, hair,
  tails) move too when your avatar has a bone with the same name.

VRMA and FBX motion is carried over as each bone's turn away from the file's rest pose, so the
two rigs' bone axes never have to match. Arms, legs, hands and fingers then copy the file's bone
directions, so an A-pose file plays right on a T-pose avatar (and the other way round), and
longer or shorter limbs still point where the file's do. Hips movement is scaled to your
avatar's leg length. These items play from your avatar's rest pose rather than on top of
tracking (**Transform > Fix axes > Start** switches that).

If an animation still comes in sideways, mirrored or upside down, open **Transform > Fix axes**:
**Swap** exchanges two axes and **Invert** flips one, for every bone of the item at once, while
it plays. **Reset** puts them back. The setting is saved with the item.

Only bones your rig actually has are driven; the status line says how many bones and morphs
mapped. Then **Save**, and **Activate** to play.

### Missing names

An animation or pose made on another model often names bones and blendshapes yours does not
have (`Eyelid_ClosedL` where your face has `eyeBlinkLeft`, `Eyebrow_L` where your rig has
`Brow.L`). **Missing names** beside Import Animation lists them for the selected item, with the
count on the button. Each one shows the closest name your model has and how alike they are:
**Use** takes it, **Pick...** opens your model's bone or blendshape list to choose one yourself
(VRM expression clips included), and **Undo** puts the old name back. **Auto-match** swaps every
close match at once, each of your bones and shapes used once.

Matching reads names the way people write them: camelCase, `_L` / `.L` / `Left`, VRoid `Fcl_`
names, ARKit names, VRChat visemes, Mixamo and Blender prefixes and the common MMD morphs, and
treats words like blink and close, sorrow and sad, or eyebrow and brow as the same. **Careful**
only takes close names, **Loose** also takes weaker guesses. With **Auto-match after an import**
on (the default), imported animations and pose files are matched straight away and the status
line says how many names were swapped and how many are left.

### Sharing poses (export and import)

- **Export Poses...** opens a checklist of your items. Tick the ones to share, then export a
  `.json` (same layout as `posestudio.json`, just the chosen items).
- **Import Poses...** picks a shared `.json`. Items are **added** to yours. If a name already
  exists, you choose **Overwrite same-named**, **Keep both (rename imported)** or **Skip
  same-named**, so an import never quietly replaces your own work.

> **Physics and Pose Studio dances:** Pose Studio applies its pose early in the frame, before
> physics, so spring and jiggle bones (VRM SpringBone,
> [PhysBones and Jiggle Physics](https://github.com/alienware377/VNyan-PhysBones-JigglePhysics))
> react to a Pose Studio animation the same way they react to tracked motion.

### Configuring (`posestudio.json`)

Saved to `%USERPROFILE%\AppData\LocalLow\Suvidriel\VNyan\posestudio.json`, no admin needed. If
the file changes on disk while VNyan runs, Pose Studio reloads it within a second.

| Field (per item) | Meaning |
|------------------|---------|
| `name` | Label in the dropdown |
| `type` | `"toggle"` or `"animation"` |
| `active` | On/off state |
| `blendTime` | Ease time in seconds |
| `speed` | Animation cycles per second |
| `waveform` | `"sine"`, `"triangle"` or `"pulse"` |
| `useKeyframes` | `true` to use the keyframe timeline instead of a wave |
| `keyframes[]` | `{ seconds, channels[] }`: each keyframe has a duration and a pose per target. A transform channel may carry `quat` `[x,y,z,w]`, which overrides its euler `rotation` (blended smoothly between keyframes). A channel `id` of `ik:<GoalName>` animates that IK goal's target as an offset per keyframe. |
| `fit[]` | Fit to this model offsets per body group (`Hands`, `Feet`, `Hips`) |
| `useTrigger` | `true` to drive strength from a blendshape |
| `triggerMesh` | Source mesh name (empty = any mesh) |
| `triggerShape` | Source blendshape name |
| `triggerCurve` | Response exponent (1 = linear) |
| `triggerScale` | Overall output strength % |
| `hotkey` | Key combo string, e.g. `"F8"` or `"Ctrl+Shift+E"` (empty = no hotkey) |
| `bones[]` | `{ bone, usePosition, useRotation, useScale, position[3], rotation[3], scale[3] }` |
| `meshes[]` | `{ mesh, usePosition, useRotation, useScale, position[3], rotation[3], scale[3] }` |
| `blendshapes[]` | `{ mesh, shape, weight }` (empty `mesh` searches every mesh) |
| `hideMeshes[]` | Mesh names to hide while the item is on; shown again when it turns off |
| `visMeshes[]` | `{ mesh, state }`: meshes the item shows or hides (`"show"`, `"hide"` or empty). A keyframe may carry its own `vis[]` list to flip them when it is reached; the mesh must be listed here too |
| `loopStart` | On a keyframe: the loop goes back to this key instead of the first |
| `offPlay` | Name of the item that starts when this one is turned off |
| `playOnce` | `true` = the animation stops on its last key and turns itself off |
| `onWith[]`, `onWithMode` | Names of items that turn this one on while all are on; strength is the weakest (`"min"`) or all multiplied (`"product"`) |
| `importantMeshes[]` | Animations: meshes that must be seen; toggles hiding them are turned off |
| `ikGoals[]` | 2-bone IK goals; see [IK](#inverse-kinematics-ik) |
| `idleAnim` | `true` = play this item by itself once head tracking goes still (only one item should have it) |

Beside `items`, `groups` holds the folders and `switchSets` the *Only one at a time* sets.

Global `settings`: `idleDelay` (seconds of stillness before the idle item takes over, default
`15`, the *Idle Wait (s)* slider), `idleMotionThreshold` (degrees of head motion per frame that
still count as "you're there", default `0.02`) and `bundledOffered` (bundled animations already
offered once).

Bone and mesh names accept Unity humanoid names (`Head`, `LeftHand`, ...) or the model's own names.

### Props

An item can show **VNyan prop files** (`.vnprop`, the files VNyan's own Props panel loads) while it
is on: a hat, glasses, a beard, something held in a hand. Open the **Props** section of the item:

- **+ Prop File...** picks a `.vnprop` file. It starts on the **Head** bone exactly as it was built.
- **Bone** is the bone the prop sits on and moves with (Head for hats and glasses, a hand for
  something held). Humanoid names and the model's own bone names both work.
- **Move / Turn / Size** move, turn and size it from where it was built: metres (X to the side,
  Y up, Z forward), degrees, and a size multiplier. **Reset Offsets** puts it back as built.
  **Remove Prop** takes it out of the item.
- **Retry File** tries the file again, for example after a missing file was put back. A file that
  changed needs a new file name, because each file is read once per VNyan run.

Pose Studio loads the props itself and saves them with the item, so they come back after a
restart and after an avatar reload, and they follow the item's switch, its hotkey and node graph
triggers. A prop that is also loaded in VNyan's Props panel is shared, not loaded twice. Material
Studio looks in the same item switch together with it, so one toggle can change an outfit and add
its props.

### Inverse kinematics (IK)

Each animation item can carry **2-bone IK goals** that run after the pose is applied. A goal pins
a hand or foot to a target in a chosen space, so limbs stay planted even while the body sways or
turns.

#### Adding an IK goal

In the Pose Studio window, open **Inverse kinematics (IK)** and click **Add IK Goal**. Fill in:

| Field | Meaning |
|-------|---------|
| **Upper / Lower / End** | The three bones of the limb (e.g. `LeftUpperLeg` / `LeftLowerLeg` / `LeftFoot`) |
| **Space** | What the target is measured against: `root` (avatar root), `world`, or any bone name (e.g. `Chest`) |
| **Capture** | *bind (rest pose)* pins where the hand or foot is when the avatar loads (good for feet, centred under the body); *play (first frame)* pins wherever it lands once the pose has run (good for hands already in a pose) |
| **Hold end rotation** | Also lock the end bone's angle (sole stays flat, hand angle kept) |
| **Weight** | 0 to 1 blend of the IK result over the plain pose |
| **Enable** | Turn this goal on or off without removing it |

After editing goals, click **Reload** to capture and apply them again.

Foot goals bend the knee forward, toward the way the pinned foot points (never backwards, even
when the foot is turned back for a kneel). That keeps knees from bending sideways or crossing on
avatars whose legs stand perfectly straight.

#### In `posestudio.json`

```json
"ikGoals": [
  {
    "enabled": true,
    "name": "LeftLeg",
    "upper": "LeftUpperLeg",
    "lower": "LeftLowerLeg",
    "end": "LeftFoot",
    "space": "root",
    "captureMode": "bind",
    "holdRotation": true,
    "weight": 1.0,
    "capture": true,
    "position": [0, 0, 0],
    "rotation": [0, 0, 0]
  }
]
```

`captureMode` is `"bind"` or `"play"`. Set `capture: false` and give an explicit
`position`/`rotation` to pin to a fixed point instead.

### Notes

- While on, a toggle **holds** the bones and meshes it uses at (rest + offset), which pauses the
  avatar's idle animation on those bones only. Pick just what you mean to move.
- Position offsets are in body terms (x to the side, y up, z forward), also on avatars whose
  skeleton isn't lined up with the body, so a hip dip always goes down. Rotations are local; very
  large rotations on humanoid bones can look odd.
- Hotkeys work everywhere (even when VNyan isn't in front) through Windows' `GetAsyncKeyState`.
- Blendshapes are applied after VNyan's own face update, so VNyan doesn't paint over them and
  tracking still shows underneath.
- Runs alongside PhysBones, Jiggle Physics and VRM spring bones; they're independent.

---

## Rebuild from source

The prebuilt `dist/` files should load on any VNyan with Unity 2022.3. If they don't (check
VNyan's log for a bundle version error), you can rebuild against your own VNyan and Unity.

### DLL only (no Unity needed)

Run this from the repo root (the `.rsp` file uses paths relative to it):

```
csc.exe -noconfig @build/build_posestudio.rsp
```

The `.rsp` takes its references from `VNyan_Data\Managed` inside a VNyan folder, written as
`C:\Program Files\VNyan` in the file. Change those paths to point at your own VNyan folder.
It uses the .NET Framework `csc.exe` that comes with Windows (C# 5). The DLL **must** stay
named `PoseStudio.dll`: the bundle finds its scripts by assembly name.

### `.vnobj` bundle (needs Unity 2022.3.x)

```
Unity.exe -batchmode -quit -nographics -projectPath "<repo>\_unitybuild" -executeMethod PoseStudioBuild.Build
```

> **Important:** VNyan loads the autostart prefab by the addressable name `vnyanitem`. The build
> script sets it for you. If you rebuild by hand and the plugin button never shows up, check that
> the bundle's addressable name is `vnyanitem` (not the prefab's path).

After rebuilding, copy the new DLL and `.vnobj` into `dist/PoseStudio/` before running the installer.

---

## Credits

Pose Studio was originally named `JayoPoseStudio`. It was renamed in v2.0.0 out of respect for
[Jayo](https://github.com/jayo-exe)'s brand; the originals that inspired this project are his.

MIT licensed, see [LICENSE](LICENSE).
