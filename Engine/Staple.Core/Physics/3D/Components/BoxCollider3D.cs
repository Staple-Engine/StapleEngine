using System.Numerics;

namespace Staple;

/// <summary>
/// Represents a 3D box collider
/// </summary>
public partial class BoxCollider3D : Collider3D
{
    /// <summary>
    /// Size of the box
    /// </summary>
    public partial Vector3 size { get; set; }

    public BoxCollider3D()
    {
        size = Vector3.One;
    }
}
