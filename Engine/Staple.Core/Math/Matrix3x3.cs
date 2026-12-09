using System;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace Staple;

/// <summary>
/// Represents a 3x3 matrix
/// </summary>
public struct Matrix3x3
{
    public float M11;
    public float M12;
    public float M13;

    public float M21;
    public float M22;
    public float M23;

    public float M31;
    public float M32;
    public float M33;

    public static readonly Matrix3x3 Identity = new()
    {
        M11 = 1,
        M22 = 1,
        M33 = 1,
    };

    public static Matrix3x3 FromMatrix4x4(Matrix4x4 matrix)
    {
        return new()
        {
            M11 = matrix.M11,
            M12 = matrix.M12,
            M13 = matrix.M13,
            M21 = matrix.M21,
            M22 = matrix.M22,
            M23 = matrix.M23,
            M31 = matrix.M31,
            M32 = matrix.M32,
            M33 = matrix.M33,
        };
    }

    public override readonly int GetHashCode()
    {
        var hashCode = new HashCode();

        hashCode.Add(M11);
        hashCode.Add(M12);
        hashCode.Add(M13);
        hashCode.Add(M21);
        hashCode.Add(M22);
        hashCode.Add(M23);
        hashCode.Add(M31);
        hashCode.Add(M32);
        hashCode.Add(M33);

        return hashCode.ToHashCode();
    }

    public static bool operator==(Matrix3x3 lhs, Matrix3x3 rhs)
    {
        return lhs.M11 == rhs.M11 &&
            lhs.M12 == rhs.M12 &&
            lhs.M13 == rhs.M13 &&
            lhs.M21 == rhs.M21 &&
            lhs.M22 == rhs.M22 &&
            lhs.M23 == rhs.M23 &&
            lhs.M31 == rhs.M31 &&
            lhs.M32 == rhs.M32 &&
            lhs.M33 == rhs.M33;
    }

    public static bool operator !=(Matrix3x3 lhs, Matrix3x3 rhs)
    {
        return lhs.M11 != rhs.M11 ||
            lhs.M12 != rhs.M12 ||
            lhs.M13 != rhs.M13 ||
            lhs.M21 != rhs.M21 ||
            lhs.M22 != rhs.M22 ||
            lhs.M23 != rhs.M23 ||
            lhs.M31 != rhs.M31 ||
            lhs.M32 != rhs.M32 ||
            lhs.M33 != rhs.M33;
    }

    public override readonly bool Equals([NotNullWhen(true)] object obj)
    {
        return obj is Matrix3x3 m && this == m;
    }
}
