namespace Staple;

/// <summary>
/// Represents a 3D cylinder collider
/// </summary>
public partial class CylinderCollider3D : Collider3D
{
    /// <summary>
    /// The height of the cylinder
    /// </summary>
    public partial float height { get; set; }

    /// <summary>
    /// The radius of the cylinder
    /// </summary>
    public partial float radius { get; set; }

    public CylinderCollider3D()
    {
        height = radius = 1;
    }
}
