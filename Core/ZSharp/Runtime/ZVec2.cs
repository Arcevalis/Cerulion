using System;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The <c>Vector2</c> value type scripts see. It mirrors <see cref="ZVec3"/>
/// and is a plain value type, so a script cannot reach engine memory through it.
/// </summary>
/// <remarks>
/// A script's <c>Scale</c> is a <c>Vector2</c>: X stretches horizontally and Y
/// vertically. That is unrelated to the engine's own world axes, which keep Z up.
/// </remarks>
public readonly struct ZVec2 : IEquatable<ZVec2>
{
    public readonly double X;
    public readonly double Y;

    public ZVec2(double x, double y)
    {
        X = x;
        Y = y;
    }

    public static ZVec2 Zero => new(0, 0);

    public double LengthSquared => (X * X) + (Y * Y);
    public double Length => Math.Sqrt(LengthSquared);

    public static ZVec2 operator +(ZVec2 a, ZVec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static ZVec2 operator -(ZVec2 a, ZVec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static ZVec2 operator -(ZVec2 a) => new(-a.X, -a.Y);
    public static ZVec2 operator *(ZVec2 a, double scale) => new(a.X * scale, a.Y * scale);
    public static ZVec2 operator *(double scale, ZVec2 a) => new(a.X * scale, a.Y * scale);
    public static ZVec2 operator /(ZVec2 a, double scale) => new(a.X / scale, a.Y / scale);

    public static bool operator ==(ZVec2 a, ZVec2 b) => a.Equals(b);
    public static bool operator !=(ZVec2 a, ZVec2 b) => !a.Equals(b);

    public bool Equals(ZVec2 other) => X.Equals(other.X) && Y.Equals(other.Y);

    public override bool Equals(object? obj) => obj is ZVec2 other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(X, Y);

    public override string ToString() => $"({X}, {Y})";

    /// <summary>
    /// Widens to a <c>Vector3</c> with a zero Z, which is how a script turns a 2D
    /// size into a 3D one when it has to.
    /// </summary>
    public ZVec3 ToVec3() => new(X, Y, 0);
}
