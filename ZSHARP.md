# ZScript Support (ZSharp)

Cerulion reads ZScript with its own frontend. Declarations are lowered onto the same actor definition
pipeline DECORATE uses, and functions are compiled to C# and loaded as a real assembly. There is no
bytecode VM, no JIT and no interpreter.

This file tracks what works today and what is deliberately ignored. Update it with the code, the same
way `ACS.md` and `UDMF.md` are kept current.

## Status

**Milestone M1.** Classes, `default`, `states`, `const`, `enum`, `version` and `#include` load as before.
On top of that, a class can now declare fields and functions, type check them, and run `Tick` and
`PostBeginPlay` against a small native `Actor` surface. Script code that uses anything outside that
surface is reported and the class keeps its actor definition but does not execute.

## Pipeline

```
ZSCRIPT lump -> lexer -> parser -> semantic binder (typed tree)
             -> IZSharpCompilerBackend (Roslyn, in Compiler/)
             -> collectible AssemblyLoadContext -> one ZBehavior per entity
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
| `class Name : Parent` | Parent resolves through DECORATE, ZScript, or the built in actor definitions. `: Actor` is accepted and means the native root. A class with no parent is an actor. |
| `class Name abstract` | `abstract`, `final`, `native` and the `play` / `ui` / `data` scopes are parsed and recorded. Scope rules are not enforced yet. |
| `class Name replaces Other` | Later definitions win, matching DECORATE. |
| `default { ... }` | Properties, `+FLAG` / `-FLAG`, and bare flags. Values are constant folded. |
| `states { ... }` | Labels, frames, durations (`4`, `-1`, `random(a, b)`), frame keywords (`Bright`, `Fast`, `Slow`, `NoDelay`, `CanRaise`, `Light`, `Offset`), numeric sprite names such as `0000`, and `A_*` actions. A trailing `;` is allowed after frames, branches and `goto`. |
| `Stop`, `Loop`, `Wait`, `Fail`, `Goto Label+offset` | As their DECORATE equivalents. `Goto Super::Label` is rewritten to the declared parent class. |
| `const` | `const NAME = expr;`, `const TYPE NAME = expr;`, and comma separated lists. |
| `enum` | `enum Name { A, B = 4, C }`. Members are reachable as `Name.Member` and, when unambiguous, bare `Member`. |
| Fields | `int counter;`, `static int shared;`, `readonly string label;`, several per line (`int a, b = 2;`), initializers, `private` / `protected`. |
| Functions | `void Tick()`, parameters with defaults, `return`, `virtual`, `override`, `final`, `static`, and the C style `void` parameter list meaning "no parameters". A `static` function cannot use `self`, `super`, or an instance field or function, because it has no instance to reach them through. |
| Statements | Blocks, local declarations (including `let` and several per line), `if` / `else`, `while`, `do` / `while`, `for` (including `for (int i = 0, j = 0; ...)`), `switch` on integers, `break`, `continue`, `return`. An empty `case` falls through to the next one; a section with statements ends where it ends. |
| Expressions | Literals, `self`, fields, locals, calls, `Super.Method()`, `as`, numeric casts (`int(x)`, `double(x)`), class casts (`Actor(x)`), unary and binary operators, `?:`, assignment and compound assignment, `++` / `--`, vector members (`vel.X`, `vel.Length`), and `..` / `+` string concatenation. |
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
| `Vector3` | `ZVec3` | A plain value type; scripts cannot reach engine memory through it. `X`, `Y`, `Z`, `Length` and `LengthSquared` are readable; a component cannot be written, because the vector is a value and the write would be lost. |
| a class name | `ZEntityRef` | A handle, not a reference. See "Handles". |

Implicit conversions are widening numbers (`int` to `float` / `double`, `float` to `double`), `null` to a
class type, a subclass to its base, `string` to `name` and `name` to `string`. Everything else needs a
cast.

### Native `Actor` surface

| Member | Notes |
|---|---|
| `int health` | Read and write, through any actor expression: `target.Health -= 10`. |
| `Vector3 pos` | Read only in M1. Writing one component would be silently lost, so a write is an error. |
| `double angle` | Degrees, normalized to 0..360 on read. |
| `Vector3 vel` | Read and write. `vel.X`, `vel.Length` and the other members are readable. |
| `Actor target`, `Actor owner` | Read and write. Assigning `null` clears. |
| `bool IsDead()` | `health <= 0`. |
| `void A_Log(string)` | Writes through the engine log, so a script has at least one way to be observed. A behavior may write 64 lines per tick; further calls are dropped with one summary line. This is the one `A_*` function M1 provides; M2 owns the rest. |
| `void Tick()`, `void PostBeginPlay()` | Virtual hooks the engine calls. Use `override`. |
| `void Initialize()` | Runs field initializers. Overriding it is not supported yet. |

Anything else on `Actor` (radius, height, scale, flags, `Level`, `Spawn`, `Destroy`, `A_*`) is M2. Code
that uses it is reported and the class does not execute.

## Not supported

Reported, never guessed at. A class that uses one of these keeps its actor definition but gets no
behavior, because a half applied class looks like an engine bug.

| Construct | Diagnostic |
|---|---|
| Inline state code (`POSS A 4 { A_Look(); }`) | `ZS0005`, class is not registered at all |
| Array fields and locals (`int values[8];`, `string names[]`) | `ZS0016`, class does not execute |
| `struct`, `mixin`, `properties`, `flagdef` | `ZS0006` |
| `new`, `foreach`, `try` / `catch`, `is` | `ZS0002` or `ZS0016`, class does not execute |
| Reading or writing a script field, or calling a script function, through another object (`other.counter`, `other.Bump()`) | `ZS0016`. M2 adds cross object access. Native members such as `other.Health` work. |
| `override void Initialize()` | `ZS0016` |
| A `switch` case that falls through to the next case | `ZS0016`, C# has no fallthrough. An empty `case` is allowed and falls through. |
| A `switch` on anything but an integer, or a case value that is not an integer constant | `ZS0016` |
| A statement that is not an assignment or a call (`Health;`) | `ZS0016` |
| `let x = null` | `ZS0016`, a type cannot be inferred from `null` |
| `native` and `abstract` functions | `ZS0006`, class does not execute |
| `class Name : Object` | `ZS0016`, only actors can run |
| A class named in `replaces` that does not exist, or `EventHandler` parents | `ZS0008`, the composer cannot build it |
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
| `ZS0005` | error | Inline state code, requires the M2 state code support. |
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

## Loading order

1. Every archive is indexed and `DefinitionEntries.Track` records each entry whose file name is `ZSCRIPT`
   (any extension), in archive load order.
2. All `ZSCRIPT` lumps are parsed as one unit, expanding includes in place.
3. Classes are lowered to DECORATE syntax and handed to the normal DECORATE frontend, so they join the
   same definition store and inheritance graph.
4. The unit is type checked into a bound tree, then compiled and loaded. Step 4 never removes a
   definition: a script problem only removes execution.
5. `EntityDefinitionComposer.LoadAllDefinitions` composes everything, and each definition of a class with
   a behavior gets a reference to it.
6. `ZMAPINFO` `DoomEdNums` assigns editor numbers. A malformed entry is skipped and logged; it does not
   abort the rest of the MAPINFO file.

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
- **Saving.** Script fields are not serialized. Loading a save recreates the behavior, runs field
  initializers, and does **not** replay `PostBeginPlay`; a save-time warning states the limitation once
  per world. Behaviors are created after every restored entity is linked and registered, so a field
  initializer that resolves `target` or `owner` finds it.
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
  the backend version and the text of every source file in the unit, includes included. A corrupt entry
  is deleted and recompiled once. Set `compatibility.enablezscriptcache` to false when testing script
  changes. The cache is not authenticated: an assembly already present under a key is loaded and run, the
  same trust the engine places in its own user data directory.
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
| M2 | Inline state code, the tier 1 `Actor` and `A_*` standard library, `EventHandler` hooks, cross object field access, custom field save data. Acceptance target: RadiusDebug works completely. |
| M3 | PSprites and `Screen` 2D drawing for `BaseStatusBar` and `RenderOverlay`. |
| M4 | `LevelLocals`, geometry mutation through the existing sector and line APIs, `LineTrace`, menus, serializers. |

### Known M1 gaps worth knowing

- No randomness: `random()` outside a state duration, and any RNG function, is M2. Scripts are therefore
  deterministic for demos.
- No cross entity *script* access: a script cannot read another actor's script fields or call its script
  functions. The native surface (`health`, `angle`, `vel`, `target`, `owner`, `IsDead`, `A_Log`) does work
  through a handle such as `target`.
- Declaring a function with defaults and then calling it with fewer arguments is an error; arity is exact.
- The `A_Log` native is deliberately minimal, and a behavior may write 64 lines per tick. The rest of the
  standard library is M2.

## Related

- `ACS.md` for the ACS VM and action special support.
- `UDMF.md` for map format property and special support.
- UZDoom's ZScript grammar (`zcc-parse.lemon`) is the reference for syntax questions. Both projects are GPL-3.0.
