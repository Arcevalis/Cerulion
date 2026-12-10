# ACS Support

Implements functionality from the [ACS Cross-Port Support Proposal](https://gist.github.com/Gutawer/25d5690569f78ea9ff7f41956ef30472). Features that are not in the cross port support proposal are supported in UZDoom.

##  Script Types

| Script Type | Activator |
|-------------|-----------|
|Open         |World      |
|Enter        |Player     |
|Respawn      |Player     |
|Death        |Player     |

## Opcodes

| Opcode Number(s) | Opcode Function Name | Cross Port | Notes |
|------------------|----------------------|------------|-------|
| 57 + 58          | Random               | ✔ |
| 59 + 60          | ThingCount           | ✔ |
| 61 + 62          | TagWait              | ✔ |
| 63 + 64          | PolyWait             | ✘ |
| 65 + 66          | ChangeFloor          | ✔ |
| 67 + 68          | ChangeCeiling        | ✔ |
| 80               | LineSide             | ✘ |
| 83               | ClearLineSpecial     | ✘ |
| 86               | EndPrint             | ✔ |
| 90               | PlayerCount          | ✘ |
| 91               | GameType             | ✘ |
| 92               | GameSkill            | ✔ |
| 93               | Timer                | ✔ |
| 94               | SectorSound          | ✘ |
| 95               | AmbientSound         | ✘ |
| 97               | SetLineTexture       | ✔ |
| 98               | SetLineBlocking      | ✘ |
| 99               | SetLineSpecial       | ✘ |
| 100              | ThingSound           | ✘ |
| 101              | EndPrintBold         | ✔ |
| 102              | ActivatorSound       | ✘ |
| 103              | LocalAmbientSound    | ✘ |
| 104              | SetLineMonsterBlocking | ✘ |
| 131              | PrintName            | ✘ |
| 132              | SetMusic             | ✔ |
| 138 + 139        | SetGravity           | ✘ |
| 142              | ClearInventory       | ✔ |
| 143 + 144        | GiveInventory        | ✔ |
| 145 + 146        | TakeInventory        | ✔ |
| 147 + 148        | CheckInventory       | ✔ |
| 149 + 150        | Spawn                | ✔ |
| 151 + 152        | SpawnSpot            | ✔ |
| 153 + 154        | SetMusic             | ✔ |
| 155 + 156        | LocalSetMusic        | ✔ | Only implements first two arguments. Order argument is not implemented.
| 159 - 162        | HudMessage           | ✘ | The message opcodes. Text, type (plain, fade out, type on, fade in out), id, colour (including colour names), x, y, hold time, alpha and the in/out times are implemented, and a message keeps the font and HUD size it was created under. Not implemented: the type-on animation (`HUDMSG_TYPEON` plays as a plain message with its fade out), `HUDMSG_LAYER_*`, clip rectangles, wrap width, `HUDMSG_LOG` and `HUDMSG_NOTWITH*`. Only a plain message treats a zero hold time as "until replaced". Coordinates follow `DHUDMessage`: below 1 they are a fraction of the view (`|x|` past 1 wraps back into it and centres the text, past 2 is the middle), at or above 1 they are HUD size units whose tenths digit picks the alignment (0 centred, 1 left, 2 right) and whose fourth tenth centres the text inside the box. A message with a colour is drawn with the Doom font's grayscale variant so the colour shows, because Doom's font is stored already red and a tint only multiplies it.
| 165 + 166        | SetFont              | ✘ | A FONTDEFS (as a `FONTDEFS` or `FONTS` entry) or TTF font, or the name of an image: an image name becomes a single picture font whose only character is `A`, which is the `SetFont("E1M1LS")` + `HudMessage(s:"A")` idiom. Any other character draws that picture again here, where the reference draws nothing; do not use a picture font for real text. A mod's definition replaces the engine's definition of the same name. The reference's built-in names are mapped first: `SMALLFONT` and `BIGFONT` both become this engine's Doom text font, because it ships only one, and `BIGFONT` keeps the reference font's 12 unit height so its text is still the size the script asked for rather than the Doom font's own 8. `CONSOLEFONT` is the engine's console font.
| 174              | Random               | ✔ |
| 180              | SetThingSpecial      | ✔ |
| 190              | FadeTo               | ✘ | The screen fade covers the view and the weapon; the engine's own HUD and status bar draw over it. A fade that interrupts another starts from the previous *amount* only: the colour changes immediately, where the reference blends from the old colour too.
| 192              | FadeCancel           | ✘ |
| 196              | GetActorX            | ✔ |
| 197              | GetActorY            | ✔ |
| 198              | GetActorZ            | ✔ |
| 220              | Sin                  | ✔ |
| 221              | Cos                  | ✔ |
| 222              | VectorAngle          | ✔ |
| 247              | PlayerNumber         | ✘ |
| 248              | ActivatorTID         | ✘ |
| 254              | SetHudSize           | ✘ | Only the messages use the size; the engine's HUD and status bar keep their own layout. The third argument (cover the status bar) and a negative size are ignored.
| 259              | GetActorFloorZ       | ✔ |
| 260              | GetActorAngle        | ✔ |
| 261              | GetSectorFloorZ      | ✔ |
| 262              | GetSectorCeilingZ    | ✔ |
| 282              | GetActorCeilingZ     | ✔ |
| 283              | SetActorPosition     | ✔ |
| 288              | ThingCountName       | ✔ |
| 289              | SpawnSpotFacing      | ✔ |
| 327              | ChangeLevel          | ✘ |
| 342              | ThingCountSector     | ✔ |
| 343              | ThingCountNameSector | ✔ |
| 344              | CheckPlayerCamera    | ✘ | The tid of the actor a player's view is drawn from, or -1 when there is none, the player is not in the game, or the view is another player's body. |

## Functions

| Func Number | Function Name | Cross Port |
|-------------|---------------|------------|
| 1           | GetLineUDMFInt       | ✔ |
| 2           | GetLineUDMFFixed     | ✔ |
| 3           | GetThingUDMFInt      | ✔ |
| 4           | GetThingUDMFFixed    | ✔ |
| 5           | GetSectorUDMFInt     | ✔ |
| 6           | GetSectorUDMFFixed   | ✔ |
| 7           | GetSideUDMFInt       | ✔ |
| 8           | GetSideUDMFFixed     | ✔ |
| 9           | GetActorVelX         | ✔ |
| 10          | GetActorVelY         | ✔ |
| 11          | GetActorVelZ         | ✔ |
| 20          | SpawnSpotForced      | ✔ |
| 21          | SpawnSpotFacingForced | ✔ |
| 23          | SetActorVelocity     | ✔ |
| 36          | SpawnForced          | ✔ |
| 46          | UniqueTID            | ✔ |
| 47          | IsTIDUsed            | ✔ |
| 48          | Sqrt                 | ✔ |
| 49          | FixedSqrt            | ✔ |
| 50          | VectorLength         | ✔ |
| 61          | PlaySound            | ✘ | `PlaySound(tid, "sound"[, channel[, volume]])`: the channel, looping and attenuation arguments are ignored, and a tid that names nothing makes no sound.
| 97          | SetMusicVolume       | ✘ | A per world multiplier on the configured music volume, 0 to 1, reset when a map starts.
| 207         | Floor                | ✔ |
| 208         | Round                | ✔ |
| 209         | Ceil                 | ✔ |
| 300         | GetLineX             | ✔ |
| 301         | GetLineY             | ✔ |
| 401         | SetFogDensity        | ✘ |

## Line Specials From Scripts

An ACS function that the reference implements as a line special (`Thing_ChangeTID`, `TeleportOther`,
`Thing_Activate`, `SetPlayerProperty`, `ChangeCamera`, …) is compiled to a line-special opcode and arrives in
`WorldExecutor.CallSpecImpl`, which routes it through the same `SpecialManager` handling a map line uses.

- `SetPlayerProperty` supports `PROP_FROZEN`, `PROP_TOTALLYFROZEN` and `PROP_GODMODE`. A totally frozen player keeps
  only `+use`, as the reference's `CheckFrozen` does; a frozen one keeps looking and firing but cannot move. The other
  properties (fly, noclip, the powerups) are accepted but do nothing: a script gives a powerup with `GiveInventory`.
- `ChangeCamera(tid, who, revert)` draws the view through the actor with that tid, or hands it back to the player
  when the tid is zero or names nothing (the reference resolves an unknown tid to no camera, which reverts). A `who`
  of zero applies to the activating player; anything else applies to every player in the game, and a script whose
  activator is not a player always takes that every-player branch. `revert` arms the reference's
  `CF_REVERTPLEASE`: the view goes back to the player on the first tic they actually move. A later `ChangeCamera`
  with `revert` of zero leaves an armed hand-back alone, as the reference's `if (arg2)` does, and only handing the
  view back clears it.
- A view camera is an ordinary actor. The view is its origin plus its `CameraHeight` (half its height when the
  definition set none), its own angle and pitch, and none of the player's bob, quake, wall clipping or mouse-look
  offsets; the renderer draws the world from it, hides the weapon and the crosshair, and moves the sound listener to
  it. Input, autoaim, the status bar and messages stay on the player. The camera's entity id and the revert flag are
  saved with the player; the *pitch* and the path progress are not, so a save taken mid-cutscene comes back with the
  same position and yaw, level and still.
- A `MovingCamera` (editor number 9072) is a path follower over `InterpolationPoint` nodes (9070). The camera's
  `args[0] + 256 * args[1]` names the first node, `args[2]` selects a linear path (bit 0) and whether the yaw and
  pitch come from the node angles (bits 1 and 2) or from the direction of travel (bit 3), and `args[3]` names an
  actor to aim at. Each node reads `args[0]` as its pitch (degrees, positive down, clamped to ±89), `args[1]` as the
  octics to reach it (35 tics per 8), `args[2]` as the octics to hold, and `args[3] + 256 * args[4]` as the next
  node's tid. `Thing_Activate` starts the path; it runs once, node by node, and stops at the end. A spline needs four
  nodes and draws one segment per node past the third (n nodes, n−3 segments); it starts on the second and stops on
  the last node it can draw towards. A linear path needs two nodes and draws n−1 segments. Path progress is not
  saved, so a save taken mid-cutscene resumes the script with the camera still the view source but no longer moving.
  Node and script pitches are converted to the engine's positive-up `Entity.PitchRadians` when they are read.
- A special this engine does not implement is a no-op; the VM does not look at the result, so it neither fails nor
  stops the script. `-loglevel debug` logs every script line special and whether the engine accepted it.
