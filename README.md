# Gun Rig

A mod for H3VR2 in RETUBED, for players with a physical gun stock (a "gun rig").

- **Gun rig mode.** The hand on the main grip alone places the gun. The other hand still holds the fore-end, works the
  action, and reloads, but it no longer turns the gun.
- **One calibration for every gun.** You line up the sights of one gun once. Every other gun is then held by its own
  sight line, so its sights land in the same place: iron sights, mounted optics, and beads.
- **No virtual stock.** The game no longer holds a shouldered gun at a set distance from your eye. Recoil stays as for a
  shouldered gun.

Only guns with a stock are changed. Pistols, and any gun without a stock, are held as in the game.

## Requirements

- RETUBED 0.3.4 or newer, with mods turned on. Made for game build v200609.
- TubeKit 1.4.0 or newer, installed on RETUBED's Mods page.

## Set it up

1. Open the wrist menu, the **RETUBED** tab, and **Gun Rig**. The page is also in the VendO's ConfiguR app.
2. Take a rifle with iron sights in your trigger hand and shoulder your stock.
3. Press **Set up universal calibration** and let go of both triggers. The text above the gun says what each stick does:
   - Orientation: the right stick turns the gun up, down, and sideways. The left stick rolls it.
   - Press **A** for position: the right stick moves the gun sideways and up, the left stick forward and back.
4. Pull both triggers to save.

A calibration made with the headset version of this mod is taken over on the first start, if RETUBED has your save.

## Settings

| Setting | Default | What it does |
| --- | --- | --- |
| Gun rig mode | On | The trigger hand alone places a gun with a stock. |
| Disable virtual stock | On | A shouldered gun is not held at a set distance from your eye. |
| Exclude pump shotguns | On | Pump-action shotguns keep the game's own two-handed aiming and virtual stock. |
| Per-gun calibration | Off | Each gun can have its own correction on top. **Calibrate held gun** replaces the setup button. |
| Per-gun: skip with optics | On | A gun with an optic uses the universal calibration only. |

## Good to know

- A gun's sight line comes from its optic, else from its measured iron sights, else from its front sight. A gun from
  another mod with no recognizable front sight gets a line 4.5 cm above the bore: use per-gun calibration for it.
- Folding or adjusting a stock does not move the gun. An opened break action stays on target.
- Do not use it together with another mod that changes how guns are held.

The magazine help of the headset version is a mod of its own: Mag Assist.

## For modders

TubeKit's project layout. `build.cmd` builds and installs, `test.cmd` runs the desktop self-test, which holds every gun
of the game. MIT licensed.
