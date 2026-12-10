# Cerulion Agent Guide

Cerulion is a Doom engine written in C#/.NET 10, a rebranded fork of [Helion](https://github.com/Helion-Engine/Helion)
(same engine, new identity), GPL-3.0. It is a source port, not a mod: IWADs/PWADs are user-supplied and are not in the repo.

Everything the project owns is `Cerulion` (`Cerulion.*` namespaces, `Cerulion` assembly/executable, `cerulion.*` runtime
files). The only `Helion` spellings left are third-party identifiers and upstream links. See [Rebranding](#rebranding).

## Orientation

| Area | Where | What lives there |
|---|---|---|
| Simulation | `Core/World/` | `WorldBase`/`SinglePlayerWorld`, sectors/lines/sides/subsectors, entities + definitions, physics, blockmap/BSP traversal, specials (`Special/`), save games (`Save/`). |
| Renderer | `Core/Render/` | OpenGL 3.3: static geometry + dynamic reconciliation, flood-fill portals, 3D sectors, sprites, sky spheres, HUD, transitions, profiling counts. |
| Resources | `Core/Resources/` | `Wad`/`PK3`/`DirectoryArchive`, `ArchiveCollection`, texture/flat management, definition parsers (DEHACKED, DECORATE, MAPINFO, ZMAPINFO, UMAPINFO, ANIMDEFS, gameconf, …). |
| Maps | `Core/Maps/` | Doom/Hexen/UDMF parsing, `UdmfMapWriter`, BSP construction (bundled zdbsp-sharp), GL nodes. |
| Scripting | `Core/ZSharp/` | ZScript frontend (lexer, parser, AST, semantic binder) and the compiled execution runtime (`ZBehavior`, `ZEventHandler`, `ZEntityRef`, cache). No VM; see `ZSHARP.md`. ACS runs on the `CerulionACS` VM (our fork of ACSVM) through `Core/ACS/`; see `ACS.md`. |
| Compiler | `Compiler/` | The only Roslyn user: C# code generation plus `RoslynZSharpCompilerBackend` behind `IZSharpCompilerBackend`. Never referenced by AOT publishes. |
| Layers | `Core/Layer/` | World, menus, console, options, intermission, endgame, endoom, titlepic, loading, IWAD selection. |
| Client | `Client/` | Window/input/music, console commands, config persistence, startup. No engine logic; that stays in `Core`. |
| Tests | `Tests/` | xunit + FluentAssertions + NSubstitute; map-driven `GameActions` harness (~2411 tests). |
| Benchmarks | `BenchmarkSuite/` | BenchmarkDotNet over `Core` + `Tests`; WADs in `Resources/`. |
| Content | `Assets/Assets/**` | Game content packed into `assets.pk3` after Client build / Tests post-build. Edit these, never a generated `assets.pk3`. |
| Logo | `Assets/Misc/Cerulion.png` | Canonical 1254² RGBA logo; all icons/art are generated from it (see Rebranding). |
| Reference | `/mnt/blue/GZDoom/UZDoom` | A reference port's C++ source tree, checked out beside this repo (read only, not part of it). It is the authority for script semantics: `wadsrc/static/zscript/` declares the native classes and their virtual signatures (`events.zs` for `EventHandler`, `WorldEvent`, `StaticEventHandler`), and `src/` has the engine side. When a ZScript construct is in doubt, read it there instead of guessing, and keep `Core/ZSharp/Semantic/ZSharpNativeClasses.cs` in step with it. |

## Build

- Requires the .NET 10 SDK (`global.json`, roll-forward latestMinor); every project targets `net10.0`.
- `dotnet build` at the repo root builds all five projects through `Cerulion.slnx` and regenerates `assets.pk3`.
- `Core`/`Client` Release builds set `WarningLevel=0`; use Debug to see warnings. Nullable enabled, unsafe allowed.
- Root path property is `$(CerulionRootDir)` (`Directory.Build.targets`); use it instead of `..\` in csproj paths.
- RID-only defines: `LINUX`/`WINDOWS`/`MACOS` exist only with `-r <rid>`; `AOT` only with `-p:AOT=true`. A plain build defines none.
  `Directory.Build.targets` **appends** them to `$(DefineConstants)` and is imported after the project body, so a project that
  assigns `DefineConstants` instead of appending would silently drop `AOT` (and vice versa). Verify with
  `dotnet msbuild Client/Client.csproj -p:Configuration=Release -p:RuntimeIdentifier=linux-x64 -p:AOT=true -getProperty:DefineConstants`.
- Publishing goes to `Publish/<rid>_SelfContained` or `Publish/<rid>_AOT` (gitignored):

```sh
cd Client
dotnet publish -c Release -r linux-x64 -p:SelfContainedRelease=true
dotnet publish -c Release -r linux-x64 -p:AOT=true        # must run on the target OS
```

- Native deps are declared in `Client/Client.csproj` (`DirectPInvoke`, `LinkerArg`). Add a new P/Invoke there too or AOT linking breaks.
- Linux packaging scripts consume the self-contained publish, because the AOT publish cannot run ZScript:
  `Scripts/buildAndPackageAppImage.sh` → `Cerulion.AppImage`; `Scripts/buildAndPackageDeb.sh <version>` →
  `Cerulion-<version>.deb`. `Scripts/buildAndPrepareAppDir.sh` takes `PUBLISH_PROFILE=AOT` for the smaller artifact.
  `Justfile` wraps build (`build` self-contained, `build-aot` AOT) and the installs.
- If Core fails on missing `CerulionACS`/`ThreadHandle`, the restore is stale: `dotnet restore`.

## Verify

| Goal | Command | Notes |
|---|---|---|
| Compile everything | `dotnet build` | ~5 s incremental, ~20 s clean. Must be 0 warnings/0 errors in Debug. |
| Full test suite | `dotnet test` | ~2.5 min, 2411 tests. Needs `assets.pk3`, so build first if assets changed. |
| One class | `dotnet test Tests/Tests.csproj --filter "FullyQualifiedName~SectorFlood"` | Fastest feedback loop. |
| ZScript frontend | `dotnet test Tests/Tests.csproj --filter "FullyQualifiedName~Unit.ZSharp"` | Parsing, semantics, code generation, cache and runtime, no world, ~1 s. |
| ZScript end to end | `dotnet test Tests/Tests.csproj --filter "FullyQualifiedName~GameAction.ZScript"` | Real worlds: executes scripts and loads `Tests/Resources/{zscript,realworld,psprites,zsweapon,zshandlers,zslevel,zsgeom,zsmove,zstrace}.zip`. |
| One test | `dotnet test Tests/Tests.csproj --filter "DisplayName~Player max jump"` | Filters on the `[Fact(DisplayName=…)]` text. |
| Benchmarks | `dotnet run -c Release --project BenchmarkSuite -- --filter "*EntityCreate*"` | Uses `BenchmarkSuite/Resources` WADs. |
| Run the game | `dotnet run --project Client -- -iwad /path/to/doom.wad` | IWADs are not bundled; `-portable` keeps user data beside the binary. |

`--no-build` is only safe right after a successful `dotnet build`; editing anything under `Assets/Assets/` requires a
rebuild so `assets.pk3` (and the copy in `Tests/bin`) is refreshed.

### Real-map acceptance check

The checked-in fixtures use a one-sector box map, so a real map is the only way to see level geometry at scale, and it is
local-only because WADs are user-supplied and not in the repo. Load one through `WorldAllocator` with a probe pk3 whose
script records what it reads, and assert those fields against the engine: a real UDMF map (a `zdoom` namespace map from a
user mapset) reports thousands of sectors, lines and sides, hundreds of tagged sectors and a non-trivial `PointInSector`,
and it is what exposed the `P_PointOnLineSide` sign error in `IsPointInLevel` that the box fixture could not. Build the
probe into a zip next to the WAD and pass the pk3 as `extraFiles`, because `LoadMap` extracts the zip and loads the map
file first. Do not check the map in, and do not make a test depend on a path outside the repo.

### Review every stage

A milestone or sub-milestone is not finished when the tests pass. **Before reporting any stage as done, run one subagent
code review of the whole stage diff** (the working tree against the last commit, or the stage's commits against their
base) and fix every blocking finding before moving on:

- **One review per stage.** Do not send the reviewer back to check the fixes or start a second round. Verify each fix
  yourself — reproduce the finding, change the code, confirm the new test fails without the fix — and report what changed
  and what you rejected. A further review is the next stage's job, on the next stage's diff.
- Give the reviewer the stage's scope in its own words — what the stage set out to do, which files it touched, and which
  behaviour is subtle enough to get wrong — because a fresh subagent does not see this conversation.
- Tell it to check the diff against the reference port in `/mnt/blue/GZDoom/UZDoom` where semantics are claimed, and to
  distrust both the code and the commit message: a comment that asserts reference behaviour is a claim to verify at the
  cited `file:line`, not evidence.
- Ask for findings by severity (blocking / non-blocking / nit), each with evidence (a failing test, a reproduction, or
  the reference line), so a report can be acted on without a second investigation.
- Verify each blocking finding yourself before changing anything. A review is an input, not an instruction: a wrong
  finding fixed "because the reviewer said so" is a new bug with a paper trail. Reproduce it first, then fix it, then
  confirm the new test fails without the fix.
- The reviewer reads and runs things; it never edits the tree or commits. Keep the review's job separate from the
  implementation's so a stale checkout can never hide a regression.
- A stage that the review found nothing blocking in still gets the review; "no findings" is the result that says the
  stage is reviewable, not a reason to skip it.

## Test harness

The suite runs the real engine against real maps. Know these three rules before touching it:

1. **One cached world per class.** `WorldAllocator.LoadMap(zip, wad, map, testKey, …)` keeps a single static world keyed by
   `testKey` (usually `GetType().Name`). Every test in a class reuses it, so state written by one test is visible to the next.
2. **Order is pinned, not incidental.** `Tests/TestCaseOrdering.cs` sorts test cases by (class, method) and collections by name.
   xunit otherwise derives order from framework internals, which shifts whenever types are renamed. That used to flip ~12
   state-dependent tests and produce an infinite loop. Keep the orderer.
3. **Isolate anything that mutates.** Either reset mutated state in `Dispose`, or pass `cacheWorld: false` to `LoadMap` when a
   class asserts pristine state (that reloads the map per test; it costs ~0.5 s each, so only use it where needed).

```csharp
[Collection("GameActions")]                 // required for anything that calls WorldAllocator
public class MyTests
{
    private readonly SinglePlayerWorld World;

    public MyTests() => World = WorldAllocator.LoadMap("Resources/my.zip", "my.WAD", "MAP01", GetType().Name,
        (world) => { }, IWadType.Doom2, cacheWorld: false);
}
```

- Classes that call `WorldAllocator` must be in `[Collection("GameActions")]`; the collection serialises them.
- Zips under `Tests/Resources/*` are copied to the test output dir and extracted at runtime.
- Drive the map with `GameActions` helpers (`GetSector`, `GetLine`, `GetEntity`, `EntityCrossLine`, `TickWorld`, …) rather
  than ad-hoc physics; `TickWorld` with a predicate has a 60 s watchdog and throws instead of hanging.
- Simulation is 35 tics/second (`Constants.TicksPerSecond`); one `world.Tick()` is one tic.
- Flaky-looking physics is usually leaked state, not physics: run the test alone, then the class, then the folder, and compare.

## Runtime invariants

- **35 tics/second, single simulation thread.** Rendering interpolates between tics; nothing in `Core` knows about a window.
- **Static geometry + dynamic state.** The world builds static buffers once and reconciles sector/line changes; sector data
  changes are tracked with `LineDataTypes`/`SectorDataTypes` flags and `DataChanges`. Anything that changes world geometry must
  go through the special/`SectorPlane` APIs so reconciliation sees it.
- **`WorldStatic` is a snapshot of the current world**, not a cache: `WorldStatic.World`, `.DataCache`, `.EntityManager`,
  `.SoundManager`, `.Frames`, `.Random` plus per-world flags (`IsFastMonsters`, `MissileClip`, `Sector3D`, …) are assigned when a
  world is constructed. Never store a world-owned object (line, sector, entity, special) in a `static` field: it will outlive
  its world and silently affect the next map. `A_LineEffect` did exactly that with a shared dummy line; single-use activations
  then leaked across maps. Per-world state belongs on `WorldBase`, `SpecialManager` or `EntityManager`.
- **Definitions are per-`ArchiveCollection`**, i.e. per world: `Definitions.EntityFrameTable` etc. are rebuilt when a world
  loads, and DEHACKED/DECORATE patches are applied to them. Don't cache a `EntityDefinition`, `EntityFrame` or `LineSpecial`
  across worlds either.
- **Config** is an INI (`config.ini`) driving `Core/Util/Configs`; keys are dot-separated (`files.directories`). Options UI
  sections come from `OptionSectionType` (Keys, Mouse, Controller, General, Player, Video, Render, Audio, Hud, Automap, Compat, Misc).
- **Console commands** are private `[ConsoleCommand("name", "help")]` methods on `partial Client` classes, registered by
  reflection in `Client.cs`.
- **User data** lives under `Cerulion` (`Saved Games\Cerulion`, `$XDG_CONFIG_HOME/Cerulion`, `~/Library/Application Support/Cerulion`),
  or beside the binary in portable mode (`config.ini` present or `-portable`). Logs: `cerulion.log`, `errorlog.txt`.

## Conventions

- Private instance fields use `m_camelCase`. Newer files use file-scoped namespaces, older ones block namespaces; match the file.
- Match the surrounding style; the codebase uses collection expressions, `DynamicArray`, and `Vec2D/Vec3D` value types heavily.
- Engine logic in `Core`, presentation/IO in `Client`. If a test needs it, it belongs in `Core`.
- Keep public surface small; `Core` is the engine and `Client` is a consumer of it.
- ACS/UDMF feature support is documented in `ACS.md` / `UDMF.md`. Update them when you add support, not after.
- ZScript support and its limits are documented in `ZSHARP.md`; diagnostics there are part of the mod-facing contract.
- `Core/ZSharp` is the frontend plus runtime and stays compiler agnostic. Roslyn appears only in `Compiler/`, behind
  `IZSharpCompilerBackend`; importing a Roslyn type into `Core` breaks both the seam and the AOT story.
- **Edit files with the `edit` tool. Never with Python, `sed -i` or `perl -pi`.** No exceptions, not even for a quick
  one line fix, a "mechanical" rename, or a string replacement you have already done by hand: run one `edit` per change
  instead. Scripted in place rewrites bypass the diff a reviewer sees and have already damaged this repo twice: a Perl
  placeholder collision collapsed markers in 1,554 files, and a Python paren scan appended C# after the end of a file.
  A `python3 -c` that only *reads* files or inspects data (`struct.unpack`, image pixel counts, parsing an MD3) is fine;
  anything that writes a tracked file is not. Use `write` only when replacing a whole file on purpose, and read the file
  back after any bulk change.
- **Never commit.** Do not run `git commit`, `git tag` or `git push`; leave the changes in the working tree. Writing the
  commit message is fine and expected: propose it in the response (or in a `COMMIT_MESSAGE.md` snippet) so the user can
  review and commit. Staging is also the user's call unless they ask for it.

## Gotchas

- **ZScript binds through DECORATE.** `ZSharp` lowers classes to DECORATE text and hands them to
  `DecorateParser`, so property/flag/state semantics have a single owner. `Definitions.ZScript.Bind()` must run before
  `EntityDefinitionComposer.LoadAllDefinitions()` or inheritance stops resolving. An inline state code block is lowered
  to a frame action (`A_ZSHARPSTATECODE`) with an ordinal and compiled into the class behavior, so the frame and the
  block stay together. A class that fails to type check keeps its actor definition but gets no behavior.
- **AOT and ZScript.** A NativeAOT publish cannot generate code, so `Client` does not reference `Compiler/` there and
  installs no backend. ZScript declarations keep loading; executable script code reports `ZS0018` and does not run. Trimmed
  (non-AOT) publishes root the `Core` assembly, because script code calls its members by name at run time. A trimmed single
  file publish also drops framework facades nothing links against (`netstandard` among them), so
  `MetadataReferenceProvider` resolves references from the assemblies already loaded and treats a missing facade as normal:
  it may only fail when no framework assembly at all can be read.
- **The AppImage and the DEB are self-contained, not AOT**, because a packaged build has to run ZScript. An AOT artifact still
  exists for size and startup (CI zips one, `just build-aot` makes one) and loads ZScript declarations only; a user who runs a
  scripted mod on it gets one `ZS0018` warning and no behaviour.
- **Script behaviors are per entity and per world.** One `ZBehavior` is created after the entity is linked and registered,
  ticks from `Entity.Tick` after the frame state machine, and is dropped in `Entity.Dispose`. A save load recreates it without
  replaying `PostBeginPlay`, and does so after every restored entity is linked and registered. For a map-placed actor the
  engine defers `PostBeginPlay` until `EntityManager.PopulateFrom` finishes, so a script sees its per-thing data; a runtime
  spawn runs it immediately. The generated assembly lives in a collectible load context that `ArchiveCollection` releases
  when its data is cleared and when it is disposed, so never cache a behavior type or instance across worlds.
- **`ZEntityRef` never stores a world.** It keeps the world id and the entity id and resolves through `WorldStatic.World`, so
  a static script field holding a handle cannot keep a disposed map alive. Do not add an `IWorld` field back to it.
- **World event handlers are per world, not per entity.** A script class extending `EventHandler` is not lowered into an
  actor definition; `ZSharpRuntime.CreateEventHandlers()` instantiates one `ZEventHandler` per class and
  `WorldBase.RegisterScriptEventHandlers()` owns it. `WorldBase` calls `WorldTick` after `TickEntities`, and
  `WorldThingSpawned`/`WorldThingDestroyed`/`WorldThingDied` from `EntityManager` and `HandleEntityDeath`. The hooks are
  guarded by `ZScriptHost`, the same budget and fault policy a `ZBehavior` uses. A handler subclass is skipped by the
  lowering too: a subclass that declares nothing shares its base class's generated type, so only the class that owns the
  type is registered and instantiated. An `abstract` handler is never instantiated, because the reference only creates a
  class a mod asks for by name: `ZSharpCompiler.RegistrationName` registers the first concrete subclass that shares its
  generated type in its place, and drops it when there is none. A handler runs only when the mod asks for it:
  `WorldBase.RegisterScriptEventHandlers` reads the `gameinfo` block's `AddEventHandlers`/`EventHandlers` and the map's
  `EventHandlers`, instantiates them in that order and dedupes by generated type, so a declared but unlisted class stays
  dormant (logged once). A subclass that declares nothing resolves through `ZSharpRuntime.EventHandlerAliases` to the class
  that owns the generated type, and an unknown name is a warning, not a fatal error.
- **One bad script class never stops another.** A class that fails to bind keeps its actor definition and loses its
  behavior, but a member reference *into* that class from another one would generate code against a type that does not
  exist and fail the whole assembly. The binder records every cross class reference while it binds, then rejects the ones
  that point at a class that did not compile, propagating until it settles. `RejectUncompilableReferences` in
  `ZSharpSemanticBinder` owns that rule; do not emit a member access whose declaring class has an empty `CodegenOwner`.
  For the same reason an engine hook (`Tick`, `DoEffect`, `PostBeginPlay`) may only be run on `self` or through `Super`.
- **A class cast yields null when the class does not match.** `ZNative.CastAs` checks the handle against the object's
  definition and returns the null handle otherwise, which is the reference's own rule (`DynCast` in `jit_move.cpp`
  returns null on a mismatch). The `let p = MyClass(e.Thing); if (p)` idiom is everywhere in mods, and a cast that kept
  the handle would pass the truth test and then fault the behavior, or silently read the wrong entity through a native
  member. `ZSharpSemanticBinder.MakeCast` drops a cast that cannot fail (the same class or an upcast), so only a
  downcast, or a cast between unrelated classes, emits the check. `Class(x)` and `x as Class` both go through
  `MakeCast`: never construct a `ZSharpBoundCast` directly.
- **Script fields are saved, behind a layout signature.** `EntityModel.ScriptState` carries a generated per-class blob written by
  `ZBehavior.SaveScriptState`; `ZEntityRef` state stores only the entity id and rebinds to the current world on load. Static
  fields are deliberately not saved, they are rebuilt from their initializers. Handler state travels in
  `WorldModel.EventHandlerStates`. The blob starts with an envelope (`ZScriptHost.StateFormatVersion`, then
  `StateLayoutSignature`, hashed by `ZSharpSaveLayout.SignatureOf` from the saved fields' names and declared types of the
  class and its generated bases). A blob whose envelope does not match resets the fields, logs `ZS0022` once per class and
  leaves the class running; a body that cannot be read after a valid envelope still faults the behavior (`ZS0020`). One
  classifier, `ZSharpSaveLayout.EncodingOf`, decides what is saved, and both the generated writer and reader use it: a new
  savable type must be added there and given write/read statements in `EmitScriptState`, or it is silently not saved and not
  signed. Never hash a slot number or a generated field name — the signature must survive a recompile of the same script.
- **Scripted inventory effects are hidden entities.** A player's inventory has no actors, so `ActorActions.GiveInventory`
  creates a hidden entity (`EntityManager.Create(..., owner, inventoryEffect: true)`) whose `Tick` calls `DoEffect` and whose
  disposal calls `OnDestroy`. That entity is skipped by physics, damage and rendering; do not make it visible or blockmapped.
- **Models are MODELDEF plus MD3.** `EntityDefinition.Model` is attached during composition; `ModelRenderer` queues an entity
  whose current frame maps to a `FrameIndex`, multiplies the MODELDEF scale by the entity's `Scale`, and draws after sprites.
  `MODELDEF` supports `#include`, expanded in `DefinitionEntries.ParseModelDef`. An MD3 vertex layout is detected, not assumed.
  An MD3 surface names its texture by archive path, so `ModelRenderer.LoadTexture` resolves it with
  `ImageRetriever.GetByFullPath`, not by texture or sprite name, and `CreateTexture` uploads it as a one layer texture array,
  so the shader samples `sampler2DArray` at layer 0 exactly like a sprite. The suite cannot render, so any change here has to
  be checked in-client against a MODELDEF mod (RadiusDebug is the one in `Tests/Resources`).
- **The model pass has to match three global conventions or it silently draws nothing.** Its depth test must follow reversed
  Z (`ShaderVars.ReversedZ` → `DepthFunc(Greater)`, otherwise nearer fragments lose and models only show through walls). `MD3`
  triangles are wound clockwise as seen from the outside, so the pass declares `FrontFace(Cw)` with `CullFace(Back)`; a camera
  inside a model (RadiusDebug puts a box round the player) then costs nothing instead of filling the screen. And its queue
  belongs to the world traversal: `EntityRenderer.Clear` drops it once per tick and `RenderOpaque` must not clear it, or every
  intermediate frame draws no models and they flicker at the 35 Hz tick rate.
- **A script's `Scale` is two dimensional** (`vector2` in the reference): X stretches horizontally, Y vertically. `Entity.Scale`
  keeps world axes with Z up, so `ZEntityRef.Scale` exchanges Y and Z and `ModelRenderer` uses the horizontal component for both
  model axes that lie in the floor plane.
- **Bind a buffer before uploading it.** `BufferObject.Upload()` calls `glBufferData`, which writes into the buffer that is
  bound at that moment. Uploading unbound silently fills whatever was bound last and leaves this buffer without storage; the
  VAO built from it then points its attributes at nothing, and the driver reads vertices from address 0 and segfaults (that
  is exactly how `ModelRenderer` crashed). `ArrayBufferObject.PerformUpload` now asserts the buffer is bound.
- **Cvars are per archive collection.** `CVARINFO` declarations become `CVar` values in `ArchiveCollection.CVars`; engine
  values such as `compat_nopassover` are computed providers. Scripts read and write them through `ZNative.CVar*`, which falls
  back to a default when the name is absent.
- **Scripts cannot hang or flood the engine.** Every behavior has a per tick work budget (a separate per thread one for
  `static` functions, which have no instance) and every entry point catches; a fault logs `ZS0020` and that behavior goes
  inert. Do not remove the budget checks from generated loop bodies without replacing them. `A_Log` is capped per behavior per
  tick for the same reason. Script tick time is reported by `WorldProfiler.TickScript` (inside `TickEntity`) and world handler
  time by `TickScriptEvent`; keep those scopes around any new script entry point that runs per tic.
- **Renaming a type changes xunit's order** (see Test harness). If a rename suddenly reddens unrelated tests, suspect shared
  world state, not your rename.
- **`assets.pk3` is generated.** It is gitignored; both `Tests` and `Client` post-build targets zip `Assets/Assets` into
  `bin/.../assets.pk3`. A stale copy makes tests fail in confusing ways (missing sprites/definitions).
- **An image file defines a texture.** A wad defines one for every lump between `TX_START` and `TX_END`, a pk3 or directory
  archive for every file whose first path segment is a `textures` folder, both named after the entry.
  `DefinitionEntries.CreateImageDefinitionsFrom` owns that. Only `textures` counts here, which is a Cerulion choice rather
  than reference behaviour: `patches` and `hires` share the textures namespace so a declared texture can reference their
  files, but the reference also turns a `patches` file into a wall patch texture the map can name, and this engine does
  not. A declared definition always wins: both image passes skip a name `Definitions.Textures` already holds, because the
  tracker overwrites and `TEXTURES` is parsed before that pass. Miss the registration and every wall and flat an archive's
  textures folder provides resolves to `-`, which renders as black with no error in the log.
- **UID/entry order matters** inside `assets.pk3` only for duplicate names; the zip is rebuilt from the source tree.
- **AOT**: any new native call needs `DirectPInvoke` (and `LinkerArg` when linking statically); AOT builds are single-file and
  cannot cross-compile. `Publish/` is gitignored output.
- **`$(RuntimeIdentifier)`-only defines** (`LINUX`, `WINDOWS`, `MACOS`) mean `#if` code paths are invisible to a plain build.
- **The UDMF namespace** token is `cerulion`; `UdmfMap.ParseNamespace` also accepts the legacy `helion` token so pre-rename maps
  keep loading. Many `Tests/Resources/*.zip` maps still declare `helion`.
- **Save files record the engine version** (`SaveGameModel.AppVersion`); format changes are not backward compatible.
- **Benchmark resource** `BenchmarkSuite/Resources/cerulion-castle.zip` must keep its inner `cerulion-castle.wad` name, because the code
  passes both names to `WorldAllocator.LoadMap`.
- **A world level script class is not an actor and must not be lowered.** `EventHandler` and `BaseStatusBar` subclasses are
  skipped by `ZScriptClassBinder` (and by the inheritance walk that marks them) because they have no actor definition: the world
  instantiates them. Missing that skip lowers a class whose parent DECORATE does not know, which reports `ZS0008` and loses the
  class. Add a new world level base to `IsWorldObjectParent` there and to `ZSharpClassKind`.
- **A scripted status bar replaces the native bar only when it overrides `Draw`.** `ZSharpStatusBarInfo.HasCustomDraw` is decided
  at compile time by walking the class's script ancestors, because a generated subclass inherits its base's generated `Draw`
  override, and `World.ScriptStatusBarReplacesNative` gates the engine's own bar. A bar that only wants the other hooks still gets
  the JSON bar. Several *unrelated* bar classes resolve to the most derived one with one warning; a normal base/derived pair is not
  warned about. A bar is never saved, because everything it shows comes from the live world.
- **A status bar is initialized, attached and re-attached explicitly.** `RegisterScriptStatusBar` calls `Initialize()` (which runs
  the generated `OnInitialize`, i.e. the class's field and `static` initializers) before `Init()`; skipping it silently leaves
  every field at its CLR default, and a `Font` field at `null` throws on the first text call and faults the whole bar. A respawn
  creates a new `Player` object, so `RespawnPlayer` calls `NotifyScriptStatusBarPlayerRespawned()` or the bar keeps drawing the
  dead player for the rest of the map. `ScreenSizeChanged` fires from the HUD pass when the surface size changes (including the
  first frame), `DrawCrosshair` replaces the engine crosshair when overridden, and `GetTopOfStatusBar` offsets the weapon.
- **A script draws in truecolor.** `WorldLayer` turns palette drawing off around the status bar and the frame hooks: with it on,
  a mod's `Font.CR_*` tint would be translated through the palette. A tint also multiplies the glyph, so Doom's `SmallFont` is
  already red and cannot be recoloured; HudLab uses `SmallFontGrayscale` for that reason. `AcsHudRenderer` does the same
  around its messages, for the same reason: a truecolour picture font drawn with the palette on comes out black. It also
  draws a *tinted* message with `SmallFontGrayscale` (`AcsHudRenderer.FontFor`), because the reference recolours a glyph
  through the palette while a multiply tint would leave `CR_GRAY` text dark red; an untinted message keeps the font's own
  colours, as the reference's `CR_UNTRANSLATED` does.
- **An unregistered ACS opcode or function kills the script thread.** ACSVM translates a module's bytecode once at load and
  emits `Code::Kill` for anything the host did not register (`Tracer.cpp`: `UnknownCode` for an opcode, `UnknownFunc` for a
  function). The thread then ends silently: no log, no partial effect, and nothing after that statement ever runs. That is
  why a map's intro can do nothing at all while `ACS.md` lists everything around it, and why the diagnostics matter: with
  `-loglevel debug` every script line special is logged with whether the engine accepted it, and every `HudMessage` with
  what it asked for. Add support in the order the script calls it, or the script still dies at the first gap. Line specials
  are the opposite: they always return 0 to the VM and never kill.
- **`HudMessage` drops its own stack arguments.** The VM drops a fixed number of words per host opcode, but how many optional
  arguments a message has is decided at the call site (0 to 3). `PCD_OPTHUDMESSAGE` pushes a marker
  (`WorldExecutor.HudMessageMarker`) after the six fixed arguments and `PCD_ENDHUDMESSAGE` counts down to it and drops what
  it found through `ThreadHandle.DropStack`. Without that each message would leak its optional arguments into a stack ACSVM
  only reserves in chunks, and a HUD loop would corrupt the heap. `DropStack` is the one API this engine needed from its
  `CerulionACS` fork. A message with no optional arguments emits no `PCD_OPTHUDMESSAGE` at all, which is why the end opcode
  reads the six fixed arguments from the stack in that case.
- **The ACS HUD is per world, ticked, and deliberately not saved.** `WorldBase.AcsHud` holds the script's font, its
  `SetHudSize`, its screen fade and its messages. `WorldBase.Tick` advances it right after `AcsExecutor.Exec()`, a message
  replaces the one in its id slot (id 0 is the anonymous one), and only a *plain* message treats a zero hold time as
  "until replaced". A message keeps the font and the HUD size it was created under, as the reference's `DHUDMessage` does,
  because a script may select another font for a later message while an earlier one is still fading. Nothing here is
  saved, so a save taken mid intro resumes the script thread without the screen state or the freeze; the reference does
  save its messages, its fade thinker and the player's cheats, so that is a known gap rather than a design choice.
  `AcsHudRenderer` draws the HUD through `IHudRenderContext`, so it shares the engine's queue and painter order; the
  engine's own HUD and status bar draw over it. `SetHudSize` affects messages only, never the status bar. Coordinates
  below 1 are a fraction of the view, at or above 1 are HUD size units, and the tenths digit picks the alignment (0
  centred, 1 left, 2 right), as `DHUDMessage::Draw` does; its other two rules are implemented there too, so `|x|` past 1
  wraps back into the view and centres the text (the mid-print idiom) and a fourth tenth centres the text inside the box.
  A sized message is drawn inside a virtual dimension pushed with the **window's** aspect ratio, not the HUD size's: the
  reference scales x and y independently, while the HUD size's own ratio would letterbox it (a 640x400 HUD would be
  1728 pixels wide on a 1920 pixel window) and anchor it at the left edge.
- **A script can move the view to another actor.** `Player.CameraActor` is the reference's `player_t::camera`. While it is
  set, `Player.ViewEntity` is the renderer's viewer entity, `Player.GetCamera` builds the view from that actor's origin
  plus `GetCameraHeight()` (`Properties.CameraHeight`, or half its height) and its own angle and pitch, and the weapon
  psprite and the crosshair are suppressed, because the reference asks `camera->player` for both. Input, autoaim,
  messages, the status bar and the automap's player arrow stay on the player; the sound listener follows the view. A
  camera that is a player's own body is that player's view, not an actor view. `ChangeCamera` sets it, and its `revert`
  argument arms the reference's `CF_REVERTPLEASE`, which hands the view back on the first tic the player actually moves;
  a later call with `revert` of zero leaves it armed. The camera entity id is saved in `PlayerModel.Camera` and rebound
  in `EntityManager.FinalizeFromWorldLoad`, because the camera may be created after the player in the same save; a
  destroyed camera clears it. Path followers (the `InterpolationPoint` nodes of editor number 9070 and a `MovingCamera`
  of 9072) move themselves in `Tick` and
  re-derive `Sector`/`SectorId`/`SubsectorId` from the position, because the renderer reads the view's sector and island
  and the actor is outside the blockmap; their path progress is deliberately not saved, the same gap as the ACS HUD, and
  their pitches are converted from the reference's positive-down convention to the engine's positive-up one.
- **A font name may be a picture.** `ArchiveCollection.GetFont` falls back to a single picture font (`SinglePictureFont`, one
  glyph `A` covering the whole image) when a name is neither a FONTDEFS nor a TTF font but is an image, which is the
  `SetFont("E1M1LS")` + `HudMessage(s:"A")` idiom. A FONTDEFS is either a `FONTS` or a `FONTDEFS` entry (the reference's lump
  name), and a definition a mod ships *replaces* the engine's of the same name rather than failing, because tightening a font
  the IWAD already defines is the normal case. `AcsHud.ResolveFont` maps the reference's built-in font names first, or a
  mod asking for the big Doom font would get the mapset's raw `BIGFONT` picture lump instead. It also returns the height to
  draw at: this engine ships one Doom text font, so `SMALLFONT` and `BIGFONT` both resolve to it, and `BIGFONT` keeps the
  reference font's 12 unit height (`AcsHud.BigFontHeight`) so a caption is still the size the script asked for. Size picks a
  font by name: `LargeHudFont` is the status bar *number* font, so aliasing `BIGFONT` to it drew every character as a digit.
  A message captures that height with its font and HUD size, and a sized message is drawn inside its HUD size
  (a pushed virtual dimension, the reference's `DTA_VirtualWidth`/`DTA_VirtualHeight` pair) so position and glyphs scale
  together.
- **Scripts draw only through the captured screen target.** `ZScreen` holds an ambient `[ThreadStatic]` `IZScreenTarget` and the
  frame's `ZRenderFrame`, captured with `Begin`/`End` (a pair is never nested) around a frame hook and released in a `finally`.
  A drawing native reads `ZScreen.Current` and, when it is null, drops the draw and logs `ZS0021` once per class instead of
  painting nothing or faulting the script; the measurement natives (`Screen.GetWidth` and friends) return 0 / 1.0 silently,
  because measuring from `Init` is legal. `HudScreenTarget` is the only implementation and adapts `IHudRenderContext`, so a
  scripted HUD shares the engine's draw queue and painter order; do not give scripts their own command list.
- **A HUD clip is applied to the quads, not to the GL scissor.** `IHudRenderContext.ClipRect` translates the rectangle through
  `RenderCommands.TranslateHudRect` (the same offset/virtual-space transform every draw uses, or the clip would be displaced by
  `SetOffset`) and queues a `HudClip` command; `LegacyHudRenderer` clamps each quad (image crop, shape, glyph) while rescaling its
  texture coordinates. The HUD draws in a virtual coordinate space projected onto the viewport, so a scissor would have to
  reproduce that projection, while a quad already carries the UVs a clamp needs. An empty rectangle clips everything away rather
  than clearing the clip. `WorldLayer` clears the clip and restores palette drawing after each script hook, and
  `LegacyHudRenderer.Clear()` drops it at the end of the pass, so a mod that forgets to clear it cannot crop the rest of the frame.
- **`Color`, `TextureID` and `Font` are an `int` and a `string` at run time.** They are value types with no identity and no null
  (`ZSharpTypeKind.Color` maps to `int`, `TextureID` and `Font` to `string`), which is why `Color(...)` packs through
  `ZColors.Pack` (alpha first, and the three argument form leaves alpha at 0 exactly as the reference does) and why a `TextureID`
  field defaults to `string.Empty`. `TextureID` and `Font` are different ZScript types even though both are strings, so a conversion
  between them is rejected.
- **Engine constants and globals are a fallback, not a declaration.** `ZSharpNativeConstants` and `ZSharpNativeGlobals` are consulted
  after locals, script constants and class members, so a mod may shadow `DTA_Alpha` or `gametic`, and nothing there is assignable.
  The values are copied verbatim from the reference (`TAG_USER = 1<<30`, `DTA_Base = TAG_USER + 5000`, `PSprite.WEAPON = 1`); change
  them only from the reference, never to make a mod work.
- **A frame action has two dispatch forms.** `EntityFrame.ActionFunction` is the zero argument delegate every existing action uses;
  `EntityFrame.FrameActionFunction` receives that frame's `FrameArgs`, because an action may change the entity's state before it
  reads them. The frame stores the action *name* it was built with (`ActionName`) and resolves both delegates from it, so an
  action that exists only in `EntityActionFunctions.FrameActionFunctions` is dispatched and no longer warns as unknown.
  `A_ZSharpStateCode` and the `A_Overlay` family are in that table only, because both read their arguments; register an
  argument taking action there and never in both tables. State code ids are unique to the whole compilation unit
  (`ZSharpParseContext.StateCodeCount`), so a frame can only ever match its own class's block. `A_ZSharpStateCode` picks
  the behavior by the definition the sprite table recorded for the frame (`Player.StateDefinition`), so a weapon sprite
  frame runs the weapon class's block and a frame that fell back to the player class runs the player's. An inline block's
  `self` is the object the frame acts on and `invoker` is the state owner that pointed the layer, the reference's
  `DPSprite.Caller` (`Player.StateCallerWeapon`): for an actor frame both are the entity, for a weapon sprite frame `self`
  is the player pawn and `invoker` is the weapon, and a layer a player state pointed has the pawn as its caller. The two are
  independent — the definition picks the block, the caller is `invoker` — so a weapon state overlaying a player-class label
  runs the player's block with the weapon as `invoker`. `ZBehavior.RunStateCode(ordinal, self, invoker)` swaps the
  behavior's `Self` field for the block, so a weapon block's `self.Health` is the player's. A weapon that leaves the
  inventory clears the caller of the layers it pointed (the reference's pointer nulls with the actor); the frame keeps
  animating, and a block of that weapon class stops because its holder is gone (it resumes if the class is owned again),
  while a block of another class that still runs on that layer gets the player pawn as `invoker` instead of faulting.
  Generated `OnStateCode` falls back to
  `base.OnStateCode`, so a subclass that declares its own blocks still runs inherited ones.
- **A player's sprite layers are one ordered table.** `Player.PSprites` owns the animation of the weapon (layer 1), its
  flash (1000) and every overlay a mod adds, so `Weapon` has no frame state of its own: its methods set and tick layers
  through the table. Layer 1's offset *is* `Player.WeaponOffset`, which is what raise, lower, bob and the HUD interpolation
  already use; every other layer owns its offset, and `PSPF_ADDWEAPON`/`PSPF_ADDBOB` add the weapon's. A layer that
  reaches `Stop` stops drawing, and one whose `Stop` frame has positive tics is cleared by its tick, as the reference
  clears a finished psprite; a `-1` frame is held and keeps drawing. The HUD draws the layers in id order and skips an
  empty one. A new layer must be created through `PSpriteTable`, never by constructing a `PSprite`, or ticking, saving and
  `FindPSprite` will not know it exists. A weapon change removes the flash layer, because the flash belonged to the old
  weapon; overlays survive, as they do in the reference.
- **A script weapon runs on a hidden inventory-effect entity.** A `Weapon` is an `InventoryItem`, not an `Entity`, so
  `Weapon.EnsureScriptEntity` gives it the same hidden entity a scripted item uses (`owner` = the player, `IsInventoryEffect`,
  outside the blockmap/physics/rendering) and that entity carries the class's behavior. It is created when the weapon is
  given and once after a load (`Player.EnsureWeaponScriptEntities` from `EntityManager.FinalizeFromWorldLoad`, which finds a
  restored holder instead of duplicating it), never during the restore itself; `Weapons.Remove`/`Clear` destroy it and run
  `OnDestroy`. Creation is gated on `Inventory.Weapons.OwnsWeapon`: the player keeps ticking the weapon that is lowering
  after it left the inventory, and a holder created from there would be orphaned and tick forever. Its frame state is set to
  the null frame, because a weapon's states are psprite states and its `Spawn` chain is the pickup sprite.
  `Weapon.ScriptEntity`/`ScriptBehavior` are read only; `Weapon` still owns no frame state.
- **`A_Overlay` resolves a layer's label against the class the call is written in.** Layers 1 and 1000 resolve against
  the animated weapon only, and the label is a string here (with the reference's `"Label+2"` offset syntax) because there
  is no script `State` type. Any other layer resolves against the weapon whose state is running, else the player's own
  class, and the animated weapon is the last fallback, so a label both classes define (such as `Spawn`) means the
  caller's. The reference resolves the label at compile time against the class that owns the call; the extra fallbacks
  are a deliberate leniency for labels we cannot reject. The transient `Player.StateCallerWeapon` is what tells the table
  who called. The layer's `Caller` (the reference's `DPSprite.Caller`) is stamped from that caller when the layer is
  created or re-pointed and is what a frame action sees as `invoker`; the class whose block runs is the definition the
  frame resolved to, so the two are independent. `A_OverlayOffset`, `A_OverlayScale`,
  `A_OverlayFlags`, `A_ClearOverlays` and `A_WeaponOffset` share their implementation with the DECORATE actions through
  `PSpriteTable`; never fork the semantics between the script native and the frame action. Setting a frame runs its action,
  and that action may call `A_Overlay` again, so `PSpriteTable.SetState` has a nesting cap: past it the frame is set without
  running the action, which stops a self-referential state from overflowing the stack. Every layer draws rotation 0 of its
  frame through the sprite table (`SpriteDefinition.Rotations[frame, 0]`), so a state borrowed from a rotated actor shows
  its front lump (`PLAYA1`). Weapon and flash try their cached `SPRTA0` name buffer first and fall back to the table, so a
  weapon sprite shipped with rotations still draws.
- **Script randomness never touches `WorldStatic.Random`.** `WorldBase.ScriptRandom` and `.ClientRandom` hold named PCG32
  streams seeded from `PcgRandom.DefaultSeed` and the stream name's CRC; the simulation streams are saved in
  `WorldModel.RandomStreams` and restored on load, the client ones are not. Always obtain a stream with `Get(name)` so it is
  created and seeded once, and remember the default stream is the empty name: `SetRandomSeed(42)` does not seed
  `Random[Loot]`. A script's `Random` calls must never move the Doom generator that drives monsters and demos.
- **A wrapper's write is a property setter that calls an engine setter, never a field write.** The renderer reconciles
  from world events (`SectorLightChanged`, `PlaneTextureChanged`, `SideTextureChanged`, `SectorPlaneTransformed`,
  `SectorFogColorChanged`), not from `DataChanges`, so a setter that only assigned the field would leave the screen
  unchanged; the same engine setters raise the flags the save stores. That is why `lightlevel`, `friction`, `gravity`,
  a line's `special`, the elements of its `args`, `SetTexture` and the plane transform members call `IWorld` or the
  `Sector`/`SectorPlane` API, and why `Line.alpha`, `Side.Light`, the side offsets and `Sector.special` are read only:
  the first three are baked into the static geometry with no invalidation event and the last has behaviour set up at load,
  so a write would be a silent no-op. `IScriptArray` element writes are allowed only for a field-held array of values
  (`Line.args`); a view of objects (`Level.Sectors`) is refused at bind time.
- **A script angle is degrees; the engine stores radians.** `ZEntityRef.Angle` and `ZSector.SetAngle` both convert with
  `MathHelper.ToRadians`, because the reference declares these members in degrees (`PARAM_ANGLE` →
  `DAngle::fromDeg` in `vmthunks.cpp`), while `Entity.AngleRadians` and `SectorPlane.RenderOffsets.Rotate` are radians
  (`Vec2D.Rotate` is a `cos`/`sin` rotation). A new angle member must convert too, and so must its test.
- **A script plane move is a plane distance, and one call is one complete move.** `Sector.MoveFloor`/`MoveCeiling`
  take the reference's destination `D` (a flat floor's is `-height`, a ceiling's is `height`) and convert it through
  the plane normal, which is the inverse of the reference's `PointToDist`. `WorldBase.MoveSectorPlane` owns the step:
  it clamps the destination against the opposite plane, lands on it when the step would pass it, moves through a
  transient `SectorMoveSpecial` that is never registered as the sector's active mover (registering it would block
  engine specials and sector links), and reconciles the renderer with the `SectorPlaneTransformed` recipe — start,
  move, finish — so a stepped mover rebuilds its static geometry once per call. `Line.Activate` goes through
  `IWorld.ActivateSpecialLine`, so the engine's activation bits, locks and repeat state gate it; the `SPAC_*` mask
  chooses the context, and a tag-based special needs the line's `args[0]` to be the target sector's tag.
- **A script trace is the engine's hit scan with damage turned off, and its pitch is the reference's sign.**
  `Actor.LineTrace` goes through `ZNative.LineTrace` → `IWorld.TraceLine` → `FireHitScan` with
  `Constants.HitscanTestDamage`, so it stops exactly where a bullet would and the traversal, the blockmap and the
  3D sector checks cannot drift between them; `WorldBase.DescribeLineTrace` then names the surface from the same
  geometry (`GetOrderedSectors`, `GetLineOpening`, `ToFloorZ`/`ToCeilingZ`). Two conventions are easy to get
  wrong: a script's `pitch` is degrees and **positive downwards** while `Entity.PitchRadians` is positive up, so
  the wrapper negates it and the engine API takes radians; and the traversal moves the intersection onto a plane
  when it clamps it, so a surface hit is the case where the reported height *equals* the plane (a ceiling hit is
  `ceilingZ - Constants.CeilingPlaneOffset`, and a trace has to put it back on the plane). A ray with no
  horizontal extent cannot be walked through the 2D blockmap at all, so it is traced against the start sector's
  own planes; `HitScanOptions.NoIgnoreSky` is what makes a sky clip reportable at all, and `TRF_NOSKY` is a post
  filter over the reported texture rather than a traversal option.
- **`out` is an object convention, and a struct local is constructed when it is declared.** `FLineTraceData` is a
  native struct in the reference and a CLR reference here, so `out` needs no ref plumbing: the callee writes the
  object the caller made. Only an object type may be an `out`/`inout` parameter (`ZS0016` otherwise), an
  `out FLineTraceData data = null` default is legal so a call may leave the argument out, and assigning the
  parameter itself only rebinds the callee's local. `Compiler/CSharpCodeGenerator.LocalDefault` emits
  `new ZLineTraceData()` for such a local: `= default` would be null and the first field read would fault the
  behavior. Only an `out` argument may be null — a struct local, assignment, return value or ordinary argument is
  `ZS0016` — for the same reason. A field of the type is refused as unserializable, like every other wrapper that
  is not a geometry handle. `ZSharpParser` also refuses `null` as a `default` block property value, because a
  null constant would otherwise have been emitted as the empty string.
- **`Line.ObjectHealth` defaults to one shared instance.** `Line.ObjectHealth` starts as the static
  `ObjectHealth.Default`, so a write must give the line its own copy first or it changes every line in the map and flips
  every destructible check. `WorldBase.SetLineHealth` owns that (and turns on `m_explosionTraverseLines`, which is
  computed at load, so a script-armed line is actually visited by a radius explosion); a line's health persists as
  `LineModel.Health` under `LineDataTypes.Health`, because the save model did not carry it before.
- **A wrapper class is a CLR reference, not an entity handle.** `ZPlayerInfo`, `ZPSprite` and the level geometry types
  are reference types with an `IsValid` property, so `if (p)` and `p == null` lower to a null-safe `?.IsValid` (the
  operand may be a null literal) and a `null` literal lowers to `null` (an entity class still lowers to
  `default(ZEntityRef)` and a value-type `.IsValid`). A native field on a wrapper is an ordinary property write, not a
  `ZNative` setter: `CSharpCodeGenerator.Assignment` decides by whether the holder class has a `ClrName`. A wrapper
  member is declared once in `ZSharpNativeClasses` with its CLR spelling in `ZSharpFieldInfo.ClrMember`, and a
  wrapper function is a `ZSharpMethodInfo` with `IsClrCall` and, when the spelling differs from the ZScript name,
  `ClrMember` (`isSlope` is `IsSlope`); both emit an ordinary access, so a new member needs no enum value and no
  codegen switch case. A new wrapper class needs a `ClrName`, an `IsValid`, a `SameAs`, and its members — the
  binder emits a truth test, a null check and an identity test for every class, so a wrapper missing one breaks the
  whole assembly, not just that expression. `Resolve` and `IsNativeClassName` have to list the class; a script
  class extending one cannot execute and the lowering pass reports it as `ZS0008`.
- **Level geometry handles are `(world id, index)`, and an invalid one is inert.** `ZSector`, `ZLine`, `ZSide` and
  `ZSecPlane` resolve through `WorldStatic.World`, never hold the engine object, and read defaults, ignore writes and
  report `Index() == -1` once the world is gone (the `ZEntityRef` policy). `ZSharpClassInfo.Handle` marks the three
  collection handles: their instance fields save as the index (`ZScriptState.Write/ReadSector`) and re-stamp the world
  on read, while a non-static field of any other wrapper class is rejected at bind time with `ZS0016` because it has no
  serialized form (a status bar is exempt, it is never saved). `is` against any wrapper is rejected for the same
  reason: there is no run-time class to test and the emitted `ZNative.IsA` would not compile. An array index outside
  the collection still faults the behavior, because that is a script bug, not staleness.
- **An array is one script type, `IZScriptArray<T>`.** A script-made array (`ZArray<T>`, from an initializer list) and
  a live engine view (`ZNativeArray<T>`, from `Level.Sectors` or a sector's `lines`) both implement it, so either can
  be held by a `let` local or a `T name[]` local and `Size()` binds as a real member call
  (`ZSharpNativeStatics` instance entry with `InstanceSyntax`). Never materialise an engine array: the view reads the
  world so a length or an element cannot go stale. `TypeName` emits the interface for the array kind.
- **`Level` is an ordinary global, not a binder special case.** `ZSharpNativeGlobals` maps it to `ZGlobals.Level`
  (one stateless `ZLevelLocals`), so `Level.X` is a normal member access and `LevelLocals l = Level;` binds. Do not
  reintroduce a `Level.` branch in `BindMember`: it made `Level` unusable as a value and duplicated the member list.
- **A native class name is matched case insensitively, so a local may shadow it.** `BindMemberCall` only takes the
  static-call path when the name is not a local and not a field of the enclosing class; a local called `sector` or
  `line` is a value, not the type of the same name.
- **`ZWorldScriptObject` is the base for world level script objects** (event handlers and status bars). It owns
  `Initialize`, which is idempotent and is the only thing that runs the generated `OnInitialize` (the class's field and `static`
  initializers), so every world that owns one has to call it once. The budget and fault policy come from `ZScriptHost`.
  `ZSharpClassInfo.Kind` decides which runtime base a generated class derives from and is resolved from the nearest ancestor
  that has a kind (`EventHandler` or `BaseStatusBar`), not from the immediate parent, so it does not depend on declaration
  order; set the kind on the root native class and let subclasses inherit it.

## Rebranding

The fork was renamed Helion → Cerulion. Keep it consistent:

- **Do not rename** these third-party/upstream identifiers:
  - NuGet packages `Helion.ZMusic`, `Helion.GLFW`, `Helion.OpenALSoft`, `Helion.SDLControllerWrapper`.
  - Upstream links (`github.com/Helion-Engine/Helion`, the Doomworld thread) and the GPLv3 attribution in `README.md`.
  - The legacy `helion` UDMF namespace token accepted in `Core/Maps/Udmf/UdmfMap.cs`.
- The ACS runtime is ours, not upstream's: `Cerulion.CerulionACS`, CLR namespace `CerulionACS`, native library
  `CerulionACS-native`. It is a fork of [HelionACS](https://github.com/Helion-Engine/HelionACS) kept in a sibling checkout
  (`../CerulionACS` from the repo root) because the engine needs host calls upstream does not expose. Build and pack it
  there (`README.md` in that checkout), then bump `Core/Core.csproj`. A version that is not published yet has to be
  restored from its `dist/` folder, and this repo's `nuget.config` clears inherited sources, so pass the source
  explicitly: `dotnet restore --source ../CerulionACS/dist --source https://api.nuget.org/v3/index.json`.
- Everything else uses `Cerulion`/`cerulion`: namespaces, `RootNamespace`/`AssemblyName`, MSBuild properties, file names,
  packaging scripts, CI artifact names, docs.
- Logo assets are generated from `Assets/Misc/Cerulion.png`: `Client/cerulion.ico` (16–256 px), `Scripts/appImageResources/Cerulion.png`
  and `Scripts/packageResources/Cerulion.png` (256 px), and the `CerulionIcon.Pixels` RGBA literal (100×100) in
  `Client/CerulionIcon.cs`. Regenerate all of them on logo change and keep the literal's RGBA byte order.
- Shipping names: `Cerulion.AppImage`, `Cerulion-<version>.deb`, `Cerulion-<tag>-<rid>_{SelfContained,AOT}.zip` (`.gitignore` matches them).

## Release

1. Bump `AssemblyVersion`/`FileVersion` in `Directory.Build.props`.
2. Update `RELEASENOTES.md` (it becomes the release body).
3. Commit, then push a tag. Any tag runs `.github/workflows/Release.yml` (Linux/Windows/macOS matrix, self-contained + AOT,
   AppImage, GitHub release). `.github/workflows/Nightly.yml` updates the `nightly` tag from `dev`.
