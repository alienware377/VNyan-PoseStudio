using System.Collections.Generic;

namespace PoseStudio
{
    // Every "?" explanation in the plugin, in one table. The key is the name of the control the
    // chip sits on (a GameObject name); a key ending in * matches every name that starts with
    // the text before it. To explain a new control, add one line here: the chip shows up by itself.
    // Keep the words plain and short: what it does, and when you would use it.
    static class PoseHelpTexts
    {
        public static readonly string[][] TABLE =
        {
            // ----- header and footer -----
            new[] { "Toggle_Enabled", "The master switch for all of Pose Studio. Off puts your model back to normal and nothing plays. Your items and settings are kept. Press Save to remember the switch." },
            new[] { "Button_UpdateAvailable", "A newer Pose Studio has been released. Press it to open the download page." },
            new[] { "Button_Reload", "Loads the saved file again and drops changes you have not saved. If there was unsaved work, a Restore unsaved button appears so you can bring it back." },
            new[] { "Button_Save", "Writes your items, groups and settings to the file. Until you press it, changes only live in this session (a safety copy is also kept)." },
            new[] { "Button_RestoreUnsaved", "Brings back the unsaved work that was kept safe before a reload, a change to the file on disk, or a restart. Press Save afterwards to keep it." },

            new[] { "Btn_Backup", "Copies your saved Pose Studio settings into a backup folder, so you can go back to them later. Press Save first if you want your latest changes in the backup. Works together with: Restore (brings a backup back)." },
            new[] { "Btn_Restore", "Lists your newest backups. Pick one and it replaces your Pose Studio settings the next time VNyan starts. Works together with: Back up (makes the backups). Back up your current settings first if you may want them again." },

            // ----- the sections of the main window -----
            new[] { "Hdr_Poses", "Your list of poses. Pick the pose to edit in the Item box, make a new one with + Toggle or + Animation, or remove the one shown. Everything below edits the pose shown here. Works together with: This pose (its name and switches)." },
            new[] { "Hdr_Files", "Bring poses in and out: import a motion file as a new animation, fix the bone and shape names your model does not have, or share poses as a file. Nothing changes on your model until you switch a pose on. Works together with: Your poses (new items show up in the list)." },
            new[] { "Hdr_Playback", "Buttons that act on all poses at once: stop every running animation, make animations take turns, or show a small floating window with your favourite poses. Works together with: This pose (its star puts a pose in the favourites)." },
            new[] { "Hdr_ThisPose", "The basics of the pose shown in Your poses: its name, a star to make it a favourite, a hotkey, and the switches that turn it on, make it loop, or play it while tracking is lost. Works together with: How it plays (speed and fade)." },
            new[] { "Hdr_HowPlays", "How the pose moves: let a blendshape decide how strong it is, pick the wave shape and speed of a loop, and the fade time when it turns on or off. Works together with: This pose (Animate on a loop must be on for the wave and speed to show)." },
            new[] { "Hdr_Links", "Poses that start or follow each other: play another pose when this one turns off, switch this one on by itself when other poses are on, and mark the meshes (an outfit, say) it needs. Works together with: Only one at a time (sets of outfits)." },
            new[] { "Fav_Btn", "A favourite pose. Press it to turn that pose on or off with its normal fade, the same as its hotkey. Green: the pose is on. Teal: another pose's rule has it on. Grey: a blendshape decides it, so the button does nothing. Works together with: the star in This pose (adds poses here)." },
            new[] { "PoseStudioFavourites", "A small floating window with just your favourite pose buttons, so you can keep them on screen with the main window closed. Drag it by the title. Its X turns it off, the same as Favourites window: Off. Works together with: the star in This pose (adds poses here)." },

            // ----- the item list -----
            new[] { "Dropdown_Item", "The item you are editing. Press it to open your group list, then click a pose to edit it. Right-click a pose in that list to turn it on or off without opening it." },
            new[] { "Tree_Panel", "Your groups and poses. Click a group to open or shut it (the number is how many poses it holds). Click a pose to edit it, or right-click it to turn it on or off. Poses in no group are listed at the bottom. The star at the end of a row adds that pose to your favourites. Click anywhere else to close the list." },
            new[] { "Tree_MenuToggle", "Turns this pose on or off right now, like its Activate box, without opening it. It is greyed out while a blendshape decides how strongly the pose shows." },
            new[] { "Button_FavStar", "Adds the item shown to your favourites, or takes it out again. Favourites show as big one-click buttons at the top of this window (12 at most), and in the small Favourites window if you turn that on. A button lights up while its item is on. Press Save to keep the list." },
            new[] { "Button_FavWindow", "On: a small Favourites window with just your favourite buttons floats on screen, even while this window is closed. Drag it where you like, it remembers its place. Off: the buttons only show at the top of this window. Press Save to keep the switch." },
            new[] { "Button_NewToggle", "Makes a new toggle: a pose or look that you switch on and off, with a smooth fade in between." },
            new[] { "Button_NewAnim", "Makes a new animation: a pose that moves back and forth on its own while it is switched on." },
            new[] { "Button_RemoveItem", "Removes the item shown from the list. The saved file only changes when you press Save, so Reload brings it back until then." },
            new[] { "Button_ImportAnim", "Brings in a motion file (.vmd, .bvh, .vrma, .glb or .fbx) as a new animation. An .fbx with several takes gives one animation per take. A .vmd opens a small window where you check it faces the right way." },
            new[] { "Button_StopAll", "Fades out every animation that is on, each over its own Fade Time. Toggles stay as they are, and When off, play items do not start. A node graph can do the same with a Call Trigger node named PoseStudio:StopAll, for example right before it plays a VNyan animation." },
            new[] { "Button_OneAnim", "On: turning an animation on (its box, hotkey, the list menu or a node graph) takes over from the animations that were on. They hold their pose and give way as the new one comes in. Toggles are never switched off. Off (the default): several animations can play together. A node graph can set it with PoseStudio:OneAnimation:On, :Off or :Toggle." },
            new[] { "Button_FixMissing", "Lists the bones and blendshapes this item names that your model does not have, for example from an animation made on another model. Swap each one to one your model has: take the suggested name, pick one yourself, or let Auto-match do them all. The number is how many are missing." },
            new[] { "Button_ExportPoses", "Saves the items you tick into one file you can keep or share. Groups that hold them go along." },
            new[] { "Button_ImportPoses", "Loads items from a file made with Export Poses. If a name is already used, you choose to overwrite, keep both or skip." },

            // ----- groups -----
            new[] { "Hdr_Groups", "Groups for a long list. A pose can sit in several groups. Groups only tidy the list, they never change how a pose plays." },
            new[] { "Grp_Name", "The name of the current group. Type a new name and press Enter. The arrows beside it step through your groups." },
            new[] { "Grp_Prev", "Shows the previous group. The name box, Pick poses and +/- this pose then work on that group." },
            new[] { "Grp_Next", "Shows the next group. The name box, Pick poses and +/- this pose then work on that group." },
            new[] { "Grp_New", "Makes a new empty group and opens the pose picker so you can tick what goes in it." },
            new[] { "Grp_Delete", "Deletes the current group. The poses inside it stay in your list." },
            new[] { "Grp_Pick", "Opens a side list where you tick the poses that belong in this group." },
            new[] { "Grp_AddThis", "Puts the pose shown in the window into this group, or takes it out if it is already there." },
            new[] { "Grp_Picker", "Tick the poses that belong in the current group. Changes show at once; press Save in the main window to keep them." },
            new[] { "Grp_Find", "Type part of a name to show only the poses that match." },
            new[] { "Grp_TickAll", "Ticks every pose that is listed right now, so a Find filter limits it." },
            new[] { "Grp_UntickAll", "Unticks every pose that is listed right now." },
            new[] { "Grp_PickDone", "Closes this list. Your ticks stay; press Save in the main window to keep them in the file." },

            // ----- only one at a time -----
            new[] { "Hdr_Switch", "Sets of poses where only one stays on, such as outfits or hair styles. Turning one on turns the others in its set off. Turning one off brings nothing back. A pose can be in several sets." },
            new[] { "Sw_Name", "The name of the current set. Type a new name and press Enter. The arrows beside it step through your sets." },
            new[] { "Sw_Prev", "Shows the previous set. The name box, Pick poses and +/- this pose then work on that set." },
            new[] { "Sw_Next", "Shows the next set. The name box, Pick poses and +/- this pose then work on that set." },
            new[] { "Sw_New", "Makes a new empty set and opens the pose picker so you can tick what belongs in it." },
            new[] { "Sw_Delete", "Deletes the current set. Its poses stay in your list and keep their on or off state. Press Save to keep this." },
            new[] { "Sw_Pick", "Opens a side list where you tick the poses that belong in this set. A star marks a pose that also moves bones or shapes: when it is switched off, all of that goes off with it." },
            new[] { "Sw_AddThis", "Puts the pose shown in the window into this set, or takes it out if it is already there." },
            new[] { "Sw_GoBack", "When ticked, switching off the pose that is on brings back the one it replaced, so an outfit set never ends with nothing on. Turn off a sub-outfit and the outfit you had before comes back. Untick it for sets where none on is fine, like extra hair pieces." },
            new[] { "Sw_Suggest", "Looks for outfits: several poses that each hide mostly the same meshes. It only proposes. Nothing changes until you click one, and you can still edit the set afterwards." },
            new[] { "Sw_Picker", "Tick the poses that belong in the current set. Only one of them stays on at a time. A star marks a pose that also moves bones or shapes, and (on) marks one that is on now. Changes show at once; press Save in the main window to keep them." },
            new[] { "Sw_Picker_suggest", "Suggested sets. Click one to make it a set, then tidy it in the picker that opens. Nothing is kept until you press Save in the main window." },
            new[] { "Sw_Picker_rule", "Tick the items that must all be on before the shown item turns on by itself. Changes show at once; press Save in the main window to keep them." },
            new[] { "Sw_Find", "Type part of a name to show only the poses that match." },
            new[] { "Sw_TickAll", "Ticks every pose that is listed right now, so a Find filter limits it." },
            new[] { "Sw_UntickAll", "Unticks every pose that is listed right now." },
            new[] { "Sw_PickDone", "Closes this list. Your ticks stay; press Save in the main window to keep them in the file." },

            // ----- the item itself -----
            new[] { "Input_Name", "The name of this item. Type a new name and press Enter. Its groups and hotkey follow the new name." },
            new[] { "Button_AssignHotkey", "Press it, then press the key you want (hold Ctrl, Shift or Alt for a combination). Esc cancels. The key then turns this item on and off, even when VNyan is in the background. A VNyan node graph can do the same with a Call Trigger node named PoseStudio:Play:<item name> (also On, Off and Toggle), for example from a channel point redeem." },
            new[] { "Button_ClearHotkey", "Removes the hotkey from this item." },
            new[] { "Toggle_Active", "Turns this item on or off right now. Its hotkey does the same. If the item is in an Only one at a time set, turning it on turns the others in that set off. It has no effect while a blendshape decides how strongly the item shows." },
            new[] { "Toggle_Anim", "Makes this item an animation that moves back and forth on a loop, instead of a pose you hold on or off." },
            new[] { "Toggle_IdleAnim", "Plays this animation by itself when your face tracking has stopped moving for a while. Only one item can be the idle animation, and it has to be an animation." },
            new[] { "Slider_idlewait", "How many seconds of no head movement before the idle animation starts. One setting shared by all items, not one per item." },
            new[] { "Toggle_Trigger", "Lets a blendshape (for example your mouth opening) decide how strongly this item shows, instead of switching it on or off. The small arrow at the right folds the rows below away without turning it off." },
            new[] { "Button_PickTrigger", "Choose the blendshape that drives this item. The more it opens, the more the item shows." },
            new[] { "Button_ClearTrigger", "Forgets the chosen blendshape. Until you pick another, the item goes back to its normal on and off." },
            new[] { "Slider_tcurve", "Shapes the response. 1 follows the blendshape straight. Higher waits longer before showing much, lower shows more early on." },
            new[] { "Slider_tscale", "The most strength the item can reach, as a percent. At 100 the blendshape fully open gives the item fully on." },
            new[] { "Dropdown_Wave", "The shape of the back and forth for animations that do not use keyframes: smooth sine, straight triangle, or pulse (half on, half off). Keyframe animations ignore it." },
            new[] { "Slider_speed", "Without keyframes: how many back and forth cycles per second. With keyframes: how fast the whole animation plays (1 is as made, 2 is double speed, 0 stops it)." },
            new[] { "Dropdown_OffPlay", "Another item that starts when this one is turned off, for example putting a sword away. The body keeps this item's last pose until the other one has faded in. Turning this item back on stops the other one." },
            new[] { "Toggle_FollowByKey", "For an item with When off, play: the handover takes this item's last keyframe time and ease instead of the next item's Fade Time, and the next one stands on its first keyframe until it is fully in. So the last pose glides into the next item's first pose like two keyframes, then it plays on." },
            new[] { "Toggle_PlayOnce", "For animations: plays from the first keyframe to the last one, then switches itself off. Off means it loops." },
            new[] { "Button_TurnOnWith", "Link this item to others: while all of them are on, this one turns on by itself, and it goes off again as soon as one of them is off. It fades along with them. Its own on and off box stays as you set it: ticked by hand it simply stays on." },
            new[] { "Dropdown_RuleMode", "How strong it gets while its items fade. Weakest: as strong as the weakest of them. Multiplied: their strengths multiplied, so it comes in later (half and half gives a quarter)." },
            new[] { "Button_ImportantMeshes", "For animations. Pick the meshes this animation needs to be seen, for example a sword. When it is turned on, any toggle that is on and hides one of them is turned off. Turn such a toggle on again by hand and it stays on. A toggle that is on only through its Turn on with rule cannot be turned off this way." },
            new[] { "Slider_blend", "Fade Time: how many seconds the whole item (bones, meshes, blendshapes and looks together) takes to ease in when switched on and out when switched off. It does nothing while a blendshape drives the item." },

            // ----- keyframes -----
            new[] { "Hdr_Keyframes", "Lets an animation move through several poses in turn instead of the simple wave. Each keyframe holds its own pose." },
            new[] { "Toggle_Keyframes", "Plays the animation through your keyframes instead of the wave. While it is on, the Transform and Blendshape sliders edit the chosen key's pose." },
            new[] { "Dropdown_Keyframe", "Pick the keyframe to look at and pose. The number shows how long it takes to reach the next key." },
            new[] { "Button_AddKey", "Adds a keyframe at the end that starts as a copy of the chosen one, then turns keyframes on if they were off." },
            new[] { "Button_RemoveKey", "Removes the chosen keyframe." },
            new[] { "Slider_kfsec", "Seconds it takes to move from this keyframe to the next. The last keyframe loops back to the first." },
            new[] { "Dropdown_LoopFrom", "Where the loop starts again. Keys before it play once as a lead-in each time the item is turned on, for example drawing a sword before breathing in the pose. Play once ignores this." },
            new[] { "Button_Timeline", "Opens the Timeline window, where you see all the keyframes along a strip and can drag them. It needs an animation with keyframes turned on." },

            // ----- transform -----
            new[] { "Hdr_Bone", "Move, turn or resize bones and whole mesh objects (clothes, accessories). Add a target, pick it, then use the sliders. With a keyframe chosen, the sliders edit that key's pose." },
            new[] { "Dropdown_Bone", "The bones and meshes this item moves. [B] marks a bone and [M] a mesh object. The sliders below edit the one you pick." },
            new[] { "Button_AddBone", "Opens your model's bone list. Click a bone to make it part of this item." },
            new[] { "Button_AddMesh", "Opens the list of mesh objects, such as clothes and accessories. Click one to move, turn or resize it with this item." },
            new[] { "Button_RemoveBone", "Takes the chosen bone or mesh out of this item." },
            new[] { "Button_HideMesh", "Opens a list of meshes. Pick the ones to hide while this item is on. They come back when it is off." },
            new[] { "Button_VisMesh", "Opens a list of meshes. Pick the ones this item should show or hide, for example a sword that swaps from its sheath to the hand. Then choose what happens below." },
            new[] { "Dropdown_VisMesh", "The meshes this item shows or hides. Pick one, then choose Show or Hide next to it." },
            new[] { "Dropdown_VisState", "With a keyframe chosen: show or hide the mesh exactly when that key is reached, until another key changes it. Without keyframes: while the item is on. It wins over Hide Mesh and can show a mesh that is hidden on the model." },
            new[] { "Toggle_UsePos", "Position: lets the Pos sliders move the chosen target. Untick it to leave its position alone." },
            new[] { "Toggle_UseRot", "Rotation: lets the Rot sliders turn the chosen target. Untick it to leave its turn alone." },
            new[] { "Toggle_UseScale", "Scale: lets the Scale sliders resize the chosen target. Untick it to leave its size alone." },
            new[] { "Slider_posX", "Moves the target along its own X direction, in metres, away from where it rests. Needs Position ticked. Small steps go a long way." },
            new[] { "Slider_posY", "Moves the target along its own Y direction, in metres, away from where it rests. Needs Position ticked." },
            new[] { "Slider_posZ", "Moves the target along its own Z direction, in metres, away from where it rests. Needs Position ticked." },
            new[] { "Slider_rotX", "Turns the target around its own X axis, in degrees, from its resting turn. Needs Rotation ticked." },
            new[] { "Slider_rotY", "Turns the target around its own Y axis, in degrees, from its resting turn. Needs Rotation ticked." },
            new[] { "Slider_rotZ", "Turns the target around its own Z axis, in degrees, from its resting turn. Needs Rotation ticked." },
            new[] { "Slider_sclX", "Resizes the target along X. 1 is its normal size, 2 is double, 0 flattens it. Needs Scale ticked." },
            new[] { "Slider_sclY", "Resizes the target along Y. 1 is its normal size, 2 is double, 0 flattens it. Needs Scale ticked." },
            new[] { "Slider_sclZ", "Resizes the target along Z. 1 is its normal size, 2 is double, 0 flattens it. Needs Scale ticked." },
            new[] { "Hdr_FixAxes", "For an animation that comes in sideways, mirrored or upside down. Swaps or inverts the axes every bone of this item turns and moves around. Try one button at a time while the item plays." },
            new[] { "Ax_SwapXY", "Swaps the X and Y axes for every bone of this item: a turn around X becomes a turn around Y, and the other way round." },
            new[] { "Ax_SwapYZ", "Swaps the Y and Z axes for every bone of this item." },
            new[] { "Ax_SwapXZ", "Swaps the X and Z axes for every bone of this item." },
            new[] { "Ax_FlipX", "Inverts X for every bone of this item: turns around X go the other way and moves along X go to the other side. Click again to undo." },
            new[] { "Ax_FlipY", "Inverts Y for every bone of this item. Click again to undo." },
            new[] { "Ax_FlipZ", "Inverts Z for every bone of this item. Click again to undo." },
            new[] { "Ax_Reset", "Puts the axes back the way the file has them." },
            new[] { "Ax_FromRest", "Where this item's bone turns start from. Rest pose: from the avatar's T-pose, so a whole-body animation from a file (VRMA, FBX) looks the way it was made, and tracking is ignored on those bones while it plays. On top of tracking: added to whatever tracking and VNyan already do, best for small hand-made moves. New VRMA and FBX imports start on rest pose." },

            // ----- blendshapes and materials -----
            new[] { "Hdr_Blend", "Blendshapes (changes of face or body shape), expression clips and Material Studio looks that this item switches on." },
            new[] { "Dropdown_Blend", "The blendshapes, clips and looks in this item. [VRM] marks an expression clip and [Look] a Material Studio look. The slider below sets the one you pick." },
            new[] { "Button_AddBlend", "Opens the list of blendshapes and expression clips. Click one to add it to this item." },
            new[] { "Button_RemoveBlend", "Takes the chosen blendshape, clip or look out of this item." },
            new[] { "Button_AddLook", "Adds a look recorded in Material Studio (a change of colours, textures or shader) to this item. It fades in and out with the item." },
            new[] { "Slider_weight", "How strongly the chosen blendshape, clip or look is applied when the item is fully on, in percent. 100 is its normal full amount. It can go from minus 1000 to 1000." },

            // ----- inverse kinematics -----
            new[] { "Hdr_Props", "Things like a hat, glasses or a beard that this item puts on your model while it is on. Each one sits on a bone and moves with it. Pose Studio loads the prop files itself, so they come back after a restart. Works together with Material Studio looks in the same item, so one switch changes the outfit and its props." },
            new[] { "Dropdown_Prop", "The props in this item. Pick one to edit it." },
            new[] { "Button_AddProp", "Pick a VNyan prop file (.vnprop) to show while this item is on. It starts on the Head bone exactly as it was built." },
            new[] { "Button_RemoveProp", "Takes the chosen prop out of this item. Press Save to keep the change." },
            new[] { "Input_PropName", "A name for the chosen prop, so you can tell them apart in the list." },
            new[] { "Dropdown_PropBone", "The bone the prop sits on and moves with. Head for hats, glasses and beards, a hand for something held." },
            new[] { "Input_PropPos*", "Moves the prop away from its bone, in metres: X is sideways, Y is up, Z is forward. 0 keeps it where it was built." },
            new[] { "Input_PropRot*", "Turns the prop around X, Y and Z, in degrees. 0 keeps it as it was built." },
            new[] { "Input_PropScl*", "Makes the prop bigger or smaller along X, Y and Z. 1 is its built size." },
            new[] { "Button_PropReset", "Puts the chosen prop back on its bone exactly as it was built: no move, no turn, size 1." },
            new[] { "Button_PropReload", "Tries the prop file again, for example after a missing file was put back. A changed file needs a new file name, because each file is read once per VNyan run." },
            new[] { "Prop_Info", "Which file the chosen prop comes from and whether it is showing right now." },
            new[] { "Hdr_IK", "Inverse kinematics (IK) pins a hand or foot in place while the body moves, bending the arm or leg to keep it there. Each pin is one limb." },
            new[] { "Dropdown_IKGoal", "The pins in this item. Pick one to edit it." },
            new[] { "Button_AddIK", "Adds a new pin to this item. Then fill in its three bones and its space below." },
            new[] { "Button_RemoveIK", "Removes the chosen pin." },
            new[] { "Toggle_IKEnabled", "Turns this one pin on or off without deleting it." },
            new[] { "Input_IKUpper", "The top bone of the limb, for example LeftUpperLeg or LeftUpperArm. Type it and press Enter." },
            new[] { "Input_IKLower", "The middle bone of the limb, for example LeftLowerLeg or LeftLowerArm. Type it and press Enter." },
            new[] { "Input_IKEnd", "The bone that is held in place, for example LeftFoot or LeftHand. Type it and press Enter." },
            new[] { "Input_IKSpace", "What the pin is held relative to: root (your model), world (the room) or a bone name such as Chest. Type it and press Enter." },
            new[] { "Dropdown_IKCapture", "When the pin's spot is remembered. Bind takes it from the model's neutral pose. Play takes it on the first frame of the animation, which suits hands that only reach their pose once it plays." },
            new[] { "Toggle_IKHoldRot", "Also keeps the foot or hand turned the same way, so a foot stays flat on the ground." },
            new[] { "Input_IKWeight", "How much the pin overrides the normal pose, from 0 to 1. At 1 the limb is fully held. Type it and press Enter." },

            // ----- fit to this model -----
            new[] { "Hdr_Fit", "Nudges this item to suit your model, for example a dance made for a different body. Each slider shifts a group of body parts the item uses, in metres. The middle is no change." },
            new[] { "Slider_fitArmsOut", "Moves the hands and fingers this item uses sideways, in metres. Plus spreads the left and right apart, minus brings them together." },
            new[] { "Slider_fitArmsUp", "Moves the hands this item uses up (plus) or down (minus), in metres." },
            new[] { "Slider_fitArmsFwd", "Moves the hands this item uses forward (plus) or back (minus), in metres." },
            new[] { "Slider_fitFeetOut", "Moves the feet this item uses sideways, in metres. Plus spreads the feet apart, minus brings them together." },
            new[] { "Slider_fitFeetFwd", "Moves the feet this item uses forward (plus) or back (minus), in metres." },
            new[] { "Slider_fitHipsUp", "Moves the hips this item uses up (plus) or down (minus), in metres." },

            // ----- bone, mesh and blendshape browser (the text depends on what it is showing) -----
            new[] { "Browser_bone", "Every bone on your model. Press + to open a bone, then press a name to add it to the item. Set how it moves, turns or resizes in the main window." },
            new[] { "Browser_mesh", "Every mesh object on your model, such as clothes and accessories. Press a name to add it to the item so it can move, turn or resize." },
            new[] { "Browser_hidemesh", "Press a mesh to hide it while this item is on. Hidden ones are ticked. Press again to stop hiding it. They come back when the item is off." },
            new[] { "Browser_vismesh", "Press a mesh to add it, press again to take it out together with its keyframe switches. Then choose Show or Hide in the main window." },
            new[] { "Browser_importantmesh", "Press a mesh to mark it as needed by this animation. Marked ones are ticked. Press again to unmark it. When the animation is turned on, toggles that hide a marked mesh are turned off." },
            new[] { "Browser_blend", "Your Material Studio looks, your model's expression clips and every blendshape, grouped by mesh. Press one to add it to the item." },
            new[] { "Browser_look", "Your Material Studio looks for this model. Press one to add it to the item. It fades in and out with the item." },
            new[] { "Browser_trigger", "Pick the blendshape that will drive this item. Open a mesh with + and press a shape. The item then follows that shape's amount." },
            new[] { "Browser_export", "Tick the items to put in the file, then press the green Export button at the top." },
            new[] { "Browser_importconflict", "Some imported items have the same name as items you already have. Choose what to do with them. Nothing changes until you choose." },
            new[] { "Browser_missing", "Bones and blendshapes this item names that your model does not have. Use takes the suggested name (the % is how alike the names are), Pick... lets you choose from your model's list, and Undo puts an old name back. Green suggestions are close enough for Auto-match." },
            new[] { "Browser_swap", "Press the bone, blendshape or expression clip the missing name should use from now on. Back to missing names returns to the list without changing anything." },
            new[] { "Miss_Auto", "Auto-match swaps every missing name that has a close enough match, best matches first, using each of your model's bones and shapes once. Matching: Careful only takes close names, Loose also takes weaker guesses." },
            new[] { "Miss_OnImport", "When on, every animation or pose file you import gets its missing names matched straight away, the same way Auto-match does. The status line says how many were matched and how many are left." },
            new[] { "Browser_mmdadjust", "A motion file from MMD was loaded and is playing on your model. Try the choices until it looks right, then press Keep this, or cancel the import." },
            new[] { "Export_Do", "Asks where to save, then writes the ticked items into one file. Groups that hold them go along." },
            new[] { "Act_Overwrite*", "Replaces your items that have the same names with the imported ones." },
            new[] { "Act_Keep both*", "Imports everything. An imported item whose name is already used gets a number added to its name." },
            new[] { "Act_Skip*", "Imports only the items with new names and leaves the matching ones alone." },
            new[] { "Act_Cancel*", "Imports nothing and closes this list." },
            new[] { "Mmd_P*", "Each choice turns the imported motion a different way. Click them one at a time and watch your model, then keep the one that looks right." },
            new[] { "Mmd_T_*", "A tick that changes how the imported motion is turned: mirror left and right, face the other way, or lay flat or stand up. The model updates at once." },
            new[] { "Mmd_Apply", "Keep this adds the motion as it looks now. Cancel import throws it away." },
            new[] { "OpenMaterialStudio", "Opens Material Studio, where you record a look (a change of colours, textures or shader) to use here." },

            // ----- timeline window -----
            new[] { "PoseStudioTimeline*", "The strip shows one diamond per keyframe along the animation's time. Click the strip to move the playhead (this pauses it), click a diamond to select that key, and drag a diamond to retime it. Lanes mode adds a row per bone, mesh or blendshape, with green and red boxes that choose what Capture and Paste touch." },
            new[] { "Button_TLPlay", "Plays or pauses the playhead so you can stop on one moment. The item must also be switched on for you to see it on your model." },
            new[] { "Toggle_TLSnap", "Makes a key you drag land on whole tenths of a second." },
            new[] { "Button_TLCapture", "Writes the pose your model is in right now into the selected key. Only the rows marked green are included." },
            new[] { "Button_TLAddAt", "Adds a key where the playhead is. It copies the pose the animation shows at that moment, so nothing visibly changes." },
            new[] { "Button_TLDelete", "Deletes the selected key." },
            new[] { "Slider_tlspeed", "How fast this animation plays. 1 is as made, 2 is double speed, 0 stops it." },
            new[] { "Slider_tlzoom", "Stretches the strip so you can place keys more exactly." },
            new[] { "Slider_tlpan", "Slides the strip sideways when it is zoomed in." },
            new[] { "Toggle_TLLanes", "Shows a row for each group of bones, meshes and blendshapes, so you can see what each key changes. Boxes at the left choose what Capture and Paste touch." },
            new[] { "Slider_tllscroll", "Scrolls the rows up and down when there are more than fit." },
            new[] { "Button_TLMaskAll", "Includes every row in Capture and Paste." },
            new[] { "Button_TLMaskNone", "Leaves every group out of Capture and Paste. Switch rows back on in the lanes view." },
            new[] { "Input_tlsec", "Seconds from the selected key to the next one. Type a number and press Enter." },
            new[] { "Dropdown_TLEase", "How the move from the selected key to the next one speeds up and slows down: linear, smooth, ease in or ease out." },
            new[] { "Button_TLCopy", "Copies the selected key's pose. You can paste it into another key or into another item." },
            new[] { "Button_TLPasteInto", "Replaces the selected key's pose with the copied one. Only the rows marked green are replaced." },
            new[] { "Button_TLPasteNew", "Adds a new key after the selected one, holding the copied pose." },
        };

        static Dictionary<string, string> exact;
        static List<string[]> prefixes;

        static void Build()
        {
            exact = new Dictionary<string, string>();
            prefixes = new List<string[]>();
            for (int i = 0; i < TABLE.Length; i++)
            {
                string k = TABLE[i][0];
                if (k.EndsWith("*")) prefixes.Add(new[] { k.Substring(0, k.Length - 1), TABLE[i][1] });
                else exact[k] = TABLE[i][1];
            }
            // the longest prefix wins
            prefixes.Sort(delegate(string[] a, string[] b) { return b[0].Length.CompareTo(a[0].Length); });
        }

        // The explanation for a control name, or null when there is none yet.
        public static string Lookup(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (exact == null) Build();
            if (name.EndsWith("(Clone)")) name = name.Substring(0, name.Length - 7);
            string t;
            if (exact.TryGetValue(name, out t)) return t;
            for (int i = 0; i < prefixes.Count; i++)
                if (name.StartsWith(prefixes[i][0])) return prefixes[i][1];
            return null;
        }
    }
}
