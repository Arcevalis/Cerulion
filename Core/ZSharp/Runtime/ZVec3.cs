using System;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The <c>Vector3</c> value type scripts see. It is a plain value type so a
/// script cannot reach engine memory through it.
/// </summary>
public readonly struct ZVec3 : IEquatable<ZVec3>
{
    public readonly double X;
    public readonly double Y;
    public readonly double Z;

    public ZVec3(double x, double y, double z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public static ZVec3 Zero => new(0, 0, 0);

    public double LengthSquared => (X * X) + (Y * Y) + (Z * Z);
    public double Length => Math.Sqrt(LengthSquared);

    public static ZVec3 operator +(ZVec3 a, ZVec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static ZVec3 operator -(ZVec3 a, ZVec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static ZVec3 operator -(ZVec3 a) => new(-a.X, -a.Y, -a.Z);
    public static ZVec3 operator *(ZVec3 a, double scale) => new(a.X * scale, a.Y * scale, a.Z * scale);
    public static ZVec3 operator *(double scale, ZVec3 a) => new(a.X * scale, a.Y * scale, a.Z * scale);
    public static ZVec3 operator /(ZVec3 a, double scale) => new(a.X / scale, a.Y / scale, a.Z / scale);

    public static bool operator ==(ZVec3 a, ZVec3 b) => a.Equals(b);
    public static bool operator !=(ZVec3 a, ZVec3 b) => !a.Equals(b);

    public bool Equals(ZVec3 other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);

    public override bool Equals(object? obj) => obj is ZVec3 other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(X, Y, Z);

    public override string ToString() => $"({X}, {Y}, {Z})";
}

/// <summary>
/// Formatting and comparison helpers the generated code calls, so scripts get
/// culture invariant numbers and case insensitive <c>name</c> comparisons
/// without the generator having to emit those rules inline.
/// </summary>
public static class ZSharpFormat
{
    public static string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static string Number(uint value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static string Number(float value) =>
        value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    public static string Number(double value) =>
        value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Compares two <c>name</c> values, which are case insensitive in ZScript.</summary>
    public static bool NameEquals(string? a, string? b) =>
        string.Equals(a, b, System.StringComparison.OrdinalIgnoreCase);
}
