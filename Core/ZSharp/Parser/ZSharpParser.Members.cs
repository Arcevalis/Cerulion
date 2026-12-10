using System;
using System.Collections.Generic;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Lexer;

namespace Cerulion.ZSharp.Parser;

/// <summary>
/// Parsing of class members: fields and functions. A member that M1 cannot
/// execute is still parsed and recorded, then reported, so the actor definition
/// keeps loading and the reason is visible in the log.
/// </summary>
public sealed partial class ZSharpParser
{
    private static readonly Dictionary<string, ZSharpMemberModifier> ModifierKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["static"] = ZSharpMemberModifier.Static,
        ["const"] = ZSharpMemberModifier.Const,
        ["readonly"] = ZSharpMemberModifier.ReadOnly,
        ["private"] = ZSharpMemberModifier.Private,
        ["protected"] = ZSharpMemberModifier.Protected,
        ["public"] = ZSharpMemberModifier.Public,
        ["virtual"] = ZSharpMemberModifier.Virtual,
        ["override"] = ZSharpMemberModifier.Override,
        ["final"] = ZSharpMemberModifier.Final,
        ["abstract"] = ZSharpMemberModifier.Abstract,
        ["native"] = ZSharpMemberModifier.Native,
        ["action"] = ZSharpMemberModifier.Action,
        ["ui"] = ZSharpMemberModifier.Ui,
        ["play"] = ZSharpMemberModifier.Play
    };

    /// <summary>
    /// Modifiers that exist in ZScript but change nothing for M1. They are
    /// consumed so the rest of the member still parses, and the member is
    /// reported as not executable.
    /// </summary>
    private static readonly HashSet<string> UnsupportedModifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        "vararg", "meta", "transient", "deprecated", "clearscope", "internal"
    };

    private static readonly HashSet<string> UnsupportedMemberKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "mixin", "mixinclass", "struct", "properties", "flagdef", "extend"
    };

    /// <summary>
    /// Class level constructs that are skipped as a whole. Anything else that
    /// starts with an identifier is parsed as a field or a function.
    /// </summary>
    private static bool IsUnsupportedClassMember(ZSharpToken token) =>
        token.Kind == ZSharpTokenKind.Identifier && UnsupportedMemberKeywords.Contains(token.Text);

    private void ParseMember(ZSharpClassDecl declaration)
    {
        ZSharpToken startToken = m_reader.Current;
        ZSharpMemberModifier modifiers = ZSharpMemberModifier.None;
        bool sawVar = false;
        bool unsupported = false;

        while (m_reader.Current.Kind == ZSharpTokenKind.Identifier)
        {
            ZSharpToken token = m_reader.Current;

            if (token.IsIdentifier("var"))
            {
                sawVar = true;
                m_reader.Advance();
                continue;
            }

            if (ModifierKeywords.TryGetValue(token.Text, out ZSharpMemberModifier modifier))
            {
                modifiers |= modifier;
                m_reader.Advance();
                continue;
            }

            if (UnsupportedModifiers.Contains(token.Text))
            {
                unsupported = true;
                m_reader.Advance();
                continue;
            }

            break;
        }

        // "var counter = 1;" leaves the type to be inferred. M1 cannot know it
        // without a full inference pass over the initializer, so the class keeps
        // its definition but does not execute.
        if (sawVar && m_reader.Current.Kind == ZSharpTokenKind.Identifier &&
            (m_reader.Peek(1).IsSymbol("=") || m_reader.Peek(1).IsSymbol(";")))
        {
            ReportUncompilableMember(declaration, startToken.Span, "an implicitly typed 'var' field");
            SkipMemberDeclaration();
            return;
        }

        ZSharpTypeName? type = ParseTypeName();
        if (type == null)
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.InvalidClassBody,
                $"Expected a member type in class '{declaration.Name}', got {Describe(m_reader.Current)}",
                m_reader.Current.Span);
            declaration.HasErrors = true;
            SkipMemberDeclaration();
            return;
        }

        // Arrays are not part of M1: "int[] values". The type was read, so the
        // rest of the declaration can be skipped without guessing.
        if (m_reader.Current.IsSymbol("["))
        {
            ReportUncompilableMember(declaration, type.Span, "an array type");
            SkipMemberDeclaration();
            return;
        }

        ZSharpToken nameToken = m_reader.Current;
        string? name = ConsumeIdentifierOrNull();
        if (name == null)
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.InvalidClassBody,
                $"Expected a member name after '{type.Name}', got {Describe(nameToken)}", nameToken.Span);
            declaration.HasErrors = true;
            SkipMemberDeclaration();
            return;
        }

        // "int values[8]" declares a fixed size array. ZScript writes the
        // brackets after the name, so both positions are checked.
        if (m_reader.Current.IsSymbol("["))
        {
            ReportUncompilableMember(declaration, nameToken.Span, "an array member");
            SkipMemberDeclaration();
            return;
        }

        if (m_reader.Current.IsSymbol("("))
        {
            ParseMethod(declaration, name, type, modifiers, unsupported, startToken.Span);
            return;
        }

        ParseField(declaration, name, type, modifiers, unsupported, startToken.Span);
    }

    private void ParseField(ZSharpClassDecl declaration, string name, ZSharpTypeName type,
        ZSharpMemberModifier modifiers, bool unsupported, ZSharpSpan span)
    {
        if (unsupported)
            ReportUncompilableMember(declaration, span, $"the modifiers of field '{name}'");

        // "int a, b = 2, c;" declares several fields of one type. Mods use it
        // constantly, and treating it as a syntax error would drop the class.
        while (true)
        {
            ZSharpExpression? initializer = null;
            if (m_reader.TryConsumeSymbol("="))
            {
                initializer = ParseExpressionOrReport("a field initializer");
                if (initializer == null)
                    declaration.HasUncompilableMembers = true;
            }

            declaration.Fields.Add(new ZSharpFieldDecl(name, type, modifiers, initializer, span));

            if (!m_reader.TryConsumeSymbol(","))
                break;

            string? nextName = ConsumeIdentifierOrNull();
            if (nextName == null)
            {
                m_diagnostics.Error(ZSharpDiagnosticCode.InvalidClassBody,
                    $"Expected a field name after ',', got {Describe(m_reader.Current)}", m_reader.Current.Span);
                declaration.HasErrors = true;
                SkipMemberDeclaration();
                return;
            }

            name = nextName;
        }

        if (!m_reader.TryConsumeSymbol(";"))
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.InvalidClassBody,
                $"Expected ';' after the field '{name}', got {Describe(m_reader.Current)}", m_reader.Current.Span);
            declaration.HasErrors = true;
            SkipMemberDeclaration();
        }
    }

    /// <summary>
    /// A parameter mode keyword (<c>in</c>, <c>out</c> or <c>inout</c>) followed by a type. A
    /// parameter could in theory be named after one of them, so the keyword only counts when
    /// another identifier follows it.
    /// </summary>
    private bool IsParameterMode(string keyword) =>
        m_reader.Current.IsIdentifier(keyword) && m_reader.Peek(1).Kind == ZSharpTokenKind.Identifier;

    private void ParseMethod(ZSharpClassDecl declaration, string name, ZSharpTypeName returnType,
        ZSharpMemberModifier modifiers, bool unsupported, ZSharpSpan span)
    {
        m_reader.Advance();
        List<ZSharpParameterDecl> parameters = [];

        // C style "void" in the parameter list means no parameters, which real
        // mods write often.
        if (m_reader.Current.IsIdentifier("void") && m_reader.Peek(1).IsSymbol(")"))
            m_reader.Advance();

        if (!m_reader.Current.IsSymbol(")"))
        {
            while (true)
            {
                ZSharpToken parameterToken = m_reader.Current;

                // The reference's parameter modes. Only out and inout change anything for a
                // caller, and only for an object type, but all three spellings are accepted so
                // a signature copied from the reference still parses.
                bool isOut = false;
                if (IsParameterMode("out") || IsParameterMode("inout"))
                {
                    isOut = true;
                    m_reader.Advance();
                }
                else if (IsParameterMode("in"))
                {
                    m_reader.Advance();
                }

                ZSharpTypeName? parameterType = ParseTypeName();
                if (parameterType == null)
                {
                    m_diagnostics.Error(ZSharpDiagnosticCode.InvalidClassBody,
                        $"Expected a parameter type in '{name}', got {Describe(m_reader.Current)}",
                        m_reader.Current.Span);
                    declaration.HasErrors = true;
                    SkipBalanced("(", ")");
                    SkipMemberDeclaration();
                    return;
                }

                if (m_reader.Current.IsSymbol("["))
                {
                    ReportUncompilableMember(declaration, parameterType.Span, "an array parameter");
                    SkipBalanced("(", ")");
                    SkipMemberDeclaration();
                    return;
                }

                string? parameterName = ConsumeIdentifierOrNull();
                if (parameterName == null)
                {
                    m_diagnostics.Error(ZSharpDiagnosticCode.InvalidClassBody,
                        $"Expected a parameter name in '{name}', got {Describe(m_reader.Current)}",
                        m_reader.Current.Span);
                    declaration.HasErrors = true;
                    SkipBalanced("(", ")");
                    SkipMemberDeclaration();
                    return;
                }

                ZSharpExpression? defaultValue = null;
                if (m_reader.TryConsumeSymbol("="))
                    defaultValue = ParseExpressionOrReport("a parameter default value");

                parameters.Add(new ZSharpParameterDecl(parameterType, parameterName, defaultValue, parameterToken.Span,
                    isOut));

                if (!m_reader.TryConsumeSymbol(","))
                    break;
            }
        }

        if (!ExpectSymbol(")"))
        {
            declaration.HasErrors = true;
            SkipMemberDeclaration();
            return;
        }

        ZSharpBlockStatement? body = null;
        int errorsBefore = m_diagnostics.ErrorCount;

        if (m_reader.Current.IsSymbol("{"))
        {
            body = ParseBlock();
        }
        else if (!m_reader.TryConsumeSymbol(";"))
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.InvalidClassBody,
                $"Expected a body or ';' after '{name}', got {Describe(m_reader.Current)}", m_reader.Current.Span);
            declaration.HasErrors = true;
            SkipMemberDeclaration();
            return;
        }

        bool bodyBroken = m_diagnostics.ErrorCount > errorsBefore;
        if (bodyBroken)
        {
            // A broken body must not drop the actor definition, only the code.
            declaration.HasUncompilableMembers = true;
        }

        bool hasNoBody = body == null;
        bool declaredNative = (modifiers & (ZSharpMemberModifier.Native | ZSharpMemberModifier.Abstract)) != 0;

        if (unsupported)
            ReportUncompilableMember(declaration, span, $"the modifiers of function '{name}'");

        if (hasNoBody && !declaredNative)
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.InvalidClassBody,
                $"Function '{name}' has no body and is not native or abstract", span);
            declaration.HasUncompilableMembers = true;
        }
        else if (hasNoBody)
        {
            m_diagnostics.Warning(ZSharpDiagnosticCode.UnsupportedConstruct,
                $"Function '{name}' is native or abstract and cannot run in this build, class '{declaration.Name}' will not execute",
                span);
            declaration.Unsupported.Add(new ZSharpUnsupportedConstruct("native-member", span));
            declaration.HasUncompilableMembers = true;
        }

        declaration.Methods.Add(new ZSharpMethodDecl(name, returnType, modifiers, parameters, body, span));
    }

    private void ReportUncompilableMember(ZSharpClassDecl declaration, ZSharpSpan span, string construct)
    {
        m_diagnostics.Warning(ZSharpDiagnosticCode.UnsupportedConstruct,
            $"{char.ToUpperInvariant(construct[0])}{construct[1..]} is not supported yet; class '{declaration.Name}' will load but will not execute",
            span);
        declaration.Unsupported.Add(new ZSharpUnsupportedConstruct("code-member", span));
        declaration.HasUncompilableMembers = true;
    }

    /// <summary>
    /// Skips the member that could not be read: a balanced body if one follows,
    /// otherwise everything up to the terminating semicolon.
    /// </summary>
    private void SkipMemberDeclaration()
    {
        if (m_reader.Current.IsSymbol("{"))
        {
            SkipBalanced("{", "}");
            return;
        }

        SkipToSemicolon();
    }
}
