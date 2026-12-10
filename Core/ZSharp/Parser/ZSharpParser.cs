using System;
using System.Collections.Generic;
using Cerulion.Maps.Specials;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Lexer;

namespace Cerulion.ZSharp.Parser;

/// <summary>
/// Recursive descent parser for the declaration level subset of ZScript that
/// Cerulion supports. Unsupported members are parsed (so the rest of the class
/// still loads) and reported, never silently dropped.
/// </summary>
public sealed partial class ZSharpParser
{
    private const int MaxIncludeDepth = 64;
    private const int MaxTotalCharacters = 16 * 1024 * 1024;

    private static readonly HashSet<string> StateFramePropertyKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "bright", "fast", "slow", "nodelay", "canraise", "light", "offset"
    };

    private readonly ZSharpSourceFile m_source;
    private readonly ZSharpParseContext m_context;
    private readonly ZSharpDiagnosticBag m_diagnostics;
    private readonly ZSharpTokenReader m_reader;
    private readonly int m_depth;

    private ZSharpParser(ZSharpSourceFile source, ZSharpParseContext context, int depth)
    {
        m_source = source;
        m_context = context;
        m_diagnostics = context.Diagnostics;
        m_depth = depth;
        context.TotalCharacters += source.Text.Length;
        context.Script.Sources.Add(source.Name);
        m_reader = new ZSharpTokenReader(ZSharpLexer.Tokenize(source.Name, source.Text, context.Diagnostics));
    }

    /// <summary>
    /// Parses one or more root files as a single compilation unit. Include
    /// directives are expanded in place so constants declared before an
    /// include are visible after it.
    /// </summary>
    public static ZSharpScript Parse(IReadOnlyList<ZSharpSourceFile> roots, ZSharpIncludeResolver includeResolver,
        ZSharpDiagnosticBag diagnostics)
    {
        ZSharpParseContext context = new(diagnostics, includeResolver);

        foreach (var root in roots)
        {
            if (context.TotalCharacters + root.Text.Length > MaxTotalCharacters)
            {
                diagnostics.Error(ZSharpDiagnosticCode.SourceTooLarge,
                    $"ZScript sources exceed {MaxTotalCharacters / (1024 * 1024)} MiB, stopping compilation",
                    new ZSharpSpan(root.Name, 1, 1));
                break;
            }

            if (context.IncludeStack.Contains(root.Name))
                continue;

            context.IncludeStack.Add(root.Name);
            new ZSharpParser(root, context, 0).ParseDeclarations();
            context.IncludeStack.RemoveAt(context.IncludeStack.Count - 1);
        }

        return context.Script;
    }

    private void ParseDeclarations()
    {
        while (!m_reader.Done)
        {
            int before = m_reader.Index;

            ZSharpToken token = m_reader.Current;
            if (token.Kind == ZSharpTokenKind.Include)
            {
                ExpandInclude();
            }
            else if (token.Kind != ZSharpTokenKind.Identifier)
            {
                m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken,
                    $"Unexpected {Describe(token)} at the top level of a ZScript file", token.Span);
                m_reader.Advance();
            }
            else if (token.IsIdentifier("version"))
            {
                ParseVersion();
            }
            else if (token.IsIdentifier("class"))
            {
                ParseClass();
            }
            else if (token.IsIdentifier("enum"))
            {
                ParseEnum();
            }
            else if (token.IsIdentifier("const"))
            {
                ParseConst();
            }
            else
            {
                SkipConstruct(token.Span, token.Text, null);
            }

            if (m_reader.Index == before)
                m_reader.Advance();
        }
    }

    private void ExpandInclude(ZSharpClassDecl? classBody = null)
    {
        ZSharpToken token = m_reader.Advance();

        if (m_depth + 1 > MaxIncludeDepth)
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.IncludeDepthExceeded,
                $"Include depth limit of {MaxIncludeDepth} reached, not expanding '{token.Text}'", token.Span);
            return;
        }

        ZSharpSourceFile? included = m_context.IncludeResolver(m_source.Name, token.Text);
        if (included == null)
        {
            m_diagnostics.Warning(ZSharpDiagnosticCode.IncludeNotFound,
                $"Cannot find include '{token.Text}', skipped", token.Span);
            return;
        }

        if (m_context.IncludeStack.Contains(included.Name))
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.IncludeDepthExceeded,
                $"Circular include of '{included.Name}', skipped", token.Span);
            return;
        }

        if (m_context.TotalCharacters + included.Text.Length > MaxTotalCharacters)
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.SourceTooLarge,
                $"ZScript sources exceed {MaxTotalCharacters / (1024 * 1024)} MiB, not expanding '{token.Text}'", token.Span);
            return;
        }

        m_context.IncludeStack.Add(included.Name);
        ZSharpParser child = new(included, m_context, m_depth + 1);
        if (classBody == null)
            child.ParseDeclarations();
        else
            child.ParseClassBody(classBody);
        m_context.IncludeStack.RemoveAt(m_context.IncludeStack.Count - 1);
    }

    private void ParseVersion()
    {
        m_reader.Advance();

        if (m_reader.Current.Kind != ZSharpTokenKind.String)
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken, "version requires a quoted version string",
                m_reader.Current.Span);
            return;
        }

        ZSharpToken versionToken = m_reader.Advance();
        string version = versionToken.Text;
        m_context.Script.Version ??= version;

        if (TryGetMajorVersion(version, out int major) && major > 5)
        {
            m_diagnostics.Warning(ZSharpDiagnosticCode.UnsupportedVersion,
                $"ZScript version '{version}' is newer than the supported version 5, some constructs may be ignored",
                versionToken.Span);
        }

        m_reader.TryConsumeSymbol(";");
    }

    private static bool TryGetMajorVersion(string version, out int major)
    {
        major = 0;
        int dot = version.IndexOf('.');
        string majorText = dot >= 0 ? version[..dot] : version;
        return int.TryParse(majorText, out major);
    }

    private void ParseClass()
    {
        ZSharpToken classToken = m_reader.Advance();
        string? name = ConsumeIdentifierOrReport("a class name");
        if (name == null)
        {
            SkipToNextTopLevelDeclaration();
            return;
        }

        ZSharpClassDecl declaration = new(name, classToken.Span);
        ParseClassFlags(declaration);

        if (m_reader.TryConsumeSymbol(":"))
        {
            declaration.ParentName = ConsumeIdentifierOrReport("a parent class name");
            if (declaration.ParentName == null)
            {
                SkipToNextTopLevelDeclaration();
                return;
            }

            while (m_reader.TryConsumeSymbol(","))
            {
                ZSharpToken mixinToken = m_reader.Current;
                string? mixinName = ConsumeIdentifierOrReport("a mixin class name");
                if (mixinName == null)
                    break;

                m_diagnostics.Warning(ZSharpDiagnosticCode.UnsupportedConstruct,
                    $"Mixin '{mixinName}' is not supported yet and is ignored", mixinToken.Span);
                declaration.Unsupported.Add(new ZSharpUnsupportedConstruct("mixin", mixinToken.Span));
            }
        }

        if (m_reader.TryConsumeKeyword("replaces"))
        {
            declaration.Replaces = ConsumeIdentifierOrReport("a class name to replace");
            if (declaration.Replaces == null)
            {
                SkipToNextTopLevelDeclaration();
                return;
            }
        }

        // The reference grammar puts the flags after the ancestry, and its own
        // library writes `class Canvas : Object native abstract`, so they are read
        // there as well as straight after the name.
        ParseClassFlags(declaration);

        if (m_reader.TryConsumeSymbol(";"))
        {
            RegisterClass(declaration);
            return;
        }

        if (!ExpectSymbol("{"))
        {
            SkipToNextTopLevelDeclaration();
            return;
        }

        ParseClassBody(declaration);
        if (!ExpectSymbol("}"))
            declaration.HasErrors = true;

        RegisterClass(declaration);
    }

    /// <summary>
    /// The modifiers a class may carry, in either position: <c>abstract</c>,
    /// <c>final</c>, <c>native</c>, the play scope and <c>deprecated</c> /
    /// <c>version</c>. <c>replaces</c> is not one of them, it is read separately
    /// because it takes a class name.
    /// </summary>
    private void ParseClassFlags(ZSharpClassDecl declaration)
    {
        while (m_reader.Current.Kind == ZSharpTokenKind.Identifier)
        {
            if (m_reader.TryConsumeKeyword("abstract"))
            {
                declaration.IsAbstract = true;
                continue;
            }

            if (m_reader.TryConsumeKeyword("final"))
            {
                declaration.IsFinal = true;
                continue;
            }

            if (m_reader.TryConsumeKeyword("native"))
            {
                declaration.IsNative = true;
                continue;
            }

            if (m_reader.TryConsumeKeyword("play") || m_reader.TryConsumeKeyword("ui") || m_reader.TryConsumeKeyword("data"))
                continue;

            if (m_reader.TryConsumeKeyword("deprecated"))
            {
                if (m_reader.Current.IsSymbol("("))
                    SkipBalanced("(", ")");
                continue;
            }

            if (m_reader.Current.IsIdentifier("version") && m_reader.Peek(1).IsSymbol("("))
            {
                m_reader.Advance();
                SkipBalanced("(", ")");
                continue;
            }

            break;
        }
    }

    private void RegisterClass(ZSharpClassDecl declaration)
    {
        if (m_context.LookupClass(declaration.Name) != null)
        {
            m_diagnostics.Warning(ZSharpDiagnosticCode.DuplicateClass,
                $"Class '{declaration.Name}' is declared more than once, the last declaration wins", declaration.Span);
        }

        m_context.Script.ClassLookup[declaration.Name] = declaration;
        m_context.Script.Classes.Add(declaration);
    }

    private void ParseClassBody(ZSharpClassDecl declaration)
    {
        while (!m_reader.Done && !m_reader.Current.IsSymbol("}"))
        {
            int before = m_reader.Index;
            ZSharpToken token = m_reader.Current;

            if (token.Kind == ZSharpTokenKind.Include)
            {
                ExpandInclude(declaration);
            }
            else if (token.IsIdentifier("default"))
            {
                ParseDefaultBlock(declaration);
            }
            else if (token.IsIdentifier("states"))
            {
                ParseStatesBlock(declaration);
            }
            else if (token.IsIdentifier("const"))
            {
                ParseConst();
            }
            else if (token.IsIdentifier("enum"))
            {
                ParseEnum();
            }
            else if (IsUnsupportedClassMember(token))
            {
                SkipConstruct(token.Span, token.Text, declaration.Unsupported);
                declaration.HasUncompilableMembers = true;
            }
            else if (token.Kind == ZSharpTokenKind.Identifier)
            {
                ParseMember(declaration);
            }
            else
            {
                m_diagnostics.Error(ZSharpDiagnosticCode.InvalidClassBody,
                    $"Unexpected {Describe(token)} in class '{declaration.Name}'", token.Span);
                declaration.HasErrors = true;
                m_reader.Advance();
            }

            if (m_reader.Index == before)
                m_reader.Advance();
        }
    }

    private void ParseDefaultBlock(ZSharpClassDecl declaration)
    {
        m_reader.Advance();

        if (!ExpectSymbol("{"))
        {
            declaration.HasErrors = true;
            return;
        }

        while (!m_reader.Done && !m_reader.Current.IsSymbol("}"))
        {
            int before = m_reader.Index;
            ZSharpToken token = m_reader.Current;

            if (token.Kind == ZSharpTokenKind.Include)
            {
                ExpandInclude(declaration);
            }
            else if (token.IsSymbol(";"))
            {
                m_reader.Advance();
            }
            else if (token.IsSymbol("+") || token.IsSymbol("-"))
            {
                ParseFlagEntry(declaration, token.IsSymbol("+"));
            }
            else if (token.Kind == ZSharpTokenKind.Identifier)
            {
                ParseDefaultMember(declaration);
            }
            else
            {
                m_diagnostics.Warning(ZSharpDiagnosticCode.RecoveredMember,
                    $"Unexpected {Describe(token)} in the default block of '{declaration.Name}', skipped", token.Span);
                declaration.Unsupported.Add(new ZSharpUnsupportedConstruct("default-member", token.Span));
                m_reader.Advance();
            }

            if (m_reader.Index == before)
                m_reader.Advance();
        }

        if (!ExpectSymbol("}"))
            declaration.HasErrors = true;
    }

    private void ParseFlagEntry(ZSharpClassDecl declaration, bool value)
    {
        ZSharpToken signToken = m_reader.Advance();
        string? name = ConsumeDottedIdentifier();
        if (name == null)
        {
            declaration.HasErrors = true;
            SkipToSemicolon();
            return;
        }

        declaration.DefaultEntries.Add(ZSharpDefaultEntry.CreateFlag(name, value, signToken.Span));
        m_reader.TryConsumeSymbol(";");
    }

    private void ParseDefaultMember(ZSharpClassDecl declaration)
    {
        ZSharpToken nameToken = m_reader.Current;
        string? name = ConsumeDottedIdentifier();
        if (name == null)
        {
            declaration.HasErrors = true;
            m_reader.Advance();
            return;
        }

        // A bare name with no value is a flag, which ZScript allows in place of
        // "+NAME". Anything with a value is a property.
        if (IsAtStatementEnd())
        {
            declaration.DefaultEntries.Add(ZSharpDefaultEntry.CreateFlag(name, true, nameToken.Span));
            m_reader.TryConsumeSymbol(";");
            return;
        }

        List<ZSharpValue> arguments = ParsePropertyArguments(declaration);
        declaration.DefaultEntries.Add(ZSharpDefaultEntry.CreateProperty(name, arguments, nameToken.Span));
        SkipToSemicolon();
    }

    private bool IsAtStatementEnd()
    {
        ZSharpToken token = m_reader.Current;
        return token.IsSymbol(";") || token.IsSymbol("}");
    }

    private List<ZSharpValue> ParsePropertyArguments(ZSharpClassDecl declaration)
    {
        List<ZSharpValue> arguments = [];

        if (m_reader.TryConsumeSymbol("("))
        {
            if (!m_reader.Current.IsSymbol(")"))
            {
                while (true)
                {
                    ValueParseResult result = TryParseSingleValue(out ZSharpValue? argument);
                    if (result != ValueParseResult.Success)
                    {
                        if (result == ValueParseResult.NotAValue)
                        {
                            m_diagnostics.Error(ZSharpDiagnosticCode.InvalidClassBody,
                                "Expected a value after the property name", m_reader.Current.Span);
                        }

                        declaration.HasErrors = true;
                        BreakOutOfParentheses();
                        return arguments;
                    }

                    arguments.Add(argument!);
                    if (!m_reader.TryConsumeSymbol(","))
                        break;
                }
            }

            if (!ExpectSymbol(")"))
                declaration.HasErrors = true;

            return arguments;
        }

        ValueParseResult singleResult = TryParseSingleValue(out ZSharpValue? single);
        if (singleResult == ValueParseResult.Success)
        {
            arguments.Add(single!);
        }
        else
        {
            if (singleResult == ValueParseResult.NotAValue)
            {
                m_diagnostics.Error(ZSharpDiagnosticCode.InvalidClassBody,
                    "Expected a value after the property name", m_reader.Current.Span);
            }

            declaration.HasErrors = true;
        }

        return arguments;
    }

    private void BreakOutOfParentheses()
    {
        int depth = 0;
        while (!m_reader.Done)
        {
            ZSharpToken token = m_reader.Current;
            if (token.IsSymbol("("))
            {
                depth++;
                m_reader.Advance();
                continue;
            }

            if (token.IsSymbol(")"))
            {
                m_reader.Advance();
                if (depth == 0)
                    return;

                depth--;
                continue;
            }

            if (token.IsSymbol(";") && depth == 0)
                return;

            m_reader.Advance();
        }
    }

    /// <summary>
    /// Reads a constant expression and nothing else. Unlike
    /// <see cref="TryParseSingleValue"/> this never falls back to treating an
    /// identifier as literal text, which is what const and enum declarations
    /// require.
    /// </summary>
    private bool TryEvaluateConstant(out ZSharpConstantValue? value)
    {
        value = null;

        if (!TryParseExpression(out ZSharpExpression? expression, out ZSharpParseError error))
        {
            if (error.IsValid)
                m_diagnostics.Error(ZSharpDiagnosticCode.NonConstantExpression, error.Message, error.Span);

            return false;
        }

        ZSharpConstantEvaluator evaluator = new(m_context.LookupConstant);
        if (evaluator.TryEvaluate(expression!, out value, out string? evaluationError))
            return true;

        if (evaluationError != null)
            m_diagnostics.Error(ZSharpDiagnosticCode.NonConstantExpression, evaluationError, expression!.Span);

        return false;
    }

    private enum ValueParseResult
    {
        /// <summary>A value was read.</summary>
        Success,

        /// <summary>Nothing that looks like a value starts here.</summary>
        NotAValue,

        /// <summary>
        /// An expression was started but is not valid. The expression parser
        /// already reported why, and the caller must not fall back to a prefix
        /// of it.
        /// </summary>
        Invalid
    }

    private ValueParseResult TryParseSingleValue(out ZSharpValue? value)
    {
        value = null;

        if (!CanStartValue())
            return ValueParseResult.NotAValue;

        ZSharpToken startToken = m_reader.Current;

        if (!TryParseExpression(out ZSharpExpression? expression, out ZSharpParseError error))
        {
            // If the expression parser complained, the text is a broken
            // expression rather than an identifier that properties such as
            // "RenderStyle Add" accept literally. Never keep a prefix of it.
            if (error.IsValid)
                m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken, error.Message, error.Span);

            return ValueParseResult.Invalid;
        }

        ZSharpConstantEvaluator evaluator = new(m_context.LookupConstant);
        if (evaluator.TryEvaluate(expression!, out ZSharpConstantValue? constant, out string? evaluationError))
        {
            // A null only makes sense as a parameter default, which is read by the binder
            // rather than here; a property value has no null state, and emitting an empty
            // string for one would silently change the definition.
            if (constant!.IsNull)
            {
                m_diagnostics.Error(ZSharpDiagnosticCode.NonConstantExpression,
                    "null is not a value here", startToken.Span);
                return ValueParseResult.Invalid;
            }

            value = ConvertConstant(constant, startToken.Span);
            return ValueParseResult.Success;
        }

        if (evaluationError != null)
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.NonConstantExpression, evaluationError, expression!.Span);
            return ValueParseResult.Invalid;
        }

        // Properties also accept plain text: "RenderStyle Add",
        // "MissileType PlasmaBall", "MyEnum.Member".
        if (TryGetDottedName(expression!, out string? text) && text != null)
        {
            value = new ZSharpValue(ZSharpValue.ValueKind.Identifier, text, 0, 0, startToken.Span);
            return ValueParseResult.Success;
        }

        m_diagnostics.Error(ZSharpDiagnosticCode.NonConstantExpression,
            "Property values must be constant expressions or plain names", expression!.Span);
        return ValueParseResult.Invalid;
    }

    /// <summary>
    /// Flattens a plain name or a dotted enum style name such as
    /// <c>MyEnum.Member</c> into the text a property can carry.
    /// </summary>
    private static bool TryGetDottedName(ZSharpExpression expression, out string? text)
    {
        switch (expression)
        {
            case ZSharpNameExpression name:
                text = name.Name;
                return true;
            case ZSharpMemberExpression member:
                if (TryGetDottedName(member.Target, out string? prefix) && prefix != null)
                {
                    text = $"{prefix}.{member.Member}";
                    return true;
                }

                break;
        }

        text = null;
        return false;
    }

    private static ZSharpValue ConvertConstant(ZSharpConstantValue constant, ZSharpSpan span) => constant.Kind switch
    {
        ZSharpConstantValue.ValueKind.Integer =>
            new ZSharpValue(ZSharpValue.ValueKind.Integer, constant.Integer.ToString(System.Globalization.CultureInfo.InvariantCulture),
                constant.Integer, 0, span),
        ZSharpConstantValue.ValueKind.Boolean =>
            new ZSharpValue(ZSharpValue.ValueKind.Boolean, constant.Integer != 0 ? "true" : "false", constant.Integer, 0, span),
        ZSharpConstantValue.ValueKind.Double =>
            new ZSharpValue(ZSharpValue.ValueKind.Double, constant.ToString(), 0, constant.Real, span),
        _ => new ZSharpValue(ZSharpValue.ValueKind.String, constant.Text, 0, 0, span)
    };

    private void ParseStatesBlock(ZSharpClassDecl declaration)
    {
        m_reader.Advance();
        ZSharpToken braceToken = m_reader.Current;
        ZSharpStatesBlock block = new(braceToken.Span);

        if (!ExpectSymbol("{"))
        {
            declaration.HasErrors = true;
            return;
        }

        while (!m_reader.Done && !m_reader.Current.IsSymbol("}"))
        {
            int before = m_reader.Index;
            ZSharpToken token = m_reader.Current;

            if (token.Kind == ZSharpTokenKind.Include)
            {
                ExpandInclude(declaration);
            }
            else if (token.IsSymbol("{"))
            {
                ReadInlineStateCode(declaration);
            }
            else if (token.Kind is not (ZSharpTokenKind.Identifier or ZSharpTokenKind.String or
                ZSharpTokenKind.Integer))
            {
                m_diagnostics.Warning(ZSharpDiagnosticCode.RecoveredMember,
                    $"Unexpected {Describe(token)} in the states of '{declaration.Name}', skipped", token.Span);
                declaration.Unsupported.Add(new ZSharpUnsupportedConstruct("states-member", token.Span));
                m_reader.Advance();
            }
            else if (TryParseStateBranch(block))
            {
                // Consumed a Stop/Loop/Wait/Fail/Goto element.
            }
            else if (IsStateLabel(out int labelTokens))
            {
                string label = ConsumeStateLabel(labelTokens);
                if (label.Contains('.', StringComparison.Ordinal))
                {
                    // Dotted labels cannot be expressed through the DECORATE
                    // frontend, and dropping just the label would silently move
                    // its frames under the previous state. Skip the class.
                    m_diagnostics.Warning(ZSharpDiagnosticCode.UnsupportedConstruct,
                        $"State label '{label}' uses a dotted name, which requires ZScript execution support; class '{declaration.Name}' is skipped",
                        token.Span);
                    declaration.HasErrors = true;
                }

                block.Elements.Add(new ZSharpStateLabel(label, token.Span));
            }
            else
            {
                ParseStateFrame(declaration, block);
            }

            if (m_reader.Index == before)
                m_reader.Advance();
        }

        ExpectSymbol("}");
        declaration.States = block;
    }

    private bool TryParseStateBranch(ZSharpStatesBlock block)
    {
        ZSharpToken token = m_reader.Current;

        if (token.IsIdentifier("stop") || token.IsIdentifier("loop") || token.IsIdentifier("wait") || token.IsIdentifier("fail"))
        {
            m_reader.Advance();
            ZSharpStateBranchType type = token.Text.ToUpperInvariant() switch
            {
                "STOP" => ZSharpStateBranchType.Stop,
                "LOOP" => ZSharpStateBranchType.Loop,
                "WAIT" => ZSharpStateBranchType.Wait,
                _ => ZSharpStateBranchType.Fail
            };
            block.Elements.Add(new ZSharpStateBranch(type, token.Span));
            m_reader.TryConsumeSymbol(";");
            return true;
        }

        if (!token.IsIdentifier("goto"))
            return false;

        m_reader.Advance();
        ZSharpToken labelToken = m_reader.Current;
        string? label = ConsumeIdentifierOrReport("a state label after goto");
        if (label == null)
        {
            block.Elements.Add(new ZSharpStateBranch(ZSharpStateBranchType.Stop, token.Span));
            return true;
        }

        string? parentName = null;
        if (m_reader.TryConsumeSymbol("::"))
        {
            // "goto Super::Death" jumps into the parent class's state chain.
            parentName = label;
            label = ConsumeIdentifierOrReport("a state label after '::'");
            if (label == null)
            {
                block.Elements.Add(new ZSharpStateBranch(ZSharpStateBranchType.Stop, token.Span));
                return true;
            }
        }

        int offset = 0;
        if (m_reader.TryConsumeSymbol("+"))
        {
            if (m_reader.Current.Kind == ZSharpTokenKind.Integer &&
                int.TryParse(m_reader.Current.Text, out int parsedOffset))
            {
                offset = parsedOffset;
                m_reader.Advance();
            }
        }

        block.Elements.Add(new ZSharpStateGoto(label, parentName, offset, labelToken.Span));
        m_reader.TryConsumeSymbol(";");
        return true;
    }

    /// <summary>
    /// True when the current identifiers form a state label, including dotted
    /// forms such as <c>Death.Corpse:</c>.
    /// </summary>
    private bool IsStateLabel(out int tokensAhead)
    {
        tokensAhead = 0;
        if (m_reader.Current.Kind != ZSharpTokenKind.Identifier)
            return false;

        int offset = 1;
        while (m_reader.Peek(offset).IsSymbol(".") && m_reader.Peek(offset + 1).Kind == ZSharpTokenKind.Identifier)
            offset += 2;

        if (!m_reader.Peek(offset).IsSymbol(":"))
            return false;

        tokensAhead = offset;
        return true;
    }

    private string ConsumeStateLabel(int tokensAhead)
    {
        System.Text.StringBuilder builder = new(m_reader.Advance().Text);
        for (int i = 1; i < tokensAhead; i += 2)
        {
            m_reader.Advance();
            builder.Append('.');
            builder.Append(m_reader.Advance().Text);
        }

        m_reader.Advance();
        return builder.ToString();
    }

    private void ParseStateFrame(ZSharpClassDecl declaration, ZSharpStatesBlock block)
    {
        ZSharpToken spriteToken = m_reader.Advance();
        string sprite = spriteToken.Text;

        if (!TryConsumeFrameLetters(out string frames))
        {
            m_diagnostics.Warning(ZSharpDiagnosticCode.RecoveredMember,
                $"Expected frame letters after sprite '{sprite}' in '{declaration.Name}', frame skipped", spriteToken.Span);
            declaration.Unsupported.Add(new ZSharpUnsupportedConstruct("state-frame", spriteToken.Span));
            return;
        }

        string tics = ParseFrameTics(out bool hasTics);

        ZSharpStateFrame frame = new(sprite, frames, hasTics ? tics : "1", null, spriteToken.Span);
        while (m_reader.Current.Kind == ZSharpTokenKind.Identifier &&
               StateFramePropertyKeywords.Contains(m_reader.Current.Text))
        {
            string? property = ParseFrameProperty();
            if (property == null)
                break;

            frame.FrameProperties.Add(property);
        }

        TryParseActionCall(declaration, frame);

        if (m_reader.Current.IsSymbol("{"))
            ReadInlineStateCode(declaration, frame);

        // DECORATE allows a terminating semicolon after a state line, and mods
        // written for it keep it in ZScript.
        m_reader.TryConsumeSymbol(";");

        block.Elements.Add(frame);
    }

    private bool TryConsumeFrameLetters(out string frames)
    {
        ZSharpToken token = m_reader.Current;

        if (token.Kind is ZSharpTokenKind.Identifier or ZSharpTokenKind.String)
        {
            m_reader.Advance();
            frames = token.Text;
            return frames.Length > 0;
        }

        if (token.Kind == ZSharpTokenKind.Symbol && token.Text is "#" or "\\" or "_")
        {
            m_reader.Advance();
            frames = token.Text;
            return true;
        }

        frames = string.Empty;
        return false;
    }

    private string ParseFrameTics(out bool hasTics)
    {
        hasTics = false;

        if (m_reader.Current.IsSymbol("-") && m_reader.Peek(1).Kind == ZSharpTokenKind.Integer)
        {
            m_reader.Advance();
            hasTics = true;
            return "-" + m_reader.Advance().Text;
        }

        if (m_reader.Current.Kind == ZSharpTokenKind.Integer)
        {
            hasTics = true;
            return m_reader.Advance().Text;
        }

        if (m_reader.Current.IsIdentifier("random") && m_reader.Peek(1).IsSymbol("("))
        {
            m_reader.Advance();
            ExpectSymbol("(");
            int low = ConsumeSignedIntegerOrZero();
            ExpectSymbol(",");
            int high = ConsumeSignedIntegerOrZero();
            ExpectSymbol(")");
            hasTics = true;
            return $"random({low}, {high})";
        }

        return "1";
    }

    private string? ParseFrameProperty()
    {
        ZSharpToken token = m_reader.Advance();
        string keyword = token.Text.ToUpperInvariant();

        switch (keyword)
        {
            case "BRIGHT":
                return "Bright";
            case "FAST":
                return "Fast";
            case "SLOW":
                return "Slow";
            case "NODELAY":
                return "NoDelay";
            case "CANRAISE":
                return "CanRaise";
            case "LIGHT":
                {
                    if (!ExpectSymbol("("))
                        return null;

                    string name = m_reader.Current.Kind == ZSharpTokenKind.String
                        ? m_reader.Advance().Text
                        : ConsumeIdentifierOrReport("a light name") ?? string.Empty;

                    if (!ExpectSymbol(")"))
                        return null;

                    return $"Light (\"{name}\")";
                }
            case "OFFSET":
                {
                    if (!ExpectSymbol("("))
                        return null;

                    int x = ConsumeSignedIntegerOrZero();
                    if (!ExpectSymbol(","))
                        return null;

                    int y = ConsumeSignedIntegerOrZero();
                    if (!ExpectSymbol(")"))
                        return null;

                    return $"Offset ({x}, {y})";
                }
        }

        return null;
    }

    private int ConsumeSignedIntegerOrZero()
    {
        bool negative = m_reader.TryConsumeSymbol("-");
        if (m_reader.Current.Kind != ZSharpTokenKind.Integer)
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.InvalidClassBody, "Expected an integer", m_reader.Current.Span);
            return 0;
        }

        int value = int.TryParse(m_reader.Advance().Text, out int parsed) ? parsed : 0;
        return negative ? -value : value;
    }

    private void TryParseActionCall(ZSharpClassDecl declaration, ZSharpStateFrame frame)
    {
        if (m_reader.Current.Kind != ZSharpTokenKind.Identifier)
            return;

        ZSharpToken token = m_reader.Current;
        bool startsWithActionPrefix = token.Text.StartsWith("A_", StringComparison.OrdinalIgnoreCase);
        bool isActionSpecial = ActionSpecialHelper.Exists(token.Text);
        bool hasArguments = m_reader.Peek(1).IsSymbol("(");

        if (!startsWithActionPrefix && !isActionSpecial)
        {
            if (!hasArguments)
                return;

            // A user defined action function. M0 cannot compile function bodies,
            // so calling it would silently do nothing. Report it and leave the
            // frame without an action so the animation still plays.
            m_diagnostics.Warning(ZSharpDiagnosticCode.UnsupportedConstruct,
                $"Custom action function '{token.Text}' requires ZScript execution support and is ignored",
                token.Span);
            declaration.Unsupported.Add(new ZSharpUnsupportedConstruct("action-function", token.Span));
            SkipBalanced("(", ")");
            return;
        }

        m_reader.Advance();
        List<ZSharpValue> arguments = [];
        bool supported = true;

        if (hasArguments && m_reader.TryConsumeSymbol("("))
        {
            if (!m_reader.Current.IsSymbol(")"))
            {
                while (true)
                {
                    ValueParseResult result = TryParseSingleValue(out ZSharpValue? argument);
                    if (result != ValueParseResult.Success)
                    {
                        supported = false;
                        BreakOutOfParentheses();
                        break;
                    }

                    arguments.Add(argument!);
                    if (!m_reader.TryConsumeSymbol(","))
                        break;
                }
            }

            if (supported)
                supported = ExpectSymbol(")");
            else
                m_reader.TryConsumeSymbol(")");
        }

        if (!supported)
        {
            m_diagnostics.Warning(ZSharpDiagnosticCode.UnsupportedConstruct,
                $"Action function '{token.Text}' uses arguments that cannot be lowered yet and is ignored", token.Span);
            declaration.Unsupported.Add(new ZSharpUnsupportedConstruct("action-arguments", token.Span));
            return;
        }

        frame.Action = new ZSharpActionCall(token.Text, arguments, token.Span);
    }

    private void ReadInlineStateCode(ZSharpClassDecl declaration, ZSharpStateFrame? frame = null)
    {
        ZSharpToken braceToken = m_reader.Current;

        if (frame == null)
        {
            // A block in a states block that does not follow a frame has nothing
            // to run it. Report it instead of guessing which frame it meant.
            m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken,
                $"A state code block in class '{declaration.Name}' has to follow a state frame", braceToken.Span);
            declaration.HasErrors = true;
            SkipBalanced("{", "}");
            return;
        }

        // The id is unique to the unit, not to the class: a frame that runs with a
        // different class's behavior must not match some block by accident.
        frame.CodeIndex = m_context.StateCodeCount++;
        declaration.StateCodeCount++;
        frame.Code = ParseBlock();
    }

    private void ParseEnum()
    {
        ZSharpToken enumToken = m_reader.Advance();
        string? name = ConsumeIdentifierOrReport("an enum name");
        if (name == null)
            return;

        string? typeName = null;
        if (m_reader.TryConsumeSymbol(":"))
            typeName = ConsumeIdentifierOrReport("an enum type");

        if (!ExpectSymbol("{"))
            return;

        ZSharpEnumDecl declaration = new(name, typeName, enumToken.Span);
        long nextValue = 0;

        while (!m_reader.Done && !m_reader.Current.IsSymbol("}"))
        {
            int before = m_reader.Index;
            ZSharpToken memberToken = m_reader.Current;

            if (memberToken.Kind != ZSharpTokenKind.Identifier)
            {
                m_diagnostics.Warning(ZSharpDiagnosticCode.RecoveredMember,
                    $"Unexpected {Describe(memberToken)} in enum '{name}', skipped", memberToken.Span);
                m_reader.Advance();
            }
            else
            {
                m_reader.Advance();
                long value = nextValue;

                if (m_reader.TryConsumeSymbol("="))
                {
                    if (TryEvaluateConstant(out ZSharpConstantValue? initializer) && initializer != null && initializer.IsNumeric)
                    {
                        value = initializer.Kind == ZSharpConstantValue.ValueKind.Integer
                            ? initializer.Integer
                            : (long)initializer.AsDouble();
                    }
                    else
                    {
                        m_diagnostics.Error(ZSharpDiagnosticCode.NonConstantExpression,
                            $"Enum member '{memberToken.Text}' requires a constant integer value", memberToken.Span);
                    }
                }

                declaration.Members.Add(new ZSharpEnumMember(memberToken.Text, value, memberToken.Span));
                nextValue = value + 1;
                m_reader.TryConsumeSymbol(",");
            }

            if (m_reader.Index == before)
                m_reader.Advance();
        }

        ExpectSymbol("}");

        m_context.Script.Enums.Add(declaration);
        foreach (var member in declaration.Members)
        {
            string qualified = $"{declaration.Name}.{member.Name}";
            if (!m_context.Script.ConstantLookup.TryAdd(qualified, ZSharpConstantValue.FromInteger(member.Value)))
            {
                m_diagnostics.Warning(ZSharpDiagnosticCode.RedefinedConstant,
                    $"Enum member '{qualified}' is defined more than once, the last value wins", member.Span);
                m_context.Script.ConstantLookup[qualified] = ZSharpConstantValue.FromInteger(member.Value);
            }

            // ZScript requires the enum type prefix, but older mods use the bare
            // member name. Accept it when unambiguous.
            m_context.Script.ConstantLookup.TryAdd(member.Name, ZSharpConstantValue.FromInteger(member.Value));
        }
    }

    private void ParseConst()
    {
        m_reader.Advance();

        string? first = ConsumeIdentifierOrReport("a constant name");
        if (first == null)
            return;

        string name = first;
        string? typeName = null;

        if (m_reader.Current.Kind == ZSharpTokenKind.Identifier)
        {
            typeName = first;
            name = m_reader.Advance().Text;
        }

        while (true)
        {
            if (!ExpectSymbol("="))
                return;

            ZSharpSpan valueSpan = m_reader.Current.Span;
            if (!TryEvaluateConstant(out ZSharpConstantValue? constant) || constant == null)
            {
                m_diagnostics.Error(ZSharpDiagnosticCode.NonConstantExpression,
                    $"Constant '{name}' requires a constant expression", valueSpan);
                SkipToSemicolon();
                return;
            }

            ZSharpConstDecl declaration = new(name, typeName, constant, valueSpan);
            m_context.Script.Constants.Add(declaration);

            if (!m_context.Script.ConstantLookup.TryAdd(name, constant))
            {
                m_diagnostics.Warning(ZSharpDiagnosticCode.RedefinedConstant,
                    $"Constant '{name}' is defined more than once, the last value wins", declaration.Span);
                m_context.Script.ConstantLookup[name] = constant;
            }

            if (!m_reader.TryConsumeSymbol(","))
                break;

            string? nextName = ConsumeIdentifierOrReport("a constant name");
            if (nextName == null)
                return;

            name = nextName;
        }

        SkipToSemicolon();
    }

    private string? ConsumeDottedIdentifier()
    {
        string? name = ConsumeIdentifierOrReport("an identifier");
        if (name == null)
            return null;

        while (m_reader.Current.IsSymbol(".") && m_reader.Peek(1).Kind == ZSharpTokenKind.Identifier)
        {
            m_reader.Advance();
            name = $"{name}.{m_reader.Advance().Text}";
        }

        return name;
    }

    /// <summary>
    /// Skips a member that M0 does not understand. Reports once, then consumes
    /// either a balanced block or up to the terminating semicolon.
    /// </summary>
    private void SkipConstruct(ZSharpSpan span, string keyword, List<ZSharpUnsupportedConstruct>? sink)
    {
        m_diagnostics.Warning(ZSharpDiagnosticCode.UnsupportedConstruct,
            $"'{keyword}' declarations are not supported yet and are ignored", span);
        sink?.Add(new ZSharpUnsupportedConstruct(keyword, span));

        int braceDepth = 0;
        int parenDepth = 0;

        while (!m_reader.Done)
        {
            ZSharpToken token = m_reader.Current;

            if (token.IsSymbol("(") || token.IsSymbol("["))
            {
                parenDepth++;
                m_reader.Advance();
                continue;
            }

            if (token.IsSymbol(")") || token.IsSymbol("]"))
            {
                if (parenDepth > 0)
                    parenDepth--;
                m_reader.Advance();
                continue;
            }

            if (token.IsSymbol("{"))
            {
                braceDepth++;
                m_reader.Advance();
                continue;
            }

            if (token.IsSymbol("}"))
            {
                // A closing brace at depth zero belongs to the enclosing class.
                if (braceDepth == 0)
                    return;

                braceDepth--;
                m_reader.Advance();
                if (braceDepth == 0)
                    return;

                continue;
            }

            if (token.IsSymbol(";") && braceDepth == 0 && parenDepth == 0)
            {
                m_reader.Advance();
                return;
            }

            m_reader.Advance();
        }
    }

    private void SkipBalanced(string open, string close)
    {
        if (!m_reader.TryConsumeSymbol(open))
            return;

        int depth = 1;
        while (!m_reader.Done && depth > 0)
        {
            ZSharpToken token = m_reader.Advance();
            if (token.IsSymbol(open))
                depth++;
            else if (token.IsSymbol(close))
                depth--;
        }
    }

    private void SkipToSemicolon()
    {
        int depth = 0;
        while (!m_reader.Done)
        {
            ZSharpToken token = m_reader.Current;
            if (token.IsSymbol("(") || token.IsSymbol("{"))
                depth++;
            else if (token.IsSymbol(")") || token.IsSymbol("}"))
            {
                if (depth == 0)
                    return;

                depth--;
            }
            else if (token.IsSymbol(";") && depth == 0)
            {
                m_reader.Advance();
                return;
            }

            m_reader.Advance();
        }
    }

    private void SkipToNextTopLevelDeclaration()
    {
        while (!m_reader.Done)
        {
            ZSharpToken token = m_reader.Current;
            if (token.Kind == ZSharpTokenKind.Identifier &&
                (token.IsIdentifier("class") || token.IsIdentifier("enum") || token.IsIdentifier("const") ||
                 token.IsIdentifier("version")))
            {
                return;
            }

            if (token.IsSymbol("{"))
            {
                SkipBalanced("{", "}");
                continue;
            }

            m_reader.Advance();
        }
    }

    private bool ExpectSymbol(string symbol)
    {
        if (m_reader.TryConsumeSymbol(symbol))
            return true;

        m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken,
            $"Expected '{symbol}', got {Describe(m_reader.Current)}", m_reader.Current.Span);
        return false;
    }

    private string? ConsumeIdentifierOrReport(string expected)
    {
        if (m_reader.Current.Kind == ZSharpTokenKind.Identifier)
            return m_reader.Advance().Text;

        m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken,
            $"Expected {expected}, got {Describe(m_reader.Current)}", m_reader.Current.Span);
        return null;
    }

    private static string Describe(ZSharpToken token) => token.Kind switch
    {
        ZSharpTokenKind.EndOfFile => "end of file",
        ZSharpTokenKind.Symbol => $"'{token.Text}'",
        _ => $"'{token.Text}'"
    };
}
