# ZScript Support (ZSharp)

Cerulion reads ZScript with its own frontend. Declarations are lowered onto the same actor definition
pipeline DECORATE uses, and functions are compiled to C# and loaded as a real assembly. There is no
bytecode VM, no JIT and no interpreter.

This file tracks what works today and what is deliberately ignored. Update it with the code, the same
way `ACS.md` and `UDMF.md` are kept current.

## Status

**Milestone M4 (in progress).** Declarations still load through DECORATE, and executable script code is compiled to C# and
run per entity or per world. On top of M1, a class can now use inline state code, the tier 1 `Actor` and
`EventHandler` surface, `CVARINFO` globals, `ThinkerIterator`, `Level`, local arrays, the `is` operator and
cross object script field and function access. A level's sectors, lines and sides are read through handles and
written back through the engine's own setters. Script fields are saved, and a save whose class changed its
saved fields resets that class's fields instead of misreading them. The acceptance target, Nash
Muhandes' RadiusDebug, loads, runs and renders its MODELDEF model without a single diagnostic.

## Pipeline

```
ZSCRIPT lump -> lexer -> parser -> semantic binder (typed tree)
             -> IZSharpCompilerBackend (Roslyn, in Compiler/)
             -> collectible AssemblyLoadContext
             -> one ZBehavior per entity, one ZEventHandler per world
```

- The frontend (`Core/ZSharp/{Lexer,Parser,Ast,Semantic}`) has no compiler reference.
- `IZSharpCompilerBackend` is the seam. `RoslynZSharpCompilerBackend` is the only implementation, and it
  lives in `Compiler/Cerulion.ZSharp.Compiler.csproj`, which is not part of any AOT publish.
- The generated assembly is keyed by a hash of the engine version, the backend version and the text of
  every source file in the unit, including each expanded `#include`, and cached on disk.

## Supported declarations

| Construct | Notes |
|---|---|
| `version "x.y"` | Recorded. Versions above 5 load with a warning. |
| `#include "path"` | Resolved relative to the including file, then to the archive root, preferring the includer's own archive. Depth limit 64, 16 MiB per lump and per compilation unit. `..` segments are rejected. |
| `class Name : Parent` | Parent resolves through DECORATE, ZScript, or the built in actor definitions. `: Actor` is accepted and means the native root. A class with no parent is an actor. `: EventHandler` makes a world event handler instead of an actor. |
| `class Name abstract` | `abstract`, `final`, `native` and the `play` / `ui` / `data` scopes, written after the name or after the parent (`class Canvas : Object native abstract` is the order the reference's own library uses). An abstract world level object is never instantiated, and an abstract actor keeps its definition so a mod can inherit from it. Scope rules are not enforced yet. |
| `class Name replaces Other` | Later definitions win, matching DECORATE. |
| `default { ... }` | Properties, `+FLAG` / `-FLAG`, and bare flags. Values are constant folded. |
| `states { ... }` | Labels, frames, durations (`4`, `-1`, `random(a, b)`), frame keywords (`Bright`, `Fast`, `Slow`, `NoDelay`, `CanRaise`, `Light`, `Offset`), numeric sprite names such as `0000`, and `A_*` actions. A trailing `;` is allowed after frames, branches and `goto`. |
| Inline state code | `POSS A 4 { Health = 100; }` compiles as a block bound to that frame. It runs when the frame is entered and sees `self` and `invoker`, the actor the frame acts on and the state owner that pointed the layer, and its `return` value is accepted for compatibility; `Fail` / `Stop` still come from the state. The block's id is unique to the compilation unit, so a frame that runs under a different class's behavior cannot match another class's block. A weapon class's blocks run on its hidden holder entity (see "Script execution"). |
| `Stop`, `Loop`, `Wait`, `Fail`, `Goto Label+offset` | As their DECORATE equivalents. `Goto Super::Label` is rewritten to the declared parent class. |
| `const` | `const NAME = expr;`, `const TYPE NAME = expr;`, and comma separated lists. |
| `enum` | `enum Name { A, B = 4, C }`. Members are reachable as `Name.Member` and, when unambiguous, bare `Member`. |
| Fields | `int counter;`, `static int shared;`, `readonly string label;`, several per line (`int a, b = 2;`), initializers, `private` / `protected`. |
| Functions | `void Tick()`, parameters with defaults, `return`, `virtual`, `override`, `final`, `static`, and the C style `void` parameter list meaning "no parameters". A `static` function cannot use `self`, `super`, or an instance field or function, because it has no instance to reach them through. |
| Statements | Blocks, local declarations (including `let`, several per line, and array locals), `if` / `else`, `while`, `do` / `while`, `for` (including `for (int i = 0, j = 0; ...)`), `switch` on integers, `break`, `continue`, `return`. An empty `case` falls through to the next one; a section with statements ends where it ends. |
| Expressions | Literals, `self`, fields, locals, calls, `Super.Method()`, `as`, numeric casts (`int(x)`, `double(x)`), class casts (`Actor(x)`), unary and binary operators, `?:`, assignment and compound assignment, `++` / `--`, vector members (`vel.X`, `vel.Length`), array indexing, `is`, and `..` / `+` string concatenation. |
| `is` | `target is "Inventory"` or `target is Inventory` becomes a definition hierarchy check. |
| Array locals | `String names[] = { "a", "b" };` is a fixed size array. The initializer list is the length; `names[i]` is bounds checked at run time. Array fields and `new` are still unsupported. |
| Truthiness | `if (target)`, `if (health)`, `if (count = Next())`, `target && other` test an object for validity and a number for non zero. |
| `name` | A string literal is accepted wherever a `name` is expected, and `==` / `!=` on names compares case insensitively. |

Property and flag names come from the DECORATE tables, so anything DECORATE accepts in a `default` block
is available to ZScript as well.

### Types

| ZScript | C# | Notes |
|---|---|---|
| `int`, `uint`, `float`, `double`, `bool` | same | |
| `string` | `string` | |
| `name` | `string` | Compared case insensitively. |
| `Vector3` | `ZVec3` | A plain value type; scripts cannot reach engine memory through it. `X`, `Y`, `Z`, `Length` and `LengthSquared` are readable. The components of `Scale` are also writable. Built from `(x, y, z)` or `Vector3(x, y, z)`. |
| `Vector2` | `ZVec2` | The same value type in two dimensions: `X`, `Y`, `Length`, `LengthSquared` and the arithmetic operators. Built from `(x, y)` or `Vector2(x, y)`. Comparing it with a `Vector3` is an error, and so is assigning one to the other, because the reference keeps them distinct. |
| `Color` | `int` | A packed `0xAARRGGBB` integer, so a script can store one in an `int` and pass one where an int is expected. `Color(alpha, red, green, blue)` and `Color(red, green, blue)` are the reference's two constructors; each component is clamped to 0..255, and the three argument form leaves alpha at 0 exactly as the reference does. |
| `TextureID` | `string` | A texture name. The empty string means "no texture". A string literal or a `name` converts to one. |
| `Font` | `string` | A font name, as the archive collection knows it. A string literal or a `name` converts to one. |
| an actor class | `ZEntityRef` | A handle, not a reference. See "Handles". |
| `ThinkerIterator` | `ZThinkerIterator` | `Create("Actor")` and `Next()`, a snapshot of the thinkers at creation. |
| `WorldEvent` | `ZWorldEvent` | The `thing` member of an event. |
| `PlayerInfo` | `ZPlayerInfo` | The player a status bar draws for, and `FindPSprite(layer)`. |
| `PSprite` | `ZPSprite` | One player sprite layer. A reference, so `PSprite psp = null` and `if (psp)` work. |
| `T name[]` | `IZScriptArray<T>` | Fixed size, built from an initializer list; `Size()` and indexing. A live view such as `Level.Sectors` is the same type, so either one can be held by a local. |
| `LevelLocals` | `ZLevelLocals` | The type of `Level`. Every member reads the live world, so `LevelLocals l = Level;` and `let l = Level;` are legal and a stale value can never describe a disposed map. |
| `Sector`, `Line`, `Side` | `ZSector`, `ZLine`, `ZSide` | Handles to level geometry, not copies. A reference, so `if (sector)` and `sector == null` work. |
| `SecPlane` | `ZSecPlane` | A sector's floor or ceiling plane, from `Sector.floorplane` / `ceilingplane`. |
| `FLineTraceData` | `ZLineTraceData` | One trace's result, declared by a script and filled by `LineTrace`. The reference declares it as a struct; here it is a reference, so assigning one to another shares it instead of copying the fields, and a script field of the type is refused. |
| `SectorTagIterator` | `ZSectorTagIterator` | The tag walk `Level.CreateSectorTagIterator(tag)` returns. |

A `Color`, a `TextureID` and a `Font` are value types with no identity and no `null`: nothing a script can do
to one can reach engine state.

Implicit conversions are widening numbers (`int` to `float` / `double`, `float` to `double`), `int` to
`Color` and `Color` to `int`, a string literal or a `name` to `TextureID` / `Font` (and back), `null` to a
class type, a subclass to its base, `string` to `name` and `name` to `string`. Everything else needs a
cast.

A class cast (`RadiusDebug(x)`, or the same thing written `x as RadiusDebug`) is checked against the
object's class and yields the null handle when it does not match, so the reference's
`let plr = MyPlayerPawn(e.Thing); if (plr)` idiom is safe. An upcast cannot fail and is compiled away; only a
downcast, or a cast between classes that are not related, emits the check.

#### `out` and `inout` parameters

A function may declare `out` and `inout` parameters, and a call passes an object to one like any other
argument. This engine implements them by sharing the object rather than by passing a reference to the caller's
storage, so:

- the parameter must be an object type — `Actor`, a wrapper class, or `FLineTraceData`. An `out int` or
  `out double` is refused with `ZS0016` rather than accepted and silently losing the write;
- the callee may read and write the object and the caller sees it, which is what `out FLineTraceData` needs. The
  only `out` parameter this engine declares is `LineTrace`'s, and the object it fills is the engine's result, so
  an `FLineTraceData`'s own members stay read only;
- assigning the parameter itself (`data = other;`) rebinds only the callee's own local;
- a null literal is only accepted for an `out` parameter, because a struct passed by value cannot be null. A
  local, a return value and an ordinary argument of the type are refused with `ZS0016`.

`in` is accepted and means nothing, exactly as in the reference.

### Native `Actor` surface

| Member | Notes |
|---|---|
| `int health` | Read and write, through any actor expression: `target.Health -= 10`. |
| `Vector3 pos` | Read only. Use `SetOrigin` to move. |
| `double angle` | Degrees, normalized to 0..360 on read. |
| `Vector3 vel` | Read and write. `vel.X`, `vel.Length` and the other members are readable. |
| `Actor target`, `Actor owner` | Read and write. Assigning `null` clears. |
| `double radius`, `double height` | Read and write. |
| `Vector3 scale` | Read and write; `Scale.X = double(radius) * 2` works. The reference declares `scale` as a `vector2`: `X` is the horizontal stretch and `Y` the vertical one. `Entity` keeps a scale per world axis, so `Y` is exchanged with `Z` at the boundary and a script's `Scale.Z` reads back as 1 and writes nothing. |
| `double floorz`, `double ceilingz` | Read only. |
| `bool bSolid`, `bShootable`, `bInvisible`, `bDropped`, `bSpecial`, `bIsMonster` | Read and write. |
| `bool IsDead()` | `health <= 0`. |
| `void A_Log(string)` | Writes through the engine log. A behavior may write 64 lines per tick; further calls are dropped with one summary line. |
| `void A_SetSize(double radius, double height, bool testpos = false)` | Same implementation the DECORATE frame action uses. `testpos` undoes the resize when the actor no longer fits. |
| `void A_GiveInventory(name item, int amount = 1)`, `void A_TakeInventory(name item, int amount = 1)` | Same implementation the frame actions use. A scripted item gets a hidden effect entity so its `DoEffect` runs. |
| `void SetOrigin(Vector3 pos, bool onGround = true)` | Moves the actor, optionally dropping it onto the floor. |
| `Actor Spawn(string className, Vector3 pos, int flags = 0)` | Runs the same definition lookup a DECORATE spawn does. `NO_REPLACE` is accepted. |
| `void Destroy()` | Removes the actor and runs its `OnDestroy` hook. |
| `void Tick()`, `void PostBeginPlay()`, `void DoEffect()`, `void OnDestroy()` | Virtual hooks the engine calls. Use `override`; `Super.Tick()` and `Super.OnDestroy()` call the engine base. |
| `void Initialize()` | Runs field initializers. Overriding it is not supported. |
| zero argument `A_*` actions | `A_Look`, `A_Chase`, `A_ClosetLook`, `A_ClosetChase`, `A_FaceTarget`, `A_Tracer`, `A_SargAttack`, `A_TroopAttack`, `A_SkelMissile`, `A_SkullAttack`, `A_VileChase`, `A_HealChase`, `A_SeekTracer`, `A_SpawnFly`, `A_KeenDie`, `A_LineEffect`, `A_WeaponReady`. Actions that read frame arguments are not in this table; the psprites ones are listed under "Player sprites". |
| `PlayerInfo player` | The player whose body this is, or an invalid handle for a non player. `player.FindPSprite(PSP_WEAPON)` is how a script reaches its sprite layers. |
| `A_Overlay(...)` and the rest of the psprites family | See "Player sprites". |
| `ThinkerIterator` | `ThinkerIterator.Create("Actor")`, then `Actor(it.Next())` in a loop. |
| `bool LineTrace(double angle, double distance, double pitch, int flags = 0, double offsetz = 0, double offsetforward = 0, double offsetside = 0, out FLineTraceData data = null)` | Casts a ray from the actor and fills `data` with what it hit; see "Ray casting". |

### Ray casting

`LineTrace` casts a ray from the actor and reports the first surface or actor it meets. The argument order and
defaults are the reference's, and so are the conventions that are easy to get wrong:

- `angle` is degrees, and `pitch` is degrees **positive downwards**, which is the reference's `pitch`; it is not
  the same sign as the engine's internal pitch, and the conversion is inside the member.
- `distance` is measured along the ray, so a steep ray covers less ground than a flat one.
- The ray starts at the actor's own height (`pos.Z`, which is its feet) plus `offsetz`, so `offsetz: 32` aims
  from 32 units up. `offsetforward` and `offsetside` move the start along the trace angle and to its right;
  `FLineTraceData` positions are world coordinates when `TRF_ABSPOSITION` / `TRF_ABSOFFSET` say so.
- The actor itself is never a hit.
- `data` may be left out or passed as `null` when only the answer matters, and it may be reused for any number
  of traces: every call refills it.

`FLineTraceData` is a value a script declares and hands over, and reading it never reaches engine memory:

```zscript
FLineTraceData data;
if (LineTrace(angle, 1024, 0, TRF_THRUACTORS, 32, 0, 0, data))
{
    if (data.HitType == TRACE_HitWall)
        A_Log(data.HitTexture);
    else if (data.HitType == TRACE_HitActor && data.HitActor)
        data.HitActor.Health -= 10;
}
```

| Member | Notes |
|---|---|
| `int HitType` | One of `TRACE_HitNone`, `TRACE_HitFloor`, `TRACE_HitCeiling`, `TRACE_HitWall`, `TRACE_HitActor`. The reference's `TRACE_CrossingPortal` and `TRACE_HasHitSky` are declared but never reported, because a trace here cannot cross a portal and `LineTrace` never asks for sky reporting. |
| `Actor HitActor`, `Line HitLine`, `Sector HitSector` | What was hit. `HitLine` is only set for a wall hit, so `if (data.HitLine)` is how a mod guards it. `HitSector` is the sector the ray was travelling in for a wall or plane hit, and the actor's own sector for an actor hit; a hit on a 3D sector plane reports the control sector that owns the plane. |
| `TextureID HitTexture` | The surface's texture: a wall's top, middle or bottom texture, or a sector's floor or ceiling flat. |
| `Vector3 HitLocation`, `Vector3 HitDir`, `double Distance` | Where the ray stopped, the unit direction it travelled in, and how far along that it went. On a miss the location is the end of the ray and the distance is the whole length. |
| `int LineSide` | 0 or 1, the side of `HitLine` that was hit. A one-sided line always reports 0, as the reference does. |
| `int LinePart` | Which of the side's textures: 0 top, 1 middle, 2 bottom. It is 0 unless a wall was hit. |
| `int SectorPlane` | 0 when a floor was hit, 1 when a ceiling was. |
| `int NumPortals` | Always 0. This engine has no line or sector portals. |

The members are read only: a write is `ZS0016` rather than a change to what the engine reported. `if (data)` is
true while the result still belongs to the current world, which is a holder test and not a "did it hit" test —
ask the call, or `HitType`.

The flags are the reference's `TRF_*` mask, and every one of them is honoured:

| Flag | Effect |
|---|---|
| `TRF_ABSPOSITION` | `offsetforward`, `offsetside` and `offsetz` are the ray's world position. |
| `TRF_ABSOFFSET` | The two horizontal offsets are world axes instead of the trace's own frame. |
| `TRF_THRUACTORS` | Passes every actor, so only a surface is reported. |
| `TRF_THRUSPECIES` | Passes actors of the shooter's own class (the reference's default species). A mod declared `species` is not modelled. |
| `TRF_THRUBLOCK` | Ignores `ML_BLOCKEVERYTHING`. |
| `TRF_THRUHITSCAN` | Ignores `ML_BLOCKHITSCAN`. |
| `TRF_NOSKY` | A sky surface is a miss, and the call returns false. |
| `TRF_ALLACTORS` | Considers every actor, not only the shootable ones. |
| `TRF_SOLIDACTORS` | Considers solid actors as well as shootable ones. |
| `TRF_BLOCKUSE` | A line's `ML_BLOCKUSE` flag blocks the trace. |
| `TRF_BLOCKSELF` | The lines that block the shooter itself (projectile, monster, player, floater) also block the trace. |

The trace is the engine's own hit scan with damage turned off, so it stops exactly where a bullet would. That
has three consequences worth knowing: a floor or ceiling is reported where the ray meets the plane of the sector
it is travelling in (not of every sector it crosses), a 3D floor is reported as the plane it is rather than as an
`F3DFloor` handle, and `Hit3DFloor` therefore does not exist here.

### Native `Weapon` surface

A weapon class is DECORATE side, so these read the definition the class was built with. They are read only:
one value belongs to every instance of the class, and writing it would change all of them.

| Member | Notes |
|---|---|
| `name AmmoType1`, `name AmmoType2` | The ammo the first and second attack use. The reference declares them `class<Ammo>`; this engine has no class handles, so they are names. Each falls back to the generic `Weapon.AmmoType` when only that was declared. |
| `int AmmoUse1`, `AmmoUse2`, `AmmoGive1`, `AmmoGive2` | Ammo used per shot, and given on pickup. The first attack's value falls back to the generic `Weapon.AmmoUse` / `Weapon.AmmoGive`. |
| `int MinSelAmmo1`, `MinSelAmmo2` | Ammo needed to auto-select the weapon. `MinSelectionAmmo1` is the DECORATE property spelling; it is not a ZScript member, as in the reference. |
| `int Kickback`, `SelectionOrder`, `SlotNumber` | Weapon behaviour and slot ordering. |
| `float BobSpeed`, `BobRangeX`, `BobRangeY` | Bobbing, as the reference declares it. |
| `name ReadySound`, `UpSound` | The sounds played when the weapon is ready and raises. This engine has no `sound` type, so they are names. |
| `Weapon SisterWeapon` | The named sister weapon, as its hidden holder. Only a script weapon has one, so an unscripted sister reads as an invalid handle. |

A class whose parent is a DECORATE weapon (such as `class MyGun : Pistol`) resolves its base to this
class, so `self.AmmoUse1` reads the definition. A weapon reached through `invoker` is an `Actor` handle, so
cast it first: `Weapon(invoker).AmmoUse1`.

The generic and numbered DECORATE forms are separate fields in this engine, so the numbered one wins when
it was declared and the generic one fills in otherwise. The reference has one field per attack with two
property spellings, so its rule is simply "the last declaration wins"; the two differ only for a class that
declares both forms, which is rare.

### Globals and engine values

| Global | Notes |
|---|---|
| `CVARINFO` names | `server int radiusdebugmode = 0;` declares a cvar a script can read and write as a global. `compat_nopassover` is always declared and reads the compatibility setting. |
| `Level` | The level object, of type `LevelLocals`. See "Level and geometry". |
| `Console.Printf(format, ...)` | A `printf` subset (`%s`, `%d`, `%f`, `%x`) with `\c[NAME]` colour codes. The line goes to the console. It is a `vararg` native call, so any number of extra arguments is accepted and each one is boxed. |
| `consoleplayer` | `0`. This engine is single player. |
| `gametic`, `leveltime` | Tics, from engine start and from the level clock. |
| `smallfont` / `SmallFont`, `bigfont` / `BigFont`, `ConFont` | The standard fonts, as `Font` values. |
| `multiplayer`, `netgame` | `false`. |
| `viewactive` | `true` while a level view is being drawn. |
| `automapactive` | `true` while the automap is shown. |

### Level and geometry

`Level` is a `LevelLocals` value, so it can be stored in a local, passed to a function and given a declared
type; every member reads the world the script is running in. The geometry members hand out handles and the
three arrays are live views over the world's own lists.

| `Level` member | Type | Notes |
|---|---|---|
| `time`, `totaltime` | `int` | Tics, from the map clock and the engine clock. Divide by 35 for seconds. |
| `partime`, `sucktime` | `int` | Seconds, as the MAPINFO entry declares them. |
| `levelnum`, `cluster` | `int` | From the MAPINFO entry. |
| `levelname` | `string` | The MAPINFO title, which is the reference's `Level.LevelName`. A `$` lookup resolves through the language table; a map that declares no name reads its lump name rather than an empty string. |
| `mapname` | `string` | The lump name, such as `MAP01`. |
| `airsupply` | `int` | Tics a player can stay submerged. MAPINFO writes it in seconds and the parser converts; `0` means the level never drowns anyone. |
| `pixelstretch` | `float` | `1.2`, the Doom pixel aspect, as the reference declares it. |
| `total_secrets`, `found_secrets`, `total_items`, `found_items`, `total_monsters`, `killed_monsters` | `int` | The level statistics. |
| `sectors`, `lines`, `sides` | `Array<…>` | Live views: the length and the elements come from the world, so they cannot go stale. |
| `PointInSector(Vector2)` | `Sector` | The sector a position is in, by BSP lookup. |
| `IsPointInLevel(Vector3)` | `bool` | True inside the map: the point must be on the front side of every one sided line of its subsector and between that sector's planes. |
| `Vec2Diff`, `Vec3Diff`, `Vec2Offset`, `Vec3Offset` | vector | The reference applies a portal transform here; there are no portals in this engine, so they are the plain difference and sum. The offset forms take the optional `absolute`. |
| `CreateSectorTagIterator(int)` | `SectorTagIterator` | Walks the sectors that carry a tag: `while ((i = it.Next()) >= 0)`. |

| `Sector` member | Type | Notes |
|---|---|---|
| `Index()`, `sectornum` | `int` | The sector's index. |
| `lightlevel` | `int` | Read and written. A write goes through the engine's sector light setter, which also sets both planes, so the change reaches the renderer's light pass for floors, ceilings and walls. That setter is the one every light special in the engine uses, so a plane light written separately earlier is overwritten by a later sector write; the reference's setter touches only the sector field. |
| `special` | `int` | Read only. The sector's special as this engine interprets it: a Hexen or UDMF map's number is the map's own, while a Doom format special is translated at load, so a Doom secret sector reads 73 (the engine's `Secret`) where the reference reports the raw 9. The behaviour behind it is set up at load, so writing the number would not apply the effect. |
| `friction`, `gravity` | `double` | Read and written. |
| `floorplane`, `ceilingplane` | `SecPlane` | |
| `CenterFloor()`, `CenterCeiling()` | `double` | The plane's height at the sector's centre point, which is the bounding box centre for more than three lines and the endpoint average otherwise. |
| `lines` | `Array<Line>` | The sector's lines. |
| `CountTags()`, `GetTag(int)` | `int` | All of a sector's tags, not just the first. |
| `GetTexture(int)` | `TextureID` | The flat, where 0 is `Sector.floor` and 1 `Sector.ceiling`. |
| `GetLightLevel()` | `int` | |
| `SetLightLevel(int)`, `ChangeLightLevel(int)` | | The reference's two light functions. The value is clamped to the engine's `short` range, not to 0..255, exactly as the reference clamps it. |
| `GetPlaneLight(int)`, `SetPlaneLight(int, int)` | `int` | One plane's own light, which a light transfer line also writes. A plane light is not what the renderer's light buffer reads for a flat or a wall (that is the sector's `lightlevel`), so a plane-only change is stored and saved but usually invisible; use `lightlevel` to change what is drawn. |
| `SetTexture(int, TextureID)` | | A flat by name. The name is looked up in the flat namespace, and a name the mapset does not define leaves the plane as it was and logs `ZS0006` once. |
| `SetXOffset`, `AddXOffset`, `SetYOffset`, `AddYOffset` | `(int, double)` | The plane's texture offset, where 0 is `Sector.floor` and 1 `Sector.ceiling`. |
| `SetXScale`, `SetYScale` | `(int, double)` | The plane's texture scale, one axis at a time. The engine stores 0 for "unscaled", which is why a single axis can be set without disturbing the other. |
| `SetAngle(int, double)` | | The plane's texture rotation in degrees, which is the unit the reference's `SetAngle` takes; the engine stores the radian value the renderer rotates the texture coordinates by. |
| `SetFade(Color)`, `SetFogDensity(int)` | | The sector's fog colour and density, which the engine keeps together: each call keeps the other value. |
| `MoveFloor(speed, dest, crush, direction, hexencrush, instant = false)`, `MoveCeiling(speed, dest, crush, direction, hexencrush)` | `int` | One step of a plane move. `dest` is the reference's destination plane distance (`D`), not a height: a flat floor's `D` is `-height` and a flat ceiling's is `height`, so `s.MoveFloor(8, s.floorplane.D + 8, -1, -1, false)` lowers the floor eight units, and `s.MoveCeiling(8, s.ceilingplane.D + 8, -1, 1, false)` raises the ceiling eight. `speed` is a positive height per call and `direction` is `-1` down or `1` up. `crush < 0` means the move does not crush anything. The result follows the reference's `EMoveResult`: `Sector.MOVE_PASTDEST` when the plane reached the destination (even if it crushed or blocked something on the way, and also when the engine left it at the destination), `Sector.MOVE_CRUSHED` when the step was stopped before the destination, whether it crushed an entity or was blocked by one, and `Sector.MOVE_OK` while it is still travelling freely. A floor is never raised through the ceiling and a ceiling is never lowered through the floor. The reference's `instant` is accepted but not implemented: it snaps the entities a plane carries rather than interpolating them, which this engine's mover does not distinguish. A mod drives a move itself: one call is one step, so call it per tic. |

| `Line` member | Type | Notes |
|---|---|---|
| `Index()` | `int` | The line's index. |
| `v1`, `v2`, `delta` | `Vector2` | This engine has no shared vertex pool, so the endpoint is its position rather than a `Vertex`; `l.v1.p` is `l.v1` here. |
| `special` | `int` | Read and written. The engine's special number; a Doom format map's special is translated at load, as the reference does. A write keeps the line's arguments and updates the blockmap, so a hitscan reaches the line with its new special. |
| `alpha` | `double` | Read only, because the wall geometry is baked and this engine has no event that would redraw it. |
| `frontsector`, `backsector` | `Sector` | The back sector is an invalid handle on a one sided line. |
| `sidedef` | `Array<Side>` | Two entries; the second is invalid on a one sided line. |
| `args` | `Array<int>` | The five special arguments, read and written element by element (`args[0] = 1`). The array itself cannot be replaced. Writing the first argument clears the UDMF string form of it. |
| `GetHealth()`, `GetHealthGroup()` | `int` | |
| `SetHealth(int)` | | Arms a line the map did not make destructible: the value is clamped at zero and the line gets its own health rather than sharing the engine's default instance. |
| `Activate(Actor activator, int side, int type)` | `bool` | Fires the line's special the way the engine's own use key would: the line's activation bits, its lock and whether it was already used decide whether it fires, and `side` (0 front, 1 back) is the side the caller counts as being on. `type` is the reference's `SPAC_*` activation mask: `SPAC_Use` / `SPAC_UseThrough` / `SPAC_UseBack` / `SPAC_MUse` select a use, `SPAC_Cross` / `SPAC_MCross` / `SPAC_PCross` / `SPAC_AnyCross` a cross, and `SPAC_Impact` / `SPAC_Push` / `SPAC_MPush` an impact. The mask is reduced to one family, the first this engine matches (use, then cross, then impact), so a combined mask can be refused where the reference's own mask test would pass; a mask with no family fires nothing. The return value is whether the special actually ran, so a special that finds no sector (a tag with no matching sector, for instance) reports false where the reference reports the activation as used; a tag-based special needs `args[0]` to be the target sector's tag. |

| `Side` member | Type | Notes |
|---|---|---|
| `Index()` | `int` | The side's index. |
| `sector`, `linedef` | `Sector`, `Line` | |
| `Light` | `int` | The side's raw light level, read only: it is baked into the wall geometry, which this engine only rebuilds on a sector or plane change. |
| `GetTexture(int)` | `TextureID` | 0 is `Side.top`, 1 `Side.mid` and 2 `Side.bottom`. |
| `SetTexture(int, TextureID)` | | A wall texture by name, resolved in the wall texture namespace, with the same refusal and `ZS0006` warning as a flat. |
| `GetTextureXOffset`, `GetTextureYOffset` (int), `GetTextureXScale`, `GetTextureYScale` (int) | `double` | The engine keeps one offset for the whole side and applies it to all three tiers, so every tier reads the same offset. |

| `SecPlane` member | Type | Notes |
|---|---|---|
| `Normal`, `D` | `Vector3`, `double` | The plane equation in the reference's orientation: a flat floor is `(0, 0, 1)` with `D = -height` and a flat ceiling `(0, 0, -1)` with `D = height`, which is what the plane distance a `MoveFloor` takes is measured against. |
| `isSlope()` | `bool` | True when the normal is not vertical. |
| `PointOnSide(Vector3)` | `int` | 1 above, -1 below and 0 within the reference's epsilon. |
| `ZatPoint(Vector2)` | `double` | The plane's height at a map position, which is how a sloped sector is read. |

**Handles.** A `Sector`, `Line`, `Side` or `SecPlane` is a world id and an index, never the engine object, so
it cannot keep a disposed map alive. An invalid handle is inert: reading it yields zero, or the engine's own
default where that is not zero (`gravity` is 1, `alpha` is 1, a scale is 1), writing does nothing, `Index()` is -1
and `if (handle)` is false, which is the same policy the entity handles use.
Two handles compare equal when they name the same object, `== null` and `!= null` are safe, and `is` is
rejected because a handle is already typed. An index outside an array faults the behavior (`ZS0020`), because
that is a script bug rather than staleness.

**Saving.** A `Sector`, `Line` or `Side` held in an instance field is saved as its index and re-stamped with
the world that loads it, so it names the same object after a load. A field of any other wrapper class
(`LevelLocals`, `PlayerInfo`, `PSprite`) has no serialized form and is rejected with `ZS0016`, which is what
used to break the whole script; a status bar is exempt because it is rebuilt from the live world and never
saved. Static fields are not saved at all.

**Writing.** A writable member is a property or a function of the handle, and every one of them calls the
engine's own setter, which is what makes the change real. The renderer reconciles from events
(`SectorLightChanged`, `PlaneTextureChanged`, `SideTextureChanged`, `SectorPlaneTransformed`,
`SectorFogColorChanged`) rather than from the data change flags, so a write that only set the field would be
invisible; the same setters raise the flags the save stores, so a write survives a save and load. A member with
no engine path stays read only instead of being silently ineffective, which is why `Line.alpha`, `Side.Light`,
the side offsets and scales, `Sector.special` and the plane flags cannot be written. A texture or flat name the
mapset does not define is refused with a `ZS0006` warning for the same reason, and writing through an invalid
handle still does nothing, an element of `args` included.

A plane move is a different shape: `Sector.MoveFloor` and `MoveCeiling` perform one complete step and report
what happened, exactly as the reference's own one-step functions do, so a mod that wants a continuous move
calls them once per tic from its own `Tick`. Each step is reconciled as a plane change with no animation, so
the moved plane's static geometry is rebuilt once per call rather than staying in the renderer's dynamic pass
the way an engine elevator does; that is correct but costs one rebuild per step.

**Not exposed.** `Vertex` and `Level.Vertexes` (no shared pool), the natives that return several values at
once (`Line.GetMidTexturePosition`, `Sector.GetFriction`, `FindLowestFloorSurrounding`, …), `Line.flags` and
`Side.Flags` (this engine keeps line and side flags as named fields, not the reference's bit mask, so a bit
test would report false for a flag the map set), `Side.SetTextureXOffset` and the side scale setters,
`Sector.SetSpecial` / `TransferSpecial` / `SetColor` / `SetAlpha` / `SetBase` / `SetPlaneTexZ`, the optional
`floorclip` argument of the reference's `Sector.SetTexture` (this engine has no floor clip state to adjust, so
the member takes two arguments), `Level.gravity` / `aircontrol` / `airfriction` / `maptime` / `starttime`,
`Level.ExecuteSpecial`, the UDMF property getters, portals and 3D floor objects, array mutation (`Push`,
`Pop`, `Resize`, …), `foreach` and geometry creation. A member that is not here is an unknown member
diagnostic rather than a silent zero.

### Engine constants

The constants a mod reads without declaring anything. Their values are copied from the reference port, so a
mod that compares or passes one gets the number the reference would give it. A declaration of your own with
the same name wins, so these can be shadowed.

| Constant | Notes |
|---|---|
| `DTA_*` | The `DrawTextureTags` values (`DTA_Alpha`, `DTA_320x200`, `DTA_SrcX`, …), starting at `TAG_USER = 1<<30`. |
| `FSMode_*` | The `EScaleMode` values, including `FSMode_Fit320x200 = 1000`. |
| `STYLE_*` | The `ERenderStyle` values. Carried so a mod that mentions one parses; render styles are not implemented. |
| `TEXTCOLOR_*` | The text colour escape sequences (`"\034A"` style), usable as prefixes inside a string. |
| `Font.CR_*` | The `Font` colour ranges, plus `Font.NUM_TEXT_COLORS`. |
| `TexMan.Type_*` / `TexMan.TYPE_*`, `TexMan.TryAny` and the other `TexMan` flags | Texture lookup types and flags. |
| `PSprite.WEAPON`, `PSprite.FLASH`, `PSprite.STRIFEHANDS`, `PSprite.TARGET*` | The psprite layer ids. `WEAPON` is 1 and `FLASH` is 1000. |
| `PSP_WEAPON`, `PSP_FLASH`, `PSP_STRIFEHANDS`, `PSP_TARGET*` | The same layer ids under the names the actions use. |
| `Sector.MOVE_OK`, `Sector.MOVE_CRUSHED`, `Sector.MOVE_PASTDEST` | What `MoveFloor` and `MoveCeiling` report. |
| `SPAC_*` | The reference's line activation mask, which is the `type` argument of `Line.Activate`: `SPAC_Cross`, `SPAC_Use`, `SPAC_Impact`, `SPAC_AnyCross`, `SPAC_UseBack`, and the rest, with `SPAC_PlayerActivate` as their union. |
| `TRF_*` | The reference's `ELineTraceFlags`, the `flags` argument of `LineTrace`: `TRF_ABSPOSITION`, `TRF_THRUACTORS`, `TRF_NOSKY`, `TRF_BLOCKSELF` and the rest. |
| `TRACE_*` | The reference's `ETraceResult`, which is what `FLineTraceData.HitType` reports: `TRACE_HitNone`, `TRACE_HitFloor`, `TRACE_HitCeiling`, `TRACE_HitWall`, `TRACE_HitActor`, and the two this engine never reports. |
| `WOF_*` | `A_OverlayOffset` / `A_OverlayScale` flags: `KEEPX`, `KEEPY`, `ADD`, `INTERPOLATE`, `RELATIVE`, `ZEROY`. |
| `PSPF_*` | The psprite flags `A_OverlayFlags` sets. `ADDWEAPON`, `ADDBOB` and the alpha are the ones this engine draws. |
| `Sector.floor`, `ceiling`, `walltop`, `wallbottom`, `sprites` | The plane position the sector methods take, as the reference's `EPlane` declares them. |
| `Side.top`, `mid`, `bottom` | The wall texture tier for `Side.GetTexture` and the offset and scale reads. |

### Vararg native calls

A native function declared `vararg` accepts any number of extra arguments after its fixed ones. Each extra
argument is boxed and passed as one list; the callee reads it with a typed reader, so a missing or mistyped
value becomes a default rather than an exception. An array has no boxed form and is rejected with `ZS0016`.
`Console.Printf` and the tag-taking drawing calls (`Screen.DrawTexture`, `DrawText`, `DrawChar`) are the
`vararg` functions a script can reach.

### World event handlers

A class that extends `EventHandler` is not an actor and has no definition. One instance exists per world and
the engine calls these hooks:

| Hook | When |
|---|---|
| `WorldLoaded(WorldEvent e)`, `WorldUnloaded(WorldEvent e)` | After the world is populated and before it is disposed. `e.IsSaveGame` is true when the world was rebuilt from a serialized model (a save game or a state preserving map restart), which is the usual guard against redoing setup the restored world already has. |
| `WorldTick()` | Once per tic, after entity ticking. |
| `WorldThingSpawned(WorldEvent e)`, `WorldThingDestroyed(WorldEvent e)`, `WorldThingDied(WorldEvent e)` | When an entity is created, destroyed or killed. `e.Thing` is the handle. |

The names and signatures follow the reference port's `events.zs`, so an override is written exactly as a mod
already writes it. `WorldEvent` exposes `Thing`, `IsSaveGame` and `IsReopen`; `IsReopen` is always false
because this engine has no hubs, and the damage fields are not modelled.

`WorldLoaded`, `WorldTick` and the entity events are available; a handler has no `self` and cannot use actor
instance members.

A handler only runs when the mod asks for it, which is the reference's rule. Two lists are read, in this
order:

| Where | Key | Meaning |
|---|---|---|
| `gameinfo` block of `ZMAPINFO`/`MAPINFO` | `AddEventHandlers = "A", "B"` | Appends to the game-wide list. |
| `gameinfo` block of `ZMAPINFO`/`MAPINFO` | `EventHandlers = "A", "B"` | Also appends: it is the same list under its other spelling, so a mod adds to the base game's handlers instead of replacing them. |
| map block of `ZMAPINFO`/`MAPINFO` | `EventHandlers = "A", "B"` | The handlers for that map, appended to the ones inherited from `defaultmap`. |

Both lists are applied (game-wide first, then the map's) and a repeated name is created once. A class the unit
compiled but nothing lists does not run, and the log names it once per map so the omission is visible. A listed
name that is not a compiled `EventHandler` class is a warning, not a fatal error: the world still loads. A
handler subclass that declares nothing shares its base class's generated type, so listing either name
instantiates the one instance that type holds, and it is saved under the class that owns the type. An
`abstract` handler is never instantiated. These keys are read from the `gameinfo` block only; the separate
`GAMEINFO` lump is a startup-info file (`STARTUPTITLE` and friends) and has no event handler keys in the
reference either, so there is nothing to read there. An old, unbraced `MAPINFO` block has no `=` (the
reference's parser skips assignment only for the braced format), so a list there is written
`EventHandlers "A", "B"`; a `ZMAPINFO` block is braced and uses `= `.

A loaded save restores each listed handler's fields; a saved handler whose class is no longer listed is
dropped with a log line.

### The scripted HUD

Drawing happens inside a frame hook. The engine captures a screen target for the duration of the hook, every
`Screen` call writes into it immediately, and there is no queued command list and no other thread involved.

| Hook | When |
|---|---|
| `RenderUnderlay(RenderEvent e)` on an `EventHandler` | At the start of the HUD pass, over the 3D view and under everything else the HUD draws. |
| `BaseStatusBar.Draw(int state, double TicFrac)` | Where the engine's own status bar would be drawn. `state` is 0 for the normal bar and 1 for the fullscreen HUD. |
| `RenderOverlay(RenderEvent e)` on an `EventHandler` | At the end of the HUD pass, over the HUD as well as the view. |

Both frame hooks receive a `RenderEvent` with `ViewPos`, `ViewAngle`, `ViewPitch`, `ViewRoll`, `FracTic` and
`Camera`. They are called every frame while the HUD is drawn; a menu, the console, the automap-only view and a
paused game do not call them, so a mod cannot draw over those. A `Screen` call outside a frame hook is dropped
and reported once per class as `ZS0021`; the class keeps running.

#### `BaseStatusBar`

A class that extends `BaseStatusBar` is not an actor and has no definition. One instance exists per world,
created after the world is populated, and it is never saved: everything it shows is derived from the live
world each frame.

| Hook | When |
|---|---|
| `Init()` | Once, after the world is populated. Layout constants belong here. |
| `AttachToPlayer(PlayerInfo player)` | Right after `Init`, and again after a respawn, because a respawn creates a new player object. `CPlayer` holds the result. |
| `Tick()` | Once per tic, charged to the script event timer. |
| `ScreenSizeChanged()` | When the HUD's size changes, including the first frame, so the bar can redo its layout. |
| `Draw(int state, double TicFrac)` | Per frame, with a screen target captured. |
| `GetTopOfStatusBar()` | Asked for the bar's top edge in screen pixels from the top; the engine raises the weapon by half the space the bar covers. |
| `DrawCrosshair(double TicFrac)` | When the engine would draw its own crosshair, which it skips when this is overridden. |

`CPlayer` is a `PlayerInfo` with `mo` (an actor handle), `health` and `armor`. A bar that overrides `Draw`
owns the status bar, and the engine's own JSON bar is not drawn for it; a bar that does not override it only
gets its other hooks, and the native bar is drawn as usual. Overriding `Draw` on a script base class counts:
the subclass inherits the generated override. A class that declares no `Draw` of its own therefore still owns
the bar when a script ancestor declares one.

A mod that declares several bar classes gets the most derived one. That is the normal base/derived shape and is
not warned about; unrelated bar classes are, with one warning.

The class's field and `static` initializers run once before `Init`, so
`int panelTop = 12;` is 12 by the time any hook runs.

A bar that owns the HUD also takes over the message line the engine's bar would have drawn: the "picked up a
shotgun" style text is rendered by the native bar, so a mod that replaces the bar has to draw its own. The
console log and the centred messages are separate and still draw.

#### `Screen`

Coordinates are real framebuffer pixels from the top left, y down, unless a call asks for a virtual space.
`Screen.GetWidth()` and `GetHeight()` report the space currently in effect, so a layout and the calls that
draw it always agree.

| Function | Notes |
|---|---|
| `GetWidth()`, `GetHeight()`, `GetTextScreenSize()` | The drawing surface, or 0 / `(0, 0)` outside a frame hook. Measuring never reports a warning: nothing was drawn. |
| `GetAspectRatio()` | The surface's aspect ratio, or 1.0 outside a frame hook. |
| `DrawTexture(TextureID tex, bool animate, double x, double y, ...)` | `animate` is accepted and ignored: the texture manager already resolves an animated texture. |
| `DrawText(Font font, int normalColor, double x, double y, String text, ...)`, `DrawChar(...)` | `normalColor` is a `Font.CR_*` value. A tint multiplies the glyph, so a pre-tinted font such as Doom's `SmallFont` cannot be recoloured; use a grayscale font. |
| `DrawLine`, `DrawThickLine`, `DrawLineFrame`, `Clear` | Drawn in the current space; they take no tag list, so they are always real pixels unless a virtual dimension is already pushed. |
| `SetClipRect(x, y, w, h)`, `ClearClipRect()` | The clip applies to the queued quads, not to the GL scissor, so it stays correct under a virtual resolution and under `SetOffset`. A zero width or height clips everything away rather than clearing the clip. The engine clears it after each hook and after the status bar, so a forgotten clip cannot crop the rest of the frame; clear it yourself when only part of your own drawing should be clipped. |
| `SetOffset(x, y)` | Returns the previous offset so a caller can restore it. |
| `GetTextureWidth` / `GetTextureHeight` / `GetTextureLeftOffset` / `GetTextureTopOffset` | Read the archive collection, so they work from `Init` as well as from a frame hook. Both offset functions are 0: this engine's texture resources carry no drawing offset. |

Tags honoured: `DTA_Alpha`, `DTA_Color` / `DTA_FillColor`, `DTA_ScaleX` / `DTA_ScaleY` (text scales uniformly
by the smaller of the two), `DTA_DestWidth` / `DTA_DestHeight`, `DTA_VirtualWidth` / `DTA_VirtualHeight`,
`DTA_320x200`, `DTA_Clean` / `DTA_CleanNoMove`, `DTA_KeepRatio`, `DTA_SrcX` / `DTA_SrcY` / `DTA_SrcWidth` /
`DTA_SrcHeight`, `DTA_LeftOffset` / `DTA_TopOffset`, `DTA_CenterOffset`, and the `F` variants of the size and
offset tags. Any other tag is skipped and reported once per session as `ZS0006`.

#### `Font` and `TexMan`

| Function | Notes |
|---|---|
| `Font.StringWidth(String text, bool localize = true)`, `GetHeight()`, `GetCharWidth(int)`, `CanPrint(...)` | Measured from the font's glyphs, so they work outside a frame hook and a bar can lay itself out in `Init`. Colour escapes are skipped. |
| `Font.FindFont(Name)`, `Font.GetFont(Name)` | A font name, or the empty string / the small font when it is missing. |
| `TexMan.CheckForTexture(String name, int usetype = Type_Any, int flags = TryAny)` | Resolves a texture name; the empty string means it was not found. This engine has one flat texture namespace, so the use type does not change the answer. |
| `TexMan.GetScaledSize(TextureID)`, `GetName(TextureID)`, `TextureID.IsValid()` | Size and name of a texture, and whether it resolved. |

The HUD grid factors `CleanXFac`, `CleanYFac`, `CleanWidth` and `CleanHeight` are available as globals. The
factor is the reference's: one value for both axes from a 400x240 grid, at least 1 and stepped down from 4, so
1920x1080 gives 3. `CleanWidth` and `CleanHeight` are the surface in those clean units (`width / factor`), not
in real pixels. Outside a frame hook the factor is 1 and the widths are the 320x200 grid.

### Player sprites

A player's weapon, its flash and anything a mod adds are layers of one table, ordered by id. The engine's
weapon code advances layer 1 and layer 1000 the same way it always did, so a mod that only adds an overlay
cannot disturb a vanilla weapon.

| Layer | Meaning |
|---|---|
| `PSP_WEAPON` (1) | The weapon sprite. Its offset is the player's weapon offset, which is what raise, lower and bob already move. |
| `PSP_FLASH` (1000) | The weapon's flash, drawn over the weapon and at the weapon's offset. |
| any other id | An overlay a mod created. Layers are drawn in id order, so a higher id is drawn later (on top). |

| Member | Notes |
|---|---|
| `PSprite PlayerInfo.FindPSprite(int layer)` | The layer, or an invalid handle a script tests with `if (psp)`. |
| `int ID`, `PlayerInfo Owner`, `Actor Caller` | `Caller` is the weapon that pointed the layer, as its hidden holder entity, or the player when a player state did; it is read and write, and a write maps the actor's class to the weapon this player owns (or clears it). `ID` and `Owner` are read only. |
| `double X`, `Y` | Read and write, in the 320x200 units the HUD draws in: 32 is the top of the weapon area and 128 the bottom. |
| `double Alpha`, `Vector2 Scale`, `int Tics` | Read and write. `Alpha` is clamped to 0..1, and `Tics` is the frame's remaining time. `Scale` is assigned as a whole vector; a component write (`psp.Scale.X = 1`) is rejected. |
| `Name Sprite`, `int Frame` | Read only: the sprite lump and the frame letter index the layer is on. |

| Action | Notes |
|---|---|
| `bool A_Overlay(int layer, statelabel start, bool nooverride = false)` | Points a layer at a state label, creating it when it does not exist. False when the label is missing or `nooverride` is set and the layer already exists. `A_Overlay(layer)` with no state allocates an empty layer, so a later offset or alpha call has something to act on. The label is a string here, with the reference's `"Label+2"` offset syntax. |
| `A_OverlayOffset(int layer = PSP_WEAPON, double wx = 0, double wy = 32, int flags = 0)` | Sets or adds the offset. `WOF_KEEPX`, `WOF_KEEPY`, `WOF_ADD` and `WOF_INTERPOLATE` are honoured; `WOF_RELATIVE` is accepted and ignored. |
| `A_WeaponOffset(double wx = 0, double wy = 32, int flags = 0)` | `A_OverlayOffset` for layer 1. |
| `A_OverlayAlpha(int layer, double alph)`, `A_OverlayScale(int layer, double wx = 1, double wy = 0, int flags = 0)` | Alpha and scale. A zero `wy` copies `wx` unless `WOF_ZEROY` is set. |
| `A_OverlayFlags(int layer, int flags, bool set)` | Sets or clears `PSPF_*` bits. Layer 1 always adds the weapon bob, so clearing `PSPF_ADDBOB` on the weapon layer stores the flag but does not change the draw. |
| `int A_ClearOverlays(int start = 0, int stop = 0, bool safety = true)` | Removes the layers in the range and returns how many went. The defaults mean everything, and `safety` keeps the weapon, its flash, the Strife hands and the targeter range. |

A DECORATE weapon state can call the same actions, as in `A_Overlay(1001, "Glow")`. A frame action reads the
arguments of the frame that triggered it, so a weapon's own arguments are used even though the entity that
runs the frame is the player.

A layer other than 1 and 1000 resolves its label against the class the call is written in: the weapon whose
state is running, else the player's own class. The animated weapon is the last fallback, so a weapon-only
label stays reachable from a player state. An `A_Overlay(1001, "Glow")` written in a weapon state therefore
means the weapon's `Glow`, and one written in a player state means the player's, which is the reference's
rule. A label only one of the two classes defines is found either way.

A layer that reaches a `Stop` frame stops drawing. A `Stop` frame with positive tics clears the layer when
they run out, so its action does not run again; a `-1` tic frame is held and keeps drawing.

An overlay always draws rotation 0 of its frame, as a first person sprite does. A state taken from an actor
that has rotations therefore shows the front view (`PLAYA1`), and the HUD finds it through the sprite table
instead of building a lump name, which would ask for a `PLAYA0` that does not exist.

### Randomness

`Random`, `FRandom`, `Random2`, `RandomPick`, `FRandomPick` and `SetRandomSeed` are the reference's
intrinsics, including the `[Name]` suffix that picks a stream. A stream is seeded from the world seed and the
stream's name, so asking for a new stream never shifts an existing one and two names give two sequences.

| Call | Result |
|---|---|
| `int Random(int min, int max)`, `Random()` | An integer in the range, inclusive. No arguments means 0..255. |
| `double FRandom(double min, double max)` | A real in the range. |
| `int Random2(int mask = 255)` | `(rand & mask & 255) - (rand & mask & 255)`, the reference's spread helper. |
| `int RandomPick(int a, int b, ...)`, `double FRandomPick(...)` | One of the given values, chosen with the stream. Only numbers are accepted. |
| `void SetRandomSeed(int seed)` | Resets one stream. Without a suffix it resets the default stream, which is not the stream `Random[Loot]` draws from; write `SetRandomSeed[Loot](42)` for that. |
| `CRandom`, `CFRandom`, `CRandom2`, `CRandomPick`, `CFRandomPick`, `CSetRandomSeed` | The same calls on a separate client side stream, so a HUD cannot move the simulation's sequence. |

The streams belong to the world, not to the engine: a script's `Random` calls never move the Doom generator
that drives monster behaviour and demo playback. The seed is a fixed constant rather than a per game time
seed, so a demo replays a scripted mod's randomness; the trade is that a new game starts the same sequence.
A stream name is hashed as written, so `Random[Loot]` and `Random[loot]` are two streams, as they are in the
reference. Stream state is part of the save, so a load continues where the save was.

## Not supported

Reported, never guessed at. A class that uses one of these keeps its actor definition but gets no
behavior, because a half applied class looks like an engine bug.

| Construct | Diagnostic |
|---|---|
| Array fields (`int values[8];`) and `new` | `ZS0016` / `ZS0002`, class does not execute |
| `Array<T>` as a declared type (`Array<Sector> list`) | `ZS0002`, only a `T name[]` local or an inferred `let` can hold an array |
| `is` against a handle or any wrapper class (`if (sector is Sector)`) | `ZS0016`, a handle is already typed |
| A non-static field of a wrapper class that is not a geometry handle (`LevelLocals`, `PlayerInfo`, `PSprite`, `FLineTraceData`) | `ZS0016`, it has no serialized form; a status bar is exempt |
| `out` or `inout` on a value type (`void Foo(out int amount)`) | `ZS0016`, only an object can be passed by out here |
| A local or assignment of a struct type set to `null` (`FLineTraceData data = null;`) | `ZS0016`, a struct value always exists |
| `struct`, `mixin`, `properties`, `flagdef` | `ZS0006` |
| `foreach`, `try` / `catch` | `ZS0002` or `ZS0016`, class does not execute |
| `override void Initialize()` | `ZS0016` |
| A `switch` case that falls through to the next case | `ZS0016`, C# has no fallthrough. An empty `case` is allowed and falls through. |
| A `switch` on anything but an integer, or a case value that is not an integer constant | `ZS0016` |
| A statement that is not an assignment, a call or a print (`Health;`) | `ZS0016` |
| `let x = null` | `ZS0016`, a type cannot be inferred from `null` |
| `native` and `abstract` functions | `ZS0006`, class does not execute |
| `class Name : Object` | `ZS0016`, only actors and event handlers can run |
| A `CustomInventory` `Pickup` / `Use` state block | Compiles and its inline code is bound, but the engine's pickup path adds the item by definition rules and does not run the block. |
| A class named in `replaces` that does not exist | `ZS0008`, the composer cannot build it |
| Custom action functions in state frames (`MyAttack()`) | `ZS0006`, the frame plays without the action |
| A dotted state label (`Death.Corpse:`) | `ZS0006`, class is not registered |
| A property the DECORATE frontend rejects | `ZS0012`, class is not registered |
| A broken constant expression (`Speed 2 * unknown`) | `ZS0010`, class is not registered |
| A missing closing brace or unreadable member | `ZS0002`, `ZS0011`, class is not registered |

The map still loads and every other class in the mod stack is bound.

## Diagnostics

Errors and warnings are written to `cerulion.log` as `file(line,column): severity CODE: message`. A
compilation unit keeps at most 250 diagnostics and logs a `N further diagnostic(s) suppressed` line after
that, so a malformed script cannot flood the log.

| Code | Severity | Meaning |
|---|---|---|
| `ZS0001` | error | Lexical error: unterminated string or comment, unexpected character, invalid escape. |
| `ZS0002` | error | Unexpected token or unclosed brace. |
| `ZS0003` | warning | A constant or enum member is defined more than once, the last value wins. |
| `ZS0004` | warning | An `#include` target does not exist. |
| `ZS0005` | retired | Inline state code used to be rejected. The code is retired and never emitted; a mod can still see it in an old log. |
| `ZS0006` | warning | Unsupported construct, skipped. |
| `ZS0007` | warning | Duplicate class name, the last declaration wins. |
| `ZS0008` | warning | A class extends a class that does not exist, so the composer cannot build it. |
| `ZS0009` | warning | `version` newer than the supported version. |
| `ZS0010` | error | An expression is not constant where a constant is required. |
| `ZS0011` | error | Malformed class body, a member could not be read. |
| `ZS0012` | error | Lowering failed, for example an unknown property name. |
| `ZS0013` | error | Include depth limit or an include cycle. |
| `ZS0014` | error | A lump or the whole unit exceeds 16 MiB. Oversized lumps are rejected before they are decoded. |
| `ZS0015` | warning | A member inside a class could not be read and was skipped; the class still binds. |
| `ZS0016` | error | A function body or field did not type check. The actor definition still loads; the class does not execute. |
| `ZS0017` | error | Code generation or C# compilation failed for the whole unit. Reports the first C# errors with their script locations. |
| `ZS0018` | warning | Script execution is not available in this build. Declarations still load. |
| `ZS0019` | warning | The compilation cache could not be read or written; the build ran without it. |
| `ZS0020` | error | A script threw or exceeded its execution budget at run time, and that behavior was disabled. |
| `ZS0021` | warning | A drawing call was made outside a frame hook, so it had nothing to draw into. The draw is dropped and the class keeps running; the message is logged once per class. |
| `ZS0022` | warning | A saved script state was written by an older state format or by a different version of the class. Its fields are reset to their initializers, the save still loads and the class keeps running. The message is logged once per class. |

## Loading order

1. Every archive is indexed and `DefinitionEntries.Track` records each entry whose file name is `ZSCRIPT`
   (any extension), in archive load order.
2. All `ZSCRIPT` lumps are parsed as one unit, expanding includes in place.
3. Classes are lowered to DECORATE syntax and handed to the normal DECORATE frontend, so they join the
   same definition store and inheritance graph. A class extending `EventHandler` is skipped here because it
   is not an actor.
4. The unit is type checked into a bound tree, then compiled and loaded. Step 4 never removes a
   definition: a script problem only removes execution.
5. `EntityDefinitionComposer.LoadAllDefinitions` composes everything, and each definition of a class with
   a behavior gets a reference to it. `MODELDEF` blocks (with their `#include` files) are parsed alongside
   the other definitions and attach their model to the class. `ZMAPINFO` `DoomEdNums` assigns editor
   numbers right after composition, before any map or world exists; a malformed entry is skipped and
   logged and does not abort the rest of the MAPINFO file.
6. After the world is populated, `RegisterScriptEventHandlers` creates one handler instance per listed
   `EventHandler` class and applies its saved fields.

Because binding happens before composition, a ZScript class can extend a DECORATE class from any archive
in the stack. The one exception is `compatibility.preferdehacked`: when an archive ships DEHACKED,
DECORATE and ZSCRIPT together, DECORATE is still parsed so the script's parents exist. Classes whose
parent cannot be found are reported as `ZS0008`, never dropped silently.

## Script execution

- **Entry points.** A spawned entity gets one behavior, created after it is linked and registered, so
  `self` already resolves. Field initializers run first, then `PostBeginPlay`. `Tick` runs inside
  `Entity.Tick` after the frame state machine, 35 times a second, matching the order the engine uses for
  native actor code. For an actor placed by the map, `PostBeginPlay` waits until every thing exists and
  its per thing data (health, flags, args) has been applied, which is when ZDoom runs it; a runtime spawn
  runs it immediately.
- **Saving.** Script fields are serialized per entity by `EntityModel.ScriptState`, which the generated class
  writes in `SaveScriptState` and reads in `LoadScriptState`. Loading a save recreates the behavior, runs
  field initializers, applies the saved fields, and does **not** replay `PostBeginPlay`. A handle saved in a
  field keeps only the entity id and rebinds to the new world. Static fields are not saved; a world event
  handler's fields travel in `WorldModel.EventHandlerStates`. Behaviors are created after every restored entity
  is linked and registered, so a field initializer that resolves `target` or `owner` finds it.
- **Save compatibility.** A blob is written positionally, so it starts with an envelope: a state format
  version, then a layout signature of the class's saved fields. The signature is a hash of the names and
  declared types of the fields the class and its generated bases write, so adding, removing, renaming,
  reordering or retyping a saved field changes it — including a change between two types that save the same
  way, such as `String` to `Name`. A method, a `static` field, a `default` block property, the class's
  position in the script and another class's fields do not change it, and recompiling the same script keeps
  it. A save whose version or signature does not match the class resets that class's fields to their
  initializers, logs `ZS0022` once per class, and lets the class keep running: the save still loads, only
  the fields that class cannot read are dropped, so a mod that changes one class keeps every other class's
  saved state. A body that cannot be read *after* a valid envelope still faults the behavior (`ZS0020`),
  because that is a broken save rather than a changed class. There is no field migration: a class whose
  saved fields changed starts that class over.
- **Inline state code.** A block bound to a frame runs through `A_ZSHARPSTATECODE` with the block's ordinal when
  the frame is entered. The frame still owns the tic duration, so a zero tic frame runs the block and moves on
  in the same tic, matching how ZDoom runs a zero duration state. The block runs on the behavior of the class
  that owns the frame, and the ordinal is unique to the whole unit, so a frame that belongs to another class
  than the one ticking cannot run the wrong block. A subclass that declares its own blocks still runs the ones
  it inherits from its generated base.
- **`self` and `invoker` in a state block.** `self` is the object the frame acts on and `invoker` is the state
  owner that pointed the sprite layer, which is the reference's `DPSprite.Caller`. For an actor frame they are
  the same handle. For a weapon sprite frame `self` is the player pawn and `invoker` is the weapon's hidden holder
  entity (a weapon is not an entity itself), which is the reference's `CallAction(Owner->mo, Caller, …)` split:
  `A_Overlay` and the other `A_*` actions read the player, and a weapon class's own fields are reached through
  `invoker` (or by casting it, `MyGun(invoker)`). The two are independent: the class whose block runs is the one
  the frame's label resolved to, and the caller is whatever created or last re-pointed the layer. So a weapon
  state that overlays a label only the player class defines runs the player's block with the weapon as `invoker`,
  while a player state that overlays a weapon label runs the weapon's block with the player pawn as `invoker`. A
  layer's caller is cleared when the weapon that set it leaves the inventory, because the reference's pointer
  clears with the actor; the frame keeps animating and a block that belongs to that weapon class stops, since the
  class has no holder any more (it resumes if the class is given back). A block that still runs on such a layer,
  because it belongs to the player's class, sees the player pawn as `invoker` rather than faulting the way the
  reference's null state owner would.
- **Inventory effects.** A scripted item held by a player is backed by a hidden entity owned by the player. Its
  `Tick` calls the class's `DoEffect` and then its `Tick` override, and its disposal calls `OnDestroy`, which is
  what RadiusDebug uses to keep one debug model per actor. The entity never enters the blockmap, physics or
  rendering.
- **Weapon behaviours.** A script weapon class (`class MyGun : Pistol`) runs on the same kind of hidden entity,
  created when the player is given the weapon and destroyed with it. The class's fields, functions, `Tick`,
  `DoEffect`, `PostBeginPlay` and `OnDestroy` all run, its `states` are the player's sprite layers, and a weapon
  state's inline block runs as described above. Only an owned weapon has a holder: the player keeps ticking the
  weapon that is lowering after it left the inventory, and that one gets nothing back, or an orphaned holder
  would tick for the rest of the map. The holder is not animating the weapon's pickup `Spawn` chain. A save
  carries the holder like any other inventory effect, so the class's fields come back; a save written before
  weapon behaviours existed gets a holder when it loads. `Weapon` is a native type, so `Weapon(invoker)` and
  `is Weapon` bind, and it exposes the DECORATE weapon properties read only (`AmmoType1`, `AmmoUse1`,
  `AmmoGive1`, `KickBack`, `BobSpeed`, `ReadySound`, …); the class's own script fields are the rest of its state.
- **World event handlers.** The listed `EventHandler` classes are created after the world is populated and
  disposed with it. `WorldTick` runs after entity ticking; the thing events come from spawn, destroy and
  death. They use the same budget and fault policy as a behavior.
- **Profiling.** `World.TickScript` is charged for inline state code, `DoEffect` and the `Tick`
  override, and is nested inside `World.TickEntity`. `World.TickScriptEvent` covers world event handler
  ticks. Both appear in the in-client profiler (World section), the profiler threshold log, and
  `Profiler.LogStats`, so a script that is too expensive is visible without a special build. A timer
  measured several times per frame adds up its spans, so script time stays a share of the entity tick
  rather than growing with the number of scripted actors.
- **Budget.** Each tick gets 2,000,000 work units, charged at method entry, at every loop body and after
  `continue`. That covers every back edge, so an infinite loop or unbounded recursion is stopped instead
  of hanging the simulation thread. A `static` function charges a per thread budget instead, because it
  has no instance.
- **Faults.** A script that throws or runs out of budget logs `ZS0020` once and that behavior becomes
  inert. Other entities and classes are unaffected.
- **Handles.** `ZEntityRef` stores the world id and the entity id, never a reference. The world is looked
  up through the engine's current world, so a handle never keeps a disposed map alive. A destroyed entity
  or a replaced world reports `IsValid` false; reads return defaults and writes are ignored, so a script
  that checks `if (target)` works and one that forgets cannot crash the simulation.
- **Threading.** Scripts run on the simulation thread only. Nothing takes a lock.
- **Cache.** Compiled assemblies are cached in `<user data>/zsharp-cache`, keyed by the engine version,
  the backend version and the text of every source file in the unit, includes included. Both versions carry
  the module id of the assembly they belong to, which changes on every rebuild, so a development build cannot
  reuse an assembly compiled against an older runtime. A corrupt entry is deleted and recompiled once. Set
  `compatibility.enablezscriptcache` to false when testing script changes. The cache is not authenticated: an
  assembly already present under a key is loaded and run, the same trust the engine places in its own user
  data directory.
- **NativeAOT.** An AOT publish does not reference the compiler, so it loads declarations only and reports
  `ZS0018` when a mod ships executable script code. Trimmed publishes root the engine assembly, because
  script code binds to its members by name at run time.

## Editor numbers

ZScript classes have no editor number syntax. Use ZMAPINFO:

```
doomednums
{
    30001 = "ZsImp"
}
```

## Configuration

| Key | Default | Notes |
|---|---|---|
| `compatibility.enablezscript` | `true` | Disables ZScript loading without removing a mod's script file. |
| `compatibility.enablezscriptcache` | `true` | Disables the compiled assembly cache. |

## Roadmap

| Milestone | Scope |
|---|---|
| M0 (done) | Declarations: class, `default`, `states`, `const`, `enum`, includes, diagnostics, `DoomEdNums`. |
| M1 (done) | Fields, functions, expressions, statements, semantic and scope checking, `IZSharpCompilerBackend` with a Roslyn backend, disk cache, collectible `AssemblyLoadContext`, `ZBehavior`, `ZEntityRef`. |
| M1.5 (done) | Engine primitives the standard library needs: actor size and origin, inventory effects, unified action implementations, CVARINFO and the cvar registry, thinker enumeration, `Level`, MODELDEF and MD3 model rendering, per entity scale. |
| M2 (done) | Inline state code, the tier 1 `Actor` and `A_*` standard library, `EventHandler` hooks, cross object field and function access, local arrays, `is`, script field save data. Acceptance: RadiusDebug loads, runs and renders with zero diagnostics. |
| M2.5 (done) | The `Vector2` / `Color` / `TextureID` / `Font` value types, the engine constants and globals, `vararg` native calls, a shared world script object base, the render-phase screen seam with a HUD backed target, and a frame action dispatch that passes arguments. No mod visible behaviour of its own. |
| M3a (done) | `Screen`, `Font` and `TexMan` drawing, the `DTA_*` tag subset this engine honours, `ZS0021` for a draw outside a frame hook. |
| M3b (done) | `BaseStatusBar` with its lifecycle, `PlayerInfo`, and one scripted bar per world that can replace the native bar. |
| M3c (done) | `RenderUnderlay` / `RenderOverlay` on an `EventHandler`, with the `RenderEvent` camera state. |
| M3d (done) | Psprites as a layer table with `FindPSprite`, `PSprite` and the `A_Overlay` family, the weapon and its flash moved onto that table, and randomness (`Random`, `FRandom`, `RandomPick`, named streams). Acceptance: `psprites.zip` replaces the player class, adds an overlay, clears it, and replays a seeded stream across a save. |
| M3e (done) | HudLab acceptance mod, documentation, in-client verification. Covers M3a to M3d. |
| M3f (done) | Behaviours for inventory items and weapons: a ZScript weapon gets its own script fields, functions and inline state code on a hidden holder entity, `invoker` is the weapon for its psprite frames, `Weapon` is a native type, and `ZMAPINFO`/`GameInfo` event handler lists decide which handlers run. Acceptance: `zsweapon.zip` runs a script weapon's hooks, state block, overlay and save; `zshandlers.zip` runs one listed handler out of two. |
| M4a (done) | The M3f follow-ups: `defaultmap` properties reach every map and `airsupply` is reachable and converted, a sprite layer's caller is separate from the class whose block runs, and a weapon class exposes its DECORATE properties read only. |
| M4b (done) | `LevelLocals` as a real typed value, the live `Level.Sectors` / `Lines` / `Sides` arrays, read-only `Sector` / `Line` / `Side` / `SecPlane` handles with save-as-index and inert invalid handles. Acceptance: `zslevel.zip` reads every member against the engine. |
| M4c.1 (done) | Writable level state through the engine's own setters: a sector's light, friction, gravity, plane light, flats, plane offsets, scales, angles and fog; a line's special, arguments and health; a side's wall textures. Acceptance: `zsgeom.zip` writes all of them and the test compares the script's reading, the engine's state, the data change flags and a save round trip. |
| M4c.2 (done) | One step of a plane move (`Sector.MoveFloor` / `MoveCeiling` with the reference's plane-distance destination and `MOVE_*` results) and `Line.Activate`, with the reference's `SPAC_*` mask mapped onto the engine's activation contexts. Acceptance: `zsmove.zip` moves both planes of the box map, fires a real walk-over light line, and refuses a repeat, a use activation and no activation type. |
| M4d (done) | `Actor.LineTrace` with `out FLineTraceData`, including `out` and `inout` parameters in the language. Acceptance: `zstrace.zip` casts the wall, floor, ceiling, actor, miss, absolute position, sky and no-sky rays from the box map and the test compares the reported fields with the engine's own trace and the map's geometry, including a reused result and a missing result; `skyshowcase.zip` and `sector3d-physics.zip` cover a two-sided sky line and 3D sectors. |
| M4e (done) | A script state layout signature, so a save from a different version of a mod's class resets its fields instead of misreading them. Acceptance: the frontend compares the signature against every way of editing a class's saved field list, and a blob from one compilation is loaded by a second compilation of the same class with a different layout and resets its fields instead of faulting. |
| M5 | Menus and parameterised weapon actions. |

### Known gaps worth knowing

- `FLineTraceData` is the one struct type a script can declare, and it exists so `LineTrace` can fill it. It has
  no `Hit3DFloor` (this engine has no such object), it cannot be constructed with `FLineTraceData()` (declare a
  local instead), and a script field of the type is refused. The trace behind it is the engine's hit scan, so a
  floor or ceiling is reported for the sector the ray travels in rather than for every sector it crosses, a
  straight up or down ray sees only the start sector's own planes and not a 3D floor inside it, and a `species` a
  mod declares is not modelled — `TRF_THRUSPECIES` compares actor definitions. A ray that passes *between* the two
  ceilings of a sky hack line is a wall hit on the upper tier, exactly as in the reference.
- The engine names the random stream, not the mod: `random()` and `Random()` are the same call, and the default
  stream is the one without a `[Name]` suffix. State durations written `random(a, b)` are still averaged at
  definition load rather than rolled, because the tic count is baked into the frame; a rolled duration needs a
  ranged tick on `EntityFrame`. There is no `-seed` or `rngseed` command, and the world seed is a fixed
  constant so a demo replays a scripted mod's randomness.
- A weapon class runs, but only through the engine's own weapon code. Its `states` are the player's sprite
  layers, so a script reads the DECORATE weapon properties through `Weapon` but cannot write them or set the
  weapon flags: those stay DECORATE side. A parameterised weapon action
  (`A_FireBullets`, `A_ReFire`, …) can still only be a frame action, because a script call has no frame
  arguments; a block can call the argument-less actions and the sprite layer natives. A weapon's `Tick` sees
  the holder as `self`, so `self.player` is null there (as in the reference) — `self.Owner.player` is the
  player. A map-placed weapon pickup is an entity of the same definition and ticks its pickup state; it is
  not the inventory instance.
- A psprite layer is identified by id. Layer 0 means the weapon layer, because the reference's "the layer the
  running frame belongs to" needs frame state information this engine does not carry. `PSprite.CurState`,
  `SetPSprite`, `baseScale`, rotation, pivot, the vertex offsets, translations, render styles and flip/mirror are
  not modelled; `PSPF_FLIP`, `PSPF_MIRROR` and `PSPF_RENDERSTYLE` are stored but not drawn.
- No array fields, `new`, `foreach` or `try` / `catch`. An array local can be read and written element by
  element (`values[i] = 1`); an out of range index faults the behavior. A geometry array is a live view of the
  world: a line's `args` is writable element by element, while a view of objects (`Level.Sectors`, a sector's
  `lines`) is refused at compile time, because the world's own list is not a script value.
- A local or a field named `sector`, `line`, `side` or `secplane` shadows the native type of that name, because
  every name is matched without case. Inside that scope `Sector.floor` is reported as an unknown member rather
  than silently folding to 0, which is the trade the binder makes; rename the local (`Sector sec = …`) and the
  plane and tier constants resolve again.
- `Sector.MoveFloor`/`MoveCeiling` report the reference's `EMoveResult`, and a step that this engine blocks
  before the destination reads as `MOVE_CRUSHED` whether or not anything was configured to be crushed, because
  the reference's own non-arrival branch returns `crushed` for a blocked step too. The destination is clamped
  against the opposite plane unconditionally; the reference skips that when its `COMPATF2_FLOORMOVE`
  compatibility flag is set, which this port has no separate switch for.
- `Line.SetHealth` writes the line it is called on. The reference also moves a line's health *group*, which
  every member of the group reads through; this engine keeps the group's own health field unused (only the
  group's line list is read, and only to zero every member when one is destroyed) and damages each line
  through its own value, so a grouped line is set on its own. A mod that drives a group has to set each line.
  `GetHealth()` likewise reports the line's own value rather than the group's. An armed line is also only
  reachable by a hitscan when it has a special, because that path is gated on the blockmap's "has a special"
  flag; radius explosions reach any armed line, and writing a special makes the hitscan path work.
- `Sector.special` is the engine's interpreted special. A Doom format map's sector special is translated at
  load (so 9 reads 73, the engine's `Secret`), while a Hexen or UDMF map keeps the map's number. A mod that
  compares the raw Doom number should not rely on it here; `Sector` also reads its flags through the engine's
  own fields, and `Line.flags` / `Side.Flags` are not exposed at all because this engine does not keep the
  reference's bit mask.
- `Level.IsPointInLevel` uses this engine's BSP and linedefs. It is faithful for walls and planes, but it does
  not model portals or 3D floors, and a point exactly on a one sided line counts as inside, which is what the
  reference's divline test answers.
- A static function is reachable through its class name (`RadiusDebug.Enable(mo)`). A static field is only
  reached by its bare name from the class that declares it or a subclass; `Class.Field` is not bound.
- `Screen.DrawText` scales text uniformly by the smaller of `DTA_ScaleX` and `DTA_ScaleY`; a non-uniform stretch is
  not supported. A tint multiplies the glyph, so a pre-tinted font such as Doom's `SmallFont` reads as a darker
  version of the tint rather than the tint itself; use a grayscale font when a script picks colours.
- `Screen.DrawLine`, `DrawThickLine`, `DrawLineFrame` and `Clear` take no tag list, so they draw in real pixels
  unless a virtual dimension is already in effect. They cannot join a `DTA_320x200` layout in one call.
- `DTA_FlipX`, `DTA_HUDRules`, `DTA_TranslationIndex`, `DTA_RenderStyle` and the stencil, shape and canvas calls
  are not implemented: a tag is skipped with one `ZS0006` per session, and `Screen.Dim`, `ClearScreen`,
  `SetScreenFade`, `VirtualToRealCoords`, `GetClipRect` and `GetViewWindow` are not bound at all.
- `Font.CR_*` colours are representative values, not the reference's per range colour ramps, which come from game
  data this engine does not read. `Font.StringWidth` sums the glyph widths and skips colour escapes, which is
  close to what the renderer lays out but not identical for a kerning font.
- `A_SetSize` treats a negative radius or height as "keep the current value", the same way the DECORATE
  action does.
- A `user` cvar can be read and set from the console and from a script, but it is not written to
  `config.ini` yet, so it does not survive a restart. `nosave` and `cheat` are parsed and recorded only.
- `Console.Printf` supports `%s`, `%d`, `%f` and `%x`; width and precision are ignored rather than
  rejected.
- A `CustomInventory` `Pickup` / `Use` state block compiles but the pickup path does not run it.
- `ZMAPINFO` and the map info's `gameinfo` block decide which `EventHandler` classes run, and there is no
  static / map-local handler distinction because the engine only models the per-level `EventHandler`. The
  separate `GAMEINFO` lump has no event handler keys in the reference either, so none are read from it: an old,
  unbraced `MAPINFO` map block also has no `=` for these keys, so `EventHandlers "A"` is the spelling there. An
  `abstract` handler is never instantiated: a concrete subclass that shares its generated type is registered in
  its place, and one with no such subclass does not run at all. A subclass that declares nothing shares its base
  class's generated type, so listing it and its base is one instance.
- Cross object access reaches script fields and functions on another actor's behavior. It does not reach a
  class that failed to compile: the reference is rejected at compile time, so the caller stops instead of
  the whole unit failing. An engine hook (`Tick`, `DoEffect`, `PostBeginPlay`) cannot be called on another
  object; only `self` and `Super` may run one.
- `WorldEvent` carries `Thing`, `IsSaveGame` and `IsReopen`. The damage fields a `WorldThingDied` or
  `WorldThingDamaged` handler would read are not modelled.
- Models are drawn without interpolation between MD3 tags, without skin files, and without per surface
  translation or the `FrameIndex ... frame2` interpolation actually blending.
- The save layout signature detects a change to a class's *fields*, not to their *meaning*: a class that keeps
  its field list but changes what a field is used for loads the old value into it, exactly as the reference does.
  Renaming a class is a different class, because the save looks an entity up by its definition name and a handler
  by its listed class name, so that class's saved state is not applied at all; moving a class between files keeps
  its name and its layout, so it still loads. Nothing migrates values, so a class whose saved fields changed starts
  over. Two layouts that hash to the same 64 bit signature would silently load, which is accepted to keep a save
  compact.

## Related

- `ACS.md` for the ACS VM and action special support.
- `UDMF.md` for map format property and special support.
- UZDoom's ZScript grammar (`zcc-parse.lemon`) is the reference for syntax questions. Both projects are GPL-3.0.
