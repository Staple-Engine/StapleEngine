using System;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Staple;

/// <summary>
/// Axis Aligned Bounding Box
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 0)]
public readonly struct AABB
{
    /// <summary>
    /// The center of the box
    /// </summary>
    public readonly Vector3 center;

    /// <summary>
    /// The extents of the box (distance from the box as a radius)
    /// </summary>
    public readonly Vector3 extents;

    /// <summary>
    /// The minimum position of the box
    /// </summary>
    public readonly Vector3 min;

    /// <summary>
    /// The maximum position of the box
    /// </summary>
    public readonly Vector3 max;

    /// <summary>
    /// The size of the box
    /// </summary>
    public readonly Vector3 size;

    /// <summary>
    /// The corners of the box
    /// </summary>
    public Vector3[] Corners =>
        [
            new(min.X, max.Y, max.Z),
            new(max.X, max.Y, max.Z),
            new(max.X, min.Y, max.Z),
            new(min.X, min.Y, max.Z),
            new(min.X, max.Y, min.Z),
            new(max.X, max.Y, min.Z),
            new(max.X, min.Y, min.Z),
            new(min.X, min.Y, min.Z),
        ];

    /// <summary>
    /// Creates an Axis Aligned Bounding Box from a center and size
    /// </summary>
    /// <param name="center">The center of the box</param>
    /// <param name="size">The size of the box</param>
    public AABB(Vector3 center, Vector3 size)
    {
        this.center = center;
        this.size = size;

        extents = size / 2;

        min = new(center.X - extents.X, center.Y - extents.Y, center.Z - extents.Z);
        max = new(center.X + extents.X, center.Y + extents.Y, center.Z + extents.Z);
    }

    public override readonly string ToString()
    {
        return $"({center}, {extents})";
    }

    /// <summary>
    /// Checks whether this box contains a point
    /// </summary>
    /// <param name="point">The point to check</param>
    /// <returns>Whether it contains a point</returns>
    public readonly bool Contains(Vector3 point)
    {
        return point.X >= min.X && point.Y >= min.Y && point.Z >= min.Z &&
            point.X <= max.X && point.Y <= max.Y && point.Z <= max.Z;
    }

    /// <summary>
    /// Tests if an AABB intersects another
    /// </summary>
    /// <param name="other">The other box to test</param>
    /// <returns>Whether the boxes intersect</returns>
    public readonly bool Intersects(AABB other)
    {
        return min.X <= other.max.X && max.X >= other.min.X &&
            min.Y <= other.max.Y && max.Y >= other.min.Y &&
            min.Z <= other.max.Z && max.Z >= other.min.Z;
    }

    /// <summary>
    /// Creates an expanded form of this box with an increased size
    /// </summary>
    /// <param name="amount">The amount as a float</param>
    public readonly AABB Expanded(float amount)
    {
        return new AABB(center, size * amount);
    }

    /// <summary>
    /// Creates an expanded form of this box with an increased size
    /// </summary>
    /// <param name="amount">The amount as a Vector3</param>
    public readonly AABB Expanded(Vector3 amount)
    {
        return new AABB(center, size + amount);
    }

    /// <summary>
    /// Transforms this AABB with a matrix
    /// </summary>
    /// <param name="matrix">The matrix to transform with</param>
    /// <returns>The transformed AABB</returns>
    public readonly AABB Transform(in Matrix4x4 matrix)
    {
        var corners = Corners;

        for(var i = 0; i < corners.Length; i++)
        {
            ref var corner = ref corners[i];

            corner = corner.Transformed(matrix);
        }

        return AABB.CreateFromPoints(corners);
    }

    /// <summary>
    /// Transforms this AABB with a <see cref="Staple.Transform"/> in local space
    /// </summary>
    /// <param name="transform">The transform</param>
    /// <returns>The AABB, transformed</returns>
    public readonly AABB TransformLocal(Transform transform)
    {
        var matrix = transform.LocalMatrix;

        return Transform(in matrix);
    }

    /// <summary>
    /// Transforms this AABB with a <see cref="Staple.Transform"/> in globalspace
    /// </summary>
    /// <param name="transform">The transform</param>
    /// <returns>The AABB, transformed</returns>
    public readonly AABB Transform(Transform transform)
    {
        var matrix = transform.Matrix;

        return Transform(in matrix);
    }

    /// <summary>
    /// Creates an AABB from a min/max vector
    /// </summary>
    /// <param name="min">the minimum value</param>
    /// <param name="max">the maximum value</param>
    /// <returns>The AABB</returns>
    public static AABB CreateFromMinMax(Vector3 min, Vector3 max)
    {
        return new AABB((min + max) / 2, max - min);
    }

    /// <summary>
    /// Calculates a AABB from a list of points
    /// </summary>
    /// <param name="points">The points to validate</param>
    /// <returns>The AABB</returns>
    public static AABB CreateFromPoints(Span<Vector3> points)
    {
        if(points.Length == 0)
        {
            return default;
        }

        var min = Vector3.One * 999999;
        var max = Vector3.One * -999999;

        foreach (var v in points)
        {
            if (v.X < min.X)
            {
                min.X = v.X;
            }

            if (v.Y < min.Y)
            {
                min.Y = v.Y;
            }

            if (v.Z < min.Z)
            {
                min.Z = v.Z;
            }

            if (v.X > max.X)
            {
                max.X = v.X;
            }

            if (v.Y > max.Y)
            {
                max.Y = v.Y;
            }

            if (v.Z > max.Z)
            {
                max.Z = v.Z;
            }
        }

        return new AABB((min + max) / 2, max - min);
    }

    public static bool operator==(AABB lhs, AABB rhs)
    {
        return lhs.min == rhs.min &&
            lhs.max == rhs.max;
    }

    public static bool operator !=(AABB lhs, AABB rhs)
    {
        return lhs.min != rhs.min ||
            lhs.max != rhs.max;
    }

    public override bool Equals([NotNullWhen(true)] object obj)
    {
        if(obj is not AABB rhs)
        {
            return false;
        }

        return this == rhs;
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(min, max);
    }
}
