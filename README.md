# VNyan PhysBones & Jiggle Physics

![VRChat PhysBones](docs/physbones.png)
![Jiggle Physics](docs/jiggle-physics.png)

[![Latest Release](https://img.shields.io/github/v/release/alienware377/VNyan-PhysBones-JigglePhysics?label=download&color=brightgreen)](https://github.com/alienware377/VNyan-PhysBones-JigglePhysics/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

**Two free VNyan plugins that give your VRM VTuber avatar VRChat-style hair, skirt and tail physics, plus soft breast and belly jiggle. No VRChat SDK, no Unity skills needed.**

- **PhysBones:** hair, skirt and tail physics that behave like VRChat PhysBones, set up from a bone tree and live sliders.
- **Jiggle Physics:** soft-body jiggle with real squash and stretch.

Both have live tuning windows, and both save to your AppData folder, so you never need admin rights to tune or save.

> **New home:** these two plugins used to ship together with Pose Studio in
> [VNyan-PhysBones-BreastPhysics-PoseStudio](https://github.com/alienware377/VNyan-PhysBones-BreastPhysics-PoseStudio).
> Pose Studio stays there; PhysBones and Jiggle Physics now live here. Their earlier history and
> releases (v1.0.0 to v2.4.0) are in that repo.

> **New in v2.9.0:**
> - **PhysBones:** chains now **follow poses and animations**. A pose another plugin gives a chain's
>   bones (a tail wag made in Pose Studio, for example) becomes the shape the chain swings around,
>   instead of being undone on the next frame. See [Posed and animated bones](#posed-and-animated-bones).
> - **PhysBones:** **only where I made chains** now really turns the model's own physics off on the
>   bones your chains use (it found no bones before, so nothing was switched off), and the warning
>   about two kinds of physics on the same bones shows up when it should.
> - **Jiggle Physics:** no changes, it only shares the version number.
>
> **v2.8.0:**
> - **PhysBones:** **Gentle wind** (one soft breeze for every chain, with strength, direction and
>   gusts, and an **Ignore wind** tick per chain), and **Find chains for me** (finds hair, tails,
>   skirts, ears and cloth on your model and adds the ones you tick).
> - **Jiggle Physics:** an **Extra effects** panel with Rope, Shakes and jerks, Idle sway, Settle
>   bounce, Mix with animation, Move with the avatar and Swing directions. All off until you switch
>   them on.
> - **Both:** **Back up** and **Restore** buttons in the window.
>
> **v2.7.0:** the **Update** button now installs the new version for you: one click to
> download it, and it finishes when VNyan closes (one Windows permission prompt if VNyan is in
> Program Files). `install.bat` still works as before.
>
> **v2.6.0:** both solvers are faster (Jiggle Physics about 1.25x, PhysBones about 1.2x,
> and up to 1.45x with colliders) while moving exactly the same as before. Every window has an
> **X** at the top-right to close it, and an **Update** button shows up when a newer release is out.
>
> **v2.5.0:** **Copy / Paste** settings between bones or chains, and **Groups**: tick a
> set of bones and give them all the same settings at once, or edit them together live. The
> picker at the top is now a **folder tree** of your groups.
> See [Copy, paste and groups](#copy-paste-and-groups).

| Plugin | Button name | What it does |
|--------|-------------|--------------|
| **PhysBones** | "VRChat PhysBones" | VRChat-style dynamic bone physics for hair, skirts and tails. Verlet solver, chains picked from a bone tree, live sliders, colliders. |
| **Jiggle Physics** | "Jiggle Physics" | Soft-tissue jiggle (chest, pecs, belly, bum) with squash and stretch. Leaf-bone solver with volume-preserving scale. |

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
5. Updating from v1.x? The installer retires the old `Jayo*` plugin files automatically so both
   versions can't load at once. Your settings carry over.
6. Launch VNyan and open the **Plugins** window. You should see **VRChat PhysBones** and
   **Jiggle Physics**.

Pose Studio is installed separately from
[its own repo](https://github.com/alienware377/VNyan-PhysBones-BreastPhysics-PoseStudio/releases/latest).
Installing one never removes the other.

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
   The plugins went into one folder but a different VNyan.exe is running. VNyan's log
   (`%APPDATA%\..\LocalLow\Suvidriel\VNyan\Player.log`) names the copy that launched in its first
   lines. Install into that copy and restart.

If neither applies, run **`TROUBLESHOOT.bat`**. It writes a `VNyan_Diagnostics_Report.txt` with
file placement, Windows download-block status, Unity runtime versus bundle version, and the VNyan
path in use. If it comes back clean and the panel is still empty, it's almost certainly cause 1.

---

## Copy, paste and groups

Both tuning windows have a **Copy / paste & groups** section at the bottom. It works the same in
both plugins; PhysBones talks about chains, Jiggle Physics about bones.

- **Copy** remembers every setting the window shows for the selected bone or chain.
  **Paste** puts them onto the one you have selected now. **Undo paste** takes back the last
  paste (or Apply).
- Only the tuning is copied: which bone it is, its direction and its collider list stay as they were.

**Groups** are hand-picked sets of bones or chains that should share settings:

- **New** makes a group (with the shown bone already in it) and opens a list on the right.
  Tick the members there. The **Find** box narrows a long list (try `hair`); **Tick shown** and
  **Untick shown** work on whatever the list is showing.
- `<` and `>` step through your groups. Rename one by typing in the name box and pressing Enter.
- **+/- this bone** (or chain) adds or removes the one you're looking at.
- **Apply to group** gives every member the settings of the shown bone. **Paste to group**
  gives them what you copied.
- **Edit together** (on for new groups): moving any slider on a member moves it on every member,
  live. Untick it to tune members one at a time again.
- **Delete** removes the group only; the bones keep their settings.

**The picker at the top is a folder tree.** Click it and every group shows as a folder: `[+]`
opens it to list its bones or chains, `[-]` shuts it again, and anything in no group is listed
underneath. Click a folder's name to edit the **whole group**: the sliders show its first member,
and every change goes to all of them (even with Edit together off). Click a single bone or chain
to edit just that one.

Groups are saved in your config, so press **Save** to keep them. Removing a bone or chain also
takes it out of its groups.

---

## PhysBones

VRChat-PhysBone-style dynamic bone physics for hair, skirts and tails. The simulation is written
from scratch: no VRChat SDK, and no runtime or licensing dependency on VRChat. Parameters mirror
VRChat's, so settings you made for a VRChat avatar carry over.

### Configuring (`physbones.json`)

The plugin looks in these places in order and loads the first it finds:

1. `%USERPROFILE%\AppData\LocalLow\Suvidriel\VNyan\physbones.json` (your saved copy)
2. `<your VNyan folder>\physbones.json`
3. `<your VNyan folder>\Items\Assemblies\PhysBones\physbones.json`

**Save** in the tuning window always writes to place 1 (no admin needed). Once saved there, that
copy wins on every future load. The file is easy to share: send it to anyone and they drop it in.

A minimal config looks like this:

```json
{
  "chains": [
    {
      "name": "hair",
      "rootBone": "HairRoot",
      "pull": 0.2,
      "spring": 0.4,
      "stiffness": 0.1,
      "gravity": 0.05
    }
  ]
}
```

Copy `config/physbones.example.json` for a fuller starting point.

### Live tuning window

Click **VRChat PhysBones** in the Plugins panel to open the draggable tuning window. It is about three quarters as tall
as your screen: what does not fit scrolls (slim bar at the right, or the mouse wheel
anywhere over the window), and the title bar and status line stay in view. Drag the small bar at the bottom edge
to make the window taller or shorter; it remembers the height. The controls sit in fold-out sections (**[+]** opens,
**[-]** closes; only Start here is open the first time, and the window remembers what you opened).
Every button, tick box, slider and section heading has a small **?** that explains it. The Find chains,
group picker and bone browser panels open beside the window on whichever side has room.

- **Chain** picker: which chain the sliders edit, as a folder tree of your groups (pick a whole
  group to edit all its chains at once).
- **Physics enabled:** global on/off.
- **Angle limit:** switches the selected chain between the `angle` and `none` limit types.
- **Turn off my model's own physics:** turns off the model's own SpringBone, DynamicBone and MagicaCloth
  solvers so only PhysBones drives the bones. Useful when two solvers fight over a bone and jitter.
  - **only where I made chains:** the narrower version; only solvers whose bones overlap your
    chains are turned off, everything else keeps running. The **Turn it off** button on the
    warning line uses this one.
- **Sliders:** `Pull`, `Spring`, `Stiffness`, `Gravity` (-1 to 1), `Grav Falloff`, `Immobile`,
  `Max Angle`, `Radius`, `Max Stretch`. They apply **instantly**, no reload needed.
- **Bones** opens the bone browser (below). **Remove** deletes the selected chain.
- **Import / Show / Clear Colliders**, **Reload**, **Save**.
- The **X** at the top-right closes the window (the bone browser and the group picker have one too).
  When a newer release is out, an **Update** button shows next to it. It can install the update in one click, or open the release page.
- **Find chains for me:** looks through your model for hair, tail, skirt, ear, breast and cloth bones and offers them as a checklist. See [below](#find-chains-for-me).
- **Gentle wind:** a fold-out section with one soft breeze for every chain. See [below](#gentle-wind).
- **Back up / Restore** (bottom right): copies your `physbones.json` into a dated folder and puts an older copy back at the next start.
- **Copy / paste & groups:** see [above](#copy-paste-and-groups).

### Posed and animated bones

A chain takes whatever pose its bones are given from outside as its resting shape. A pose or an
animation from another plugin (a tail wag made in Pose Studio, an ear twitch) or from the model's own
animator moves the chain, and the physics swings around that pose. The chain keeps it as its
resting shape until the bones are posed again or put back (Pose Studio puts them back when a pose
fades out). Before v2.9.0 a chain went back to the shape the model loaded with on every frame, so
such poses never showed.

- The model's own physics must be off for those bones (**Turn off my model's own physics**, with
  **only where I made chains** if the rest of the model should keep its own). While it still moves
  the same bones, what it writes is not a pose to follow, so that chain behaves as it did before.
  The warning line at the top tells you when this is the case.
- A bone that something else also swings on every frame (Jiggle Physics, a VNyan pendulum) is
  shaped by both. Keep such a bone in one of them.
- To have chains ignore poses again, add `"ignorePoses": true` to `"settings"` in `physbones.json`.

### Find chains for me

Press **Find chains for me** (top of the window) and the model is searched for bones that are named
like hair, tails, skirts, ears, breasts or cloth. English and Japanese names both work (`Hair`,
`Tail`, `Skirt`, `Ear`, `Bust`, `Kemomimi`, `Ahoge`, `Ribbon`, ...) and so do VRoid secondary bones
(`J_Sec_...`, `J_Opt_...`).

- A list opens on the right: `Found 6 chains`, one row per kind with how many chains and bones it
  holds. Tick the rows you want and press **Add ticked**. **Tick all** and **Untick all** help.
- Each kind starts with settings that suit it (loose and bouncy ears and tails, firmer skirts, very
  bouncy breasts, light cloth). Ears and breasts start with **Ignore wind** on.
- A row with several chains also becomes a group, so one slider moves them all (Edit together).
- Body bones (Hips, Spine, Chest, Neck, Head, arms, legs) are never offered, and neither are
  mesh objects. A bone that already has a chain, or that sits under or holds one, is listed under
  **Already set up (left alone)** and never touched. Nothing you already made is changed.
- Added chains stay in memory until you press **Save**. **Reload** throws them away.

### Gentle wind

Open **Gentle wind** (below the colliders). The section starts closed and the wind starts off.

- **Wind on:** switches the breeze on or off. It fades in and out over about a second and a half.
- **Strength:** 0 to 1 (0.3 when first switched on). 1.0 pushes about as hard as three quarters of gravity, still a breeze.
- **Direction:** an angle around the model. 0 = from the front, 90 = from the model's right,
  180 = from behind, 270 = from its left. The wind turns with the model.
- **Gustiness:** how much strength and direction drift over time. The drift is smooth, never twitchy.
- **Ignore wind:** per chain (or per group when a group is picked at the top). Use it for ears,
  breasts or anything that should stay put. It is copied by Copy / Paste and Apply to group.

In `physbones.json` the wind lives under `settings`:
`"wind": { "enabled": true, "strength": 0.3, "direction": 0, "gustiness": 0.3 }`, and a chain can have
`"ignoreWind": true`. Files without them behave exactly as before (no wind).

### Bone browser

Click **Bones** to open a collapsible tree of the loaded model's real bone hierarchy. Click any
bone name to add a new chain rooted there. It's added straight away and selected in the Chain
dropdown. New chains stay in memory until you **Save**.

### Parameters

| Field | Range | Meaning |
|-------|-------|---------|
| `pull` | 0..1 | Force returning bones to their rest pose. Higher is snappier. |
| `spring` | 0..1 | Bounciness. Higher means more bounce. |
| `stiffness` | 0..1 | Resistance to bending away from the rest direction. |
| `gravity` | -1..1 | World gravity (negative pulls up). |
| `gravityFalloff` | 0..1 | Less gravity near the rest pose, so bones don't sag out of their authored shape. |
| `immobile` | 0..1 | How much bones ignore avatar movement (1 = don't react to walking). |
| `limitType` | `none` / `angle` | `angle` keeps each bone within `maxAngle` of its rest direction. |
| `maxAngle` | degrees | Cone limit when `limitType` is `angle`. |
| `radius` | metres | Bone collision radius. |
| `maxStretch` | 0..1 | Allowed stretch beyond rest length (0 = rigid). |
| `colliders` | names | Which colliders this chain collides with. |

Groups are stored next to the chains as `groups`: `[{ "name", "members": [chain names], "linked" }]`.

### Colliders

`type` is `sphere`, `capsule` or `plane`.

- **sphere:** `offset` (local centre) and `radius`.
- **capsule:** `offset`, then either `axis` + `height` or `offsetEnd`, and `radius`.
- **plane:** `offset` (a point on the plane) and `axis` (the normal). Bones stay on the side the normal points to.

Set `bone` to attach a collider to a bone (it follows the bone), or `null` for a fixed world-space
collider such as a floor. A chain's `colliders` list names the colliders it uses.

### Bone names

`rootBone`, `ignore` and a collider's `bone` are looked up as a Unity humanoid name first (`Head`,
`Chest`, `Hips`, `Spine`, ...), then as a transform name, ignoring capitals. For hair, tails and
skirts use the real bone names from your model.

### How a chain is built

A chain simulates the whole subtree under `rootBone`. A bone with one child swings to aim at it.
A bone with several children is treated as a fixed split point and each branch is solved on its
own (like VRChat's `multiChildType = Ignore`). Put bones you don't want simulated in `ignore`.

### Notes and limitations

- A close **approximation** of VRChat PhysBones. The feel may differ a little, so tune with the live sliders.
- Done: pull, spring, stiffness, gravity, gravity falloff, immobile, angle limit, max stretch,
  sphere/capsule/plane colliders, multi-child splits.
- Not done yet: grab/pose, squish, hinge/polar limits, per-bone radius curves, collider `inside` mode.
- Solver stability (since v2.3.0): collisions don't add energy, collider and length constraints
  settle together, velocity is capped, and teleports (avatar reloads, seat changes) move the whole
  simulation along instead of flinging it.

---

## Jiggle Physics

Soft-tissue jiggle for chest, pec, belly and bum bones, with **squash and stretch**. These bones
are usually leaf bones (no child), so a chain solver has nothing to aim at. Jiggle Physics makes a
virtual tip along the bone's forward axis, simulates it, turns the bone to follow, then drives its
scale:

- **Stretch:** when the tip sags, the bone gets longer and thinner (keeping its volume).
- **Squish:** when a collider presses in, the bone flattens along the contact and bulges sideways.

### Configuring (`jigglephysics.json`)

Same load and save places as PhysBones (the file is `jigglephysics.json`). The starter config
defines two bones, `Bust_L` and `Bust_R`. **Rename `bone` to match your model** (common names:
`Bust_L/R`, `Breast_L/R`), or add bones with the **Bones** browser instead.

| Field | Meaning |
|-------|---------|
| `bone` | Bone or transform name |
| `axis` | The local direction the bone points (swing tip direction); default `[0,0,1]` |
| `length` | Virtual swing-arm length in metres (default `0.08`) |
| `weight` `bounce` `stiffness` `damping` `pull` | 0..1 spring feel |
| `limitType` `maxAngle` | Bra limiter (`angle` plus degrees) |
| `stretch` `squish` | 0..1 deformation strength |
| `radius` | Collision radius (m) |
| `selfCollide` `selfRadius` | Left/right self-collision sphere |
| `colliders` | World collider names (same shapes as PhysBones) |

Global `settings`: `enabled`, `substeps`, `gravityDir`, `minScale`/`maxScale` (deform limits,
default `0.65`/`1.6`), `scaleSpeed` (how fast scale eases, default `14`). Groups are stored as
`groups`, the same way as in PhysBones.

### Tuning window

Click **Jiggle Physics** (a window that scrolls and has fold-out sections with **?** help, like the PhysBones one): `Weight`, `Bounce`, `Stiffness`, `Damping`, `Pull`, `Bra Angle`,
`Stretch`, `Squish` and `Radius` sliders, which all apply instantly, plus the bra limiter and
self-collision ticks and the [copy, paste and groups](#copy-paste-and-groups) section.
**Save** writes to AppData. Turning the plugin off fully restores the original rotation **and scale**.
**Back up** (bottom right of both windows) copies your config into a dated folder under `PluginBackups`; **Restore** lists the newest ones and puts the chosen one back the next time VNyan starts.

### Extra effects

Press **Extra effects...** (under the collider buttons) to open a side panel to the left of the
tuning window. Every effect is a fold-out with a green light in its heading, all off until you
switch one on, and every control has a small **?** that explains it in plain words. The panel
edits the bone shown at the top, or every bone of a group picked there or sharing a linked group.
Copy, Paste and Apply to group carry all of these settings too. An effect you never touched writes
nothing to the file.

- **Rope:** motion that starts at the jiggle bone rolls down the bones below it like a wave in a
  rope or a whip, bounces off the end and runs back up. Sliders: Strength, Damping down the line
  (root to tip), Reverse damping (tip to root, how much of the bounce comes back), Wave amplitude,
  Wave speed, Wave length, Tension, Tip weight. It follows the bones below the jiggle bone (up to 10,
  stopping at another jiggle bone), so use it on a hair strand or tail root. A note in the section
  says how many bones it found. A rope bone that is animated keeps its animation.
- **Shakes and jerks:** small shakes, medium shakes and big jerks, each with its own light,
  Strength, How often and How long. They fire while the bone's movement speed is between the two
  markers of the speed bar (one bar, two handles, the lit part is the range, a thin line shows the
  speed right now). **Outside the range instead** flips it to below the low marker and above the
  high one. The bar goes from 0 to 3 meters a second.
- **Idle sway:** a gentle breathing motion that never stops. Strength, Speed, side to side or up
  and down, and Calm while moving.
- **Settle bounce:** a springy overshoot when movement stops. Strength, Springiness, Speed,
  Sensitivity.
- **Mix with animation:** how much of the jiggle is used, 0 to 100%.
- **Move with the avatar:** how much of the whole model's movement the bone feels, 0 to 200%.
- **Swing directions:** limits how far the bone may swing up and down, side to side and forward
  and back (along the model, so it keeps working when the model turns).

In `jigglephysics.json` each bone may carry `rope`, `shakes`, `sway`, `settle`, `mix`, `follow` and
`axes` objects, each with an `on` field. Older files without them load exactly as before.
Shakes, sway, settle bounce and the rope's wave only tilt the aim after the spring is solved, so
they can not make it run away. The big jerk gives the spring a short pull, and the usual limits
(Bra Angle, the speed cap, Calm down) still hold. Everything is clamped, so no mix of sliders can
send a bone flying.

### Notes

- Deformation writes the bone's scale every frame. If something else animates the same bones'
  scale, this plugin wins while it's on.
- If the swing looks wrong for a bone, change its `axis`.
- Works alongside PhysBones: point each plugin at different bones (PhysBones for hair and skirt,
  Jiggle Physics for chest).

---

## Rebuild from source

The prebuilt `dist/` files should load on any VNyan with Unity 2022.3. If they don't (check
VNyan's log for a bundle version error), you can rebuild against your own VNyan and Unity.

### DLL only (no Unity needed)

Run these from the repo root (the `.rsp` files use paths relative to it):

```
csc.exe -noconfig @build/build_physbones.rsp
csc.exe -noconfig @build/build_jigglephysics.rsp
```

Each `.rsp` takes its references from `C:\Program Files\VNyan\VNyan_Data\Managed`. If your VNyan
lives somewhere else, change those paths in the `.rsp` files. It uses the .NET Framework
`csc.exe` that comes with Windows (C# 5). Each DLL **must** keep its name (`PhysBones.dll`,
`JigglePhysics.dll`): the bundles find their scripts by assembly name.

### `.vnobj` bundles (needs Unity 2022.3.x)

```
Unity.exe -batchmode -quit -nographics -projectPath "<repo>\_unitybuild" -executeMethod PhysBoneBuild.Build
Unity.exe -batchmode -quit -nographics -projectPath "<repo>\_unitybuild" -executeMethod JiggleBuild.Build
```

> **Important:** VNyan loads the autostart prefab by the addressable name `vnyanitem`. The build
> scripts set it for you. If you rebuild by hand and the plugin button never shows up, check that
> the bundle's addressable name is `vnyanitem` (not the prefab's path).

After rebuilding, copy the new DLL and `.vnobj` into `dist/` before running the installer.

---

## Credits

PhysBones and Jiggle Physics were originally named `JayoPhysBones` and `JayoJigglePhysics`. They
were renamed in v2.0.0 out of respect for [Jayo](https://github.com/jayo-exe)'s brand; the
originals that inspired this project are his.

MIT licensed, see [LICENSE](LICENSE).
