using System.Collections.Generic;

namespace JigglePhysics
{
    // The "?" texts of the main tuning window, the group picker and the section headings. Keyed by the name of the
    // control (or Tree_Hdr_<section> for a heading). The Extra effects panel has its own texts (JiggleFxTips.cs).
    // Plain words about what you SEE on the model, then what higher and lower do, then which other settings it
    // works together with.
    public partial class JigglePhysicsPlugin
    {
        static Dictionary<string, string> BuildTips()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();

            // ---- section headings
            d["Tree_Hdr_start"] = "A short guide and the Calm down button. Fold it away once you know your way around. It stays folded the next time you open the window.";
            d["Tree_Hdr_bone"] = "Everything for one soft part (a bust, a belly, a tail tip): which bone is shown, its switches and its sliders. "
                + "What you move here changes your model at once. "
                + "Works together with: Copy / paste and groups (below): a group makes one edit reach many bones.";
            d["Tree_Hdr_save"] = "The buttons that add a bone, remove the shown one, reload the saved file or save your work. "
                + "Press Save when you like what you see, so VNyan remembers it next time.";
            d["Tree_Hdr_colliders"] = "Colliders are invisible balls and capsules (for example around the arms) that a soft part cannot pass through. "
                + "Import them from your model, look at them, or clear them here. "
                + "Works together with: Radius (Bone settings): it sets how big the soft part is when it bumps into them.";
            d["Tree_Hdr_fx"] = "One button that opens a side panel with extra moves: rope, shakes and jerks, idle sway and more. Every one is off until you switch it on.";
            d["Tree_Hdr_groups"] = "Copy the look of one bone onto others, or put bones into a group so one edit changes all of them. "
                + "Back up and Restore live on the last row of this section.";

            // ---- start here
            d["SH_Calm"] = "Puts every soft part back to its resting shape and size and stops all swinging right now. "
                + "Press it when the model went wild or looks squashed. Nothing is lost, you can press it any time.";
            d["SH_WarnBtn"] = "Fixes the problem written next to it, for example removes a bone that sits on the body. Press Save afterwards to keep the change.";

            // ---- bone settings
            d["Dropdown_Bone"] = "The bone (or group) you are tuning. Click it to open a folder list: groups open and shut, and bones that are in no group are listed below. "
                + "Picking a group changes all its bones at once. "
                + "Works together with: Pick bones (Copy / paste and groups): that is how bones get into a group.";
            d["Toggle_Enabled"] = "The master switch for all jiggle. Off: everything stops and your model goes back to how it was made. On: the soft parts move again. "
                + "It is saved with the file, so press Save to keep it.";
            d["Toggle_Limit"] = "On: this bone cannot swing further than Bra Angle, which keeps a bust from flying out of the clothes. Off: it swings as far as the other settings allow. "
                + "Works together with: Bra Angle (Bone settings): that slider only matters while this is ticked.";
            d["Toggle_Self"] = "On: this bone and its partner (left and right) push each other away instead of passing through. Off: they ignore each other. "
                + "Works together with: Radius (Bone settings): it sets how close they can get.";
            d["Slider_weight"] = "How heavy the soft part feels. Higher: it sags more and hangs lower. Lower: floaty, it hangs less. 0 = no sag. "
                + "Works together with: Pull (Bone settings): the pull works against the weight.";
            d["Slider_bounce"] = "How bouncy the part is. Higher: it keeps wobbling for a while after you move. Lower: it stops fast. "
                + "Too high looks like a jelly that never rests. Works together with: Damping (Bone settings): damping calms the bounce down.";
            d["Slider_stiffness"] = "How firm the part is. Higher: it keeps its shape and bends little. Lower: it bends and swings far. 0 = no resistance. "
                + "Works together with: Pull (Bone settings): both bring it back to its resting shape.";
            d["Slider_damping"] = "How quickly the wobble dies out. Higher: it settles fast, like in thick honey. Lower: it keeps swinging. 0 = nothing slows it. "
                + "Works together with: Bounce (Bone settings): high bounce needs some damping.";
            d["Slider_pull"] = "How hard the part is pulled back to its resting position. Higher: it snaps back and moves little. Lower: it drifts and returns slowly. 0 = nothing pulls it back. "
                + "Works together with: Weight (Bone settings): weight pulls it down, pull brings it back.";
            d["Slider_maxAngle"] = "The furthest the part may swing away from where it rests, in degrees. Lower: it stays tight. Higher: it swings wide. "
                + "Works together with: Bra limiter (Bone settings): it does nothing while that box is not ticked.";
            d["Slider_stretch"] = "How much the part gets longer when it sags or swings. Higher: it stretches visibly like soft rubber. 0 = it never changes length. "
                + "Works together with: Weight (Bone settings): a heavier part stretches more.";
            d["Slider_squish"] = "How much the part flattens when something presses on it. Higher: it squashes a lot. 0 = it keeps its shape. "
                + "Works together with: Import Colliders (Colliders): without a collider nothing presses on it.";
            d["Slider_radius"] = "How big the part is when it bumps into a collider, in metres: 0.04 is 4 cm. Higher: it is kept further from the body. Too big and it floats away. "
                + "Works together with: Import Colliders (Colliders): without colliders nothing is bumped.";

            // ---- save row
            d["Button_Bones"] = "Opens a list of all the bones of your model. Click the soft part you want to move (for example a bust bone) and it becomes a jiggle bone. "
                + "Body bones are refused unless you tick the box in the list.";
            d["Button_Remove"] = "Removes the bone shown in the Bone box. Nothing is deleted from your model. "
                + "Press Save to keep the change, or Reload to undo it before you save.";
            d["Button_Reload"] = "Reads the saved file again and throws away what you changed since your last Save. Use it to undo a mess.";
            d["Button_Save"] = "Writes all your bones, groups and extra effects to the file so VNyan remembers them next time. Nothing is kept until you press it. "
                + "Back up (Copy / paste and groups) makes an extra copy you can come back to.";

            // ---- colliders
            d["Button_ImportColliders"] = "Opens a file window: pick a collider file made by Weight Studio (its name ends in .jigglephysics.json). Its balls and capsules are added and given to every bone, so soft parts bump into them. "
                + "Works together with: Radius (Bone settings).";
            d["Button_ShowColliders"] = "Draws the colliders on your model as thin lines so you can check where they sit. Press again to hide them. This is only a picture, it changes nothing.";
            d["Button_ClearColliders"] = "Removes every collider from the list, so nothing blocks the soft parts any more. Press Save to keep that, or Reload to get them back.";

            // ---- copy / paste and groups
            d["Grp_Copy"] = "Remembers the settings of the bone shown in the Bone box: its sliders, its limiter and its extra effects. The name of the bone is not copied. Then use Paste on another bone.";
            d["Grp_Paste"] = "Gives the bone shown the settings you copied, extra effects included. Press Undo paste to go back one step. "
                + "Works together with: Edit together (below): bones in a group that is linked get it too.";
            d["Grp_PasteGroup"] = "Gives every bone of the shown group the settings you copied, in one go. Press Undo paste to go back one step.";
            d["Grp_Undo"] = "Takes back the last Paste, Paste to group or Apply to group, one step. It does not go further back.";
            d["Grp_Prev"] = "Shows the group before this one in the list.";
            d["Grp_Next"] = "Shows the group after this one in the list.";
            d["Grp_Name"] = "The name of the group shown. Type a new name and press Enter to rename it. With no groups yet, press New to make the first one.";
            d["Grp_New"] = "Makes a new empty group. Then press Pick bones to choose which bones belong in it.";
            d["Grp_Delete"] = "Deletes the shown group. The bones in it stay and keep their settings, they are just not together any more.";
            d["Grp_Link"] = "On: when you move a slider on one bone of this group, all the other bones in it move the same way. Off: the group only matters when you press Paste to group or Apply to group.";
            d["Grp_Pick"] = "Opens a list of all your bones to tick which ones belong in the shown group. Click it again or press Done to close the list.";
            d["Grp_AddThis"] = "Adds the bone shown in the Bone box to the shown group, or takes it out when it is already in. Quick way to tidy a group without the list.";
            d["Grp_Apply"] = "Copies the settings of the bone shown onto every other bone in the group, so they all match it. Undo paste takes it back one step.";
            d["Btn_Backup"] = "Makes a dated copy of your saved file in a Backups folder. Your current setup is saved first. The newest 20 are kept. Use Restore to go back to one.";
            d["Btn_Restore"] = "Lists your newest backups. Pick one and it replaces your setup the next time VNyan starts. Your current setup is backed up first, so you can undo it.";

            // ---- side panels
            d["Grp_Find"] = "Type part of a bone name to show only the bones that contain it.";
            d["Grp_TickAll"] = "Ticks every bone that is shown in the list below (after the filter), so they all join the group.";
            d["Grp_UntickAll"] = "Unticks every bone that is shown in the list below, so they leave the group.";
            d["Grp_PickDone"] = "Closes this list. The ticks are already applied to the group.";
            d["Body_Allow"] = "Tick this only if you really want a jiggle bone on a body bone such as Hips, Spine or an arm. It can shake your whole model. Press Calm down if that happens.";
            return d;
        }
    }
}
