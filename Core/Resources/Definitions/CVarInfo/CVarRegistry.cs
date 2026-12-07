using System;
using System.Collections.Generic;
using System.Globalization;

namespace Cerulion.Resources.Definitions.CVarInfo;

/// <summary>
/// A console variable's current value. The type comes from the declaration, so
/// every setter narrows to it and a script cannot store a string in an int cvar.
/// </summary>
public sealed class CVar
{
    public readonly CVarInfo Info;

    private int m_int;
    private double m_real;
    private bool m_bool;
    private string m_string = string.Empty;
    private Func<string>? m_provider;

    public CVar(CVarInfo info)
    {
        Info = info;
        Reset();
    }

    /// <summary>
    /// True for an engine value exposed under a cvar name, such as
    /// <c>compat_nopassover</c>. A provider is read on every access, so it always
    /// reports current engine state instead of a snapshot.
    /// </summary>
    public bool IsReadOnly => m_provider != null;

    /// <summary>Makes the value read only and read from <paramref name="provider"/>.</summary>
    public void SetProvider(Func<string> provider) => m_provider = provider;

    private string? Provided => m_provider?.Invoke();

    /// <summary>Restores the value the mod declared.</summary>
    public void Reset()
    {
        m_int = Info.DefaultInt;
        m_real = Info.DefaultDouble;
        m_bool = Info.DefaultBool;
        m_string = Info.DefaultString;
    }

    public int AsInt
    {
        get
        {
            if (Provided is { } text)
                return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : 0;

            return Info.Type switch
            {
                CVarValueType.Int => m_int,
                CVarValueType.Float => (int)m_real,
                CVarValueType.Bool => m_bool ? 1 : 0,
                _ => 0
            };
        }
    }

    public double AsDouble
    {
        get
        {
            if (Provided is { } text)
                return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) ? parsed : 0;

            return Info.Type switch
            {
                CVarValueType.Int => m_int,
                CVarValueType.Float => m_real,
                CVarValueType.Bool => m_bool ? 1 : 0,
                _ => 0
            };
        }
    }

    public bool AsBool
    {
        get
        {
            if (Provided is { } text)
                return text.Equals("true", StringComparison.OrdinalIgnoreCase) || text == "1";

            return Info.Type switch
            {
                CVarValueType.Int => m_int != 0,
                CVarValueType.Float => m_real != 0,
                CVarValueType.Bool => m_bool,
                _ => !string.IsNullOrEmpty(m_string)
            };
        }
    }

    public string AsString
    {
        get
        {
            if (Provided is { } text)
                return text;

            return Info.Type switch
            {
                CVarValueType.Int => m_int.ToString(CultureInfo.InvariantCulture),
                CVarValueType.Float => m_real.ToString("R", CultureInfo.InvariantCulture),
                CVarValueType.Bool => m_bool ? "true" : "false",
                _ => m_string
            };
        }
    }

    public void SetInt(int value)
    {
        if (IsReadOnly)
            return;

        switch (Info.Type)
        {
            case CVarValueType.Int:
                m_int = value;
                break;
            case CVarValueType.Float:
                m_real = value;
                break;
            case CVarValueType.Bool:
                m_bool = value != 0;
                break;
            default:
                m_string = value.ToString(CultureInfo.InvariantCulture);
                break;
        }
    }

    public void SetDouble(double value)
    {
        if (IsReadOnly)
            return;

        switch (Info.Type)
        {
            case CVarValueType.Int:
                m_int = (int)value;
                break;
            case CVarValueType.Float:
                m_real = value;
                break;
            case CVarValueType.Bool:
                m_bool = value != 0;
                break;
            default:
                m_string = value.ToString("R", CultureInfo.InvariantCulture);
                break;
        }
    }

    public void SetBool(bool value) => SetInt(value ? 1 : 0);

    public void SetString(string value)
    {
        if (IsReadOnly)
            return;

        switch (Info.Type)
        {
            case CVarValueType.Int:
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int integer))
                    m_int = integer;
                break;
            case CVarValueType.Float:
                if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double real))
                    m_real = real;
                break;
            case CVarValueType.Bool:
                if (value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1")
                    m_bool = true;
                else if (value.Equals("false", StringComparison.OrdinalIgnoreCase) || value == "0")
                    m_bool = false;
                break;
            default:
                m_string = value;
                break;
        }
    }

    /// <summary>Sets the value from console text, reporting whether it parsed.</summary>
    public bool Set(string text)
    {
        if (IsReadOnly)
            return false;

        switch (Info.Type)
        {
            case CVarValueType.Int:
                if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                    long.TryParse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long hex))
                {
                    m_int = unchecked((int)hex);
                    return true;
                }

                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int integer))
                    return false;

                m_int = integer;
                return true;
            case CVarValueType.Float:
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double real))
                    return false;

                m_real = real;
                return true;
            case CVarValueType.Bool:
                if (text.Equals("true", StringComparison.OrdinalIgnoreCase) || text == "1")
                {
                    m_bool = true;
                    return true;
                }

                if (text.Equals("false", StringComparison.OrdinalIgnoreCase) || text == "0")
                {
                    m_bool = false;
                    return true;
                }

                return false;
            default:
                m_string = text;
                return true;
        }
    }

    /// <summary>The value as the console shows it.</summary>
    public string Display() => AsString;
}

/// <summary>
/// The live values of the cvars a mod stack declared. It belongs to one archive
/// collection, so values survive a map change but not a mod reload with a
/// different definition set.
/// </summary>
public sealed class CVarRegistry
{
    private readonly Dictionary<string, CVar> m_cvars = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<CVar> All => m_cvars.Values;
    public int Count => m_cvars.Count;

    /// <summary>
    /// Brings the registry in line with a declaration set. Names that still exist
    /// keep their current value, so a reload does not reset a setting the player
    /// just changed.
    /// </summary>
    public void Initialize(CVarInfoDefinition definitions)
    {
        List<string> removed = [];
        foreach ((string name, CVar cvar) in m_cvars)
        {
            if (!cvar.IsReadOnly && !definitions.TryGet(name, out _))
                removed.Add(name);
        }

        foreach (string name in removed)
            m_cvars.Remove(name);

        foreach (CVarInfo info in definitions.ByName.Values)
        {
            // A changed declaration type cannot reuse the live value, because the
            // stored field belongs to the old type. A computed value keeps its
            // provider and its engine supplied declaration.
            if (!m_cvars.TryGetValue(info.Name, out CVar? existing) ||
                (!existing.IsReadOnly && existing.Info.Type != info.Type))
            {
                m_cvars[info.Name] = new CVar(info);
            }
        }
    }

    /// <summary>
    /// Exposes an engine value under a cvar name. It is read on every access and
    /// cannot be set, which is how compat settings are surfaced to scripts.
    /// </summary>
    public CVar RegisterComputed(CVarInfo info, Func<string> provider)
    {
        CVar cvar = new(info);
        cvar.SetProvider(provider);
        m_cvars[info.Name] = cvar;
        return cvar;
    }

    public bool TryGet(string name, out CVar cvar) => m_cvars.TryGetValue(name, out cvar!);

    public CVar? Get(string name) => m_cvars.TryGetValue(name, out CVar? cvar) ? cvar : null;

    public void Clear() => m_cvars.Clear();
}
