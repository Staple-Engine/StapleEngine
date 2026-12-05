namespace Staple;

/// <summary>
/// Represents a 3D capsule collider
/// </summary>
public partial class CapsuleCollider3D : Collider3D
{
    /// <summary>
    /// The height of the capsule
    /// </summary>
    public partial float height { get; set; }

    /// <summary>
    /// The radius of the capsule
    /// </summary>
    public partial float radius { get; set; }

    public CapsuleCollider3D()
    {
        height = radius = 1;
    }
}
