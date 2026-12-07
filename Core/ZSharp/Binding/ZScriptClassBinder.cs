using System.Collections.Generic;
using Cerulion.Resources.Definitions.Decorate;
using Cerulion.Resources.Definitions.Decorate.Parser;
using Cerulion.Util.Parser;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Semantic;

namespace Cerulion.ZSharp.Binding;

/// <summary>
/// Lowers one ZScript class into an <see cref="ActorDefinition"/> by way of the
/// DECORATE frontend. A class that fails to lower is reported and skipped; the
/// rest of the compilation unit is unaffected.
/// </summary>
public sealed class ZScriptClassBinder
{
    private readonly ZSharpDiagnosticBag m_diagnostics;
    private readonly ZScriptToDecorateEmitter m_emitter;

    public ZScriptClassBinder(ZSharpDiagnosticBag diagnostics)
    {
        m_diagnostics = diagnostics;
        m_emitter = new ZScriptToDecorateEmitter(diagnostics);
    }

    public bool TryBind(ZSharpClassDecl declaration, IDefinitionSink sink) =>
        TryBind(declaration, sink, null);

    /// <summary>
    /// True when a declared parent means "world level object" rather than an actor.
    /// Those classes are not lowered to DECORATE definitions: the world instantiates
    /// them and calls their hooks.
    /// </summary>
    private static bool IsWorldObjectParent(string? parent) =>
        ZSharpNativeClasses.IsEventHandlerParent(parent) || ZSharpNativeClasses.IsStatusBarParent(parent);

    private bool TryBind(ZSharpClassDecl declaration, IDefinitionSink sink, HashSet<string>? handlerClasses)
    {
        if (declaration.HasErrors)
            return false;

        // A world event handler is not an actor: it has no definition to lower, it
        // is instantiated by the world and subscribed to engine events instead. A
        // subclass of a handler is one too, wherever it is declared. A status bar is
        // the same kind of class: a world level object that owns part of the HUD.
        if (IsWorldObjectParent(declaration.ParentName) ||
            (handlerClasses != null && handlerClasses.Contains(declaration.Name)))
        {
            return false;
        }

        ZSharpEmission emission = m_emitter.Emit(declaration);
        DecorateParser parser = new(declaration.Span.FileName, _ => null);

        if (!parser.TryParse(emission.Text, out ParserException? error))
        {
            ZSharpSpan span = declaration.Span;
            if (error != null)
                span = emission.SpanForLine(error.LineNumber) ?? span;

            string reason = error?.Message ?? "unknown error";
            m_diagnostics.Error(ZSharpDiagnosticCode.DefinitionExpansionFailed,
                $"Class '{declaration.Name}' could not be lowered to an actor definition: {reason}", span);
            return false;
        }

        bool added = false;
        foreach (var actorDefinition in parser.ActorDefinitions)
        {
            sink.Add(actorDefinition);
            added = true;
        }

        return added;
    }

    /// <summary>
    /// Lowers every class and reports the ones whose parent does not exist.
    /// Parent resolution has to wait until the whole unit is bound, because
    /// ZScript allows a class to extend one that is declared later.
    /// </summary>
    /// <returns>The number of classes whose parent resolved, which is the
    /// number the definition composer can actually build.</returns>
    public int TryBindAll(IReadOnlyList<ZSharpClassDecl> declarations, IDefinitionSink sink)
    {
        List<ZSharpClassDecl> bound = [];
        HashSet<string> handlerClasses = HandlerDerivedClasses(declarations);

        foreach (var declaration in declarations)
        {
            if (TryBind(declaration, sink, handlerClasses))
                bound.Add(declaration);
        }

        int usable = 0;
        foreach (var declaration in bound)
        {
            if (string.IsNullOrEmpty(declaration.ParentName))
            {
                usable++;
                continue;
            }

            // Actor is the native root and has no definition of its own.
            if (declaration.ParentName!.Equals("Actor", System.StringComparison.OrdinalIgnoreCase))
            {
                usable++;
                continue;
            }

            if (sink.Contains(declaration.ParentName!))
            {
                usable++;
                continue;
            }

            m_diagnostics.Warning(ZSharpDiagnosticCode.UnknownParent,
                $"Class '{declaration.Name}' extends unknown class '{declaration.ParentName}' and cannot be used",
                declaration.Span);
        }

        return usable;
    }

    /// <summary>
    /// The classes whose ancestor chain ends in <c>EventHandler</c>. They are not
    /// lowered to actor definitions, so a subclass of a handler must be skipped
    /// too: lowering it would register an actor definition whose parent does not
    /// exist and warn about an unknown parent.
    /// </summary>
    private static HashSet<string> HandlerDerivedClasses(IReadOnlyList<ZSharpClassDecl> declarations)
    {
        Dictionary<string, string?> parents = new(System.StringComparer.OrdinalIgnoreCase);
        foreach (var declaration in declarations)
            parents[declaration.Name] = declaration.ParentName;

        HashSet<string> derived = new(System.StringComparer.OrdinalIgnoreCase);
        foreach (var declaration in declarations)
        {
            string? current = declaration.ParentName;

            // A malformed unit can contain an inheritance cycle; the source is not
            // a valid tree then, but the walk still has to end.
            for (int guard = 0; current != null && guard < 256; guard++)
            {
                if (IsWorldObjectParent(current))
                {
                    derived.Add(declaration.Name);
                    break;
                }

                if (!parents.TryGetValue(current, out string? parent) || parent == null ||
                    parent.Equals(current, System.StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }

                current = parent;
            }
        }

        return derived;
    }
}
