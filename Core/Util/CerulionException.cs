using System;

namespace Cerulion.Util;

/// <summary>
/// The base class that all exceptions for this project derive from. These
/// are to be reserved for critical errors that should never happen.
/// </summary>
[Serializable]
public class CerulionException : Exception
{
    /// <summary>
    /// Creates an exception that is unique to the Cerulion project.
    /// </summary>
    /// <param name="message">The exception message.</param>
    public CerulionException(string message) : base(message)
    {
    }
}
