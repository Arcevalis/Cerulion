using System.Collections.Generic;
using Cerulion.Resources.Definitions.Decorate;
using Cerulion.Resources.Definitions.Decorate.Parser;
using Cerulion.Util.Parser;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;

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

    public bool TryBind(ZSharpClassDecl declaration, IDefinitionSink sink)
    {
        if (declaration.HasErrors)
            return false;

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

        foreach (var declaration in declarations)
        {
            if (TryBind(declaration, sink))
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
}
