# ZScript Support (ZSharp)

Cerulion reads ZScript with its own frontend and lowers it onto the existing actor definition pipeline. There is no
bytecode VM: the declaration part of ZScript is compiled into the same `ActorDefinition` structures DECORATE uses, and
script execution (custom fields, methods, state code blocks) is planned as compiler output rather than an interpreter.

This file tracks what works today and what is deliberately ignored. Update it with the code, the same way `ACS.md` and
`UDMF.md` are kept current.

## Status

**Definition support.** Classes, `default` blocks, `states` blocks, `const`, `enum`, `version` and `#include` are read
and bound. No ZScript code executes yet, so a class cannot add fields, methods or inline state code. See the roadmap.

## Supported

| Construct | Notes |
|---|---|
| `version "x.y"` | Recorded. Versions above 5 load with a warning. |
| `#include "path"` | Resolved relative to the including file, then to the archive root, preferring the includer's own archive. Depth limit 64, 16 MiB per lump and per compilation unit. `..` segments are rejected. |
| `class Name : Parent` | Parent resolves through DECORATE, ZScript, or the bundled actor definitions. |
| `class Name abstract` | `abstract`, `final`, `native` and the `play` / `ui` / `data` scopes are parsed and recorded. Scope rules are not enforced yet. |
| `class Name replaces Other` | Later definitions win, matching DECORATE. |
| `default { ... }` | Properties, `+FLAG` / `-FLAG`, and bare flags. Values are constant folded. |
| `states { ... }` | Labels, frames, durations (`4`, `-1`, `random(a, b)`), frame keywords (`Bright`, `Fast`, `Slow`, `NoDelay`, `CanRaise`, `Light`, `Offset`), and `A_*` actions. |
| `Stop`, `Loop`, `Wait`, `Fail` | Emitted as their DECORATE equivalents. |
| `Goto Label+offset` | Supported. `Goto Super::Label` is rewritten to the declared parent class. |
| `const` | `const NAME = expr;`, `const TYPE NAME = expr;`, and comma separated lists. |
| `enum` | `enum Name { A, B = 4, C }`. Members are reachable as `Name.Member` and, when unambiguous, bare `Member`. |
| Negative numbers | Property values and action arguments may be negative (`Mass -5`, `A_Recoil(-2)`). |

Property and flag names come from the DECORATE tables, so anything DECORATE accepts in a `default` block is available
to ZScript as well.

## Ignored

Members that M0 does not implement are skipped as a whole, and the rest of the class still loads.

| Construct | Diagnostic |
|---|---|
| `var` fields, functions, `override`, `virtual`, `native`, `action` | `ZS0006` |
| `mixin`, `mixinclass`, `struct`, `properties`, `flagdef` | `ZS0006` |
| A custom action function call in a state frame (`MyAttack()`) | `ZS0006`, the frame plays without the action |

## Skipped classes

A whole class is skipped when it uses something this build cannot express, because guessing would change gameplay
silently:

| Construct | Diagnostic | Result |
|---|---|---|
| Inline state code (`POSS A 4 { A_Look(); }`) | `ZS0005` | Class is not registered |
| A dotted state label (`Death.Corpse:`) | `ZS0006` | Class is not registered |
| A property the DECORATE frontend rejects | `ZS0012` | Class is not registered |
| A broken constant expression (`Speed 2 * unknown`) | `ZS0010` | Class is not registered |
| A missing closing brace or unreadable member | `ZS0002`, `ZS0011` | Class is not registered |

The map still loads and every other class in the mod stack is bound.

## Diagnostics

Errors and warnings are written to `cerulion.log` as `file(line,column): severity CODE: message`. A compilation unit
keeps at most 250 diagnostics and logs a `N further diagnostic(s) suppressed` line after that, so a malformed script
cannot flood the log.

| Code | Severity | Meaning |
|---|---|---|
| `ZS0001` | error | Lexical error: unterminated string or comment, unexpected character, invalid escape. |
| `ZS0002` | error | Unexpected token or unclosed brace. |
| `ZS0003` | warning | A constant or enum member is defined more than once, the last value wins. |
| `ZS0004` | warning | An `#include` target does not exist. |
| `ZS0005` | error | Inline state code, requires script execution support. |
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

## Loading order

1. Every archive is indexed and `DefinitionEntries.Track` records each entry whose file name is `ZSCRIPT` (any
   extension), in archive load order.
2. All `ZSCRIPT` lumps are parsed as one unit, expanding includes in place.
3. Classes are lowered to DECORATE syntax and handed to the normal DECORATE frontend, so they join the same definition
   store and inheritance graph.
4. `EntityDefinitionComposer.LoadAllDefinitions` composes everything.
5. `ZMAPINFO` `DoomEdNums` assigns editor numbers. A malformed entry is skipped and logged; it does not abort the rest
   of the MAPINFO file.

Because binding happens before composition, a ZScript class can extend a DECORATE class from any archive in the stack.
The one exception is `compatibility.preferdehacked`: when an archive ships DEHACKED, DECORATE and ZSCRIPT together,
DECORATE is still parsed so the script's parents exist. Classes whose parent cannot be found are reported as `ZS0008`,
never dropped silently.

## Editor numbers

ZScript classes have no editor number syntax. Use ZMAPINFO:

```
doomednums
{
    30001 = "ZsImp"
}
```

## Configuration

`compatibility.enablezscript` (default `true`, not saved to disk) disables ZScript loading without removing a mod's
script file.

ZScript diagnostics are also bounded: a compilation unit keeps at most 250 diagnostics and reports how many were
suppressed.

## Roadmap

| Milestone | Scope |
|---|---|
| M0 (done) | Declarations: class, `default`, `states`, `const`, `enum`, includes, diagnostics, `DoomEdNums`. |
| M1 | Expressions, statements, fields, methods, semantic and scope checking, `IZSharpCompilerBackend` with a Roslyn backend, disk cache, collectible `AssemblyLoadContext`, `ZBehavior` bridge, `ZEntityRef`. |
| M2 | Inline state code, tier 1 `Actor` / `A_*` standard library, `zsharp_core.pk3`, `EventHandler` hooks, custom field save data. |
| M3 | PSprites and `Screen` 2D drawing for `BaseStatusBar` and `RenderOverlay`. |
| M4 | `LevelLocals`, geometry mutation through the existing sector and line APIs, `LineTrace`, menus, serializers. |

Not implemented yet (M1): `IZSharpCompilerBackend` will be the seam between the frontend and whatever code generator is
used. The frontend already owns lexing, parsing, the typed AST and the constant folding, and nothing in
`Core/ZSharp` depends on a compiler, so adding a backend is additive. The plan is Roslyn behind that interface with a
disk cache, which also means NativeAOT builds (no runtime code generation) would ship without script execution and
report it as unavailable. None of that exists in this build yet.

## Related

- `ACS.md` for the ACS VM and action special support.
- `UDMF.md` for map format property and special support.
- UZDoom's ZScript grammar (`zcc-parse.lemon`) is the reference for syntax questions. Both projects are GPL-3.0.
