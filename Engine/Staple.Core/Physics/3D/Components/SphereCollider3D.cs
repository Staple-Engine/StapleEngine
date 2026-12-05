namespace Staple;

/// <summary>
/// Represents a 3D sphere collider
/// </summary>
public partial class SphereCollider3D : Collider3D
{
    /// <summary>
    /// The radius of the sphere
    /// </summary>
    public partial float radius { get; set; }

    public SphereCollider3D()
    {
        radius = 0.5f;
    }
}
