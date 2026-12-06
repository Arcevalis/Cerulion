using System;

namespace Cerulion.ZSharp.Compilation;

/// <summary>
/// Raised when the script compiler cannot run at all, for example when the
/// metadata references cannot be built. The caller reports it as a normal
/// diagnostic and keeps running without scripts.
/// </summary>
public sealed class ZSharpCompilerException(string message) : Exception(message);
