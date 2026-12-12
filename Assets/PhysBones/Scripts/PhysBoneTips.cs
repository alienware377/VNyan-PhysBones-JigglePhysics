using System.Collections.Generic;

namespace PhysBones
{
    // The "?" texts of the tuning window, its side panels and its headings. Keyed by the name of the
    // control (or Tree_Hdr_<section> for a section heading). Plain words about what you SEE on the model,
    // then what higher and lower do, then which other settings it works together with.
    public partial class PhysBonePlugin
    {
        static Dictionary<string, string> BuildTips()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();

            // ---- section headings
            d["Tree_Hdr_start"] = "A short guide and the two buttons most people need first: Find chains for me, and Calm down. "
                + "Fold it away once you know your way around. It stays folded the next time you open the window.";
            d["Tree_Hdr_chain"] = "Everything for one chain (one hair strand, tail or skirt): which chain is shown, its switches and its sliders. "
                + "Whatever you move here changes your model at once. "
                + "Works together with: Copy / paste and groups (below): a group makes one edit reach many chains.";
            d["Tree_Hdr_save"] = "The buttons that add a chain, remove the shown one, reload the saved file or save your work. "
                + "Press Save when you like what you see, so VNyan remembers it next time.";
            d["Tree_Hdr_colliders"] = "Colliders are invisible balls and capsules (for example around the body) that hair and cloth cannot pass through. "
                + "Import them from your model, look at them, or clear them here. "
                + "Works together with: Radius (Chain settings): it sets how thick a chain is when it bumps into them.";
            d["Tree_Hdr_wind"] = "One soft breeze for every chain. It is off until you tick Wind on. The heading says on or off. "
                + "Works together with: Pull and Gravity (Chain settings): a chain that is pulled back firmly sways less.";
            d["Tree_Hdr_groups"] = "Copy the look of one chain onto others, or put chains into a group so one edit changes all of them. "
                + "Back up and Restore live on the last row of this section.";

            // ---- start here
            d["SH_Find"] = "Looks through your model for hair, tails, skirts, ears, bust and cloth bones and shows them on the right as a list. "
                + "Tick what you want and press Add ticked. It never touches a chain you already made or your body bones.";
            d["SH_Calm"] = "Puts every chain back to its resting shape and stops all swinging right now. "
                + "Press it when the model went wild or froze in a strange pose. Nothing is lost, you can press it any time.";
            d["SH_WarnBtn"] = "Fixes the problem written next to it, for example removes a chain that starts on a body bone or turns off your model's own physics. "
                + "Press Save afterwards to keep the change.";

            // ---- chain settings
            d["Dropdown_Chain"] = "The chain (or group) you are tuning. Click it to open a folder list: groups open and shut, and chains that are in no group are listed below. "
                + "Picking a group changes all its chains at once. "
                + "Works together with: Pick chains (Copy / paste and groups): that is how chains get into a group.";
            d["Toggle_Enabled"] = "The master switch for all PhysBones. Off: every chain stops and your model goes back to how it was made. On: they all move again. "
                + "It is saved with the file, so press Save to keep it.";
            d["Toggle_Limit"] = "On: this chain cannot bend further than Max Angle, which keeps hair out of the body and looks tidy. Off: it bends as far as the other settings allow. "
                + "Works together with: Max Angle (Chain settings): that slider only matters while this is ticked.";
            d["Toggle_DisableNative"] = "If your model already has its own hair or cloth physics, both fight over the same bones and it can look jittery. "
                + "On: your model's own physics is switched off while this plugin runs, and comes back when you switch it off again.";
            d["Toggle_ScopeNative"] = "Only matters when Turn off my model's own physics is on. On: only the model's physics on bones where you made a chain is switched off, the rest keeps running. "
                + "Off: all of the model's own physics is switched off.";
            d["Slider_pull"] = "How hard a chain is pulled back to where it started. Higher: it snaps back quickly and hardly moves away. Lower: it is floppy and slow to come back. 0 = nothing pulls it back. "
                + "Works together with: Spring (Chain settings): pull brings it back, spring decides if it overshoots.";
            d["Slider_spring"] = "How bouncy the chain is. Higher: it keeps swinging for a while after you move, like a spring. Lower: it settles quickly, like honey. "
                + "Too high looks jittery. Works together with: Pull (Chain settings): a strong pull with a high spring gives a lively wobble.";
            d["Slider_stiffness"] = "How much the chain keeps its straight shape. Higher: it stays like a stiff stick. Lower: it bends easily like a rope. 0 = no resistance to bending. "
                + "Works together with: Max Angle (Chain settings): both limit how far it can bend.";
            d["Slider_gravity"] = "How much the chain hangs down. Higher: it droops more. 0 = no sag. Below 0 it floats upward. 1 = like real gravity. Hair and tails look good between 0.05 and 0.3. "
                + "Works together with: Grav Falloff (Chain settings): it softens the sag near the resting shape.";
            d["Slider_gravityFalloff"] = "How much gravity fades when the chain is near its resting shape. Higher: hair that rests in place keeps its shape and only sags once it is pushed away. 0 = full gravity everywhere. "
                + "Works together with: Gravity (Chain settings): it does nothing while gravity is 0.";
            d["Slider_immobile"] = "How much the chain ignores your whole model moving through the room. Higher: hair stays calm when you lean or move and only reacts to its own shake. 0 = it follows every movement and swings freely. "
                + "Works together with: Gentle wind (below): wind still moves it.";
            d["Slider_maxAngle"] = "The furthest the chain may bend away from its resting direction, in degrees. Lower: tight and tidy. Higher: free swinging. "
                + "Works together with: Angle limit (Chain settings): it does nothing while that box is not ticked.";
            d["Slider_radius"] = "How thick the chain is when it bumps into a collider, in metres: 0.02 is 2 cm. 0 = a thin line that can slip into things. Too big and it floats away from the body. "
                + "Works together with: Import Colliders (Colliders): without colliders nothing is bumped.";
            d["Slider_maxStretch"] = "How much the chain may stretch longer than it is. 0 = never, it stays the same length. Higher: it stretches like rubber when pulled. Too high looks wrong on hair. "
                + "Works together with: Pull (Chain settings): a stronger pull stretches it back.";

            // ---- save row
            d["Button_Bones"] = "Opens a list of all the bones of your model. Click the bone where a hair strand, tail or skirt starts and it becomes a new chain. "
                + "Body bones are refused unless you tick the box in the list.";
            d["Button_Remove"] = "Removes the chain shown in the Chain box. If a group was picked, only the chain shown goes. Nothing is deleted from your model. "
                + "Press Save to keep the change, or Reload to undo it before you save.";
            d["Button_Reload"] = "Reads the saved file again and throws away what you changed since your last Save. Use it to undo a mess. "
                + "The Find chains list refreshes too.";
            d["Button_Save"] = "Writes all your chains, groups and the wind to the file so VNyan remembers them next time. Nothing is kept until you press it. "
                + "Back up (Copy / paste and groups) makes an extra copy you can come back to.";

            // ---- colliders
            d["Button_ImportColliders"] = "Opens a file window: pick a collider file made by Weight Studio (its name ends in .physbones.json). Its balls and capsules are added and given to every chain, so hair and cloth bump into them. "
                + "Works together with: Radius (Chain settings).";
            d["Button_ShowColliders"] = "Draws the colliders on your model as thin lines so you can check where they sit. Press again to hide them. This is only a picture, it changes nothing.";
            d["Button_ClearColliders"] = "Removes every collider from the list, so nothing blocks the chains any more. Press Save to keep that, or Reload to get them back.";

            // ---- wind
            d["Wind_On"] = "Switches a soft breeze on for every chain. You see hair, skirts and tails sway a little and the sway fades in and out gently. "
                + "Off: no wind at all. Works together with: Ignore wind (below): ears and such can skip it.";
            d["Wind_Strength"] = "How strong the breeze is. Higher: more sway. 0 = none. The top of the slider is still only a breeze, never a storm. "
                + "Works together with: Pull (Chain settings): chains that are pulled back firmly sway less.";
            d["Wind_Direction"] = "Where the wind comes from, in degrees around your model: 0 from the front, 90 from its right, 180 from behind, 270 from its left. It turns with the model.";
            d["Wind_Gust"] = "How much the wind comes and goes. 0 = perfectly steady. Higher: it swells and fades and drifts a little in direction, always smoothly. "
                + "Works together with: Strength (Gentle wind): gusts add on top of it.";
            d["Wind_Ignore"] = "On: the shown chain (or group) is not pushed by the wind. Good for ears and a bust that should not sway in a breeze. Off: it sways with the rest.";

            // ---- copy / paste and groups
            d["Grp_Copy"] = "Remembers the settings of the chain shown in the Chain box (its sliders and its angle limit). The name of the chain is not copied. Then use Paste on another chain.";
            d["Grp_Paste"] = "Gives the chain shown the settings you copied. Press Undo paste to go back one step. "
                + "Works together with: Edit together (below): chains in a group that is linked get it too.";
            d["Grp_PasteGroup"] = "Gives every chain of the shown group the settings you copied, in one go. Press Undo paste to go back one step.";
            d["Grp_Undo"] = "Takes back the last Paste, Paste to group or Apply to group, one step. It does not go further back.";
            d["Grp_Prev"] = "Shows the group before this one in the list.";
            d["Grp_Next"] = "Shows the group after this one in the list.";
            d["Grp_Name"] = "The name of the group shown. Type a new name and press Enter to rename it. With no groups yet, press New to make the first one.";
            d["Grp_New"] = "Makes a new empty group. Then press Pick chains to choose which chains belong in it.";
            d["Grp_Delete"] = "Deletes the shown group. The chains in it stay and keep their settings, they are just not together any more.";
            d["Grp_Link"] = "On: when you move a slider on one chain of this group, all the other chains in it move the same way. Off: the group only matters when you press Paste to group or Apply to group.";
            d["Grp_Pick"] = "Opens a list of all your chains to tick which ones belong in the shown group. Click it again or press Done to close the list.";
            d["Grp_AddThis"] = "Adds the chain shown in the Chain box to the shown group, or takes it out when it is already in. Quick way to tidy a group without the list.";
            d["Grp_Apply"] = "Copies the settings of the chain shown onto every other chain in the group, so they all match it. Undo paste takes it back one step.";
            d["Btn_Backup"] = "Makes a dated copy of your saved file in a Backups folder. Your current setup is saved first. The newest 20 are kept. Use Restore to go back to one.";
            d["Btn_Restore"] = "Lists your newest backups. Pick one and it replaces your setup the next time VNyan starts. Your current setup is backed up first, so you can undo it.";

            // ---- side panels
            d["Find_TickAll"] = "Ticks every chain in the Found list, so Add ticked adds them all.";
            d["Find_UntickAll"] = "Unticks every chain in the Found list, so you can tick just the few you want.";
            d["Find_Add"] = "Makes chains from everything ticked, with starter settings that suit each kind. Several chains of one kind go into a group. Press Save afterwards to keep them.";
            d["Find_Found"] = "Bones that look like hair, a tail, skirt, ears, bust or cloth and have no chain yet. Open a kind to tick what you want.";
            d["Find_Done"] = "Bones that already have a chain, so they are left alone. Open it only if you wonder why something is missing from the Found list.";
            d["Find_Kind"] = "One kind of part. Open or close it to see its entries.";
            d["Grp_Find"] = "Type part of a chain name to show only the chains that contain it.";
            d["Grp_TickAll"] = "Ticks every chain that is shown in the list below (after the filter), so they all join the group.";
            d["Grp_UntickAll"] = "Unticks every chain that is shown in the list below, so they leave the group.";
            d["Grp_PickDone"] = "Closes this list. The ticks are already applied to the group.";
            d["Body_Allow"] = "Tick this only if you really want a chain on a body bone such as Hips, Spine or an arm. It can freeze or shake your whole model. Press Calm down if that happens.";
            return d;
        }
    }
}
